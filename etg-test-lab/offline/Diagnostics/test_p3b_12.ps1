#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$source = Join-Path $root 'src/World/EtgMultiplayerNativeEnemyObstacles.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not [IO.File]::Exists($csc)) { throw "Missing Framework64 C# compiler: $csc" }
$dir = Join-Path $env:TEMP ('.p3b12-' + [guid]::NewGuid().ToString('N'))
$fixture = Join-Path $dir 'Fixture.cs'
$mutant = Join-Path $dir 'Mutation.cs'
$exe = Join-Path $dir 'Fixture.exe'
$code = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace Dungeonator {
    public class RoomHandler {
        public readonly HashSet<OccupiedCells> Registered = new HashSet<OccupiedCells>();
    }
}
namespace UnityEngine {
    public class Transform {
        public Transform parent;
        public NativeEnemyQuarantine Marker;
        public T GetComponent<T>() where T : class { return Marker as T; }
    }
}
public class OccupiedCells {
    private RoomHandler m_cachedRoom;
    public RoomHandler CurrentRoom;
    public OccupiedCells(RoomHandler registered, RoomHandler moved) {
        m_cachedRoom = registered; CurrentRoom = moved;
        if (m_cachedRoom != null) m_cachedRoom.Registered.Add(this);
    }
}
public class PlacedBlockerConfigurable {
    private List<OccupiedCells> m_allOccupiedCells;
    public readonly Transform transform = new Transform();
    public bool Active;
    public List<OccupiedCells> Cells { get { return m_allOccupiedCells; } }
    public PlacedBlockerConfigurable(bool active, List<OccupiedCells> cells) { Active = active; m_allOccupiedCells = cells; }
    public void ConfigureOnPlacement(RoomHandler room) { }
}
namespace Pathfinding {
    public class Pathfinder {
        private static readonly Pathfinder singleton = new Pathfinder();
        public static bool HasInstance;
        public static Pathfinder Instance {
            get { if (!HasInstance) throw new Exception("unexpected Pathfinder.Instance"); return singleton; }
        }
        public readonly List<OccupiedCells> Removed = new List<OccupiedCells>();
        public void DeregisterObstacle(OccupiedCells cells, RoomHandler room) {
            if (room == null || !room.Registered.Remove(cells)) throw new Exception("wrong deregistration room or duplicate");
            Removed.Add(cells);
        }
    }
}
namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type t, string name) {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0) return null;
            return t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name); }
    }
    public class HarmonyMethod {
        public readonly MethodInfo Target;
        public HarmonyMethod(Type t, string name) { Target = t.GetMethod(name); }
    }
    public class Harmony {
        public int Patches;
        public void Patch(MethodInfo original, HarmonyMethod prefix) {
            Fixture.Check(original == typeof(PlacedBlockerConfigurable).GetMethod("ConfigureOnPlacement")
                && prefix.Target == typeof(EtgMultiplayerPlugin).GetMethod("NativeQuarantineBlockerPrefix")
                && prefix.Target.ReturnType == typeof(bool) && prefix.Target.IsStatic
                && prefix.Target.GetParameters()[0].Name == "__instance"
                && prefix.Target.GetParameters()[0].ParameterType == typeof(PlacedBlockerConfigurable), "patch ABI");
            ++Patches;
        }
    }
}
namespace EtgMultiplayer {
    public class NativeEnemyQuarantine {
        public readonly List<PlacedBlockerConfigurable> Children = new List<PlacedBlockerConfigurable>();
        public static List<PlacedBlockerConfigurable> Scratch;
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> output) where T : PlacedBlockerConfigurable {
            if (Scratch != null && !ReferenceEquals(output, Scratch)) throw new Exception("scratch not reused");
            Fixture.Check(output.Count == 0, "scratch not empty on entry");
            Scratch = (List<PlacedBlockerConfigurable>)(object)output;
            for (int i = 0; i < Children.Count; i++) {
                PlacedBlockerConfigurable b = Children[i];
                if (b == null || includeInactive || b.Active) output.Add((T)b);
            }
        }
    }
    public partial class EtgMultiplayerPlugin {
        public void Install(Harmony h) { InstallNativeEnemyObstacleHooks(h); }
    }
}
public static class Fixture {
    public static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static void Run() {
        var plugin = new EtgMultiplayerPlugin(); var h = new Harmony();
        if (Environment.GetCommandLineArgs().Length > 1) {
            try { plugin.Install(h); }
            catch (MissingFieldException e) {
                Check(e.Message == "Native quarantine obstacle fields unavailable" && h.Patches == 0, "missing field guard");
                return;
            }
            throw new Exception("installer did not reject missing field");
        }
        plugin.Install(h); Check(h.Patches == 1, "installer");
        var q = new NativeEnemyQuarantine();
        var a = new RoomHandler(); var b = new RoomHandler(); var c = new RoomHandler();
        var first = new OccupiedCells(a, b); var second = new OccupiedCells(c, b);
        var unrelated = new OccupiedCells(b, b); var noRoom = new OccupiedCells(null, b);
        var list = new List<OccupiedCells> { null, first, noRoom, second };
        var inactive = new PlacedBlockerConfigurable(false, list);
        var empty = new PlacedBlockerConfigurable(true, new List<OccupiedCells>());
        q.Children.Add(null); q.Children.Add(inactive); q.Children.Add(empty);
        q.Children.Add(new PlacedBlockerConfigurable(true, null));
        Check(EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(null)
            && EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(inactive), "unmarked placement");
        var grandparent = new Transform(); var parent = new Transform(); parent.parent = grandparent;
        inactive.transform.parent = parent; grandparent.Marker = q;
        Check(!EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(inactive), "ancestor marker");
        grandparent.Marker = null; inactive.transform.Marker = q;
        Check(!EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(inactive), "self marker");
        EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(null);
        Pathfinder.HasInstance = true;
        EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(q);
        var log = Pathfinder.Instance.Removed;
        Check(log.Count == 2 && log[0] == first && log[1] == second
            && a.Registered.Count == 0 && c.Registered.Count == 0
            && b.Registered.Count == 1 && b.Registered.Contains(unrelated), "release original rooms only");
        Check(list.Count == 0 && inactive.Cells == null && empty.Cells == null
            && NativeEnemyQuarantine.Scratch.Count == 0, "clear lists and drop blocker fields");
        EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(q);
        Check(log.Count == 2 && NativeEnemyQuarantine.Scratch.Count == 0, "repeat release");
        var registered = new OccupiedCells(a, b); var offlineList = new List<OccupiedCells> { registered };
        var offline = new PlacedBlockerConfigurable(true, offlineList);
        var another = new NativeEnemyQuarantine(); another.Children.Add(offline);
        Pathfinder.HasInstance = false;
        EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(another);
        Check(a.Registered.Contains(registered) && log.Count == 2 && offlineList.Count == 0
            && offline.Cells == null && NativeEnemyQuarantine.Scratch.Count == 0, "release without Pathfinder");
    }
    public static int Main() {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine("FIXTURE: " + e.Message); return 1; }
    }
}
'@
function Build-Fixture([string]$product) {
    & $csc /nologo /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /warnaserror /optimize+ /target:exe ("/out:" + $exe) $product $fixture
    if ($LASTEXITCODE -ne 0) { throw "C#5 compilation failed ($LASTEXITCODE)" }
}
$initialTemp, $initialTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $dir -ErrorAction Stop
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($fixture, $code)
    Build-Fixture $source
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Release fixture failed ($LASTEXITCODE)" }
    foreach ($missing in 'm_allOccupiedCells', 'm_cachedRoom') {
        & $exe $missing
        if ($LASTEXITCODE -ne 0) { throw "Missing-field case $missing failed ($LASTEXITCODE)" }
    }
    # Compile and execute independent, single-fault controls in the same fixture.
    $original = [IO.File]::ReadAllText($source)
    $controls = @(
        @{ Old='(RoomHandler)quarantineCellRoom.GetValue(cells[j])'; New='cells[j].CurrentRoom'; Error='wrong deregistration room or duplicate' }
        @{ Old='(true, quarantineBlockers)'; New='(false, quarantineBlockers)'; Error='release original rooms only' }
        @{ Old='cells.Clear();'; New=';'; Error='clear lists and drop blocker fields' }
        @{ Old='quarantineBlockerCells.SetValue(blocker, null);'; New=';'; Error='clear lists and drop blocker fields' }
        @{ Old='quarantineBlockers.Clear();'; New=';'; Error='clear lists and drop blocker fields' }
        @{ Old='Pathfinder.HasInstance && room != null'; New='room != null'; Error='unexpected Pathfinder.Instance' }
    )
    foreach ($control in $controls) {
        $needle = $control.Old
        if ($original.IndexOf($needle, [StringComparison]::Ordinal) -lt 0 -or
            $original.IndexOf($needle, [StringComparison]::Ordinal) -ne $original.LastIndexOf($needle, [StringComparison]::Ordinal)) {
            throw "Mutation anchor missing or ambiguous: $needle"
        }
        [IO.File]::WriteAllText($mutant, $original.Replace($needle, $control.New))
        Build-Fixture $mutant
        $result = (& $exe 2>&1 | Out-String).Trim()
        if ($LASTEXITCODE -ne 1 -or $result -cne ('FIXTURE: ' + $control.Error)) {
            throw "Negative control $needle exited $LASTEXITCODE with $result"
        }
    }
    Write-Output 'PASS D12 Framework64 C#5: Harmony binding and both missing fields; ancestor/self/ordinary; inactive and null children, distinct original rooms, moved room, null room, no Pathfinder, repeat, scratch reuse; 6/6 negatives'
} finally {
    $env:TEMP, $env:TMP = $initialTemp, $initialTmp
    foreach ($file in $fixture, $mutant, $exe) {
        if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir, $false)
}
