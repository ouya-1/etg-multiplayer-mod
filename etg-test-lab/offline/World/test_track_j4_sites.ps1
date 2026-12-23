#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$coreName = 'EtgMultiplayer.EtgMultiplayerShrineChestCaptureCore'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$storage = 'authoringShrineChest','authoredShrineChestPrefab'
$getters = 'IsAuthoring','PrefabKind'

# Ban even stale declarations/reads. Resolve getter writes by symbol, including aliases and invalid lvalues.
function Find-CaptureViolations($index) {
    $core = Get-TestMember -Index $index -Id "T:$coreName"
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'authoringShrineChest|authoredShrineChestPrefab|IsAuthoring|PrefabKind|\\[uU]') { continue }
        $model = $null
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cnotin $storage -and $name -cnotin $getters) { continue }
            if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($token.Span)) { continue }
            $id = $token.Parent
            if ($name -cin $storage) {
                $kind = 'stale'
            } else {
                if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
                $lhs = $id
                if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                    $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
                while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
                $op = $lhs.Parent
                if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                    $kind = $op.OperatorToken.Text
                } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                    $kind = $op.OperatorToken.Text
                } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                    $kind = $op.RefKindKeyword.Text
                } else { continue }
                if (!$model) { $model = $index.Compilation.GetSemanticModel($tree) }
                $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id)
                $symbol = $info.Symbol
                if (!$symbol -and $info.CandidateSymbols.Length -eq 1) { $symbol = $info.CandidateSymbols[0] }
                if ($symbol -and $symbol.ContainingType.ToString() -cne $coreName) { continue }
            }
            $line = 1 + $token.GetLocation().GetLineSpan().StartLinePosition.Line
            [pscustomobject]@{ Site="$($tree.FilePath):$line"; Name=$name; Kind=$kind }
        }
    }
}

$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$core = Get-TestMember -Index $index -Id "T:$coreName"
if ($core.Path -cne (Join-Path $root 'src/World/EtgMultiplayerShrineChestCaptureCore.cs') -or
    $core.Node.Modifiers.Text -contains 'partial' -or $core.Node.Modifiers.Text -notcontains 'sealed') { throw 'Expected standalone capture core' }
$owner = Get-TestMember -Index $index -Id "F:$pluginName.shrineChestCapture"
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,[object[]]@())
$owners = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and $_.Type.ToString() -ceq $coreName })
if ($owners.Count -ne 1 -or $owners[0].Name -cne 'shrineChestCapture' -or $owners[0].IsStatic -or
    $owner.Node.Modifiers.Text -notcontains 'readonly' -or $owner.Node.Modifiers.Text -notcontains 'private') { throw 'Expected one private readonly instance owner' }
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if ($field.Node.Modifiers.Text -notcontains 'private' -or $field.Node.Modifiers.Text -contains 'static') { throw "Exposed or shared storage: $name" }
}
foreach ($name in $getters) {
    $prop = Get-TestMember -Index $index -Id "P:$coreName.$name"
    if (($prop.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Not getter-only: $name" }
}

$probe = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=[IO.File]::ReadAllText($core.Path)}, @{Path='Bad.cs';Text=@'
namespace EtgMultiplayer {
    class Other { public bool IsAuthoring; }
    class Bad {
        bool authoringShrineChest; byte authoredShrineChestPrefab;
        void Touch(ref bool b, out byte n) { n = 0; }
        void Check(EtgMultiplayerShrineChestCaptureCore c, Other other) {
            this.\u0061uthoringShrineChest = true; authoredShrineChestPrefab = 0;
            c.IsAuthoring = false; (c.PrefabKind) += 2; ++c.PrefabKind; c.PrefabKind--;
            Touch(ref c.IsAuthoring, out c.PrefabKind);
            other.IsAuthoring = c.IsAuthoring; // authoringShrineChest = false;
        }
    }
}
'@})
$controls = @(Find-CaptureViolations $probe)
if (($controls.Kind -join ',') -cne 'stale,stale,stale,stale,=,+=,++,--,ref,out') { throw "Negative controls: $($controls.Kind)" }
$bad = @(Find-CaptureViolations $index)
if ($bad.Count) { throw "External capture references or writes: $($bad.Count), first: $($bad[0])" }

# Extract the real hooks and verify each finally separately before exercising them without Unity.
function Get-SpawnMethod($name, $cleanup) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one $name" }
    $node = $refs[0].GetSyntax([Threading.CancellationToken]::None)
    if ($cleanup) {
        $clauses = @($node.Body.Statements | Where-Object { $_.Finally } | ForEach-Object Finally)
        if ($clauses.Count -ne 1 -or ($clauses[0].Block.ToString() -replace '\s','') -cne "{$cleanup}") { throw "Incorrect finally: $name" }
    }
    $node.ToString()
}
$restore = 'capture.Restore(previousAuthoring,previousPrefab);'
$code = @"
using System;
$([IO.File]::ReadAllText($core.Path))
namespace EtgMultiplayer {
    public class EtgMultiplayerPlugin {
        $($owner.Source)
        $(Get-SpawnMethod ShrineChestPrefab)
        $(Get-SpawnMethod ShrineChestSpawnPrefix)
        $(Get-SpawnMethod AuthorShrineChestResult 'shrineChestCapture.FinishShrine();')
        $(Get-SpawnMethod RoomClearRewardChestSpawn $restore)
        $(Get-SpawnMethod ChallengeShrineRewardChestSpawn $restore)

        // Fake only the external spawn and record boundaries.
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted = true, IsClient = false;
        static Func<Chest> ShrineSpawn, WorldSpawn;
        public struct IntVector2 {}
        public struct Vector3 { public float x, y, z; }
        public class WeightedGameObjectCollection {}
        public class PickupObject { public enum ItemQuality { Any } }
        public class Chest {
            public class Transform { public Vector3 position; }
            public class Loot { public object lootTable; }
            public Transform transform = new Transform();
            public Loot lootTable = new Loot();
            public byte ChestType, ChestIdentifier;
            public bool IsRainbowChest, IsGlitched, IsMimic, IsLocked, IsLockBroken, IsSealed, PreventFuse;
            public int unlocks;
            public void ForceUnlock() { ++unlocks; }
        }
        public class RoomHandler {
            public Chest SpawnRoomRewardChest(WeightedGameObjectCollection c, IntVector2 p) { return WorldSpawn(); }
        }
        public class GameManager {
            public static GameManager Instance = new GameManager();
            public static bool HasInstance = true;
            public RewardManager RewardManager = new RewardManager();
        }
        public class RewardManager {
            public object GunsLootTable = new object();
            public Chest D_Chest = new Chest(), C_Chest = new Chest(), B_Chest = new Chest(), A_Chest = new Chest(),
                S_Chest = new Chest(), Rainbow_Chest = new Chest(), Synergy_Chest = new Chest();
            public Chest SpawnTotallyRandomChest(IntVector2 p) { return ShrineSpawn(); }
            public Chest SpawnRewardChestAt(IntVector2 p) { return ShrineSpawn(); }
            public Chest SpawnRoomClearChestAt(IntVector2 p) { return ShrineSpawn(); }
            public Chest SpawnRewardChestAt(IntVector2 p, float odds, PickupObject.ItemQuality q) { return WorldSpawn(); }
        }
        public enum ShrineOutcome { RngChest, RewardChest, RoomClearChest }
        public class ShrineReplayEntry {
            public ShrineOutcome outcome; public IntVector2 cell; public byte stateFlags; public ShrineChestResult chestResult;
        }
        public class ShrineChestResult {
            public const int Rainbow=1, Glitch=2, Mimic=4, Locked=8, LockBroken=16, Sealed=32, PreventFuse=64;
            public byte prefab, lootKind, chestType, identifier, stateFlags; public ushort flags; public float x,y,z;
        }

        static int checks;
        int records;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); ++checks; }
        void Expect(bool active, byte kind) {
            Check(shrineChestCapture.IsAuthoring == active && shrineChestCapture.PrefabKind == kind,
                "Expected capture " + active + "/" + kind + ", got " + shrineChestCapture.IsAuthoring + "/" + shrineChestCapture.PrefabKind);
        }
        void RecordBossRewardChest(Chest prefab, Chest chest, Vector3 position) {
            Expect(true, 5);
            Check(prefab == GameManager.Instance.RewardManager.B_Chest && chest == prefab, "Nested prefab not recorded");
            ++records;
        }
        static void ExpectFailure(Func<Chest> spawn) {
            try { spawn(); } catch (InvalidOperationException) { ++checks; return; }
            throw new Exception("Spawn failure swallowed");
        }
        public static int Run() {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin(), other = new EtgMultiplayerPlugin();
            RewardManager r = GameManager.Instance.RewardManager;
            IntVector2 pos = new IntVector2();
            ShrineReplayEntry entry = new ShrineReplayEntry();
            p.Expect(false, 0);
            foreach (Func<Chest> spawn in new Func<Chest>[] {
                delegate { return RoomClearRewardChestSpawn(new RoomHandler(), null, pos); },
                delegate { return ChallengeShrineRewardChestSpawn(r, pos, 0f, PickupObject.ItemQuality.Any); }
            }) {
                bool fail = false;
                WorldSpawn = delegate {
                    p.Expect(true, 0);
                    ShrineChestSpawnPrefix(r.B_Chest);
                    p.Expect(true, 3);
                    other.Expect(false, 0);
                    if (fail) throw new InvalidOperationException();
                    return r.B_Chest;
                };
                ShrineSpawn = delegate {
                    p.Expect(true, 0);
                    ShrineChestSpawnPrefix(r.S_Chest);
                    Check(spawn() == r.B_Chest, "World result");
                    p.Expect(true, 5);
                    fail = true;
                    ExpectFailure(spawn);
                    p.Expect(true, 5);
                    return r.S_Chest;
                };
                entry.chestResult = null;
                Check(p.AuthorShrineChestResult(entry) == r.S_Chest && entry.chestResult.prefab == 5, "Shrine result");
                p.Expect(false, 5);
                ExpectFailure(spawn);
                p.Expect(false, 5);
            }
            Check(p.records == 2 && r.B_Chest.unlocks == 1, "Record or challenge unlock count");
            ShrineSpawn = delegate { p.Expect(true, 0); ShrineChestSpawnPrefix(r.C_Chest); throw new InvalidOperationException(); };
            ExpectFailure(delegate { return p.AuthorShrineChestResult(entry); });
            p.Expect(false, 2);
            ShrineChestSpawnPrefix(r.D_Chest);
            p.Expect(false, 2);
            ShrineSpawn = delegate { return null; };
            Check(p.AuthorShrineChestResult(entry) == null, "Null spawn");
            p.Expect(false, 0);
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS J4: sources=$($index.Sources.Count) externalDeclarations=0 externalWrites=0 getterOnly=2 controls=$($controls.Count) finally=3 runtimeChecks=$checks C#5."
