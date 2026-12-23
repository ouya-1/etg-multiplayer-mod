#requires -Version 7.0
param([switch]$Before)
# Offline: compile the actual sender hook and native circle/flood/cell members.
# Small stand-ins model Unity values and synchronous start; no game assemblies are loaded.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
function Plain([string]$path, [string]$boundary = $root) {
    $full = [IO.Path]::GetFullPath($path)
    for ($p = $full; ; $p = Split-Path -Parent $p) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
        if ($p -eq $boundary) { break }
        if (!$p.StartsWith($boundary + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Outside project: $path"
        }
    }
    if ((Resolve-Path -LiteralPath $full).Path -ne $full) { throw "Unexpected resolved path: $path" }
    $full
}
$null = Plain $PSCommandPath
function Member([string]$source, [string]$name) {
    $pattern = '(?m)^(?<indent>[\t ]+)(?:public|private) [^\r\n]*\b' + [regex]::Escape($name) +
        '\([^)]*\)\s*\{[\s\S]*?^\k<indent>\}'
    $matches = [regex]::Matches($source, $pattern)
    if ($matches.Count -ne 1) { throw "Expected one method: $name" }
    $matches[0].Value
}
$goop = Plain (Resolve-EtgmSrc 'EtgMultiplayerGoop.cs')
$native = [IO.File]::ReadAllText((Plain (Join-Path $root 'decompiled/DeadlyDeadlyGoopManager.cs')))
if ($Before) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $headPath = Resolve-EtgmSrc 'EtgMultiplayerGoop.cs' 'HEAD'
    $source = (git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root show --no-textconv --no-ext-diff "HEAD:$headPath") -join [Environment]::NewLine
    if ($LASTEXITCODE) { throw "git show exited $LASTEXITCODE" }
} else { $source = [IO.File]::ReadAllText($goop) }
$grid = [regex]::Match($native, '(?m)^[\t ]*public static float GOOP_GRID_SIZE = [0-9.]+f;')
if (!$grid.Success) { throw 'Native grid field missing' }
$wire = [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc 'EtgMultiplayerGoopWire.cs')))
$opcode = [regex]::Match($wire, '(?m)\bconst byte OpElectrifyCircle = [^;\r\n]+;')
if (!$opcode.Success) { throw 'Electric circle opcode missing' }
$cs = @(
@'
using System;
using System.Collections;
using System.Collections.Generic;
public struct IntVector2 {
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public override string ToString() { return "(" + x + "," + y + ")"; }
}
public struct Vector2 {
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
    public static float Distance(Vector2 a, Vector2 b) {
        float x = a.x - b.x, y = a.y - b.y;
        return (float)Math.Sqrt(x * x + y * y);
    }
}
public static class Mathf {
    public static int CeilToInt(float n) { return (int)Math.Ceiling(n); }
    public static int FloorToInt(float n) { return (int)Math.Floor(n); }
}
public sealed class GameManager {
    public static readonly GameManager Instance = new GameManager();
    public GameManager Dungeon { get { return this; } }
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) {} }
}
public sealed class GoopDefinition {
    public bool CanBeElectrified = true;
    public float fadePeriod = 0.5f, electrifiedTime = 5f;
}
public sealed class DeadlyDeadlyGoopManager {
    public sealed class GoopPositionData {
        public bool IsFrozen, IsElectrified;
        public float remainingLifespan = 20f, remainingElecTimer, remainingElectrifiedTime;
        public uint elecTriggerSemaphore;
        public IntVector2 goopPosition;
        public readonly GoopPositionData[] neighborGoopData = new GoopPositionData[8];
    }
    public readonly Dictionary<IntVector2, GoopPositionData> m_goopedCells =
        new Dictionary<IntVector2, GoopPositionData>();
    public readonly GoopDefinition goopDefinition = new GoopDefinition();
    private uint m_lastElecSemaphore;
    public IntVector2 seed;
    public int starts;
    public IEnumerator HandleRecursiveElectrification(IntVector2 cell) {
        seed = cell; starts++;
        return NativeHandleRecursiveElectrification(cell);
    }
    public GoopPositionData Add(int x, int y, bool frozen) {
        var position = new IntVector2(x, y);
        var data = new GoopPositionData { goopPosition = position, IsFrozen = frozen };
        m_goopedCells.Add(position, data);
        return data;
    }
'@
$grid.Value
(Member $native 'ElectrifyCell')
((Member $native 'HandleRecursiveElectrification').Replace('IEnumerator HandleRecursiveElectrification(', 'IEnumerator NativeHandleRecursiveElectrification('))
(Member $native 'ElectrifyGoopCircle')
'}'
('static class GoopWire { public ' + $opcode.Value + ' }')
@'
public sealed class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    private bool sessionStarted = true, hosting = true, applyingNetworkGoop;
    private int goopPrimitiveDepth, goopTransformDepth;
    private long goopLocalAuthorRejects;
    private struct GoopOp {}
    private GoopOp? goopPublishingFlood;
    private struct GoopTransformTiming { public byte kind; public DeadlyDeadlyGoopManager manager; }
    private GoopTransformTiming goopTransformTiming;
    private sealed class FloodPool {
        public IEnumerator Rent(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            IEnumerator native, object record, GoopTransformTiming timing) { return native; }
    }
    private FloodPool goopFloodPool = new FloodPool();
    private static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin) {
        return plugin != null && plugin.sessionStarted && plugin.hosting;
    }
    private IEnumerator GoopObserveHostFlood(DeadlyDeadlyGoopManager manager, IEnumerator native, GoopOp? record) {
        return native;
    }
    public Vector2 recordedCenter;
    public float recordedRadius;
    public byte recordedOp;
    public int records;
    private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
        byte op, float ax, float ay, float bx, float by, float cx, int sourceCause, bool suppressSplashes) {
        plugin.recordedCenter = new Vector2(ax, ay);
        plugin.recordedRadius = bx;
        plugin.recordedOp = op;
        plugin.records++;
        plugin.goopPublishingFlood = null;
    }
'@
(Member $source 'GoopPublishAllowed')
(Member $source 'GoopRecursiveElectrifyPostfix')
@'
}
public static class Regression {
    private static void Check(bool valid, string message) {
        if (!valid) throw new InvalidOperationException(message);
    }
    private static void Setup(DeadlyDeadlyGoopManager manager, int x, int y) {
        var target = manager.Add(x, y, false);
        var right = manager.Add(x + 1, y, false);
        target.neighborGoopData[0] = right;
        manager.Add(x - 1, y, true);
        manager.Add(x, y - 1, false);
    }
    private static void Case(int x, int y) {
        var host = new DeadlyDeadlyGoopManager();
        var guest = new DeadlyDeadlyGoopManager();
        Setup(host, x, y);
        Setup(guest, x, y);
        var target = new IntVector2(x, y);
        var plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        var direct = host.HandleRecursiveElectrification(target);
        EtgMultiplayerPlugin.GoopRecursiveElectrifyPostfix(host, target, ref direct);
        GameManager.Instance.StartCoroutine(direct);
        Check(host.m_goopedCells[target].IsElectrified, "native direct baseline");
        Check(plugin.records == 1 && plugin.recordedOp == GoopWire.OpElectrifyCircle, "direct publish");
        var peerCell = guest.m_goopedCells[target];
        guest.ElectrifyGoopCircle(plugin.recordedCenter, plugin.recordedRadius);
        Check(guest.starts == 1 && guest.seed.x == x && guest.seed.y == y && peerCell.IsElectrified,
            "wrong native seed " + guest.seed + "; expected " + target);
        Check(guest.m_goopedCells[new IntVector2(x + 1, y)].IsElectrified, "connected cell did not flood");
        peerCell.remainingElecTimer = 0.375f;
        guest.ElectrifyGoopCircle(plugin.recordedCenter, plugin.recordedRadius);
        Check(guest.starts == 2 && guest.seed.x == x && guest.seed.y == y
            && peerCell.IsElectrified && peerCell.remainingElecTimer == 0.375f
            && peerCell.remainingElectrifiedTime == guest.goopDefinition.electrifiedTime,
            "repeat changed seed or reset active electrical timer");
        var left = guest.m_goopedCells[new IntVector2(x - 1, y)];
        Check(left.IsFrozen && !left.IsElectrified, "frozen left neighbor changed");
        Check(!guest.m_goopedCells[new IntVector2(x, y - 1)].IsElectrified, "unconnected neighbor electrified");
    }
    public static int Main() {
        try {
            Case(4, 7);
            Case(-3, -7);
            Case(0, -1);
            Case(4095, -4096);
            Console.WriteLine("PASS #2393: direct seed, frozen neighbor, signed/grid boundaries, repeat");
            return 0;
        } catch (InvalidOperationException e) {
            Console.Error.WriteLine("FAIL #2393: " + e.Message);
            return 1;
        }
    }
}
'@
)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$dir = Join-Path (Plain $tempRoot $tempRoot) ('.sync-2393-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
try {
    $null = Plain $dir $tempRoot
    $file = Join-Path $dir 'fixture.cs'
    $exe = Join-Path $dir 'fixture.exe'
    [IO.File]::WriteAllLines($file, [string[]]$cs, [Text.UTF8Encoding]::new($false))
    $fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    & (Join-Path $fw 'csc.exe') /nologo /noconfig /utf8output /langversion:5 /codepage:65001 /nowarn:0649 "/r:$fw\System.dll" "/out:$exe" $file
    $compileExit = $LASTEXITCODE
    Write-Output "Framework csc /langversion:5 exit=$compileExit"
    if ($compileExit) { throw "Compiler exit $compileExit" }
    & $exe
    $fixtureExit = $LASTEXITCODE
    Write-Output "Fixture exit=$fixtureExit"
    if ($fixtureExit) { throw "Fixture exit $fixtureExit" }
} finally {
    $null = Plain $dir $tempRoot
    foreach ($artifact in @($file, $exe)) {
        if ($artifact -and (Test-Path -LiteralPath $artifact -PathType Leaf)) {
            Remove-Item -LiteralPath (Plain $artifact $tempRoot)
        }
    }
    [IO.Directory]::Delete($dir, $false)
}
