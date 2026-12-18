#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$coreName = 'EtgMultiplayer.NativeExplosionLifetimeCore'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$storage = 'explosionGeneration','nativeExplosionWarnings','nativeMechDeathEffects'
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$currentPaths = @($index.Sources.Keys)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$pluginName.nativeExplosionLifetime"
if (($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    $core.Path -cne (Resolve-CurrentSource 'EtgMultiplayerNativeExplosionLifetimeCore.cs') -or
    $owner.Source -cne 'private readonly NativeExplosionLifetimeCore nativeExplosionLifetime = new NativeExplosionLifetimeCore();') {
    throw 'Expected standalone Core and private readonly instance owner'
}
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if ('private' -notin $field.Node.Modifiers.Text -or 'static' -in $field.Node.Modifiers.Text) { throw "Exposed storage: $name" }
}
$getter = Get-TestMember -Index $index -Id "P:$coreName.Generation"
if (($getter.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw 'Writable generation' }
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,[object[]]@())
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
if (@($fields | Where-Object { $_.Type.ToString() -ceq $coreName }).Count -ne 1) { throw 'Duplicate owner' }
$visual = Resolve-CurrentSource 'EtgMultiplayerEnemyExplosionVisuals.cs'
$direct = @($fields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $owner.Path })
$i8 = @($fields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $visual })
$expectedCapture = 'nativeExplosionLifetime','explosionSequence','explosionObserved','explosionWarningsObserved',
    'explosionObservationErrors','explosionTriggers','explosionChains','enemyExplosionVisuals',
    'explosionState','explosionViews','explosionViewIdsScratch','explosionSoundErrors'
if ($direct.Count -ne 12 -or $i8.Count -ne 0 -or (Compare-Object $expectedCapture $direct.Name)) { throw 'Direct field inventory changed' }

# Pin the seven mutations and two explicit initializers to their fields and methods.
$coreTree = $index.Compilation.SyntaxTrees | Where-Object FilePath -CEQ $core.Path
$model = $index.Compilation.GetSemanticModel($coreTree)
$writes = foreach ($method in $core.Node.Members) {
    if ($method -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
    if ($method.ReturnType.ToString() -cnotin 'void','bool') { throw "Unexpected exposed result: $method" }
    foreach ($node in $method.Body.DescendantNodes()) {
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
            $node.Identifier.ValueText -cnotin $storage) { continue }
        $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$node).Symbol
        if (!$symbol -or $symbol.ContainingType.ToString() -cne $coreName -or $symbol.Kind.ToString() -ne 'Field') { throw "Not Core storage: $node" }
        $use = $node.Parent
        if ($use -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) {
            $op = $use.Name.Identifier.ValueText
            if ($op -ceq 'TryGetValue') { continue }
        } elseif ($use -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax]) {
            $op = $use.Parent.OperatorToken.Text
        } else { $op = $use.OperatorToken.Text }
        "$($method.Identifier.ValueText):$($symbol.Name):$op"
    }
}
$expected = 'Track:nativeExplosionWarnings:=','Track:nativeMechDeathEffects:=',
    'TryTake:nativeExplosionWarnings:Remove','TryTake:nativeMechDeathEffects:Remove','AdvanceGeneration:explosionGeneration:++',
    'ClearTracked:nativeExplosionWarnings:Clear','ClearTracked:nativeMechDeathEffects:Clear'
if (($writes -join ',') -cne ($expected -join ',')) { throw "Changed mutations: $writes" }
foreach ($name in $storage) {
    $decl = (Get-TestMember -Index $index -Id "F:$coreName.$name").Node
    $initial = $decl.Declaration.Variables[0].Initializer
    if ($name -ceq 'explosionGeneration') {
        if ($initial) { throw 'Generation must start at default zero' }
    } elseif ('readonly' -notin $decl.Modifiers.Text -or $initial.Value.ToString() -cne 'new Dictionary<int, EnemyExplosionWire.Frame>()') {
        throw "Changed table initializer: $name"
    }
}

# Ban stale references, including escaped tokens. Bind getter and owner writes by symbol, not receiver spelling.
function Find-LifetimeViolation($inputIndex) {
    $type = Get-TestMember -Index $inputIndex -Id "T:$coreName"
    foreach ($tree in $inputIndex.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch '\b(explosionGeneration|nativeExplosionWarnings|nativeMechDeathEffects|nativeExplosionLifetime|Generation)\b|\\[uU]') { continue }
        $model = $null
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($tree.FilePath -ceq $type.Path -and $type.Node.Span.Contains($token.Span)) { continue }
            if ($name -cin $storage) { "stale:$name"; continue }
            if ($name -cnotin 'Generation','nativeExplosionLifetime') { continue }
            $id = $token.Parent
            if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $lhs = $id
            if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
            while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                $kind = $op.OperatorToken.Text
            } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }
            if (!$model) { $model = $inputIndex.Compilation.GetSemanticModel($tree) }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id)
            $symbol = $info.Symbol
            if (!$symbol -and $info.CandidateSymbols.Length -eq 1) { $symbol = $info.CandidateSymbols[0] }
            if ($symbol -and $symbol.ContainingType.ToString() -cnotin $coreName,$pluginName) { continue }
            $kind
        }
    }
}
$probe = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=[IO.File]::ReadAllText($core.Path)},@{Path='Probe.cs';Text=@'
namespace EtgMultiplayer {
    class Other { public int Generation; }
    class EtgMultiplayerPlugin {
        readonly NativeExplosionLifetimeCore nativeExplosionLifetime = new NativeExplosionLifetimeCore();
        void Touch(ref int x, out int y) { y=0; }
        void F(Other other) {
            var alias = nativeExplosionLifetime;
            alias.\u0065xplosionGeneration++; alias.nativeExplosionWarnings.Clear(); alias.nativeMechDeathEffects.Remove(1);
            alias.Generation = 0; (alias.Generation) += 1; ++alias.Generation; alias.\u0047eneration--;
            Touch(ref alias.Generation, out alias.Generation);
            other.Generation = alias.Generation; nativeExplosionLifetime = null;
        }
    }
}
'@})
$neg = @(Find-LifetimeViolation $probe)
if (($neg -join ',') -cne 'stale:explosionGeneration,stale:nativeExplosionWarnings,stale:nativeMechDeathEffects,=,+=,++,--,ref,out,=') { throw "Bad controls: $neg" }
$bad = @(Find-LifetimeViolation $index)
if ($bad.Count) { throw "External access: $bad" }

# Project real plugin methods by symbol. Unity argument types need not be bound by this source-only index.
function MethodSource([string]$name) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Ambiguous or missing $name" }
    $refs[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
foreach ($name in 'MakeNativeExplosionScope','NativeMechDeathExplosionsPostfix') {
    if ((MethodSource $name) -cnotmatch 'generation\s*=\s*(plugin\.)?nativeExplosionLifetime\.Generation\b') { throw "Generation not captured by $name" }
}
$clearEntry = MethodSource ClearEnemyExplosionVisuals
if ($clearEntry -cnotmatch 'ExplosionVisuals\.ClearEnemyExplosionVisuals\(nativeExplosionLifetime\);') { throw 'Capture clear route' }
$clear = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnemyExplosionVisuals.ClearEnemyExplosionVisuals(EtgMultiplayer.NativeExplosionLifetimeCore)').Source
$order = 'nativeExplosionLifetime.AdvanceGeneration();','DestroyExplosionView(id);','pendingExplosionVisuals.Clear();',
         'explosionPrefabSafety.Clear();','explosionReplay.Clear();','explosionSends.Clear();','nativeExplosionLifetime.ClearTracked();','explosionPulseAt = 0;'
$at = 0
foreach ($step in $order) {
    $pos = $clear.IndexOf($step,$at)
    if ($pos -lt 0) { throw "Missing/out of order: $step" }
    $at = $pos + $step.Length
}
$wire = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyExplosionWire'
$magic = Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Magic'
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
    static class WireProtocol { $($magic.Source) }
    $($wire.Source)
    $($core.Source)
    public class EtgMultiplayerPlugin {
        $($owner.Source)
        $((Get-TestMember -Index $index -Id "F:$pluginName.explosionSequence").Source)
        $((Get-TestMember -Index $index -Id "F:$pluginName.explosionObserved").Source)
        $(MethodSource NativeExplosionScopeCurrent)
        $(MethodSource NativeExplosionFrame)
        $(MethodSource FlushNativeExplosionSpawns)
        $(MethodSource NativeExplosionDespawnPrefix)
        $clearEntry
        EtgMultiplayerPlugin ExplosionVisuals { get { return this; } }
        $clear

        static EtgMultiplayerPlugin Instance;
        bool IsClient=false, hosting=true, sessionStarted=true;
        int hostFloorCounter=4;
        bool CanCreateEnemyDummies() { return true; }
        void NativeExplosionObservationFailed(Exception e) { explosionObservationErrors++; }
        class NativeExplosionScope {
            public int floor=4, generation=0, roomX=12, roomY=-9;
            public Guid guid=Guid.NewGuid();
            public ushort component=2;
            public byte kind;
            public bool defaultEffect=false;
            public Vector3 normal;
            public List<GameObject> spawned=new List<GameObject>();
            public Dictionary<GameObject,ushort> mechEffects=new Dictionary<GameObject,ushort>();
        }
        struct Vector3 { public float x,y,z; }
        class tk2dBaseSprite { public float HeightOffGround=0; }
        class tk2dSpriteAnimator { public float ClipFps=10; }
        class Mathf { public static float Max(float x,float y) { return Math.Max(x,y); } }
        class GameObject {
            public int id;
            public GameObject transform { get { return this; } }
            public Vector3 position,lossyScale,eulerAngles;
            public int GetInstanceID() { return id; }
            public T GetComponentInChildren<T>() where T:new() { return new T(); }
        }
        class State {
            public List<int> pendingExplosionVisuals=new List<int>(), explosionPrefabSafety=new List<int>(),
                explosionReplay=new List<int>(), explosionSends=new List<int>();
            public float explosionPulseAt=1;
        }
        State explosionState=new State();
        Dictionary<uint,GameObject> explosionViews=new Dictionary<uint,GameObject>();
        List<EnemyExplosionWire.Frame> sent=new List<EnemyExplosionWire.Frame>();
        void QueueEnemyExplosionVisual(EnemyExplosionWire.Frame f) { sent.Add(f); }
        NativeExplosionScope old;
        void DestroyExplosionView(uint id) {
            Check(!NativeExplosionScopeCurrent(old) && explosionState.explosionReplay.Count==1 &&
                explosionState.explosionSends.Count==1,"callback order");
            int before=sent.Count;
            NativeExplosionDespawnPrefix(explosionViews[id]);
            Check(sent.Count==before+1 && sent[before].Target==sent[before-1].Sequence,"callback take");
            explosionViews.Remove(id);
        }
        static int checks;
        static void Check(bool ok,string why) { if(!ok) throw new Exception(why); ++checks; }
        NativeExplosionScope Spawn(GameObject go,byte kind,ushort component) {
            var s=new NativeExplosionScope { generation=nativeExplosionLifetime.Generation,kind=kind,component=component };
            s.spawned.Add(go);
            if(kind==EnemyExplosionWire.MechDeath) s.mechEffects[go]=component;
            FlushNativeExplosionSpawns(s);
            return s;
        }
        public static int Run() {
            var p=Instance=new EtgMultiplayerPlugin();
            var other=new EtgMultiplayerPlugin();
            var go=new GameObject {id=14};
            EnemyExplosionWire.Frame start;
            p.explosionSequence=uint.MaxValue;
            p.Spawn(go,EnemyExplosionWire.Warning,4);
            Check(p.sent[0].Sequence==1 && p.nativeExplosionLifetime.Generation==0,"initial/wrap");
            p.Spawn(go,EnemyExplosionWire.Warning,5);
            p.Spawn(go,EnemyExplosionWire.MechDeath,6);
            p.Spawn(go,EnemyExplosionWire.MechDeath,7);
            p.Spawn(go,EnemyExplosionWire.Warning,256);
            Check(p.sent.Count==4 && p.explosionObservationErrors==1 && p.explosionWarningsObserved==2 && p.explosionObserved==2,"invalid/counters");
            Check(!other.nativeExplosionLifetime.TryTake(go.id,out start),"instance isolation");
            p.explosionSequence=uint.MaxValue;
            NativeExplosionDespawnPrefix(go);
            NativeExplosionDespawnPrefix(go);
            NativeExplosionDespawnPrefix(go);
            Check(p.sent.Count==6 && p.explosionSequence==2,"duplicate/miss");
            for (int n=0;n<2;n++) {
                var f=p.sent[4+n]; var original=p.sent[1+2*n];
                Check(f.Sequence==n+1 && f.Kind==EnemyExplosionWire.End && f.Target==original.Sequence &&
                    f.Enemy==original.Enemy && f.Component==original.Component && f.RoomX==12 && f.RoomY==-9,"order/identity");
                var packet=EnemyExplosionWire.Encode(f,255);
                Check(packet.Length==100 && packet[4]==0xB5 && EnemyExplosionWire.Valid(packet,255),"wire");
            }
            var core=p.nativeExplosionLifetime;
            core.Track(14,null);
            core.Track(14,new EnemyExplosionWire.Frame {Kind=EnemyExplosionWire.Warning,Sequence=8,Enemy=Guid.NewGuid()});
            p.Spawn(go,EnemyExplosionWire.Blast,8);
            core.Track(14,p.sent[6]);
            Check(!core.TryTake(14,out start) && p.explosionObserved==3,"invalid/ordinary");
            var remaining=new GameObject {id=15};
            p.Spawn(remaining,EnemyExplosionWire.Warning,2);
            p.Spawn(remaining,EnemyExplosionWire.MechDeath,3);
            p.old=p.Spawn(go,EnemyExplosionWire.Warning,1);
            other.Spawn(go,EnemyExplosionWire.Warning,7);
            p.explosionViews.Add(1,go);
            p.explosionState.explosionReplay.Add(1); p.explosionState.explosionSends.Add(2);
            uint last=p.explosionSequence;
            p.ClearEnemyExplosionVisuals();
            Check(p.explosionSequence==last+1 && core.Generation==1 && !core.TryTake(15,out start),"clear tables/sequence");
            Check(p.explosionState.explosionReplay.Count==0 && p.explosionState.explosionSends.Count==0 && p.explosionState.explosionPulseAt==0,"clear state");
            p.old.spawned.Add(go); p.FlushNativeExplosionSpawns(p.old);
            Check(p.old.spawned.Count==0 && p.explosionSequence==last+1,"old iterator");
            p.ClearEnemyExplosionVisuals();
            Check(core.Generation==2 && other.nativeExplosionLifetime.Generation==0 && other.nativeExplosionLifetime.TryTake(14,out start),"independent reset");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L4: sources=$($index.Sources.Count) capture=7+4+1 visualsPluginFields=0 coreWrites=$($writes.Count) initializers=2 externalWrites=0 controls=$($neg.Count) runtimeChecks=$checks C#5"
