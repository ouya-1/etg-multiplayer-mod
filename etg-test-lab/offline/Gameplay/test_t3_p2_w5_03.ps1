#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$coreFile = 'EtgMultiplayerCoopLifeReplicationCore'
$life = 'EtgMultiplayerLifecycle'
$rec = 'EtgMultiplayerRecoveryCompletion'
$join = 'EtgMultiplayerMidRunJoin'
$ghost = 'EtgMultiplayerGhostForm'
$corePath = [IO.Path]::GetFullPath("$src/Session/$coreFile.cs")
$lifePath = [IO.Path]::GetFullPath("$src/Session/$life.cs")
$names = 'coopLifeRevision','coopLifeSendTimer','localDownAnchor','localRescueSequence','suppressWipeDeathAnimation'
$needle = '\b(' + (($names + 'coopLifeReplication') -join '|') + ')\b|\\[uU]'
$parts = @{}
$units = $life,$coreFile,$rec,$join,$ghost,'EtgMultiplayerHostContinuation','EtgMultiplayerDeathSummary','EtgMultiplayerVitals','EtgMultiplayerChestRevival','EtgMultiplayerMod','EtgMultiplayerProtocol','EtgMultiplayerProjectileWire','EtgMultiplayerHeroSacrifice'
$fields = @{}; $ownerCount = 0; $facades = @{}

function Target($expr) {
    # Follow the written location, including Vector2 components, not expressions read as indices.
    while ($null -ne $expr) {
        if ($expr -is [IdentifierNameSyntax]) {
            if ($expr.Identifier.ValueText -cin $names) { return $expr.Identifier.ValueText }
            return
        }
        if ($expr -is [MemberAccessExpressionSyntax]) {
            if ($expr.Name.Identifier.ValueText -cin $names) { return $expr.Name.Identifier.ValueText }
        } elseif ($expr -isnot [ElementAccessExpressionSyntax] -and $expr -isnot [ParenthesizedExpressionSyntax]) { return }
        $expr = $expr.Expression
    }
}

function Audit($tree,[string]$path) {
    $root = $tree.GetRoot()
    foreach ($t in $root.DescendantTrivia()) {
        if ($t.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $t.ToString() -cmatch $needle) {
            throw "Unaudited conditional target in $path"
        }
    }
    foreach ($n in $root.DescendantNodes()) {
        if ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $name = $v.Identifier.ValueText
                if ($name -ceq 'coopLifeReplication') {
                    if ($path -ne $lifePath -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                        $n.Modifiers.ToString() -cne 'private readonly' -or $n.Declaration.Type.ToString() -cne 'CoopLifeReplicationCore' -or
                        ($v.Initializer.Value.ToString() -replace '\s','') -cne 'newCoopLifeReplicationCore()') { throw "Bad owner: $path $n" }
                    $script:ownerCount++
                }
                if ($name -cnotin $names) { continue }
                if ($path -ne $corePath -or $n.Parent.Identifier.ValueText -cne 'CoopLifeReplicationCore' -or
                    $n.Modifiers.ToString() -cne 'private' -or $fields.ContainsKey($name)) { throw "External/duplicate field: $name in $path" }
                $fields[$name] = $n.Declaration.Type.ToString()
            }
        } elseif ($n -is [PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $names) {
            $name = $n.Identifier.ValueText
            $type,$getter = if ($name -ceq 'localDownAnchor') { 'Vector2','DownAnchor' }
                elseif ($name -ceq 'localRescueSequence') { 'uint','RescueSequence' } else { throw "Unsafe facade: $n" }
            if ($path -ne $lifePath -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                $n.Type.ToString() -cne $type -or $facades.ContainsKey($name) -or
                ($n.AccessorList.ToString() -replace '\s','') -cne ("{get{returncoopLifeReplication."+ $getter +";}}")) { throw "Unsafe facade: $n" }
            $facades[$name] = $true
        }
        if ($n -is [AssignmentExpressionSyntax]) { $e = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -cin 'ref','out','in') { $e = $n.Expression }
        elseif ($n -is [RefExpressionSyntax]) { $e = $n.Expression }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and $n.OperatorToken.ValueText -cin '++','--','&') { $e = $n.Operand }
        else { continue }
        $target = Target $e
        if (!$target) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $corePath -or $scope.Identifier.ValueText -cne 'CoopLifeReplicationCore' -or
            $n -is [ArgumentSyntax] -or $n -is [RefExpressionSyntax] -or $n.OperatorToken.ValueText -ceq '&') {
            throw "Forbidden write/ref/out: $target at $path line $($tree.GetLineSpan($n.Span).StartLinePosition.Line + 1)"
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -Recurse -File -Force)
foreach ($f in $files) {
    $code = [IO.File]::ReadAllText($f.FullName)
    $tree = [CSharpSyntaxTree]::ParseText($code,$opts,$f.FullName)
    $root = $tree.GetRoot()
    if ($root.ContainsDiagnostics) {
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($errors.Count) { throw "C# syntax in $($f.FullName): $errors" }
    }
    if ($f.BaseName -cin $units) {
        if ($parts.ContainsKey($f.BaseName)) { throw "Ambiguous input: $($f.BaseName)" }
        $parts[$f.BaseName] = $root.Members[0]
    }
    if ($code -cmatch $needle) { Audit $tree $f.FullName }
}
if ($fields.Count -ne 5 -or $ownerCount -ne 1 -or $facades.Count -ne 2) { throw 'Missing core fields, owner or read-only facades' }
$bad = 'p.coopLifeRevision = 123;', '++p.localRescueSequence;', 'p.coopLifeSendTimer -= dt;',
       'p.localDownAnchor.x++;', 'F(ref p.suppressWipeDeathAnimation);', 'F(out p.localDownAnchor);',
       'p.\u0063oopLifeRevision++;'
$neg = 0
foreach ($code in $bad) {
    $t = [CSharpSyntaxTree]::ParseText("class External { void Run() { $code } }",$opts)
    try { Audit $t 'negative.cs' }
    catch { if ($_.Exception.Message -notlike 'Forbidden write/ref/out:*') { throw }; $neg++; continue }
    throw "Negative escaped: $code"
}

# Project real declarations and operations, without repository writes, game assemblies or network I/O.
function Member($unit,$name) {
    $m = @(foreach ($type in $parts[$unit].Members) {
        foreach ($n in $type.Members) {
            if ($n -is [FieldDeclarationSyntax]) {
                if ($name -cin @($n.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })) { $n }
            } elseif ($n.Identifier.ValueText -ceq $name) { $n }
        }
    })
    if ($m.Count -ne 1) { throw "Expected one $unit/$name, got $($m.Count)" }
    $m[0]
}
function MethodText($unit,$name) { (Member $unit $name).ToString() }
function Site($unit,$method,$command) {
    $receiver = 'coopLifeReplication'
    if ($unit -ceq $join -and $method -ceq 'ApplyHostDirectedGhostWait' -and $command -ceq 'AnchorDownedPlayerAt') {
        $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs')),$opts).GetRoot()
        $bridge = @($tree.DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $command -and
            $_.Parent.Identifier.ValueText -ceq 'MidRunJoinPort' -and $_.Parent.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        if ($bridge.Count -ne 1 -or ($bridge[0].DescendantTokens().Text -join '') -cne
            'internalvoidAnchorDownedPlayerAt(UnityEngine.Vector2anchor){owner.coopLifeReplication.AnchorDownedPlayerAt(anchor);}') {
            throw 'Mid-run anchor does not reach the original replication operation'
        }
        $receiver = 'port'
    }
    $xs = @((Member $unit $method).DescendantNodes() | Where-Object { $_ -is [InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq "$receiver.$command" })
    if ($xs.Count -ne 1 -or $xs[0].Parent -isnot [ExpressionStatementSyntax]) { throw "Expected one statement: $unit/$method/$command" }
    $xs[0].Parent.ToString().Replace("$receiver.",'coopLifeReplication.')
}
$gates = 0
function Ordered($unit,$method,[string[]]$fragments) {
    $node = Member $unit $method
    $body = ($node.Body.DescendantTokens() | ForEach-Object Text) -join ''
    $i = 0
    foreach ($p in $fragments) {
        $j = $body.IndexOf($p,$i,[StringComparison]::Ordinal)
        if ($j -lt 0) { throw "$unit/${method}: missing or reordered $p" }
        $i = $j + $p.Length
    }
    $script:gates++
}
Ordered 'EtgMultiplayerHostContinuation' 'BeginHostContinuation' @('coopLifeReplication.BeginHostContinuation();','localVitalsCheckpoint.BeginHostContinuation();','combatProgress.BeginHostContinuation();')
$owners=@(@('EtgMultiplayerVitals','vitalsRevision'),@('EtgMultiplayerCombatReplicationProgressCore','statsRevision'))
foreach($pair in $owners){$f=@(Get-ChildItem $src -Recurse -File -Filter ($pair[0]+'.cs'));if($f.Count -ne 1 -or [IO.File]::ReadAllText($f[0].FullName) -notmatch ('void\s+BeginHostContinuation\(\)\s*\{\s*'+$pair[1]+'\s*=\s*1\s*;\s*\}')){throw ('Missing actual revision reset: '+$pair[1])}}
Ordered $life 'ResetCoopSession' @('PrepareCoopFloorLoad(nextFloor:null);','coopLifeReplication.EndSettlementKneel();','rescueSequences.Clear();','coopLifeReplication.ResetSessionRescueSequence();','receivedCoopLifeRevision=0;','coopLifeReplication.ResetSessionLifeRevision();','hasCoopLifeRevision=false;','ResetSettlement();')
Ordered $life 'ApplyLocalDowning' @('coopLifeReplication.AnchorDownedPlayerAt(player.specRigidbody.GetUnitCenter(ColliderType.HitBox));','ProtectCoopPlayer(player);')
Ordered $life 'RelocateDownedAnchorsTo' @('life.anchor=targetPos;','if(slot==0)coopLifeReplication.AnchorDownedPlayerAt(targetPos);','if(changed)coopLifeReplication.RequestBroadcast();')
Ordered $life 'HandleCoopLife' @('if(localDowned&&coopLives.TryGetValue(mySlot,outsyncedLocal)&&syncedLocal.downed&&syncedLocal.anchor!=Vector2.zero)','coopLifeReplication.AnchorDownedPlayerAt(syncedLocal.anchor);')
Ordered $join 'ApplyHostDirectedGhostWait' @('if(!port.LocalDowned&&life.downed&&life.reason==Port.LifeReasonMidRunWait&&life.anchorFloor==port.LocalFloor)','port.RecoverCoopPitFall(player);','port.AnchorDownedPlayerAt(life.anchor);','SafeHotJoinWarpPosition(life.anchor)')
Ordered $rec 'ApplyClientRecoveryCompletion' @('CoopLifelife=completion.lifeBefore;','if(completion.nextDowned)','coopLifeReplication.AnchorDownedPlayerAt(life.anchor);')
Ordered $rec 'CaptureClientRecoveryCompletion' @('rescue=localRescueSequence','nextRescue=Math.Max(localRescueSequence,BitConverter.ToUInt32(packet,96))','suppressAnimation=coopLifeReplication.WipeDeathAnimationSuppressed')
Ordered $rec 'RequireClientRecoveryCompletion' @('localRescueSequence==completion.rescue','coopLifeReplication.WipeDeathAnimationSuppressed==completion.suppressAnimation')
Ordered $rec 'PublishClientRecoveryCompletion' @('RequireClientRecoveryCompletion(completion);','coopLifeReplication.ResumeRescueSequence(completion.nextRescue);','if(completion.nextDowned)','coopLifeReplication.AnchorDownedPlayerAt(completion.lifeBefore.anchor);')
$vitalOwner = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter EtgMultiplayerVitals.cs)
if ($vitalOwner.Count -ne 1 -or [IO.File]::ReadAllText($vitalOwner[0].FullName) -cnotmatch 'void\s+ClearGhostSpeed\s*\(\)\s*\{\s*localGhostSpeed\s*=\s*0f\s*;\s*\}') { throw 'ClearGhostSpeed no longer clears the owned vitals value' }
Ordered $life 'RestoreCoopPlayerNative' @('ghostFormPlayer=null;','coopLifeReplication.ClearDownAnchor();','localRecoveryVitals.ClearGhostSpeed();')
Ordered $life 'PrepareCoopFloorLoad' @('coopLifeReplication.ClearDownAnchor();','localRecoveryVitals.ClearGhostSpeed();','coopLifeReplication.RequestBroadcast();','if(!nextFloor.HasValue)return;')
Ordered $life 'TickCoopLifecycle' @('if(reconnectWait.Slot!=0)','if(hosting&&!IsClient&&coopLifeReplication.TryTakeBroadcastTick(dt))BroadcastCoopLife();return;',
    'if(IsClient||!hosting||gm==null||gm.IsFoyer||gm.IsLoadingLevel)return;','TickHostRescues(dt);','if(coopLifeReplication.TryTakeBroadcastTick(dt))BroadcastCoopLife();')
Ordered 'EtgMultiplayerVitals' 'BuildVitalsReportPacket' @('8+VitalsRecordSize,localDownAnchor.x','12+VitalsRecordSize,localDownAnchor.y')
Ordered $ghost 'TickGhostCorpses' @('GhostCorpsePresentation.Tick(ghostCorpseState,this,ready);')
$corpseOwner = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter EtgMultiplayerGhostCorpses.cs)
if ($corpseOwner.Count -ne 1) { throw 'GhostCorpsePresentation owner' }
$corpseTree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($corpseOwner[0].FullName),$opts).GetRoot()
$corpseTick = @($corpseTree.DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Tick' -and $_.Parent.Identifier.ValueText -ceq 'GhostCorpsePresentation' })
if ($corpseTick.Count -ne 1 -or ($corpseTick[0].Body.DescendantTokens().Text -join '') -cnotlike '*host.CollectGhostCorpseInputs();*') { throw 'Tick must collect live host ghost inputs' }
Ordered $ghost 'CollectGhostCorpseInputs' @('localLife.anchorFloor==floor?localLife.anchor:localDownAnchor;')
# All thirteen state-change requests, including the floor reset and both transitions during host ticks.
foreach ($entry in @(
    @($life,'ObserveCoopVitals',4), @($life,'RelocateDownedAnchorsTo',1), @($life,'PublishRescueCancellation',1),
    @($life,'TickHostRescues',1), @($life,'TickCoopLifecycle',2), @($life,'PrepareCoopFloorLoad',1),
    @('EtgMultiplayerVitals','AcceptPlayerVitals',1), @($join,'EnterMidRunGhostWait',1), @('EtgMultiplayerChestRevival','UpdateCoopChestMode',1))) {
    $receiver = 'coopLifeReplication.RequestBroadcast'
    if ($entry[0] -ceq $join -and $entry[1] -ceq 'EnterMidRunGhostWait') {
        $receiver = 'port.RequestBroadcast'
        Ordered $join EnterMidRunGhostWait @('if(!life.downed)','life.SetPhase(Port.LifePhaseDowned,Port.LifeReasonMidRunWait);',
            'port.RequestBroadcast();','port.CatchUp.BeginWait(slot);')
        $bridgeFile = Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs'
        $bridgeTree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($bridgeFile),$opts).GetRoot()
        $bridge = @($bridgeTree.DescendantNodes() | Where-Object {
            $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RequestBroadcast' -and
            $_.Parent.Identifier.ValueText -ceq 'MidRunJoinPort' -and $_.Parent.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        if ($bridge.Count -ne 1 -or ($bridge[0].DescendantTokens().Text -join '') -cne
            'internalvoidRequestBroadcast(){owner.coopLifeReplication.RequestBroadcast();}') { throw 'Mid-run request must reach the same replication owner exactly once' }
    }
    $got = @((Member $entry[0] $entry[1]).DescendantNodes() | Where-Object {
        $_ -is [InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq $receiver }).Count
    if ($got -ne $entry[2]) { throw "Dirty notifications $($entry[0])/$($entry[1]): $got != $($entry[2])" }
}

function CommandIf($method,$command) {
    $nodes = @((Member $life $method).DescendantNodes() | Where-Object {
        $_ -is [InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq "coopLifeReplication.$command" })
    if ($nodes.Count -ne 1 -or $nodes[0].Parent.Parent -isnot [IfStatementSyntax]) { throw "Missing guarded command: $method/$command" }
    $nodes[0].Parent.Parent.ToString()
}
$tail = @(foreach ($stmt in (Member $life 'ResetCoopSession').Body.Statements) {
    if ($stmt.ToString() -ceq 'coopLifeReplication.EndSettlementKneel();') { $takeTail = $true }
    if ($takeTail) { $stmt.ToString() }
})
$nextRescue = @((Member $rec 'CaptureClientRecoveryCompletion').DescendantNodes() | Where-Object {
    $_ -is [AssignmentExpressionSyntax] -and $_.Left.ToString() -ceq 'nextRescue' })
if ($nextRescue.Count -ne 1) { throw 'Missing recovery watermark capture' }

$fixture = @(
'using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.InteropServices; using UnityEngine;'
@'
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 zero { get { return new Vector2(); } }
        public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;}
        public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
        public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;}
        public override int GetHashCode(){return x.GetHashCode() ^ y.GetHashCode();}
    }
    public struct Vector3 { public float x,y,z; public static Vector3 zero {get{return new Vector3();}} }
    public static class Mathf { public static float Max(float x,float y){return Math.Max(x,y);} }
    public static class Time { public static float unscaledTime; }
}
'@
$parts[$coreFile].ToString()
$parts['EtgMultiplayerProjectileWire'].ToString()
[IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopRecoveryInteractionCore.cs'))
'namespace EtgMultiplayer {'
($parts['EtgMultiplayerHeroSacrifice'].Members | Where-Object { $_ -is [EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CoopRevivalKind' }).ToString()
'internal static class WireProtocol {'
(MethodText 'EtgMultiplayerProtocol' 'BasePacketSize')
(MethodText 'EtgMultiplayerProtocol' 'MaxPeers')
'}'
'public sealed class CoopLifeProbe {'
(MethodText $rec 'coopRecoveryInteraction')
(MethodText 'EtgMultiplayerVitals' 'localRecoveryVitals')
'private sealed class LocalRecoveryVitalsCore {'
$recoveryVitals = Member 'EtgMultiplayerVitals' 'LocalRecoveryVitalsCore'
foreach ($recoveryMember in @('vitalsSendTimer','RequestImmediateReport')) {
    $selected = @($recoveryVitals.Members | Where-Object { $_.Identifier.ValueText -ceq $recoveryMember -or
        $_.Declaration.Variables.Identifier.ValueText -ccontains $recoveryMember })
    if ($selected.Count -ne 1) { throw "Expected one actual recovery vitals member $recoveryMember" }
    $selected[0].ToString()
}
'}'
foreach ($n in 'Magic','PacketSize','MaxPeers','BuildPacket','WritePacketHeader') { MethodText 'EtgMultiplayerMod' $n }
foreach ($n in 'coopLifeReplication','localDownAnchor','localRescueSequence','MsgCoopLife','MsgRescuePulse','CoopLifeRecordSize','LifePhaseAlive','LifePhaseDowned','LifePhaseReviveCommitted','LifePhaseRecovering','LifeReasonNone','LifeReasonCommitted','LifeProfileNone','CoopLife','LifecycleWord','BuildCoopLifePacket','BroadcastCoopLife','TickLocalRescueInput','ApplyLocalDowning') { MethodText $life $n }
foreach ($reportMember in @('DeathSummaryOpenReportCore','deathSummaryOpening','deathSummaryOpenReport','ForceLocalPlayerDownForSettlement')) { MethodText 'EtgMultiplayerDeathSummary' $reportMember }
(MethodText 'EtgMultiplayerChestRevival' 'UpdateCoopChestMode')
@'
    // Capture transport and native presentation at their boundaries; neither is run.
    private sealed class Health { internal bool IsDead; internal float Armor; internal Action Before;
        internal void ForceSetCurrentHealth(float n){if(Before!=null)Before();IsDead=n<=0f;} }
    private sealed class Body { internal Vector2 Center;
        internal Vector2 GetUnitCenter(ColliderType t){if(t!=ColliderType.HitBox)throw new Exception("not hitbox");return Center;} }
    private enum ColliderType {HitBox}
    private sealed class PlayerController { internal readonly Health healthHaver=new Health(); internal readonly Body specRigidbody=new Body();
        internal bool IsFalling; internal int DeathsThisRun; }
    private sealed class GameManager { internal static GameManager Instance=new GameManager(); internal PlayerController PrimaryPlayer; }
    private sealed class Vitals { internal int deaths,sequence; internal byte flags; }
    private sealed class Completion { internal uint nextRescue; internal CoopLife lifeBefore; }
    private sealed class RescueLog { internal Action OnClear; internal void Clear(){OnClear();} }

    private readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    private readonly RescueLog rescueSequences=new RescueLog();
    private readonly Vitals localVitals=new Vitals();
    private int hostFloorCounter=7, targetChoice=1, localRescueTarget=-1;
    private byte mySlot=2;
    private bool hosting,IsClient,sessionStarted,coopChestMode,settlementFinalized,settlementPending;
    private bool localDowned,localHeroEligible,failNative,failBroadcast,hasCoopLifeRevision;
    private float localGhostSpeed,rescueSendTimer,vitalsSendTimer;
    private bool duringDowning,logSuppressed;
    private object manualPeer;
    private byte[] snapshot,pulse;
    private CoopLife GetCoopLife(int slot){CoopLife l;if(!coopLives.TryGetValue(slot,out l))coopLives[slot]=l=new CoopLife();return l;}
    private void SetLifePhase(CoopLife l,byte phase,byte reason){l.phase=phase;l.reason=reason;}
    private void SetCoopChestMode(bool b){coopChestMode=b;}
    private void BroadcastRunPacket(byte[] p){if(failBroadcast)throw new InvalidOperationException("transport stub"); snapshot=p;}
    private bool LocalVitalsReady(){return true;}
    private int FindLocalRescueTarget(PlayerController p){return targetChoice;}
    private void SendWorldPacket(byte[] p,object peer){pulse=p;}
    private void AcceptRescuePulse(int slot,byte[] p){pulse=p;}
    private void SetLocalDowned(bool down){localDowned=down;}
    private void ApplyCoopDowningNative(PlayerController p,Action validate){duringDowning=coopLifeReplication.WipeDeathAnimationSuppressed;
        if(failNative)throw new InvalidOperationException("native stub");}
    private void RecoverCoopPitFall(PlayerController p){} private void ForceCleanupCheeseWheel(PlayerController p,object unused){}
    private void ProtectCoopPlayer(PlayerController p){} private void SetLocalLifePhase(byte p){}
    private void ObserveCoopVitals(int s,int deaths,bool down,Vector2 point,float speed){}
    private void LogBoth(string text){logSuppressed=coopLifeReplication.WipeDeathAnimationSuppressed;}
    private T Peek<T>(string name){return (T)typeof(CoopLifeReplicationCore).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(coopLifeReplication);}
    private uint Revision { get {return Peek<uint>("coopLifeRevision");} }
    private float Timer { get {return Peek<float>("coopLifeSendTimer");} }
    private static int checks;
    private static void Check(bool yes,string message){if(!yes)throw new Exception(message);checks++;}
    private void Defaults(string phase){
        Check(Revision==0u,phase+" revision");Check(Timer==0f,phase+" timer");Check(localDownAnchor==Vector2.zero,phase+" anchor");
        Check(coopLifeReplication.RescueSequence==0u,phase+" rescue");Check(!coopLifeReplication.WipeDeathAnimationSuppressed,phase+" suppression");}
    private uint oldReceived,expectedRevision,expectedRescue;
    private uint receivedCoopLifeRevision {set{
        Check(oldReceived==77u && value==0u && coopLifeReplication.RescueSequence==0u &&
              Revision==expectedRevision && resetTrace=="record","local sequence, received, outgoing order");
        oldReceived=value;resetTrace+=";received";}}
    private string resetTrace;
    private void ResetSettlement(){Check(oldReceived==0u && !hasCoopLifeRevision && Revision==0u && rescueSendTimer==0f &&
        resetTrace=="record;received","settlement sees cleared watermarks");resetTrace+=";done";}
'@
'private void ResetTail() {'
$tail
'}'
'private void ContinueHost() {'
(Site 'EtgMultiplayerHostContinuation' 'BeginHostContinuation' 'BeginHostContinuation')
'}'
'private void OnFloorChange() {'
(Site $life 'PrepareCoopFloorLoad' 'ClearDownAnchor')
(Site $life 'PrepareCoopFloorLoad' 'RequestBroadcast')
'}'
'private void NativeRestore() {'
(Site $life 'RestoreCoopPlayerNative' 'ClearDownAnchor')
'}'
'private void Relocate(int slot,Vector2 targetPos) {'
(CommandIf 'RelocateDownedAnchorsTo' 'AnchorDownedPlayerAt')
'}'
'private void Sync() { CoopLife syncedLocal;'
(CommandIf 'HandleCoopLife' 'AnchorDownedPlayerAt')
'}'
'private void GhostWait(CoopLife life) {'
(Site $join 'ApplyHostDirectedGhostWait' 'AnchorDownedPlayerAt')
'}'
'private void StageRecovery(CoopLife life) {'
(Site $rec 'ApplyClientRecoveryCompletion' 'AnchorDownedPlayerAt')
'}'
'private void Publish(Completion completion) {'
(Site $rec 'PublishClientRecoveryCompletion' 'ResumeRescueSequence')
(Site $rec 'PublishClientRecoveryCompletion' 'AnchorDownedPlayerAt')
'}'
('private uint RecoveryWatermark(byte[] packet) { return '+$nextRescue[0].Right.ToString()+'; }')
@'
    public static int Run(){
        const BindingFlags declared=BindingFlags.DeclaredOnly|BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        Type core=typeof(CoopLifeReplicationCore);
        Check(core.IsSealed && core.GetFields(declared).Length==5,"five fields only");
        foreach(FieldInfo field in core.GetFields(declared))
            Check(field.IsPrivate && !field.IsStatic && field.FieldType.IsValueType,"private value field "+field.Name);
        foreach(PropertyInfo p in core.GetProperties(declared))
            Check(!p.CanWrite && p.PropertyType.IsValueType && !p.PropertyType.IsByRef,"read-only value "+p.Name);
        foreach(MethodInfo m in core.GetMethods(declared)){
            Check(!m.IsStatic && (m.ReturnType==typeof(void)||m.ReturnType.IsValueType) && !m.ReturnType.IsByRef,
                "no mutable return "+m.Name);
            foreach(ParameterInfo p in m.GetParameters())Check(!p.ParameterType.IsByRef && p.ParameterType.IsValueType,"no ref/out "+m.Name);
        }
        var a=new CoopLifeProbe();var b=new CoopLifeProbe();a.Defaults("A initial");b.Defaults("B initial");
        var player=new PlayerController();GameManager.Instance.PrimaryPlayer=player;

        byte[] first=a.BuildCoopLifePacket();
        Check(first.Length==256 && BitConverter.ToUInt32(first,0)==0x4D475445u && first[4]==0x60 && first[6]==4,"life envelope and four records");
        Check(BitConverter.ToUInt32(first,8)==1u && a.Revision==1u && BitConverter.ToInt32(first,12)==7,"preincrement before packet");
        Check(first[16]==0 && first[76]==1 && first[136]==2 && first[196]==3,"60-byte rows");
        a.ContinueHost();Check(a.Revision==1u,"host continuation seed");
        Check(BitConverter.ToUInt32(a.BuildCoopLifePacket(),8)==2u && BitConverter.ToUInt32(a.BuildCoopLifePacket(),8)==3u,"continued packets");

        Check(a.coopLifeReplication.TryTakeBroadcastTick(0f) && a.Timer==0.1f,"immediately due");
        Check(!a.coopLifeReplication.TryTakeBroadcastTick(0.05f) && a.Timer==0.05f,"half interval");
        Check(a.coopLifeReplication.TryTakeBroadcastTick(0.05f) && a.Timer==0.1f,"exact deadline");
        a.coopLifeReplication.RequestBroadcast();Check(a.Timer==0f,"dirty resets the running clock");
        Check(a.coopLifeReplication.TryTakeBroadcastTick(0.35f) && a.Timer==0.1f && !a.coopLifeReplication.TryTakeBroadcastTick(0f),"large dt sends once, restarts at 0.1s");
        a.coopLifeReplication.RequestBroadcast();a.BroadcastCoopLife();
        Check(a.snapshot==null && a.Timer==0f,"inactive broadcast leaves clock");
        a.hosting=true;a.sessionStarted=true;a.BroadcastCoopLife();
        Check(a.snapshot!=null && BitConverter.ToUInt32(a.snapshot,8)==4u && a.Timer==0.1f,"explicit broadcast rearms after send");
        a.coopChestMode=true;a.UpdateCoopChestMode();Check(!a.coopChestMode && a.Timer==0f,"real chest transition requests send");
        a.failBroadcast=true;bool failed=false;try{a.BroadcastCoopLife();}catch(InvalidOperationException){failed=true;}
        Check(failed && a.Timer==0f && a.Revision==5u,"attempt built a packet but did not arm failed send");a.failBroadcast=false;
        b.Defaults("other after packets");

        a.targetChoice=-1;a.TickLocalRescueInput(0f);
        Check(a.pulse==null && a.coopLifeReplication.RescueSequence==0u,"no target, no pulse ordinal");
        a.GetCoopLife(1).deaths=9;a.targetChoice=1;a.IsClient=true;a.TickLocalRescueInput(0.1f);
        Check(a.pulse.Length==24 && a.pulse[4]==0x61 && a.pulse[5]==2 && a.pulse[12]==1 &&
            BitConverter.ToInt32(a.pulse,16)==9 && BitConverter.ToUInt32(a.pulse,8)==1u,"real rescue wire and preincrement");
        a.targetChoice=-1;a.TickLocalRescueInput(0.05f);Check(a.coopLifeReplication.RescueSequence==1u,"no early rescue pulse");
        a.TickLocalRescueInput(0.05f);Check(a.pulse[12]==255 && BitConverter.ToUInt32(a.pulse,8)==2u,"cancel carries next pulse ordinal");

        player.specRigidbody.Center=new Vector2(3,5);player.healthHaver.IsDead=true;a.ApplyLocalDowning(player,true);
        Check(a.localDownAnchor==new Vector2(3,5) && !a.duringDowning,"ordinary downing uses hitbox, no suppression");
        var copy=a.localDownAnchor;copy.x=99;Check(a.localDownAnchor.x==3,"anchor copied by value");
        a.Relocate(1,new Vector2(8,13));Check(a.localDownAnchor.x==3,"remote relocation does not replace local anchor");
        a.Relocate(0,new Vector2(8,13));Check(a.localDownAnchor==new Vector2(8,13),"local relocation source");
        var synced=a.GetCoopLife(2);synced.downed=true;synced.anchor=Vector2.zero;
        a.Sync();Check(a.localDownAnchor.x==8,"empty synchronization anchor ignored");
        synced.anchor=new Vector2(14,-7);a.Sync();Check(a.localDownAnchor==synced.anchor,"synchronized anchor source");
        var wait=new CoopLife();wait.anchor=new Vector2(-9,21);a.GhostWait(wait);Check(a.localDownAnchor==wait.anchor,"mid-run ghost waiting");
        a.NativeRestore();Check(a.localDownAnchor==Vector2.zero,"native restore releases anchor");
        byte[] watermarks=new byte[100];ProjectileWire.WriteUInt32(watermarks,96,1u);
        Check(a.RecoveryWatermark(watermarks)==2u,"older recovery value cannot rewind sequence");
        ProjectileWire.WriteUInt32(watermarks,96,701u);var completion=new Completion();completion.nextRescue=a.RecoveryWatermark(watermarks);
        Check(completion.nextRescue==701u && a.coopLifeReplication.RescueSequence==2u,"capture defers publication");
        var staged=new CoopLife();staged.anchor=new Vector2(12,34);a.StageRecovery(staged);
        Check(a.localDownAnchor==staged.anchor,"recovery preparation uses life anchor");
        completion.lifeBefore=new CoopLife();completion.lifeBefore.anchor=new Vector2(-5,44);a.Publish(completion);
        Check(a.localDownAnchor==completion.lifeBefore.anchor && a.coopLifeReplication.RescueSequence==701u,"publication uses saved anchor and nextRescue");
        a.targetChoice=1;a.TickLocalRescueInput(0.1f);Check(BitConverter.ToUInt32(a.pulse,8)==702u,"next pulse after restored watermark");
        var legacy=typeof(CoopLifeProbe).GetProperty("localRescueSequence",BindingFlags.NonPublic|BindingFlags.Instance);
        Check(legacy!=null && !legacy.CanWrite && (uint)legacy.GetValue(a,null)==702u,"recovery observer can still read original name");

        a.localDowned=false;player.healthHaver.IsDead=false;
        player.healthHaver.Before=delegate{Check(!a.coopLifeReplication.WipeDeathAnimationSuppressed,"pre-kneel health change not suppressed");};
        Check(a.ForceLocalPlayerDownForSettlement() && a.duringDowning && !a.coopLifeReplication.WipeDeathAnimationSuppressed &&
            a.deathSummaryOpenReport=="custom","successful kneel releases suppression before return");
        a.localDowned=false;player.healthHaver.IsDead=false;a.failNative=true;a.duringDowning=false;
        Check(!a.ForceLocalPlayerDownForSettlement() && a.duringDowning && !a.coopLifeReplication.WipeDeathAnimationSuppressed &&
            !a.logSuppressed && a.deathSummaryOpenReport=="custom-failed: InvalidOperationException","failed kneel releases suppression before error log");
        a.failNative=false;GameManager.Instance.PrimaryPlayer=null;
        Check(!a.ForceLocalPlayerDownForSettlement() && !a.coopLifeReplication.WipeDeathAnimationSuppressed &&
            a.deathSummaryOpenReport=="custom-no-player","missing player never acquires suppression");
        GameManager.Instance.PrimaryPlayer=player;

        b.Defaults("other before reset");b.coopLifeReplication.ResumeRescueSequence(uint.MaxValue);
        Check(b.coopLifeReplication.NextRescuePulseSequence()==0u,"uint rescue rollover unchanged");
        b.coopLifeReplication.ResumeRescueSequence(31);b.coopLifeReplication.AnchorDownedPlayerAt(new Vector2(9,6));
        b.coopLifeReplication.BeginSettlementKneel();b.coopLifeReplication.RestartBroadcastInterval();b.ContinueHost();
        a.coopLifeReplication.BeginSettlementKneel();a.coopLifeReplication.RestartBroadcastInterval();
        a.expectedRevision=a.Revision;a.expectedRescue=a.coopLifeReplication.RescueSequence;
        a.OnFloorChange();Check(a.localDownAnchor==Vector2.zero && a.Timer==0f,"floor clears just anchor and broadcast timer");
        Check(a.coopLifeReplication.WipeDeathAnimationSuppressed && a.Revision==a.expectedRevision &&
            a.coopLifeReplication.RescueSequence==a.expectedRescue,"floor preserves session watermarks and suppression");
        a.oldReceived=77;a.hasCoopLifeRevision=true;a.rescueSendTimer=0.05f;
        a.rescueSequences.OnClear=delegate{
            Check(!a.coopLifeReplication.WipeDeathAnimationSuppressed && a.oldReceived==77 &&
                a.coopLifeReplication.RescueSequence==a.expectedRescue && a.Revision==a.expectedRevision &&
                a.expectedRescue!=0 && a.expectedRevision!=0 && a.resetTrace==null,"rescue records clear between suppression and counters");
            a.resetTrace="record";};
        a.ResetTail();a.Defaults("A reset");Check(a.resetTrace=="record;received;done","full reset order");
        Check(b.Revision==1 && b.Timer==0.1f && b.localDownAnchor==new Vector2(9,6) &&
            b.coopLifeReplication.RescueSequence==31u && b.coopLifeReplication.WipeDeathAnimationSuppressed,"independent B retained all five");
        Check(BitConverter.ToUInt32(a.BuildCoopLifePacket(),8)==1u && a.coopLifeReplication.NextRescuePulseSequence()==1u,"fresh session ordinals restart at one");
        return checks;
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions @('/langversion:5','/nowarn:0649,0414,0169')
$checks = [EtgMultiplayer.CoopLifeProbe]::Run()
Write-Output "PASS T3-P2-W5-03 RoslynSrc=$($files.Count) owner=1 privateFields=5 getterOnlyFacades=2 externalWrites=0 refOut=0 mutableEscapes=0 negative=$neg/$($bad.Count) sourceGates=$gates dirtySites=13 CSharp5Checks=$checks life=0x60/256B rescue=0x61/24B"
