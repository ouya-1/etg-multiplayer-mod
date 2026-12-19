# Offline: parse the product with Roslyn and compile the production core in memory.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$corePath = (Resolve-Path "$src/Gameplay/Combat/EtgMultiplayerBossRoomViewLeaseCore.cs").Path
$bossPath = (Resolve-Path "$src/Gameplay/Combat/EtgMultiplayerBosses.cs").Path
$names = 'hostBossPitTilesBlocked','hostBossPitTilesRoom','bossCombatViewLeaseApplied','bossIntroMinimap'
$fields = @{}
$getters = @{}
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$pattern = '\b(' + (($names + 'bossRoomViewLease') -join '|') + ')\b|\\[uU]'
$readerPaths = @{}
$ownerFound = 0

function Target($e) {
    # Walk only the assigned location, not a read in a subscript or on the RHS.
    while ($null -ne $e) {
        if ($e -is [IdentifierNameSyntax]) {
            if ($e.Identifier.ValueText -cin $names) { return $e.Identifier.ValueText }
            return
        }
        if ($e -is [MemberAccessExpressionSyntax]) {
            if ($e.Name.Identifier.ValueText -cin $names) { return $e.Name.Identifier.ValueText }
            $e = $e.Expression
        } elseif ($e -is [ElementAccessExpressionSyntax] -or $e -is [ParenthesizedExpressionSyntax]) {
            $e = $e.Expression
        } else { return }
    }
}

function Audit([string]$code, [string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$opts)
    if ($code -cnotmatch $pattern) { return }
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "C# syntax: $path $errors" }
    foreach ($n in $tree.GetRoot().DescendantNodes()) {
        if ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $name = $v.Identifier.ValueText
                if ($name -ceq 'bossRoomViewLease') {
                    if ($path -ne $bossPath -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                        $n.Modifiers.ToString() -cne 'private readonly' -or $n.Declaration.Type.ToString() -cne 'BossRoomViewLeaseCore' -or
                        ($v.Initializer.Value.ToString() -replace '\s','') -cne 'newBossRoomViewLeaseCore()') { throw "Bad owner $path $n" }
                    $script:ownerFound++
                }
                if ($name -cnotin $names) { continue }
                if ($path -ne $corePath -or $n.Parent.Identifier.ValueText -cne 'BossRoomViewLeaseCore' -or
                    $n.Modifiers.ToString() -cne 'private' -or $fields.ContainsKey($name)) { throw "External or shared field: $name in $path" }
                $fields[$name] = 1
            }
        } elseif ($n -is [PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $names) {
            if ($path -ne $bossPath -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                $n.Identifier.ValueText -cne 'bossCombatViewLeaseApplied' -or $n.Type.ToString() -cne 'bool' -or
                ($n.AccessorList.ToString() -replace '\s','') -cne '{get{returnbossRoomViewLease.CombatViewApplied;}}') {
                throw "Unsafe facade: $n"
            }
            $getters[$n.Identifier.ValueText] = 1
        } elseif ($n -is [IdentifierNameSyntax] -and $n.Identifier.ValueText -ceq 'bossCombatViewLeaseApplied') {
            if ($path -notin $corePath,$bossPath) { $readerPaths[[IO.Path]::GetFileName($path)] = 1 }
        }
        if ($n -is [AssignmentExpressionSyntax]) { $lhs = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -cin 'ref','out') { $lhs = $n.Expression }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and
                $n.OperatorToken.ValueText -cin '++','--') { $lhs = $n.Operand }
        else { continue }
        $written = Target $lhs
        if (!$written) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $corePath -or $scope.Identifier.ValueText -cne 'BossRoomViewLeaseCore' -or $n -is [ArgumentSyntax]) {
            throw "Forbidden write/ref/out: $written in $path"
        }
    }
}

$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -Recurse -File -Force)
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.FullName }
if ($fields.Count -ne 4 -or $getters.Count -ne 1 -or $ownerFound -ne 1) { throw 'Missing private fields, owner or read-only facade' }
# The direct reads are now in the plugin and its ports; verify the forwarded reads below.
foreach ($reader in 'EtgMultiplayerBossAssembly.cs','EtgMultiplayerRoomMusic.cs') {
    if (!$readerPaths.ContainsKey($reader)) { throw "Lost external lease reader: $reader" }
}
$negatives = 0
foreach ($bad in 'p.bossIntroMinimap = null;', 'p.hostBossPitTilesBlocked ^= true;', 'p.hostBossPitTilesRoom.x++;',
                 'F(ref p.bossCombatViewLeaseApplied);','F(out p.hostBossPitTilesRoom);') {
    try { Audit "class Outsider { void X(){ $bad } }" 'negative' }
    catch { if ($_.Exception.Message -notlike 'Forbidden write/ref/out:*') { throw }; $negatives++; continue }
    throw "Negative control missed: $bad"
}

$coreText = [IO.File]::ReadAllText($corePath)
$tree = [CSharpSyntaxTree]::ParseText($coreText,$opts)
$core = $tree.GetRoot().Members[0].Members[0]
foreach ($n in $core.Members) {
    if ($n -is [FieldDeclarationSyntax] -and $n.Modifiers.ToString() -ceq 'private') { continue }
    if ($n -is [PropertyDeclarationSyntax] -and $n.Type.ToString() -cin 'bool','IntVector2' -and
        $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
    if ($n -is [MethodDeclarationSyntax] -and $n.ReturnType.ToString() -cin 'void','bool' -and
        $n.ParameterList.ToString() -cnotmatch '\b(ref|out)\b') { continue }
    throw "Mutable or unexpected core surface: $n"
}

# Bind behavioral witnesses to the original production entry points as well.
$integration = 0
function Ordered([string]$file,[string]$method,[string[]]$parts,[string]$ownerType,[switch]$getter) {
    $t = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-Path "$src/$file").Path),$opts)
    $kind = if ($getter) { [PropertyDeclarationSyntax] } else { [MethodDeclarationSyntax] }
    $m = @($t.GetRoot().DescendantNodes() | Where-Object {
        $_ -is $kind -and
        $_.Identifier.ValueText -ceq $method -and (!$ownerType -or $_.Parent.Identifier.ValueText -ceq $ownerType)
    })
    if ($m.Count -ne 1) { throw "Expected one $method in $file ($ownerType), found $($m.Count)" }
    $node = if ($getter) { $m[0].AccessorList } else { $m[0].Body }
    $body = ($node.DescendantTokens() | ForEach-Object Text) -join ''
    $i = 0
    foreach ($part in $parts) {
        $j = $body.IndexOf($part,$i,[StringComparison]::Ordinal)
        if ($j -lt 0) { throw "$method missing or reordered: $part" }
        $i = $j + $part.Length
    }
    $script:integration++
}
$bf = 'Gameplay/Combat/EtgMultiplayerBosses.cs'
Ordered $bf 'ClearBossState' @('ClearClientBossBlankLimiter();','bossRoomViewLease.ClearBossPitTiles();')
Ordered $bf 'BeginClientBossIntro' @('bossRoomViewLease.BeginIntroMinimap(Minimap.Instance);')
Ordered $bf 'EndClientBossIntro' @('bossRoomViewLease.EndIntroMinimap();','BraveTime.ClearMultiplier(gameObject);')
Ordered $bf 'TickBossCombatViewLease' @('if(bossRoomViewLease.TryAcquireCombatView())','AcquireZoomLease(ZoomLeaseBossCombat,camera);')
Ordered $bf 'ReleaseBossCombatViewLease' @('ClearDragunHeadFocus();','if(!bossRoomViewLease.TryReleaseCombatView())return;','ReleaseZoomLease(')
$assembly = 'Gameplay/Combat/EtgMultiplayerBossAssembly.cs'
Ordered $assembly 'ClientDraGunRoomUpdatePrefix' @('(p.clientBossIntro||p.bossCombatViewLeaseApplied||p.HasActiveBossFrameInRoom(room))') 'EtgMultiplayerPlugin'
Ordered $assembly 'ClearBossDeathView' @('{BossDeathViewPlayback.Clear(newBossDeathViewPort(this));}') 'EtgMultiplayerPlugin'
Ordered $assembly 'YieldedZoom' @('||owner.bossCombatViewLeaseApplied||') 'BossDeathViewPort' -getter
Ordered 'Gameplay/Combat/EtgMultiplayerBossDeathView.cs' 'Clear' @('boolyieldedZoom=port.YieldedZoom;','port.RestoreZoom(port.Camera,yieldedZoom);') 'BossDeathViewPlayback'
# Follow the real reset flow and the port members it uses back to the original instance.
$roomHost = 'World/EtgMultiplayerRoomMusic.cs'
Ordered $roomHost 'ResetCameraZoomLeases' @('{RoomPresentationFlow.ResetCameraZoomLeases(newRoomPresentationPort(this));}') 'EtgMultiplayerPlugin'
Ordered $roomHost 'BossCombatViewLeaseApplied' @('{get{returnowner.bossCombatViewLeaseApplied;}}') 'RoomPresentationPort' -getter
Ordered $roomHost 'ReleaseCombatView' @('{owner.ReleaseBossCombatViewLease(GameManager.HasInstance?GameManager.Instance:null,false);}') 'RoomPresentationPort'
Ordered $roomHost 'State' @('{get{returnowner.roomPresentationState;}}') 'RoomPresentationPort' -getter
Ordered $roomHost 'ResetCombatView' @('{owner.bossRoomViewLease.ResetCombatView();}') 'RoomPresentationPort'
Ordered 'World/EtgMultiplayerRoomPresentation.cs' 'ResetCameraZoomLeases' @('if(p.BossCombatViewLeaseApplied)p.ReleaseCombatView();','p.State.zoom.RestoreAndClearLeases();','p.ResetCombatView();') 'RoomPresentationFlow'
Ordered 'Presentation/EtgMultiplayerCameraZoom.cs' 'RestoreAndClearLeases' @('activeZoomLeases=0;')
Ordered 'Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs' 'HostDragunPitTilesPostfix' @('if(value)','plugin.bossRoomViewLease.BlockPitTiles(__instance.aiActor.ParentRoom.area.basePosition);','elseplugin.bossRoomViewLease.UnblockPitTiles();')
Ordered 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimap.cs' 'ReleaseAbandonedBossIntroMinimap' @('if(!bossRoomViewLease.HasIntroMinimap)return;','ShouldReleaseAbandonedBossIntroMinimap(','bossRoomViewLease.AbandonIntroMinimap();')

$fixture = @'
namespace Dungeonator {}
public struct IntVector2 {
    public int x, y;
    public static System.Action OnZero;
    public static IntVector2 Zero { get { if (OnZero != null) OnZero(); return new IntVector2(); } }
}
public class Minimap {
    public bool Flag, Fail;
    public string Trace = "";
    public System.Action OnWrite;
    public bool TemporarilyPreventMinimap {
        get { Trace += "r"; return Flag; }
        set { Trace += "w"; if (OnWrite != null) OnWrite(); if (Fail) throw new System.InvalidOperationException(); Flag = value; }
    }
    public void ToggleMinimap(bool show) { if (show) throw new System.Exception("visible"); Trace += "h"; }
}
namespace EtgMultiplayer {
    public static class RoomViewChecks {
        static int checks;
        static void Assert(bool ok, string name) { if (!ok) throw new System.Exception(name); checks++; }
        static void Defaults(BossRoomViewLeaseCore c) {
            Assert(!c.PitTilesBlocked && c.PitTilesRoom.x == 0 && c.PitTilesRoom.y == 0, "default pits");
            Assert(!c.CombatViewApplied && !c.HasIntroMinimap, "default view and minimap");
        }
        public static int Run() {
            var a = new BossRoomViewLeaseCore();
            var b = new BossRoomViewLeaseCore();
            Defaults(a); Defaults(b);
            var room = new IntVector2 { x = -4, y = 9 };
            a.BlockPitTiles(room);
            var copy = a.PitTilesRoom; copy.x = 71;
            Assert(a.PitTilesBlocked && a.PitTilesRoom.x == -4 && a.PitTilesRoom.y == 9, "block/copy");
            a.UnblockPitTiles();
            Assert(!a.PitTilesBlocked && a.PitTilesRoom.x == -4 && a.PitTilesRoom.y == 9, "ordinary unblock retains room");
            a.BlockPitTiles(room);
            int zeroReads = 0;
            IntVector2.OnZero = delegate {
                Assert(!a.PitTilesBlocked && a.PitTilesRoom.x == -4, "clear unblocks before resetting coordinate");
                zeroReads++;
            };
            a.ClearBossPitTiles(); IntVector2.OnZero = null;
            Assert(zeroReads == 1 && a.PitTilesRoom.x == 0 && a.PitTilesRoom.y == 0, "clear returns zero");
            Assert(!a.TryReleaseCombatView() && a.TryAcquireCombatView() && a.CombatViewApplied, "standalone acquire");
            Assert(!a.TryAcquireCombatView() && a.TryReleaseCombatView() && !a.CombatViewApplied, "standalone release");
            Assert(a.TryAcquireCombatView(), "reacquire before global reset");
            Defaults(b);
            a.ResetCombatView(); Assert(!a.CombatViewApplied && !a.TryReleaseCombatView(), "global reset");
            a.BeginIntroMinimap(null); a.EndIntroMinimap(); Assert(!a.HasIntroMinimap, "no minimap");
            var first = new Minimap();
            var second = new Minimap { Flag = true };
            a.BeginIntroMinimap(first); b.BeginIntroMinimap(second);
            Assert(a.HasIntroMinimap && b.HasIntroMinimap && first.Trace == "rhw" && second.Trace == "rhw", "capture/hide/suppress");
            int saw = 0;
            first.OnWrite = delegate { Assert(a.HasIntroMinimap, "restore before dropping normal reference"); saw++; };
            a.EndIntroMinimap();
            Assert(!a.HasIntroMinimap && !first.Flag && first.Trace == "rhww" && saw == 1, "normal restore");
            Assert(b.HasIntroMinimap && second.Flag && second.Trace == "rhw", "other minimap untouched");
            second.Flag = false;
            second.OnWrite = delegate { Assert(b.HasIntroMinimap, "restore before dropping abandoned reference"); };
            b.AbandonIntroMinimap(); Assert(!b.HasIntroMinimap && second.Flag && second.Trace == "rhww", "abandoned restore true");
            first.OnWrite = null; a.BeginIntroMinimap(first); first.Fail = true;
            bool threw = false;
            try { a.EndIntroMinimap(); } catch (System.InvalidOperationException) { threw = true; }
            Assert(threw && a.HasIntroMinimap, "normal restore failure propagates and retains reference");
            a.AbandonIntroMinimap(); Assert(!a.HasIntroMinimap, "abandoned restore failure is swallowed and releases");
            a.BlockPitTiles(room); a.TryAcquireCombatView(); Defaults(b);
            a.ClearBossPitTiles();
            Assert(a.CombatViewApplied && !a.PitTilesBlocked, "boss terrain and combat lease independent");
            a.ResetCombatView(); Defaults(a);
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ($coreText + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.RoomViewChecks]::Run()
Write-Output "PASS T3-P2-W4-07 src=$($files.Count) privateFields=4 facadeGetters=1 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$negatives/5 integration=$integration CSharp5Checks=$checks"
