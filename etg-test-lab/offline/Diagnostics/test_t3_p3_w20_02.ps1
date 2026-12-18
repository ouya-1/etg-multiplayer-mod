$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$source = [IO.File]::ReadAllText((Join-Path $root 'src/Runtime/EtgMultiplayerModLoggingShutdown.cs'))
$bridge = [IO.File]::ReadAllText((Join-Path $root 'src/Diagnostics/EtgMultiplayerPerfSwitches.cs'))
if ($source -notmatch 'internal sealed class ShutdownLogFlow' -or $source -match 'partial class EtgMultiplayerPlugin') { throw 'Extraction boundary' }
$stub = @'
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace BepInEx { public static class Paths { public static string PluginPath; } }
namespace BepInEx.Configuration { public class ConfigEntry<T> { public T Value; } }
namespace BepInEx.Logging { public class ManualLogSource { public string Warning, Info, Error; public void LogInfo(string m) { Info=m; } public void LogError(string m) { Error=m; } public void LogWarning(string m) { Warning=m; } } }
namespace EtgMultiplayer {
    internal enum LinkState { Idle, Connected }
    internal enum ChannelId { Control, State, Event, Bulk }
    internal struct PeerHandle { }
    internal partial class EtgMultiplayerPlugin {
        internal struct LinkTraceEntry { public float at; public byte type, channel; public bool tx; }
        internal class Peer {
            public uint peerDatagramsSent, datagramSentBase, peerDatagramsDecoded, datagramDecodedBase, datagramsSentTo;
            public bool hasDatagramBaseline; public int assignedSlot, traceWrites;
            public float lastRx, rttMs, lastTxAt;
            public LinkTraceEntry[] trace = new LinkTraceEntry[2];
        }
    }
    public static class ShutdownProbe {
        static void Check(bool b, string m) { if (!b) throw new System.Exception(m); }
        class Sink : System.IO.StreamWriter {
            internal int Flushes, Closes; internal bool FailWrite, FailFlush, FailClose;
            internal Sink(System.IO.Stream m) : base(m, new System.Text.UTF8Encoding(false), 1024, true) { }
            public override void Write(string v) { if (FailWrite) throw new System.IO.IOException("write"); base.Write(v); }
            public override void Flush() { Flushes++; if (FailFlush) throw new System.IO.IOException("flush"); base.Flush(); }
            public override void Close() { Closes++; if (FailClose) throw new System.IO.IOException("close"); base.Close(); }
        }
        public static void Run() {
            new EtgMultiplayerPlugin().CheckBridge();
            ShutdownLogFlow a = new ShutdownLogFlow(), b = new ShutdownLogFlow();
            BepInEx.Logging.ManualLogSource log = new BepInEx.Logging.ManualLogSource();
            System.IO.MemoryStream m = new System.IO.MemoryStream(), n = new System.IO.MemoryStream();
            Sink x = new Sink(m), y = new Sink(n); System.IO.StreamWriter w=x, z=y;
            a.WriteFileLog(ref w, log, "buffered", false); b.WriteFileLog(ref z, log, "independent", false);
            a.TickFileLog(ref w, log, .75f); b.TickFileLog(ref z, log, .75f);
            Check(x.Flushes==0 && y.Flushes==0 && m.Length==0 && n.Length==0,"buffering/independent timers");
            a.TickFileLog(ref w, log, .25f); Check(x.Flushes==1 && y.Flushes==0,"deadline");
            a.WriteFileLog(ref w, log, "critical", true); Check(x.Flushes==2,"immediate flush");
            a.TickFileLog(ref w, log, 20f); Check(x.Flushes==2,"clean does not flush");
            a.WriteFileLog(ref w, log, "pending", false); a.CloseFileLog(ref w, log, "final"); a.CloseFileLog(ref w,log,"unreachable");
            string t=System.Text.Encoding.UTF8.GetString(m.ToArray()); int i=t.IndexOf("buffered"), j=t.IndexOf("critical"), k=t.IndexOf("pending"), l=t.IndexOf("final");
            Check(w==null && x.Closes==1 && i>=0 && i<j && j<k && k<l && !t.Contains("unreachable"),"last flush/order/repeated close");
            b.TickFileLog(ref z, log, .25f); Check(y.Flushes==1 && z==y,"independent lifecycle");
            y.FailWrite=true; b.WriteFileLog(ref z,log,"bad",true); Check(z==null && log.Warning=="File log disabled: write","write failure");
            b.WriteFileLog(ref z,log,"disabled",true); b.FlushFileLog(ref z,log); b.CloseFileLog(ref z,log,"disabled");
            Sink f=new Sink(new System.IO.MemoryStream()); z=f; f.FailFlush=true;
            b.WriteFileLog(ref z,log,"badflush",true); Check(z==null && log.Warning=="File log disabled: flush","flush failure");
            Sink c=new Sink(new System.IO.MemoryStream()); z=c; c.FailClose=true;
            b.CloseFileLog(ref z,log,"badclose"); Check(z==null && log.Warning=="File log close failed: close","close failure");
            EtgMultiplayerPlugin.Peer p=new EtgMultiplayerPlugin.Peer(), other=new EtgMultiplayerPlugin.Peer();
            UnityEngine.Time.unscaledTime=1f; ShutdownLogFlow.NotePeerTrace(p,1,0,false,2);
            UnityEngine.Time.unscaledTime=2f; ShutdownLogFlow.NotePeerTrace(p,2,1,true,2);
            UnityEngine.Time.unscaledTime=3f; ShutdownLogFlow.NotePeerTrace(p,3,2,false,2);
            System.Text.StringBuilder sb=new System.Text.StringBuilder(); a.AppendPeerTrace(sb,p,2);
            Check(sb.ToString()=="tx0x02/state@-1000ms,rx0x03/event@0ms","trace rollover/chronology");
            sb.Length=0; b.AppendPeerTrace(sb,other,2); Check(sb.ToString()=="-","independent trace");
        }
    }
}
'@
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($bridge,$options)
$errors=@($tree.GetDiagnostics() | Where-Object Severity -eq Error)
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
# Exercise the actual plugin entry points against the same logger/writer used by callers.
$hostClass=$tree.GetRoot().DescendantNodes() | Where-Object { $_.Kind().ToString() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' } | Select-Object -First 1
$names=@('Log','fileLog','ModLoggingShutdownTailState','modLoggingShutdownTail','LogBoth','LogCritical','WriteFileLog','TickFileLog','FlushFileLog','CloseFileLog')
$members=@(foreach ($member in $hostClass.Members) {
    $name=if ($member.Kind().ToString() -eq 'FieldDeclaration') {$member.Declaration.Variables[0].Identifier.ValueText} else {$member.Identifier.ValueText}
    if ($name -cin $names) { $member.ToString() }
})
if ($members.Count -ne $names.Count) { throw 'Missing or ambiguous production logging bridge' }
$hostHarness = @'
namespace EtgMultiplayer {
    internal partial class EtgMultiplayerPlugin {
        int samples;
        void ProfileLog() { samples++; }
        internal void CheckBridge() {
            System.IO.MemoryStream m=new System.IO.MemoryStream();
            BepInEx.Logging.ManualLogSource logger=new BepInEx.Logging.ManualLogSource();
            Log=logger; fileLog=new System.IO.StreamWriter(m,new System.Text.UTF8Encoding(false),1024,true);
            LogBoth("ordinary");
            if (m.Length!=0 || logger.Info!="ordinary") throw new System.Exception("LogBoth bridge");
            LogCritical("urgent");
            if (m.Length==0 || logger.Error!="urgent" || samples!=2 || !object.ReferenceEquals(Log,logger)) throw new System.Exception("LogCritical bridge");
            CloseFileLog("shutdown"); CloseFileLog("ignored");
            if (fileLog!=null || !System.Text.Encoding.UTF8.GetString(m.ToArray()).Contains("shutdown")) throw new System.Exception("host close");
        }
'@
$hostHarness += [char]10 + ($members -join [char]10) + [char]10 + ' } }'
Add-Type -TypeDefinition ("#pragma warning disable 0649" + [char]10 + $source + [char]10 + $stub + [char]10 + $hostHarness) -CompilerOptions '/langversion:5'
[EtgMultiplayer.ShutdownProbe]::Run()
'PASS T3-P3-W20-02: C# 5 logging service, shutdown order, isolation, failures, peer ledger and host syntax.'
