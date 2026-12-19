#requires -Version 7.3
# #2638. Parse all product sources; emit only the isolated C# 5 fixture into memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$manager = 'EtgMultiplayer.CoopProtectionManager'
$core = Get-TestMember -Index $index -Id "T:$manager"
$holder = Get-TestMember -Index $index -Id "F:$owner.coopProtection"
$targets = 'coopProtectedPlayer','coopProtectedPlayerId','coopSavedPreventDamage','coopSavedCollisions','coopSavedColor'
if ($core.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $holder.Source -cne 'private readonly CoopProtectionManager coopProtection = new CoopProtectionManager();') {
    throw 'Expected one private per-instance protection owner'
}
$facades = foreach ($name in $targets) {
    $field = Get-TestMember -Index $index -Id "F:$manager.$name"
    $prop = Get-TestMember -Index $index -Id "P:$owner.$name"
    if ($field.Node.Modifiers.ToString() -cne 'private' -or $prop.Node.Modifiers.ToString() -cne 'private' -or
        $prop.Node.Type.ToString() -cne $field.Node.Declaration.Type.ToString() -or
        $prop.Node.AccessorList.Accessors.Count -ne 1 -or $prop.Node.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') {
        throw "Storage or accessor escaped: $name"
    }
    $prop.Source
}
# No additional storage, mutable containers or setters on the manager.
foreach ($member in $core.Node.Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        foreach ($v in $member.Declaration.Variables) {
            if ($v.Identifier.ValueText -cnotin $targets) { throw "Unexpected state $v" }
        }
    } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($member.Type.ToString() -cnotin 'PlayerController','int','bool','Color' -or
            $member.AccessorList.Accessors.Count -ne 1 -or $member.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') {
            throw "Mutable export $member"
        }
    } elseif ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $member.ReturnType.ToString() -cnotin 'void','bool') { throw "Unexpected API $member" }
}

# ValueText includes @identifiers and Unicode escapes. A write to a player's native
# health is not an assignment to the player reference. Follow value-type Color components.
function Find-ProtectionViolations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'coopProtected|coopSaved|[Cc]oopProtection|\\[uU]') { continue }
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            $name = $token.ValueText
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $inside = $tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($token.Span)
            # Only the manager may assign storage. A ref/out argument could leak even from inside it.
            if ($inside -and $token.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            if ($tree.FilePath -ceq $holder.Path -and $holder.Node.Span.Contains($token.Span)) { continue }
            if ($name -ceq 'CoopProtectionManager') { "owner:$name"; continue }
            $expr = $token.Parent
            if ($name -ceq 'coopProtection') {
                # A qualified holder (owner.coopProtection) is legal only as a receiver, never as a value.
                if ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                    $expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
                if ($expr.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                    $expr.Parent.Expression -ne $expr) { "alias:$name" }
                continue
            }
            if ($name -cnotin $targets) { continue }
            if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
                if ($expr.AccessorList.Accessors.Count -ne 1 -or $expr.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') {
                    "setter:$name"
                }
                continue
            }
            if ($expr -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { "storage:$name"; continue }
            while ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
                ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                 ($expr.Parent.Name -eq $expr -or $name -ceq 'coopSavedColor'))) { $expr = $expr.Parent }
            $op = $expr.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                "$($op.RefKindKeyword.Text):$name"
            }
            if ($inside) { continue }
            if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $expr) -or
                ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax]) -or
                ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -and $op.OperatorToken.Text -in '++','--','&')) {
                "write:$name"
            }
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='Negative.cs';Text=@'
class Bad {
    void Change() {
        this.coopProtectedPlayer = null;
        (@coopProtectedPlayerId)++;
        coopSavedColor.r = 0;
        Copy(ref this.coopSavedCollisions, out coopSavedPrevent\u0044amage);
        var alias = coopProtection;
        Take(this.coopProtection);
    }
}
'@})
$controls = @(Find-ProtectionViolations $bad)
$expected = 'write:coopProtectedPlayer','write:coopProtectedPlayerId','write:coopSavedColor','ref:coopSavedCollisions',
    'out:coopSavedPreventDamage','alias:coopProtection','alias:coopProtection'
if (($controls -join ',') -cne ($expected -join ',')) { throw "Negative controls: $controls" }
$violations = @(Find-ProtectionViolations $index)
if ($violations.Count) { throw "External protection access: $violations" }

function Method($name) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Node }
# Include real command bodies and their transitive storage in the isolated caller fixture.
function OwnerSlice($field, $names, [switch]$ClassOnly) {
    $h = Get-TestMember -Index $index -Id "F:$owner.$field"
    $type = $h.Node.Declaration.Type.ToString()
    # Bind the field's declared type, including source aliases and constructed generic owners.
    $model = $index.Compilation.GetSemanticModel($h.Node.GetLocation().SourceTree)
    $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetTypeInfo($model, $h.Node.Declaration.Type, [Threading.CancellationToken]::None).Type
    if (!$symbol -or $symbol.OriginalDefinition.DeclaringSyntaxReferences.Count -ne 1) { throw "Ambiguous/missing owner: $field ($type)" }
    $decl = $symbol.OriginalDefinition.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
    if ($h.Node.Declaration.Type -is [Microsoft.CodeAnalysis.CSharp.Syntax.GenericNameSyntax]) {
        $type = $decl.Identifier.ValueText + $decl.TypeParameterList.ToString() + ' ' + ($decl.ConstraintClauses -join ' ')
        $names += ' ' + $decl.Identifier.ValueText
    }
    $members = $decl.Members
    $lookup = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($m in $members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            foreach ($v in $m.Declaration.Variables) { $lookup[$v.Identifier.ValueText] = $m }
        } elseif ($m.Identifier.ValueText) { $lookup[$m.Identifier.ValueText] = $m }
    }
    if ($ClassOnly) {
        "$($decl.Modifiers) class $type {"
    } else {
        $h.Source
        "private sealed class $type {"
    }
    $pending = [Collections.Generic.Queue[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $names.Split(' ')) {$pending.Enqueue($name)}
    while ($pending.Count) {
        $name = $pending.Dequeue()
        $m = $lookup[$name]; if (!$m) {throw "Missing $type.$name"}
        if (!$seen.Add($m.SpanStart)) {continue}
        $m.ToString()
        foreach ($token in $m.DescendantTokens()) {
            if ($lookup.ContainsKey($token.ValueText)) {$pending.Enqueue($token.ValueText)}
        }
    }
    '}'
}
# Native parameter types are unresolved without Unity. Select them from their exact partials.
function NativeMethod($partial, $name) {
    $m = @($partial.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "Expected one $name" }
    $m[0].ToString()
}
$completion = Get-TestMember -Index $index -Id "T:$owner.ClientRecoveryCompletion"
if ($completion.Node.Modifiers.ToString() -cne 'private sealed' -or ($core.Node.DescendantTokens().ValueText -ccontains 'ClientRecoveryCompletion')) {
    throw 'Private completion record escaped its recovery owner'
}
# Resolve the host -> standalone flow -> value port route. Run the three consecutive
# ownership statements on that port; the surrounding world and transport are not under test here.
$forward = Method TickGunSoulOnlineRecovery
$flow = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.GunSoulWorldRecoveryFlow'
$online = (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.GunSoulWorldRecoveryFlow' -Kind Method -Name TickOnline).Node
$port = Get-TestMember -Index $index -Id "T:$owner.GunSoulWorldRecoveryPort"
# PlayerController is a native boundary, so select its unambiguous method from the exact port declaration.
$revive = @($port.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'RevivePlayer' })
if ($revive.Count -ne 1 -or $revive[0].ParameterList.ToString() -cne '(PlayerController player, GunSoulResetWire.Frame result)') {
    throw 'Expected one native-player revival entry on the Gun Soul value port'
}
$gate = @($online.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq 'ownResult != null && !port.RevivePlayer(player, ownResult)' -and $_.Statement.ToString() -ceq 'return;' })
if ($flow.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $flow.Node.Modifiers.ToString() -cne 'internal static' -or $gate.Count -ne 1 -or
    $forward.Body.Statements.Count -ne 1 -or
    $forward.Body.Statements[0].ToString() -cne 'GunSoulWorldRecoveryFlow.TickOnline(new GunSoulWorldRecoveryPort(this));') {
    throw 'Gun Soul online flow no longer dispatches the owned result to this port'
}
$gun = $revive[0].DescendantNodes()
$clear = @($gun | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
    $_.ToString() -ceq 'owner.coopProtection.ClearIdentity();' })
if ($clear.Count -ne 1) { throw 'Missing Gun Soul identity handoff' }
$block = $clear[0].Parent.Statements
$i = $block.IndexOf($clear[0])
if ($i -lt 1 -or $block[$i-1] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or
    $block[$i+1].ToString() -cne 'owner.SetLocalDowned(false);') { throw 'Gun Soul handoff order' }
$code = @(
@'
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using GhostShotReceiveSequenceCore = EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore;
namespace UnityEngine {
    public class Object {}
    public struct Color {
        public int value;
        public Color(int value) { this.value = value; }
        public static Color white { get { return new Color(255); } }
    }
}
namespace EtgMultiplayer {
    // Native presentation, inventory and transport are inert seams, not game evidence.
    class HealthHaver {
        public bool PreventAllDamage, IsDead;
        public float Armor;
        public float GetCurrentHealth() { return 0; }
        public float GetMaxHealth() { return 0; }
    }
    struct Vector2 { public static Vector2 zero; }
    class Body : UnityEngine.Object { public bool CollideWithOthers; public Vector2 Velocity; }
    class Sprite : UnityEngine.Object { public Color color; }
    class Inventory { public UnityEngine.Object CurrentGun, CurrentSecondaryGun; }
    class Gun { public bool IsPreppedForThrow; public object CurrentOwner; public void CeaseAttack(bool b) {} }
    class PlayerController {
        public int id, DeathsThisRun;
        public bool ForceZeroHealthState, IsGhost;
        public HealthHaver healthHaver = new HealthHaver();
        public Body specRigidbody = new Body();
        public Sprite sprite;
        public Inventory inventory = new Inventory();
        public Gun CurrentGun;
        public UnityEngine.Object knockbackDoer, spriteAnimator, primaryHand, secondaryHand;
        public int GetInstanceID() { return id; }
        public void SetInputOverride(string key) {}
        public void ClearInputOverride(string key) {}
        // Distinct wrappers can compare equal, but must not pass a reference-based ACK guard.
        public static bool operator ==(PlayerController a, PlayerController b) {
            return ReferenceEquals(a,b) || (!ReferenceEquals(a,null) && !ReferenceEquals(b,null) && a.id == b.id);
        }
        public static bool operator !=(PlayerController a, PlayerController b) { return !(a == b); }
        public override bool Equals(object o) { return this == (o as PlayerController); }
        public override int GetHashCode() { return id; }
    }
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer;
        public PlayerController[] AllPlayers;
    }
'@
    $core.Source
    'internal static class GhostShotReplication {'
    OwnerSlice ghostShotReceiveSequence 'ResetForNewRun' -ClassOnly
    '}'
    # Project the real namespace-level wait state used by the recovery bridge.
    'internal sealed class MidRunJoinFlow {'
    $midRun = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.MidRunJoinFlow').Node
    foreach ($name in 'localMidRunGhostWaiting','EndWait','PublishDownedRecovery') {
        $selected = @($midRun.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($selected.Count -ne 1) { throw "Missing MidRunJoinFlow.$name" }
        $selected[0].ToString()
    }
    'private static class Port {'
    (Get-TestMember -Index $index -Id "F:$owner.LifeReasonMidRunWait").Source -creplace '\bprivate\b','internal'
    '} }'
    'public partial class EtgMultiplayerPlugin {'
    $holder.Source
    $facades
    $completion.Source
    OwnerSlice clientRecoveryProgress 'Protect ProtectedPlayer SavedPreventDamage ReleaseProtection InheritCoopProtection ReleaseGodMode PublishCompletion CompletedEpoch'
    OwnerSlice combatProgress 'RestorePublishedHitSequence HitSequence'
    OwnerSlice pickupGrantAndIdentity 'RestoreDropId NextDropId'
    OwnerSlice coopLifeReplication 'ResumeRescueSequence RescueSequence AnchorDownedPlayerAt WipeDeathAnimationSuppressed EndSettlementKneel ResetSessionRescueSequence ResetSessionLifeRevision'
    OwnerSlice playerShotLifecycleCounters 'CurrentId ResumeRecoveredId'
    OwnerSlice playerMeshIdCursor 'PublishRecoveredId CurrentId'
    OwnerSlice teamCloneWaitSlot 'RestoreJournalWait ClearLocalWait ReleaseTeamSlot'
    OwnerSlice localRecoveryVitals 'RestoreJournalWait RestoreGhostSpeed ClearGunSoulWait RequestImmediateReport ReportCountdown'
    OwnerSlice midRunGhostWait 'PublishDownedRecovery EndWait'
    OwnerSlice coopRecoveryInteraction 'ClearHostResumeRequirement'
    OwnerSlice checkpointHandoff 'CompleteClientResume ClientHostResumeCompletedEpoch'
    (Get-TestMember -Index $index -Id "F:$owner.ghostShotReceiveSequence").Source
    OwnerSlice cloneFloorPreparation 'EndPending ResetRunSelection'
    OwnerSlice victorySettlementGate 'ResetForNextSettlement'
    OwnerSlice heroSacrificeFlow 'RevokeEligibility Routine'
    foreach ($prop in 'recoveryProtectedPlayer','recoverySavedPreventDamage','clientRecoveryCompletedEpoch','clientHostResumeCompletedEpoch','nextHitSequence','nextDropId','localRescueSequence','nextPlayerMeshId','vitalsSendTimer','heroSacrificeRoutine') {
        (Get-TestMember -Index $index -Id "P:$owner.$prop").Source
    }
    NativeMethod $holder.Node.Parent 'ProtectCoopPlayer'
    NativeMethod $completion.Node.Parent 'RecoveryCompletionObjectCurrent'
    foreach ($method in 'RequireRecovery','RequireClientRecoveryCompletion','PublishClientRecoveryCompletion',
        'ProtectForRecovery','ReleaseRecoveryProtection','RestoreCoopPlayer','ResetCoopSession','TickGodMode') {
        (Method $method).ToString()
    }
    'internal struct GunSoulWorldRecoveryPort {'
    (Get-TestMember -Index $index -Id "F:$owner.GunSoulWorldRecoveryPort.owner").Source
    (Get-TestMember -Index $index -Id "M:$owner.GunSoulWorldRecoveryPort.#ctor($owner)").Source
    'internal void Handoff(PlayerController player) {'
    foreach ($statement in $block[($i-1)..($i+1)]) { $statement.ToString() }
    '} }'
    'void GunSoulHandoff(PlayerController player) { new GunSoulWorldRecoveryPort(this).Handoff(player); }'
@'
    class ClientRecoveryHandshake { public Guid nonce; public bool hostResume; public int floor; public object journal; }
    class ClientJournalRestore { public bool completed, failed; public object journal; }
    class ClientInventoryPreparation {}
    class PlayerVitals {
        public uint sequence; public int deaths; public byte flags;
        public float health, maximum, armor; public double damageTaken, armorLost;
    }
    class CoopLife { public bool downed; public Vector2 anchor; public int anchorFloor; public byte reason, phase; public float ghostSpeed; }
    class Tail { public long recoveryCeaseSkipped, recoveryCeaseFailures; }
    class Gate {
        public void ClearRequirement() {}
        public bool TryConsumePublishedHandshake(ClientRecoveryHandshake h) { return true; }
    }
    Gate clientRecoveryGate = new Gate();
    Tail reconnectTailState = new Tail();
    const string RecoveryInput = "etgm-reconnect";
    const byte LifeReasonMidRunWait = 9, LifeReasonFloorLoad = 8, LifePhaseAlive = 0;
    ClientRecoveryHandshake clientRecoveryHandshake = new ClientRecoveryHandshake();
    Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
    Dictionary<PlayerController,ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController,ClientJournalRestore>();
    Dictionary<PlayerController,ClientRecoveryCompletion> clientRecoveryCompletions = new Dictionary<PlayerController,ClientRecoveryCompletion>();
    Dictionary<int,uint> rescueSequences = new Dictionary<int,uint>();
    List<PlayerController> godModePlayers = new List<PlayerController>();
    ClientInventoryPreparation clientInventoryPreparation;
    class HostCheckpoint {}
    class CheckpointNativeRestore {}
    static void finishCheckpointCapture(HostCheckpoint checkpoint) {}
    static void captureCheckpointLayout(HostCheckpoint checkpoint) {}
    PlayerVitals localVitals = new PlayerVitals();
    bool localDowned;
    bool IsClient, DebugModeEnabled, DebugGodModeSelected, settlementPending, settlementFinalized, suppressWipeDeathAnimation;
    bool clientRecoveryInventoryPrepared, clientHostResumeRequired, clonePreparationPending, hasCoopLifeRevision;
    bool gameOverRequested, victorySettlementRequested;

    uint receivedCoopLifeRevision;
    uint sessionEpoch;
    byte mySlot, localLifePhase;
    float localRecoveryStart, godModeTimer, rescueSendTimer;
    Vector2 localDownAnchor;
    object clientHostCheckpoint;
    bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake h) { return h == clientRecoveryHandshake; }
    bool RecoveryLifeSame(CoopLife a, CoopLife b) { return a == b; }
    bool RecoveryVitalsSame(PlayerVitals a, PlayerVitals b) { return a == b; }
    static float ResolveValidGhostSpeed(float f, PlayerController p) { return f; }
    void ClearClientInventoryPreparation() {} void CompleteGunSoulWorldRecovery() {}
    void ClearBossRevival() {} void ClearChestRevival() {} void ClearCookieRevival() {}
    void ResetBossMetaRewardDedup() {} void CancelLocalClone() {} void ResetSequentialPastQueue() {}
    void PrepareCoopFloorLoad(int? nextFloor) {} void ClearGhostMinimapIcons() {} void ResetSettlement() {}
    void ReleaseGhostCorpse(int slot) {} void StopCoroutine(System.Collections.IEnumerator r) {}
    void LogBoth(string s) {} void BeginLocalRecoveryAt(float t) {}
    string trace = "";
    void SetLocalDowned(bool down) { trace += down ? "D" : (coopProtectedPlayer == null && coopProtectedPlayerId == 0 ? "0" : "X"); localDowned = down; }
    void SetLocalLifePhase(byte phase) { trace += coopProtectedPlayer != null ? "P" : "X"; localLifePhase = phase; }
    void SetLocalAliveAndClearRecoveryStart() { trace += "A"; }
    void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owns, bool damage,
        bool collisions, Color color, Action validate, bool fieldRescue = false) {
        trace += owns && ReferenceEquals(player,coopProtectedPlayer) && player.id == coopProtectedPlayerId ? "R" : "F";
    }

    int checks;
    void Check(bool value, string label) { if (!value) throw new Exception(label); ++checks; }
    bool Saved(bool damage, bool collisions, int color) {
        return coopSavedPreventDamage == damage && coopSavedCollisions == collisions && coopSavedColor.value == color;
    }
    ClientRecoveryCompletion Stage(PlayerController next) {
        CoopLife life = new CoopLife();
        coopLives[mySlot] = life;
        return new ClientRecoveryCompletion {
            handshake=clientRecoveryHandshake, nonce=clientRecoveryHandshake.nonce,
            hit=nextHitSequence, drop=nextDropId, rescue=localRescueSequence, shot=playerShotLifecycleCounters.CurrentId, mesh=nextPlayerMeshId,
            player=next, playerId=next.id, health=next.healthHaver, body=next.specRigidbody, sprite=next.sprite,
            nativeDamage=next.healthHaver.PreventAllDamage, recoveryOwner=recoveryProtectedPlayer, recoveryDamage=recoverySavedPreventDamage,
            coopOwner=coopProtectedPlayer, coopOwnerId=coopProtectedPlayerId, coopDamage=coopSavedPreventDamage,
            coopCollisions=coopSavedCollisions, coopColor=coopSavedColor, downed=localDowned, phase=localLifePhase,
            life=life, lifeBefore=life, vitals=localVitals, before=localVitals, after=new PlayerVitals(),
            nextDowned=true, nextCoopDamage=true, nextCoopCollisions=true, nextCoopColor=new Color(42)
        };
    }
    void Reject(ClientRecoveryCompletion token, string reason, string label) {
        try { PublishClientRecoveryCompletion(token); }
        catch (InvalidDataException e) {
            Check(e.Message == reason && !token.completed && trace == "", label);
            return;
        }
        throw new Exception("Accepted stale " + label);
    }
    int Exercise() {
        var other = new EtgMultiplayerPlugin();
        var a = new PlayerController { id=11, sprite=new Sprite { color=new Color(7) } };
        var b = new PlayerController { id=22 };
        Check(coopProtectedPlayer == null && coopProtectedPlayerId == 0 && Saved(false,false,0), "defaults");
        GameManager.Instance.PrimaryPlayer = a;
        a.specRigidbody.CollideWithOthers = true;
        ProtectForRecovery();
        ProtectCoopPlayer(a);
        Check(coopProtectedPlayer == a && coopProtectedPlayerId == 11 && a.healthHaver.PreventAllDamage && Saved(false,true,7), "recovery to downed");
        a.specRigidbody.CollideWithOthers = false;
        a.sprite.color = new Color(9);
        ProtectCoopPlayer(a);
        Check(Saved(false,true,7), "repeat must not overwrite originals");
        localDowned = true;
        ReleaseRecoveryProtection();
        Check(a.healthHaver.PreventAllDamage, "overlapping downed lease");
        ProtectForRecovery();
        Check(!recoverySavedPreventDamage, "downed to recovery");
        ReleaseRecoveryProtection();
        Check(other.coopProtectedPlayer == null && other.coopProtectedPlayerId == 0 && other.Saved(false,false,0), "independent owner");
        other.ProtectCoopPlayer(a);
        Check(other.Saved(true,false,9) && Saved(false,true,7), "independent snapshots");
        b.healthHaver.PreventAllDamage = true;
        var old = Stage(a);
        ProtectCoopPlayer(b);
        Check(coopProtectedPlayer == b && coopProtectedPlayerId == 22 && Saved(true,false,255), "replacement / missing sprite");
        const string changed = "Recovery managed state changed during completion.";
        Reject(old,changed,"retired owner");
        var token = Stage(a);
        token.coopOwner = new PlayerController { id=22 };
        Reject(token,changed,"same id different reference");
        token.coopOwner = b;
        token.coopOwnerId++;
        Reject(token,changed,"stale id");
        token.coopOwnerId--;
        token.coopCollisions = true;
        Reject(token,changed,"stale collisions");
        token.coopCollisions = false;
        token.coopColor = new Color(1);
        Reject(token,changed,"stale color");
        token.coopColor = Color.white;
        token.nonce = Guid.NewGuid();
        Reject(token,"Recovery acknowledgement changed during native completion.","nonce");
        token.nonce = clientRecoveryHandshake.nonce;
        Check(!coopProtection.ReleaseGodMode(a) && Saved(true,false,255), "unrelated god-mode owner");
        GameManager.Instance.AllPlayers = new PlayerController[] { b };
        godModePlayers.Add(b);
        TickGodMode(0f);
        Check(b.healthHaver.PreventAllDamage && Saved(false,false,255), "release god mode without dropping downed protection");
        Reject(token,changed,"stale damage");
        Check(coopProtectedPlayer == b && coopProtectedPlayerId == 22 && Saved(false,false,255), "rejection left owner intact");
        token = Stage(a);
        PublishClientRecoveryCompletion(token);
        Check(token.completed && trace == "DP" && coopProtectedPlayer == a && coopProtectedPlayerId == 11 && Saved(true,true,42), "publish before phase");
        trace = "";
        GunSoulHandoff(a);
        Check(recoverySavedPreventDamage && trace == "0" && Saved(true,true,42), "Gun Soul transfer then identity-only clear");
        clientRecoveryProgress.InheritCoopProtection(false);
        ProtectCoopPlayer(a);
        a.id++;
        trace = "";
        GunSoulHandoff(a);
        Check(!recoverySavedPreventDamage && trace == "0" && Saved(true,false,9), "Gun Soul rejects changed id");
        a.id--;
        ProtectCoopPlayer(a);
        trace = "";
        GunSoulHandoff(b);
        Check(!recoverySavedPreventDamage && trace == "0" && Saved(true,false,9), "Gun Soul rejects replacement");
        ProtectCoopPlayer(b);
        token = Stage(a);
        token.nextDowned = false;
        PublishClientRecoveryCompletion(token);
        Check(token.completed && coopProtectedPlayer == null && coopProtectedPlayerId == 0 && Saved(true,false,255), "alive ACK retains values");
        trace = "";
        GameManager.Instance.PrimaryPlayer = null;
        localDowned = true;
        RestoreCoopPlayer(false);
        Check(localDowned && trace == "" && Saved(true,false,255), "missing body must retry");
        GameManager.Instance.PrimaryPlayer = a;
        RestoreCoopPlayer(false);
        Check(!localDowned && trace == "F0" && Saved(true,false,255), "replacement cannot inherit snapshot");
        a.specRigidbody.CollideWithOthers = true;
        ProtectCoopPlayer(a);
        trace = "";
        ResetCoopSession();
        Check(trace == "R00A" && coopProtectedPlayer == null && coopProtectedPlayerId == 0 && Saved(true,true,9), "restore / release / session reset");
        Check(other.coopProtectedPlayer == a && other.coopProtectedPlayerId == 11 && other.Saved(true,false,9), "reset isolation");
        return checks;
    }
    public static int Run() { return new EtgMultiplayerPlugin().Exercise(); }
} }
'@
) -join [Environment]::NewLine
$fixture = New-TestInputIndex -VirtualSource @(@{Path='CoopProjection.cs'; Text=$code})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary')
$program = $fixture.Compilation.WithAssemblyName('T3P2W109').WithOptions($options)
$image = [IO.MemoryStream]::new()
try {
    $result = $program.Emit($image)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($image.ToArray())
} finally { $image.Dispose() }
$checks = $assembly.GetType($owner,$true).GetMethod('Run').Invoke($null,$null)
"T3-P2-W1-09 PASS C#5 in-memory sources=$($index.Sources.Count) privateFields=5 getters=5 externalWrites=0 refOut=0 controls=$($controls.Count) runtimeChecks=$checks"
