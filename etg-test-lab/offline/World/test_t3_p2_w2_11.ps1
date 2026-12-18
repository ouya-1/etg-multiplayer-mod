$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$map = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerMapTeleport.cs'))
$prof = [IO.File]::ReadAllText((Join-Path $src 'Diagnostics/EtgMultiplayerProfiler.cs'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/nowarn:1701,1702','/langversion:5' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class PadAuditW211
{
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly string[] Facade = {"mapPadLookups","mapPadSceneScans","mapPadLookupTicks"};
    static readonly string[] Backing = {"profiledPadLookups","profiledPadSceneScans","profiledPadLookupTicks"};
    const string Owner = "mapPadLookupMetrics";
    const string Core = "MapPadLookupMetricsCore";

    static bool Protected(SyntaxNode n)
    {
        return n.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(i =>
            i.Identifier.ValueText == Owner || Backing.Contains(i.Identifier.ValueText) || Facade.Contains(i.Identifier.ValueText));
    }

    static bool Invalid(SyntaxNode n)
    {
        var a = n as AssignmentExpressionSyntax;
        if (a != null && Protected(a.Left)) return true;
        var arg = n as ArgumentSyntax;
        if (arg != null && arg.RefKindKeyword.RawKind != 0 && Protected(arg.Expression)) return true;
        var post = n as PostfixUnaryExpressionSyntax;
        if (post != null && Protected(post.Operand)) return true;
        var pre = n as PrefixUnaryExpressionSyntax;
        if (pre != null && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression))
            && Protected(pre.Operand)) return true;
        var id = n as IdentifierNameSyntax;
        if (id == null) return false;
        if (Backing.Contains(id.Identifier.ValueText)) return true;
        if (id.Identifier.ValueText != Owner) return false;
        var access = id.Parent as MemberAccessExpressionSyntax;
        if (access == null || access.Expression != id) return true;
        var method = id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var property = id.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
        if (property != null) return !Facade.Contains(property.Identifier.ValueText);
        if (method == null || !(access.Parent is InvocationExpressionSyntax)) return true;
        string command = access.Name.Identifier.ValueText;
        return !(method.Identifier.ValueText == "DiscoverMapPad" && new[]{"BeginLookup","BeginSceneScan","FinishLookup"}.Contains(command)
             || method.Identifier.ValueText == "Reset" && command == "ResetWindow" && Path.GetFileName(n.SyntaxTree.FilePath) == "EtgMultiplayerProfiler.cs");
    }

    public static string Run(string root)
    {
        int sources = 0, owners = 0, cores = 0, getters = 0, reads = 0, uses = 0, controls = 0, fields = 0;
        foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file);
            sources++;
            var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (error != null) throw new Exception(error.ToString());
            bool map = Path.GetFileName(file) == "EtgMultiplayerMapTeleport.cs";
            var nodes = tree.GetRoot().DescendantNodes();
            foreach (var node in nodes)
            {
                var field = node as FieldDeclarationSyntax;
                if (field != null && field.Parent is ClassDeclarationSyntax &&
                    ((ClassDeclarationSyntax)field.Parent).Identifier.ValueText == "EtgMultiplayerPlugin")
                {
                    foreach (var variable in field.Declaration.Variables)
                    {
                        string key = variable.Identifier.ValueText;
                        if (map && !field.Modifiers.Any(SyntaxKind.StaticKeyword) && !field.Modifiers.Any(SyntaxKind.ConstKeyword)) fields++;
                        if (Facade.Contains(key) || Backing.Contains(key)) throw new Exception("Direct field: " + key);
                        if (key != Owner) continue;
                        if (!map || field.ToString() != "private readonly MapPadLookupMetricsCore mapPadLookupMetrics = new MapPadLookupMetricsCore();")
                            throw new Exception("Wrong owner");
                        owners++;
                    }
                }
                var cls = node as ClassDeclarationSyntax;
                if (cls != null && cls.Identifier.ValueText == Core)
                {
                    if (!map || !cls.Modifiers.Any(SyntaxKind.PrivateKeyword) || !cls.Modifiers.Any(SyntaxKind.SealedKeyword))
                        throw new Exception("Only private sealed Core");
                    if (cls.Members.OfType<FieldDeclarationSyntax>().Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword)
                        || f.Modifiers.Any(SyntaxKind.StaticKeyword))) throw new Exception("Shared or exposed state");
                    cores++;
                }
                var prop = node as PropertyDeclarationSyntax;
                if (prop != null && Facade.Contains(prop.Identifier.ValueText))
                {
                    if (!map || !prop.Modifiers.Any(SyntaxKind.PrivateKeyword) || prop.AccessorList.Accessors.Count != 1 ||
                        !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) throw new Exception("Writable facade");
                    getters++;
                }
                var id = node as IdentifierNameSyntax;
                if (id != null && id.Identifier.ValueText == Owner) uses++;
                if (id != null && Facade.Contains(id.Identifier.ValueText)) reads++;
                if (map && node.Ancestors().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == Core)) continue;
                if (Invalid(node)) throw new Exception(file + ": forbidden mutation or escape: " + node);
            }
        }
        foreach (var mutation in new[]{"mapPadLookups++;","--this.mapPadSceneScans;","mapPadLookupTicks += 1;",
            "F(ref mapPadLookups);","F(out mapPadSceneScans);","profiledPadLookupTicks = 0;",
            "mapPadLookupMetrics.ResetWindow();","Leak(mapPadLookupMetrics);","mapPadLookupMetrics.Lookups = 1;"})
        {
            var bad = CSharpSyntaxTree.ParseText("class Broken { void Bad() { " + mutation + " } }", Options);
            if (!bad.GetRoot().DescendantNodes().Any(Invalid)) throw new Exception("Missed: " + mutation);
            controls++;
        }
        if (owners != 1 || cores != 1 || getters != 3 || uses != 7 || reads != 3) throw new Exception("Unexpected owners, calls or readers");
        return "Roslyn C#5 src=" + sources + " MapTeleportFields=" + fields + " owner=1 getters=3 reads=3 externalWrites/ref/out=0 negatives=" + controls;
    }
}
'@
[PadAuditW211]::Run($src)
function Slice([string]$text,[string]$a,[string]$b) {
    $i = $text.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) {throw "Missing $a"}
    $j = $text.IndexOf($b,$i,[StringComparison]::Ordinal)
    if ($j -lt 0) {throw "Missing $b"}
    $text.Substring($i,$j-$i)
}
function Order([string]$text,[string[]]$parts) {
    $i = 0
    foreach ($step in $parts) {
        $i = $text.IndexOf($step,$i,[StringComparison]::Ordinal)
        if ($i -lt 0) {throw "Missing/out of order: $step"}
        $i += $step.Length
    }
}
$body = Slice $map 'private sealed class MapPadLookupMetricsCore' 'private bool HasActiveMapTeleporter('
Order $body @('internal void ResetWindow()', 'profiledPadLookups = profiledPadSceneScans = 0;', 'profiledPadLookupTicks = 0;', 'private MapPadBinding DiscoverMapPad(', 'bool profile = profileEnabled;', 'long started = profile ? profileClock.ElapsedTicks : 0L;', 'if (profile) mapPadLookupMetrics.BeginLookup();', 'GetComponentInChildren<TeleporterController>(true)', 'if (pad == null)', 'if (profile) mapPadLookupMetrics.BeginSceneScan();', 'room.GetComponentsInRoom<TeleporterController>()', 'if (profile) mapPadLookupMetrics.FinishLookup(started, profileClock.ElapsedTicks);', 'MasteryTeleporterRoomField.GetValue(pad)', 'mapPadBindings.TryGetValue')
Order $map @('private void ReconcileMapTeleporter(', 'MapPadBinding binding = CachedMapPad(room);', 'if (binding != null', 'if (binding == null) binding = DiscoverMapPad(room);')
Order $prof @('.Append(" padLookups=").Append(mapPadLookups).Append(" padSceneScans=").Append(mapPadSceneScans)', '.Append(" padLookupMs=").Append((1000.0 * mapPadLookupTicks / System.Diagnostics.Stopwatch.Frequency).ToString("0.000"))', 'private void Reset()', 'profilerState.profileQueueSamples = 0;', 'mapPadLookupMetrics.ResetWindow();', 'profilerState.profileRetries = 0;')
$reset = Slice $prof 'mapPadLookupMetrics.ResetWindow();' 'profilerState.profileRetries = 0;'
# Compile actual production Core, facades, lookup, cache and the profiler's reset
# statement in one isolated C#5 projection. Only the Unity/clock inputs are fakes.
$fixture = @'
using System;
using System.Collections.Generic;

public class EtgMultiplayerPlugin
{
    private class GameObject {}
    private class Transform
    {
        public int childCount = 0;
        public Transform parent = null;
        public TeleporterController candidate;
        public T GetComponentInChildren<T>(bool inactive) where T:class { return candidate as T; }
    }
    private class TeleporterController
    {
        public Transform transform = new Transform();
        public RoomHandler room;
    }
    private class RoomHandler
    {
        public Transform hierarchyParent = new Transform();
        public TeleporterController fallback;
        public int scans;
        public List<T> GetComponentsInRoom<T>() where T:class
        {
            scans++;
            return fallback == null ? null : new List<T> { fallback as T };
        }
    }
    private static class Time { public static float unscaledTime = 1; }
    private class Clock
    {
        public long tick, step;
        public int reads;
        public long ElapsedTicks { get { reads++; tick += step; return tick; } }
    }
    private class Field
    {
        public bool fail;
        public RoomHandler GetValue(TeleporterController pad)
        {
            if (fail) throw new InvalidOperationException("binding");
            return pad.room;
        }
    }
    private readonly Field MasteryTeleporterRoomField = new Field();
    private bool profileEnabled;
    private readonly Clock profileClock = new Clock();
    // PRODUCTION
    private void Reset() { /* PROFILER */ }

    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }
    private void Expect(int lookups, int scans, long ticks, string label)
    {
        Check(mapPadLookups == lookups && mapPadSceneScans == scans && mapPadLookupTicks == ticks, label);
    }
    public static string Run()
    {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        a.Expect(0, 0, 0, "default A");
        b.Expect(0, 0, 0, "default B");
        Check(!ReferenceEquals(a.mapPadLookupMetrics, b.mapPadLookupMetrics), "instances");
        var room = new RoomHandler();
        var pad = new TeleporterController { room = room };
        room.fallback = pad;
        Check(a.DiscoverMapPad(room).pad == pad && room.scans == 1, "disabled still discovers");
        Check(a.profileClock.reads == 0, "disabled clock");
        a.Expect(0, 0, 0, "disabled");
        a.profileEnabled = true;
        a.profileClock.tick = 500;
        a.profileClock.step = 17;
        room.hierarchyParent.candidate = pad;
        var binding = a.DiscoverMapPad(room);
        Check(binding.pad == pad && room.scans == 1, "hierarchy wins");
        a.Expect(1, 0, 17, "hierarchy");
        Check(a.CachedMapPad(room) == binding && a.profileClock.reads == 2, "positive cache");
        a.Expect(1, 0, 17, "cache silent");
        room.hierarchyParent.candidate = null;
        a.profileClock.step = 3000000000L;
        Check(a.DiscoverMapPad(room).pad == pad && room.scans == 2, "fallback hit");
        a.Expect(2, 1, 3000000017L, "long duration");
        room.fallback = null;
        a.profileClock.step = 5;
        var miss = a.DiscoverMapPad(room);
        Check(miss.pad == null && a.CachedMapPad(room) == miss, "timed miss");
        a.Expect(3, 2, 3000000022L, "fallback miss");
        Check(a.profileClock.reads == 6, "two reads per discovery");
        Time.unscaledTime += 1;
        Check(a.CachedMapPad(room) == null && a.profileClock.reads == 6, "expired cache");
        room.hierarchyParent.candidate = new TeleporterController { room = new RoomHandler() };
        Check(a.DiscoverMapPad(room).pad == null && room.scans == 3, "wrong room no second search");
        a.Expect(4, 2, 3000000027L, "rejected still timed");
        a.MasteryTeleporterRoomField.fail = true;
        bool threw = false;
        try { a.DiscoverMapPad(room); } catch (InvalidOperationException) { threw = true; }
        Check(threw, "validation exception");
        a.Expect(5, 2, 3000000032L, "ticks before validation");
        b.Expect(0, 0, 0, "isolated B");
        b.profileEnabled = true;
        b.profileClock.step = 2;
        b.DiscoverMapPad(new RoomHandler());
        a.Reset();
        a.Expect(0, 0, 0, "profiler reset");
        b.Expect(1, 1, 2, "reset isolated");
        a.Reset();
        a.Expect(0, 0, 0, "reset idempotent");
        a.MasteryTeleporterRoomField.fail = false;
        room.hierarchyParent.candidate = pad;
        a.DiscoverMapPad(room);
        a.Expect(1, 0, 5, "next window");
        return "PASS T3-P2-W2-11 C#5 in-memory checks=" + checks + " order/cache/reset/instances";
    }
}
'@
$fixture = $fixture.Replace('// PRODUCTION',$body).Replace('/* PROFILER */',$reset)
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayerPlugin]::Run()
