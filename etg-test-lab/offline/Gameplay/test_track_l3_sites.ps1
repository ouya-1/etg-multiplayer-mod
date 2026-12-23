#requires -Version 7.3
# L3: Roslyn checks use the original two partials, not a moving parallel-worktree HEAD.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$S = 'src/Gameplay/Combat/EtgMultiplayerStatusMorphKillSynergies.cs'
$T = 'src/Gameplay/ItemsAndOther/EtgMultiplayerTrailsGoopCollisionFx.cs'
$C = 'EtgMultiplayerBloodthirstAccumulatorCore.cs'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$core = 'EtgMultiplayer.EtgMultiplayerBloodthirstAccumulatorCore'
$storage = 'clientBloodthirstFloor','clientBloodthirstPendingDamage','clientBloodthirstLastFlushAt'
$base = 'fe19558d9f44d08c967792623a7b0881450d474c'
$baseline = foreach ($path in $S,$T) {
    $body = git -C $root show ('{0}:{1}' -f $base,$path)
    if ($LASTEXITCODE) { throw "Missing L3 baseline: $path" }
    @{Path=(Join-Path $root $path); Text=($body -join [Environment]::NewLine)}
}
$before = New-TestInputIndex -VirtualSource $baseline
$after = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$currentPaths = @($after.Sources.Keys)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$cls = Get-TestMember -Index $after -Id "T:$core"
$owner = Get-TestMember -Index $after -Id "F:$plugin.bloodthirstAccumulator"
$hit = Get-TestMember -Index $after -Id "F:$plugin.clientBloodthirstHitAt"
function Tokens($node) { $node.DescendantTokens().Text -join '' }
function Members($index,$type) {
    $symbol = $index.Compilation.GetTypeByMetadataName($type)
    [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($symbol,@())
}
function DirectFields($members,$path) {
    $members | Where-Object {
        $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsConst -and !$_.IsImplicitlyDeclared -and
        $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $path
    } | ForEach-Object Name
}
if ($cls.Path -cne (Resolve-CurrentSource $C) -or ($cls.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    $cls.Node.Members.Count -ne 6) { throw 'Expected standalone core, three stores, one getter and two commands' }
$members = @(Members $after $plugin)
$oldMembers = @(Members $before $plugin)
$owners = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and $_.Type.ToString() -ceq $core })
if ($owners.Count -ne 1 -or $owner.Path -cne (Resolve-CurrentSource ([IO.Path]::GetFileName($S))) -or
    (Tokens $owner.Node) -cne 'privatereadonlyEtgMultiplayerBloodthirstAccumulatorCorebloodthirstAccumulator=newEtgMultiplayerBloodthirstAccumulatorCore();') {
    throw 'Expected exactly one private readonly accumulator per plugin'
}
$counts = foreach ($path in $S,$T) {
    $old = @(DirectFields $oldMembers (Join-Path $root $path))
    $new = @(DirectFields $members (Resolve-CurrentSource ([IO.Path]::GetFileName($path))))
    $expected = foreach ($name in $old) {
        if ($name -ceq $storage[0]) { 'bloodthirstAccumulator' } elseif ($name -cnotin $storage) { $name }
    }
    if (($expected -join ',') -cne ($new -join ',')) { throw "Unexpected direct fields: $path $new" }
    "$($old.Count)->$($new.Count)"
}
foreach ($name in $storage) {
    $prior = Get-TestMember -Index $before -Id "F:$plugin.$name"
    $field = Get-TestMember -Index $after -Id "F:$core.$name"
    if ((Tokens $prior.Node) -cne (Tokens $field.Node) -or $field.Node.Modifiers.Text -notcontains 'private') {
        throw "Altered storage or initialization: $name"
    }
}
$prop = Get-TestMember -Index $after -Id "P:$core.AuraFloor"
if ((Tokens $prop.Node) -cne 'internalintAuraFloor{get{returnclientBloodthirstFloor;}}') { throw 'Expected scalar getter only' }

# Count writes through the original field symbols, including dictionary mutators
# and element assignments. Check the destination of every write, not only totals.
function Write-Sites($index,$type) {
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'clientBloodthirst|\\[uU]') { continue }
        $model = $index.Compilation.GetSemanticModel($tree)
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.ValueText -cnotin $storage) { continue }
            $id = $token.Parent
            if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id)
            if (!$info.Symbol -or $info.Symbol.ContainingType.ToString() -cne $type) { throw "Unbound storage: $id" }
            $expr = $id
            if ($expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
            $op = $expr.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax]) { $op = $op.Parent }
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) {
                $write = Tokens $op
            } elseif ($op.Name.Identifier.ValueText -ceq 'Clear') {
                $write = Tokens $op.Parent
            } else { continue }
            $method = $id.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } | Select-Object -First 1
            $method.Identifier.ValueText + ':' + $write.Replace('plugin.','')
        }
    }
}
$sites = @(Write-Sites $before $plugin)
if ($sites.Count -ne 9 -or @($sites -cmatch '^ClearMasteryBloodthirstState:').Count -ne 3 -or
    @($sites -cmatch '^ClientBloodthirstPostMovementPostfix:').Count -ne 6) { throw "Unexpected baseline: $sites" }
$dest = @(Write-Sites $after $core)
$expectedSites = @('Reset:clientBloodthirstFloor=floor','Reset:clientBloodthirstPendingDamage.Clear()',
    'Reset:clientBloodthirstLastFlushAt.Clear()','TryAccumulate:clientBloodthirstPendingDamage[id]=0f',
    'TryAccumulate:clientBloodthirstLastFlushAt[id]=now','TryAccumulate:clientBloodthirstPendingDamage[id]=acc')
if (($dest -join ',') -cne ($expectedSites -join ',')) { throw "Unexpected core writes: $dest" }

# Use ValueText to include escaped identifiers. Resolve alias writes by symbol;
# readonly/reference rules also apply to writes which cannot compile.
function Violations($index) {
    $class = Get-TestMember -Index $index -Id "T:$core"
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'clientBloodthirst|AuraFloor|bloodthirstAccumulator|\\[uU]') { continue }
        $model = $index.Compilation.GetSemanticModel($tree)
        foreach ($tok in $tree.GetRoot().DescendantTokens()) {
            if ($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $class.Path -and $class.Node.Span.Contains($tok.Span)) { continue }
            if ($tok.ValueText -cin $storage) { 'stale'; continue }
            if ($tok.ValueText -cnotin 'AuraFloor','bloodthirstAccumulator') { continue }
            $id = $tok.Parent
            if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $x = $id
            if ($x.Parent.Name -eq $x) { $x = $x.Parent }
            while ($x.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $x = $x.Parent }
            $op = $x.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $x) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.OperatorToken.Text -in '++','--') { $kind = $op.OperatorToken.Text }
            elseif ($op.RefKindKeyword.Text -in 'ref','out') { $kind = $op.RefKindKeyword.Text }
            else { continue }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id)
            $sym = $info.Symbol
            if (!$sym -and $info.CandidateSymbols.Length -eq 1) { $sym = $info.CandidateSymbols[0] }
            if (!$sym -or $sym.ContainingType.ToString() -cin $core,$plugin) { $kind }
        }
    }
}
$coreText = [IO.File]::ReadAllText($cls.Path)
$probe = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=$coreText},@{Path='Probe.cs';Text=@'
namespace EtgMultiplayer {
    class Other { public int AuraFloor; }
    class Probe {
        int clientBloodthirstFloor;
        void Touch(ref int a, out int b) { b = a; }
        void Test(EtgMultiplayerBloodthirstAccumulatorCore c, Other other) {
            var alias = c;
            this.clientBloodthirstFl\u006for = 4;
            alias.clientBloodthirstPendingDamage.Clear();
            alias.clientBloodthirstLastFlushAt[2] = 3f;
            alias.AuraFl\u006for = 1; (alias.AuraFloor) += 2;
            ++alias.AuraFloor; alias.AuraFloor--;
            Touch(ref alias.AuraFloor, out c.AuraFloor);
            other.AuraFloor = c.AuraFloor; // clientBloodthirstFloor
        }
    }
}
'@})
$controls = @(Violations $probe)
if (($controls -join ',') -cne 'stale,stale,stale,stale,=,+=,++,--,ref,out') { throw "Scanner controls: $controls" }
$bad = @(Violations $after)
if ($bad.Count) { throw "Stale identifiers or external writes: $bad" }

function MethodText($name) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one plugin method: $name" }
    $refs[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
$rules = foreach ($name in 'ShouldForwardClientBloodthirstAura','ShouldCreditClientBloodthirstKill','ShouldFlushAuraAccumulatedDamage') {
    (Get-TestMember -Index $after -TypeName 'EtgMultiplayer.MasteryHiddenFloorRules' -Name $name -Kind Method).Source
}
$kill = MethodText TryCreditClientBloodthirstKill
if ($kill -cnotmatch '(?s)clientBloodthirstHitAt\.Remove\(enemyId\);.*?ShouldCreditClientBloodthirstKill.*?BloodthirstKillsField\.SetValue') {
    throw 'Kill must consume before testing the window'
}
$code = @"
using System;
using System.Reflection;
$coreText
namespace EtgMultiplayer {
    static class MasteryHiddenFloorRules {
        $($rules -join [Environment]::NewLine)
    }
    public class EtgMultiplayerPlugin {
        $($owner.Source)
        $($hit.Source)
        $(MethodText ClientBloodthirstPostMovementPostfix)
        $(MethodText ClearMasteryBloodthirstState)
        $kill

        // Only stand-ins for Unity, game objects and the network boundary.
        static EtgMultiplayerPlugin Instance;
        bool IsClient = true, sessionStarted = true;
        int myFloor = 1;
        static class Time { internal static float unscaledTime = 0f; }
        static class BraveTime { internal static float DeltaTime = 0.5f; }
        static class Dungeon { internal static bool IsGenerating = false; }
        class GameManager {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public PlayerController PrimaryPlayer = new PlayerController();
            public BloodthirstSettings BloodthirstOptions = new BloodthirstSettings();
        }
        class BloodthirstSettings {
            public float Radius = 2f, DamagePerSecond = 0.1f;
            public int NumKillsRequiredCap = 12, NumKillsAddedPerHealthGained = 2;
        }
        class Bloodthirst {
            public PlayerController player;
            public int kills = 0, required = 8;
            public object gameObject = new object();
            public Bloodthirst(PlayerController p) { player = p; }
        }
        static FieldInfo BloodthirstPlayerField = typeof(Bloodthirst).GetField("player");
        static FieldInfo BloodthirstKillsField = typeof(Bloodthirst).GetField("kills");
        static FieldInfo BloodthirstRequiredField = typeof(Bloodthirst).GetField("required");
        class PlayerController {
            public bool IsGhost = false, IsStealthed = false;
            public object CurrentRoom = new object();
            public Vector2 CenterPosition = Vector2.zero;
            public Health healthHaver = new Health();
            public Bloodthirst aura;
            public PlayerController() { aura = new Bloodthirst(this); }
            public T GetComponent<T>() where T : class { return aura as T; }
            public void PlayEffectOnActor(GameObject fx, Vector3 pos) {}
        }
        class GameObject {}
        static class BraveResources { public static T Load<T>(string name) where T : class { return null; } }
        static class AkSoundEngine { public static void PostEvent(string name, object source) {} }
        static class Mathf { public static int Min(int a, int b) { return Math.Min(a,b); } }
        struct Vector3 { public static Vector3 zero = new Vector3(); }
        struct Vector2 {
            public float x;
            public static Vector2 zero = new Vector2();
            public float sqrMagnitude { get { return x*x; } }
            public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x - b.x }; }
        }
        class AIActor {
            public bool CanBeBloodthirsted = true, IsGone = false;
            public Vector2 CenterPosition = Vector2.zero;
            public Health healthHaver = new Health();
        }
        class EnemyState { public int floor = 1; }
        class Health {
            public bool IsDead = false;
            public int id = 1;
            public EnemyState state = new EnemyState();
            public float GetCurrentHealthPercentage() { return 1f; }
            public void ApplyHealing(float x) {}
        }
        enum CoreDamageTypes { None }
        enum DamageCategory { Normal }
        const int EnemyHitNativePlayerInstantEffect = 8;
        List<AIActor> clientItemReplicaTargets = new List<AIActor>();
        List<AIActor> PlayerReplicaRoomTargets(object room, List<AIActor> scratch) { return scratch; }
        bool TryFindEnemy(Health h, out int id, out EnemyState e) { id = h.id; e = h.state; return id > 0; }
        static int checks;
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); ++checks; }
        int queued = 0, lastId = -1;
        float lastDamage = 0f;
        float Stored(string field, int id) {
            FieldInfo f = bloodthirstAccumulator.GetType().GetField(field,BindingFlags.NonPublic | BindingFlags.Instance);
            return ((Dictionary<int,float>)f.GetValue(bloodthirstAccumulator))[id];
        }
        void QueueEnemyHit(int id, EnemyState e, float damage, Vector2 pos, CoreDamageTypes type,
            DamageCategory category, bool a, object b, bool c, int effect) {
            Check(Stored("clientBloodthirstPendingDamage",id) == 0f, "queued before zeroing pending");
            Check(Stored("clientBloodthirstLastFlushAt",id) == Time.unscaledTime, "queued before flush time");
            Check(clientBloodthirstHitAt[id] == Time.unscaledTime, "queued before hit time");
            Check(e.floor == myFloor && effect == EnemyHitNativePlayerInstantEffect && !a && b == null && !c, "queue args");
            ++queued; lastId = id; lastDamage = damage;
        }

        static void Step(EtgMultiplayerBloodthirstAccumulatorCore core, int id, float frame, float now, float expected) {
            float actual;
            bool sent = core.TryAccumulate(id,frame,now,out actual);
            Check(sent == (expected > 0f) && Math.Abs(actual - expected) < 0.000001f, "damage id=" + id + " time=" + now);
        }
        public static int Run() {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin second = new EtgMultiplayerPlugin();
            EtgMultiplayerBloodthirstAccumulatorCore c = p.bloodthirstAccumulator;
            Check(c.AuraFloor == int.MinValue, "initial floor");
            c.Reset(3);
            Step(c,1,0.049f,0f,0f);
            Step(c,2,0.05f,0f,0.05f);
            Step(c,1,0.002f,0f,0.051f);
            Step(c,2,0.025f,0.199f,0f);
            Step(c,2,0.025f,0.2f,0.05f);
            Step(c,1,0.75f,0.1f,0f);
            Step(c,1,0.25f,0.1f,1f);
            Step(c,1,1.1f,0.11f,1.1f);
            Step(c,3,0.05f,-999f,0f);
            Step(c,3,0.05f,-998f,0.1f);
            Step(c,2,0.4f,0.25f,0f);
            Check(second.bloodthirstAccumulator.AuraFloor == int.MinValue, "floor isolation");
            Step(second.bloodthirstAccumulator,2,0.05f,0.25f,0.05f);
            c.Reset(4);
            Step(c,2,0.05f,0.25f,0.05f);
            p.ClearMasteryBloodthirstState();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Bloodthirst aura = player.aura;
            AIActor target = new AIActor();
            p.clientItemReplicaTargets.Add(target);
            player.IsGhost = true;
            ClientBloodthirstPostMovementPostfix(aura);
            Check(c.AuraFloor == int.MinValue, "guard before reset");
            player.IsGhost = false;
            target.CenterPosition.x = 2f;
            ClientBloodthirstPostMovementPostfix(aura);
            target.CenterPosition.x = 1.99f;
            target.healthHaver.IsDead = true;
            ClientBloodthirstPostMovementPostfix(aura);
            target.healthHaver.IsDead = false;
            target.healthHaver.state.floor = 2;
            ClientBloodthirstPostMovementPostfix(aura);
            Check(p.queued == 0 && p.clientBloodthirstHitAt.Count == 0, "radius/dead/floor");
            target.healthHaver.state.floor = 1;
            ClientBloodthirstPostMovementPostfix(aura);
            Check(p.queued == 1 && p.lastId == 1 && p.lastDamage == 0.05f, "dps * delta");
            Time.unscaledTime = 0.1f;
            ClientBloodthirstPostMovementPostfix(aura);
            Check(p.queued == 1 && p.clientBloodthirstHitAt[1] == 0f, "pending cannot refresh kill credit");
            p.myFloor = 2;
            p.TryCreditClientBloodthirstKill(player,1);
            Check(aura.kills == 0 && p.clientBloodthirstHitAt.Count == 1, "wrong floor cannot consume");
            ClientBloodthirstPostMovementPostfix(aura);
            Check(c.AuraFloor == 2 && p.clientBloodthirstHitAt.Count == 0, "floor clears hit history");
            target.healthHaver.state.floor = 2;
            ClientBloodthirstPostMovementPostfix(aura);
            Check(p.queued == 2 && p.lastDamage == 0.05f, "reused id cannot inherit damage or timer");
            Time.unscaledTime = 2.1f;
            p.TryCreditClientBloodthirstKill(player,1);
            p.TryCreditClientBloodthirstKill(player,1);
            Check(aura.kills == 1 && p.clientBloodthirstHitAt.Count == 0, "inclusive window, single credit");
            ClientBloodthirstPostMovementPostfix(aura);
            Time.unscaledTime = 4.11f;
            p.TryCreditClientBloodthirstKill(player,1);
            Check(aura.kills == 1 && p.clientBloodthirstHitAt.Count == 0, "expired consumed");
            ClientBloodthirstPostMovementPostfix(aura);
            Time.unscaledTime = 4f;
            p.TryCreditClientBloodthirstKill(player,1);
            Check(aura.kills == 1 && p.clientBloodthirstHitAt.Count == 0, "future hit consumed");
            Time.unscaledTime = 5f;
            ClientBloodthirstPostMovementPostfix(aura);
            p.TryCreditClientBloodthirstKill(player,1);
            Check(aura.kills == 2, "zero elapsed credit");
            Time.unscaledTime = 6f;
            ClientBloodthirstPostMovementPostfix(aura);
            ClientBloodthirstPostMovementPostfix(aura);
            Check(p.clientBloodthirstHitAt.Count == 1, "full reset precondition");
            p.ClearMasteryBloodthirstState();
            p.ClearMasteryBloodthirstState();
            Check(c.AuraFloor == int.MinValue && p.clientBloodthirstHitAt.Count == 0, "full reset");
            Step(c,1,0.05f,6f,0.05f);
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L3 fe19558d fields S,T=$counts sources=$($after.Sources.Count) initializers=3 baselineWrites=$($sites.Count) externalWrites=0 stale=0 controls=$($controls.Count) runtimeChecks=$checks C#5"
