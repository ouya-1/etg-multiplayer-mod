# #2853: compile the real capability contract with an offline, two-instance host.
$ErrorActionPreference = 'Stop'
$source = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src/Runtime/EtgPluginContext.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-p3b-01-' + [guid]::NewGuid().ToString('N'))
$probe = Join-Path $dir 'Probe.cs'
$exe = Join-Path $dir 'Probe.exe'
[void](New-Item -ItemType Directory -Path $dir)
try {
    [IO.File]::WriteAllText($probe, @'
using System;
using System.Reflection;
using EtgMultiplayer;

// These names exist only in the offline fixture, to exercise the rejection paths.
namespace EtgMultiplayer { internal sealed class EtgMultiplayerPlugin { } }
namespace BepInEx.Configuration { internal sealed class ConfigFile { } }

namespace P3B01
{
    internal sealed class Role : IEtgSessionRoleView
    {
        public bool Hosting { get; set; }
        public bool HasManualPeer;
        public bool IsClient { get { return HasManualPeer; } }
        public bool IsConnected { get; set; }
        public bool SessionStarted { get; set; }
        public byte LocalSlot { get; set; }
        public uint SessionEpoch { get; set; }
        public int LocalFloor { get; set; }
        public int HostFloorCounter { get; set; }
    }

    internal sealed class Config : IEtgConfigView
    {
        public bool DebugModeEnabled { get; set; }
        public float SendRateHz { get; set; }
        public float LogInterval { get; set; }
    }

    internal sealed class Sink : IEtgDiagnosticsSink
    {
        public string Last;
        public int Count;
        public void LogBoth(string message) { Last = message; Count++; }
    }

    interface IPluginLeak { EtgMultiplayerPlugin Plugin { get; } }
    interface IConfigLeak { BepInEx.Configuration.ConfigFile Config { get; } }
    interface IWritable { int Floor { get; set; } }
    sealed class StaticLeak { public static int Slot = 1; }
    sealed class SharedView { public static readonly Role Session = new Role(); }

    internal static class Probe
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
        }

        // Only scalar reads or a one-string sink. Object, generic resolvers and
        // containers would bypass the capability boundary just as surely as a plugin getter.
        static bool Narrow(Type port)
        {
            foreach (Type parent in port.GetInterfaces()) if (!Narrow(parent)) return false;
            foreach (MethodInfo method in port.GetMethods())
            {
                Type t = method.ReturnType;
                ParameterInfo[] p = method.GetParameters();
                if (method.IsGenericMethod) return false;
                if (port == typeof(IEtgDiagnosticsSink) && method.Name == "LogBoth" && t == typeof(void)
                    && p.Length == 1 && p[0].ParameterType == typeof(string)) continue;
                if (!method.IsSpecialName || !method.Name.StartsWith("get_", StringComparison.Ordinal)
                    || p.Length != 0 || !(t.IsPrimitive || t == typeof(string))) return false;
            }
            return true;
        }

        static bool NoSharedState(Type context)
        {
            foreach (FieldInfo f in context.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (!f.IsLiteral && (!f.IsInitOnly || !(f.FieldType.IsPrimitive || f.FieldType == typeof(string))))
                    return false;
            return true;
        }

        static long Cycle(EtgPluginContext a, EtgPluginContext b, int count)
        {
            long sum = 0;
            for (int i = 0; i < count; i++)
            {
                EtgPluginContext c = (i & 1) == 0 ? a : b;
                IEtgSessionRoleView s = c.Session;
                IEtgConfigView f = c.Config;
                sum += (s.Hosting ? 1 : 0) + (s.IsClient ? 1 : 0) + (s.IsConnected ? 1 : 0)
                    + (s.SessionStarted ? 1 : 0) + s.LocalSlot + (long)s.SessionEpoch + s.LocalFloor
                    + s.HostFloorCounter + (f.DebugModeEnabled ? 1 : 0) + (int)f.SendRateHz + (int)f.LogInterval;
                c.Diagnostics.LogBoth("tick");
            }
            return sum;
        }

        static void Main()
        {
            foreach (Type t in typeof(EtgPluginContext).Assembly.GetTypes())
                if (t.IsInterface && t.Namespace == "EtgMultiplayer")
                    Check(Narrow(t), "unsafe capability: " + t.Name);
            Check(NoSharedState(typeof(EtgPluginContext)), "shared context state");
            Check(!Narrow(typeof(IPluginLeak)) && !Narrow(typeof(IConfigLeak)) && !Narrow(typeof(IWritable))
                && !NoSharedState(typeof(StaticLeak)) && !NoSharedState(typeof(SharedView)), "negative controls");

            Role ra = new Role(), rb = new Role { HasManualPeer = true };
            Config fa = new Config(), fb = new Config { SendRateHz = 30, LogInterval = 7 };
            Sink da = new Sink(), db = new Sink();
            EtgPluginContext a = new EtgPluginContext(ra, fa, da), b = new EtgPluginContext(rb, fb, db);
            Check(!a.Session.Hosting && !a.Session.IsClient, "idle is not a client");
            Check(b.Session.IsClient && !b.Session.IsConnected && !b.Session.SessionStarted, "connecting is not started");
            ra.Hosting = true; ra.SessionStarted = true; ra.SessionEpoch = uint.MaxValue; ra.HostFloorCounter = 23;
            rb.IsConnected = true; rb.LocalSlot = 3; rb.SessionEpoch = 9; rb.LocalFloor = 17;
            fa.DebugModeEnabled = true; fa.SendRateHz = 60; fa.LogInterval = 5;
            Check(a.Session.Hosting && !a.Session.IsClient && !a.Session.IsConnected && a.Session.SessionStarted
                && a.Session.LocalSlot == 0 && a.Session.SessionEpoch == uint.MaxValue
                && a.Session.LocalFloor == 0 && a.Session.HostFloorCounter == 23, "host state");
            Check(!b.Session.Hosting && b.Session.IsClient && b.Session.IsConnected && !b.Session.SessionStarted
                && b.Session.LocalSlot == 3 && b.Session.SessionEpoch == 9
                && b.Session.LocalFloor == 17 && b.Session.HostFloorCounter == 0, "client state");
            fb.SendRateHz = 20;
            Check(a.Config.DebugModeEnabled && a.Config.SendRateHz == 60 && a.Config.LogInterval == 5
                && !b.Config.DebugModeEnabled && b.Config.SendRateHz == 20 && b.Config.LogInterval == 7, "live config");
            a.Diagnostics.LogBoth("a1"); b.Diagnostics.LogBoth("b1"); a.Diagnostics.LogBoth("a2");
            Check(da.Last == "a2" && da.Count == 2 && db.Last == "b1" && db.Count == 1, "misrouted log");

            MethodInfo meter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (meter != null)
            {
                Func<long> bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), meter);
                long each = Cycle(a, b, 2);
                Cycle(a, b, 4096); bytes();
                long before = bytes();
                long total = Cycle(a, b, 32768);
                long delta = bytes() - before;
                Check(total == each * 16384 && delta == 0, "dispatch bytes: " + delta);
                Console.WriteLine("dispatch: 32768 warmed cycles, " + delta + " B (stub sink)");
            }
            else Console.WriteLine("dispatch bytes not measured: Framework counter unavailable");
            Console.WriteLine("PASS: two live contexts; role, config, log isolation; five negative controls");
        }
    }
}
'@)
    & $csc /nologo /noconfig /langversion:5 /platform:x64 /optimize+ /debug- /warnaserror+ /target:exe "/out:$exe" $source $probe
    if ($LASTEXITCODE -ne 0) { throw "Framework64 C# 5 compilation failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Capability probe failed: $LASTEXITCODE" }
}
finally {
    [IO.File]::Delete($exe)
    [IO.File]::Delete($probe)
    [IO.Directory]::Delete($dir)
}
