#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
$dir = Join-Path $src 'Gameplay/ItemsAndOther/Traversal'
$rooms = [IO.Path]::GetFullPath((Join-Path $dir 'EtgMultiplayerDrillRooms.cs'))
$eye = Join-Path $dir 'EtgMultiplayerTeleporterEye.cs'
$soul = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/Combat/EtgMultiplayerGunSoulWorldRecovery.cs'))
$soulHost = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs'))
$target = 'drillRoomSentSequence'
$coreName = 'DrillRoomSentSequenceCore'
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$count = @{ fields=0; facade=0; writes=0; soulBridgeReads=0 }

function Audit([string]$code,[string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$parse)
    if (!$code.Contains($target) -and $code -cnotmatch '\\[uU]') { return }
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        if ($t.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $t.ValueText -cne $target) { continue }
        $n = $t.Parent
        $owner = $n.Ancestors() | Where-Object { $_ -is [BaseTypeDeclarationSyntax] } | Select-Object -First 1
        $inside = $path -eq $rooms -and $owner.Identifier.ValueText -ceq $coreName
        if ($n -is [VariableDeclaratorSyntax] -and $n.Parent.Parent -is [FieldDeclarationSyntax]) {
            if (!$inside -or $n.Parent.Type.ToString() -cne 'uint' -or $n.Parent.Parent.Modifiers.ToString() -cne 'private') { throw "Storage: $path $n" }
            $count.fields++; continue
        }
        if ($n -is [PropertyDeclarationSyntax]) {
            if ($path -ne $rooms -or $owner.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $n.Type.ToString() -cne 'uint' -or $n.AccessorList.Accessors.Count -ne 1 -or $n.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') { throw "Facade: $path $n" }
            $count.facade++; continue
        }
        foreach ($a in $n.Ancestors()) {
            if (($a -is [ArgumentSyntax] -and $a.RefKindKeyword.ValueText -cin 'ref','out') -or $a -is [RefExpressionSyntax] -or ($a -is [PrefixUnaryExpressionSyntax] -and $a.OperatorToken.Text -ceq '&')) { throw "Escape: $path $a" }
            if (($a -is [AssignmentExpressionSyntax] -and $a.Left.Span.Contains($t.Span)) -or (($a -is [PrefixUnaryExpressionSyntax] -or $a -is [PostfixUnaryExpressionSyntax]) -and $a.OperatorToken.Text -cin '++','--')) {
                if (!$inside) { throw "External write: $path $a" }
                $count.writes++; break
            }
        }
        if ($path -eq $soul) { throw "Direct recovery read must not bypass the topology port: $path $n" }
        if ($path -eq $soulHost) {
            $prop = $n.Ancestors() | Where-Object { $_ -is [PropertyDeclarationSyntax] } | Select-Object -First 1
            if ($owner.Identifier.ValueText -cne 'GunSoulWorldRecoveryPort' -or !$prop -or $prop.Identifier.ValueText -cne 'SentTopology') {
                throw "Unapproved topology port read: $path $n"
            }
            $count.soulBridgeReads++
        }
    }
    foreach ($tr in $tree.GetRoot().DescendantTrivia()) {
        if ($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and ($tr.ToString().Contains($target) -or $tr.ToString() -cmatch '\\[uU]')) { throw "Unaudited inactive reference: $path" }
    }
}
$files = @(Get-ChildItem $src -Filter '*.cs' -File -Recurse)
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.FullName }
if ($count.fields -ne 1 -or $count.facade -ne 1 -or $count.writes -ne 2 -or $count.soulBridgeReads -ne 1) { throw ($count | Out-String) }
$neg = 0
foreach ($bad in @('this.drillRoomSentSequence = 4;','++this.drillRoomSentSequence;','F(ref @drillRoomSentSequence);','F(out this.drillRoomSent\u0053equence);')) {
    $expected = if ($bad.StartsWith('F(')) { 'Escape:' } else { 'External write:' }
    try { Audit ("class Other { void Bad() { " + $bad + " } }") 'negative.cs' }
    catch { if (!$_.Exception.Message.StartsWith($expected)) { throw }; $neg++; continue }
    throw "Missed control: $bad"
}

function Types([string]$path) { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$parse).GetRoot().Members[0].Members }
function Pick($nodes,[string]$id) {
    $match = @($nodes | Where-Object { $_.Identifier.ValueText -ceq $id -or ($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $id) })
    if ($match.Count -ne 1) { throw "Expected exactly one source declaration: $id" }
    $match[0]
}
$roomTypes = @(Types $rooms)
$r = (Pick $roomTypes 'EtgMultiplayerPlugin').Members
$e = (Pick (Types $eye) 'EtgMultiplayerPlugin').Members
$g = (Pick (Types $soulHost) 'EtgMultiplayerPlugin').Members
$flow = Pick (Types $soul) 'GunSoulWorldRecoveryFlow'
$topology = Pick (Pick $g 'GunSoulWorldRecoveryPort').Members 'SentTopology'
if (($topology.DescendantTokens().Text -join '') -cne 'internaluintSentTopology{get{returnowner.drillRoomSentSequence;}}') {
    throw 'GunSoul topology facade is not the exact read-only production bridge'
}
$reads = @($flow.DescendantNodes() | Where-Object {
    $_ -is [MemberAccessExpressionSyntax] -and $_.Name.Identifier.ValueText -ceq 'SentTopology'
})
$readOwners = @($reads | ForEach-Object {
    if ($_.Expression.ToString() -cne 'port' -or $_.Parent -is [ArgumentSyntax] -or
        ($_.Parent -is [AssignmentExpressionSyntax] -and $_.Parent.Left -eq $_) -or
        $_.Parent -is [PrefixUnaryExpressionSyntax] -or $_.Parent -is [PostfixUnaryExpressionSyntax]) { throw 'GunSoul topology access must read the projected port' }
    ($_.Ancestors() | Where-Object { $_ -is [MethodDeclarationSyntax] } | Select-Object -First 1).Identifier.ValueText
})
if (($readOwners -join ',') -cne 'PeerReady,CompletePeer') { throw "GunSoul topology read sites: $readOwners" }
$soulWire = Pick (Types (Join-Path $src 'Networking/EtgMultiplayerGunSoulResetWire.cs')) 'GunSoulResetWire'
$wire = @(Types (Join-Path $src 'Networking/EtgMultiplayerDrillRoomWire.cs'))
$receipt = Pick (Pick (Types (Join-Path $src 'Session/EtgMultiplayerModSessionFloorBridge.cs')) 'EtgMultiplayerPlugin').Members 'ClientJournalRestore'
$baseReceipt = Pick (Types (Join-Path $src 'Session/EtgMultiplayerRecoveryCommit.cs')) 'RecoveryCommitReceipt'
$journal = Pick (Pick (Types (Join-Path $src 'Session/EtgMultiplayerRecoveryCompletion.cs')) 'EtgMultiplayerPlugin').Members 'ClientRecoveryJournal'
$teleporterPieces = @(
    'private sealed class DeferredTeleporterJournalPositionCore {'
    foreach ($name in 'pendingTeleporterJournalPosition','Snapshot','Cancel','DeferCompleted') {
        (Pick (Pick $e 'DeferredTeleporterJournalPositionCore').Members $name).ToString()
    }
    '} private sealed class TeleporterPositionTicket {'
    foreach ($name in 'original','TeleporterPositionTicket') { (Pick (Pick $e 'TeleporterPositionTicket').Members $name).ToString() }
    '} private sealed class ClientRecoveryJournal {'
    (Pick @($journal.Members | Where-Object { $_ -is [FieldDeclarationSyntax] }) 'position').ToString()
    '}'
    "$($receipt.Modifiers) class $($receipt.Identifier) $($receipt.BaseList) {"
    (Pick $receipt.Members 'teleporterTicket').ToString()
    (Pick @($receipt.Members | Where-Object { $_ -is [ConstructorDeclarationSyntax] -and $_.ParameterList.Parameters.Count -eq 0 }) 'ClientJournalRestore').ToString()
    '}'
)
$pieces = @(
    (Pick $roomTypes $coreName).ToString()
    foreach ($name in 'DrillRoomOperation','DrillParticipantState','DrillChestFlags','DrillRoomEvent') { (Pick $wire $name).ToString() }
    'internal static class GunSoulResetWire {'
    foreach ($name in 'StepsPerPart','Retirements','Step','Frame') { (Pick $soulWire.Members $name).ToString() }
    '} internal static class GunSoulWorldRecoveryFlow {'
    foreach ($name in 'CaptureRetirements','PeerReady','CompletePeer') { (Pick $flow.Members $name).ToString() }
    '} public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'GunSoulWorldReceipt','GunSoulWorldObject','gunSoulWorldState','gunSoulWorldReceipts') {
        (Pick $g $name).ToString()
    }
    'private sealed class GunSoulWorldRecoveryState {'
    foreach ($name in 'gunSoulWorldHistory','gunSoulWorldObjects') {
        (Pick (Pick $g 'GunSoulWorldRecoveryState').Members $name).ToString()
    }
    '} internal struct GunSoulWorldRecoveryPort {'
    foreach ($name in 'owner','GunSoulWorldRecoveryPort','State','History','Objects','Receipts','IsClient','Sequence','SentTopology','ResetInProgress','ResetAllowsReceipt') {
        (Pick (Pick $g 'GunSoulWorldRecoveryPort').Members $name).ToString()
    }
    '}'
    foreach ($name in 'drillRoomSequence',$target,'drillRoomStates','drillRoomHistory','drillCombatRooms','PublishDrillRoomEvent','DrillRoomRecoveryActive','BeginDrillRoomReplay','ClearDrillRooms') { (Pick $r $name).ToString() }
    foreach ($name in 'TeleporterEyeRoomCreatedPostfix','deferredTeleporterPosition','pendingTeleporterJournalPosition') { (Pick $e $name).ToString() }
    $teleporterPieces
    foreach ($name in 'GunSoulPeerWorldRecoveryReady','CompleteGunSoulPeerWorldRecovery') { (Pick $g $name).ToString() }
)
# Production methods above are compiled intact. Only Unity edges and unrelated collaborator state are fixtures.
$source = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine { public static class Object { public static void Destroy(object value) {} } }
namespace DrillTicket2734 {
using GunSoulRecoveryPeer = DrillTicket2734.EtgMultiplayerPlugin.Peer;
using GunSoulWorldObject = DrillTicket2734.EtgMultiplayerPlugin.GunSoulWorldObject;
using GunSoulWorldReceipt = DrillTicket2734.EtgMultiplayerPlugin.GunSoulWorldReceipt;
using GunSoulWorldRecoveryPort = DrillTicket2734.EtgMultiplayerPlugin.GunSoulWorldRecoveryPort;
public class GameObject { public bool activeSelf; }
public struct XY { public int x,y; }
public struct Vector2 { public float x,y; }
public struct Vector3 { public float x,y,z; public RoomHandler GetAbsoluteRoom() { return null; } }
public class Area { public XY basePosition,dimensions; }
public class RoomHandler { public Area area=new Area(); public object hierarchyParent=new object(); public bool IsRegistered(Chest c){return false;} }
public class Transform { public Vector3 position; public object parent; }
public class Breakable { public bool TemporarilyInvulnerable; }
public class Chest { public Transform transform=new Transform(); public bool IsLocked,PreventFuse; public Breakable majorBreakable=new Breakable(); }
'@
$source += ($pieces -join [Environment]::NewLine) + @'
    class MonoBehaviour { public void StopCoroutine(object o){} }
    class Coroutine {}
    class GameManager { public static bool HasInstance; public static GameManager Instance; public object gameObject; }
    class AkSoundEngine { public static void PostEvent(string name,object obj){} }
    class DrillParticipant { public Guid Identity; public DrillParticipantState State; public bool ReturnPending; public Vector2 Position; }
    class DrillTransitionContext {
        public RoomHandler Source=new RoomHandler(),Target=new RoomHandler(); public Chest Chest=new Chest(); public int ChestId;
        public DrillRoomEvent? LastChestState; public bool Completed,Detached,LocalCameraHeld,LocalShrink,LocalParticipating;
        public object DrillVfx; public MonoBehaviour Dungeon;
        public List<KeyValuePair<MonoBehaviour,Coroutine>> ChildCoroutines=new List<KeyValuePair<MonoBehaviour,Coroutine>>();
        public Dictionary<int,DrillParticipant> Participants=new Dictionary<int,DrillParticipant>();
    }
    class DrillTransitionIterator { public DrillTransitionContext context; public void Dispose(){} }
    internal class Peer {
        public byte assignedSlot; public Guid participantId,drillRoomRecoveryAttempt,admissionAttempt;
        public bool drillRoomReplayStarted; public uint drillRoomReplayCut; public int drillRoomAcknowledgedCursor,drillRoomReplayCursor; public float drillRoomRetryAt;
    }
    class Reset { public GunSoulResetWire.Frame frame; }
    Reset gunSoulReset; uint gunSoulSequence=13;
    void ApplyDrillParticipant(DrillRoomEvent v,DrillTransitionContext c) {}
    void StopClientDrillLoop(DrillTransitionContext c,GameManager gm) {}
    bool sessionStarted,IsClient,hosting; byte mySlot; Guid participantId;
    static EtgMultiplayerPlugin Instance;
    List<DrillTransitionIterator> drillTransitions=new List<DrillTransitionIterator>();
    List<object> drillRequest=new List<object>(),pendingDrillRoomEvents=new List<object>(),pendingDrillChests=new List<object>();
    Dictionary<int,Peer> peers=new Dictionary<int,Peer>(); Dictionary<int,DrillTransitionContext> drillHostRooms=new Dictionary<int,DrillTransitionContext>(),drillClientRooms=new Dictionary<int,DrillTransitionContext>();
    object pendingDrillTarget,activeDrillTransition,drillReplayCreation;
    float nextDrillChestRetry; uint applied,expectedAtClear; bool observed;
    uint drillRoomAppliedSequence { get { return applied; } set {
        Peer p=peers[1];
        Check(value==0 && expectedAtClear!=0 && drillRoomSentSequence==expectedAtClear && applied!=0,"applied before sent");
        Check(!p.drillRoomReplayStarted && p.drillRoomReplayCursor==0 && p.drillRoomAcknowledgedCursor==0 && p.drillRoomRetryAt==0 && p.drillRoomReplayCut==0 && p.drillRoomRecoveryAttempt==Guid.Empty,"clear peer replay before watermarks");
        Check(drillTransitions.Count==0 && drillRequest.Count==0 && drillRoomHistory.Count==0 && drillRoomStates.Count==0 && pendingDrillRoomEvents.Count==0 && drillHostRooms.Count==0 && drillClientRooms.Count==0,"clear history and rooms before watermarks");
        Check(pendingTeleporterJournalPosition==null && pendingDrillTarget==null && pendingDrillChests.Count==0 && nextDrillChestRetry==0 && activeDrillTransition==null && drillReplayCreation==null,"clear pending before watermarks");
        observed=true; applied=value;
    }}
    static int checks;
    static void Check(bool ok,string name){ if(!ok)throw new Exception(name); checks++; }
    public static int Run(){
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var c=new DrillTransitionContext();
        var core=typeof(DrillRoomSentSequenceCore);
        var surface=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
        foreach(var m in core.GetMethods(surface)) Check(m.ReturnType==typeof(uint)||m.ReturnType==typeof(void),"no mutable/ref return "+m.Name);
        Check(a.drillRoomSentSequence==0 && b.drillRoomSentSequence==0,"zero defaults");
        b.PublishDrillRoomEvent(DrillRoomOperation.ChestState,new DrillTransitionContext());
        Check(a.drillRoomSentSequence==0 && b.drillRoomSentSequence==1,"instance isolation");
        a.PublishDrillRoomEvent(DrillRoomOperation.Expand,c);
        Check(a.drillRoomHistory.Count==1 && a.drillRoomHistory[0].Sequence==1,"first event preincrement");
        for(int i=0;i<5;i++){
            if(i==1)c.Chest.transform.position.x++;
            if(i==2)c.Chest.transform.position.y++;
            if(i==3)c.Chest.transform.position.z++;
            if(i==4)c.Chest.IsLocked=true;
            a.PublishDrillRoomEvent(DrillRoomOperation.ChestState,c); a.PublishDrillRoomEvent(DrillRoomOperation.ChestState,c);
            Check(a.drillRoomSentSequence==(uint)(i+1) && a.drillRoomHistory.Count==i+1 && a.drillRoomHistory[i].Sequence==(uint)(i+1),"duplicate/changing chest "+i);
        }
        a.drillRoomStates.Add(c);
        var p=new Peer{assignedSlot=1,participantId=Guid.NewGuid(),admissionAttempt=Guid.NewGuid()};
        a.BeginDrillRoomReplay(new Peer());
        Check(a.drillRoomSentSequence==5,"no matching participant");
        c.Participants[1]=new DrillParticipant{Identity=p.participantId,State=DrillParticipantState.Entered|DrillParticipantState.InTarget};
        a.BeginDrillRoomReplay(p); a.BeginDrillRoomReplay(p);
        Check(p.drillRoomReplayCut==5 && a.drillRoomHistory.Count==6 && a.drillRoomHistory[5].Sequence==6 && a.drillRoomHistory[5].Operation==DrillRoomOperation.ParticipantRestore,"eligible restore uses shared sequence once");
        Instance=a; a.hosting=true; TeleporterEyeRoomCreatedPostfix(c.Target);
        a.sessionStarted=true; a.IsClient=true; TeleporterEyeRoomCreatedPostfix(c.Target);
        a.IsClient=false; a.hosting=false; TeleporterEyeRoomCreatedPostfix(c.Target);
        Check(a.drillRoomSentSequence==6 && a.drillRoomHistory.Count==6,"non-host or inactive CreepyEye ignored");
        a.hosting=true; TeleporterEyeRoomCreatedPostfix(c.Target);
        Check(a.drillRoomHistory.Count==7 && a.drillRoomHistory[6].Sequence==7 && a.drillRoomHistory[6].Operation==DrillRoomOperation.CreepyEye,"host CreepyEye follows restore");
        var receipt=new GunSoulWorldReceipt{attempt=p.admissionAttempt}; a.gunSoulWorldReceipts[p]=receipt;
        p.drillRoomAcknowledgedCursor=6; Check(!a.GunSoulPeerWorldRecoveryReady(p),"GunSoul below current");
        p.drillRoomAcknowledgedCursor=7; Check(a.GunSoulPeerWorldRecoveryReady(p),"GunSoul current");
        a.CompleteGunSoulPeerWorldRecovery(p); TeleporterEyeRoomCreatedPostfix(c.Target);
        Check(receipt.topologyCut==7 && a.drillRoomSentSequence==8 && a.GunSoulPeerWorldRecoveryReady(p),"read-only GunSoul cut");
        core.GetField("drillRoomSentSequence",surface).SetValue(a.drillRoomSequence,uint.MaxValue);
        TeleporterEyeRoomCreatedPostfix(c.Target); Check(a.drillRoomSentSequence==0 && a.drillRoomHistory[8].Sequence==0,"original uint wrap to zero");
        a.PublishDrillRoomEvent(DrillRoomOperation.Expand,c); Check(a.drillRoomSentSequence==1 && a.drillRoomHistory[9].Sequence==1,"post-wrap advance");
        a.peers[1]=p; p.drillRoomReplayCursor=9; p.drillRoomRetryAt=1; p.drillRoomRecoveryAttempt=p.admissionAttempt;
        a.drillHostRooms[1]=a.drillClientRooms[1]=c; a.drillTransitions.Add(new DrillTransitionIterator{context=c}); a.drillRequest.Add(c); a.pendingDrillRoomEvents.Add(c); a.pendingDrillChests.Add(c);
        var deferred=new ClientJournalRestore{completed=true,positionPending=true};
        a.deferredTeleporterPosition.DeferCompleted(deferred);
        Check(a.pendingTeleporterJournalPosition==deferred.teleporterTicket,"seed actual deferred position receipt");
        a.pendingDrillTarget=a.activeDrillTransition=a.drillReplayCreation=c; a.nextDrillChestRetry=1; a.applied=4; a.expectedAtClear=1;
        a.drillCombatRooms.Add(c.Target);
        a.ClearDrillRooms(); Check(a.observed && a.drillRoomSentSequence==0 && a.applied==0 && b.drillRoomSentSequence==1,"clear local only");
        Check(a.drillCombatRooms.Count == 0, "floor change releases runtime drill rooms");
        a.PublishDrillRoomEvent(DrillRoomOperation.Expand,c); Check(a.drillRoomHistory[0].Sequence==1,"first event after clear");
        return checks;
    }
 }}
'@
$source += "namespace EtgMultiplayer { $($baseReceipt.Modifiers) class $($baseReceipt.Identifier)$($baseReceipt.TypeParameterList) $($baseReceipt.ConstraintClauses) {"
$source += (Pick $baseReceipt.Members 'completed').ToString() + (Pick $baseReceipt.Members 'positionPending').ToString() + '} }'
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/warn:0'
$checks = [DrillTicket2734.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W9-10 src=$($files.Count) coreFields=1 pluginFields=0 externalWrites=0 refOut=0 mutableEscapes=0 getter=1 GunSoulReads=2 negatives=$neg runtime=$checks C#5 in-memory"
