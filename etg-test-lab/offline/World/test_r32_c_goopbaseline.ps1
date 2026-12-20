#requires -Version 7.0
# Offline Framework C# 5. Engine, inventory and network edges are stubs.
# Reuse C# stub text from R29 only; never execute or change either older test.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; $p = [IO.Directory]::GetParent($p.FullName)) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Link: $path" }
    }
}
Plain $PSCommandPath
function ReadFile($path) { Plain $path; [IO.File]::ReadAllText($path) }
function Source($unit) { ReadFile (Resolve-EtgmSrc $root "EtgMultiplayer$unit.cs") }
function Span($text, $start, $end) {
    $i = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start $start" }
    $j = $text.IndexOf($end, $i+$start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end $end" }
    $text.Substring($i,$j-$i)
}
function Member($text, $start) {
    $m = [regex]::Matches($text, '(?ms)^        '+[regex]::Escape($start)+'.*?^        \}\r?$')
    if ($m.Count -ne 1) { throw "Missing or ambiguous: $start" }
    $m[0].Value
}
function Consts($text, $names) {
    [regex]::Matches($text, '(?m)^        (?:public|internal|private) const \w+ (?:'+$names+') = [^;]+;') | ForEach-Object Value
}
# Select declarations from the actual owner, not neighboring lines of a merged partial.
$unitTypes = @{}
function Pick($unit, $owner, [string]$names) {
    $key = "$unit/$owner"
    if (-not $unitTypes.ContainsKey($key)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $unit)).GetRoot()
        $types = @($tree.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $owner })
        if ($tree.ContainsDiagnostics -or $types.Count -ne 1) { throw "Expected one valid type: $key" }
        $unitTypes[$key] = $types[0]
    }
    foreach ($name in $names.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)) {
        $hit = @($unitTypes[$key].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or
            ($_.Declaration -and @($_.Declaration.Variables.Identifier.ValueText) -ccontains $name)
        })
        if ($hit.Count -ne 1) { throw "Expected one declaration: $key.$name; found $($hit.Count)" }
        $hit[0].ToString()
    }
}
$terrain = ReadFile (Join-Path $PSScriptRoot 'test_r29_a_goopnativeadapter.ps1')
$items = ReadFile (Join-Path $PSScriptRoot '../Gameplay/test_r29_b_playerexplosiondam.ps1')
$a = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain ActiveEffects
$b = Source GoopBaseline
$n = Source GoopNativeAdapter
$g = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Goop
$wire = Resolve-EtgmSrc $root 'EtgMultiplayerGoopWire.cs'
Plain $wire
$code = @(
    'using Peer=EtgMultiplayer.EtgMultiplayerPlugin.Peer; using ActiveItemAnswer=EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer; using PendingActiveItemRequest=EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveItemRequest; using PendingActiveUseBatch=EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveUseBatch; using CombatHitScopeCore=EtgMultiplayer.EtgMultiplayerPlugin.CombatHitScopeCore; using V=EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues; using Limits=EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemProtocolLimits; using ValidationValues=EtgMultiplayer.EtgMultiplayerPlugin.PacketValidationValues;'
    Span $items 'using System;' '    public static class Object {'
@'
    public static class Object {
        public static int destroys;
        public static GameObject Instantiate(GameObject g, Vector3 p, Quaternion q){throw new Exception("optional synergy");}
        public static void Destroy(GameObject g){destroys++;}
    }
'@
    Span $items '    public static class Time {' 'internal static class FreezeResources {'
    'internal sealed class EtgMultiplayerGoopState {'
    Pick GoopState EtgMultiplayerGoopState 'Capture goopClock goopRestoredBurns goopDefinitions goopBaselineUnknownLogged'
    '} internal sealed class GoopCaptureReplayCore {'
    Pick GoopCaptureReplayCore GoopCaptureReplayCore 'goopUnknownDefinitions goopRestoredBurnId RestoredBurnId RestoreBurns RejectUnknownDefinition'
    '} internal sealed class EtgMultiplayerActiveEffectsState {'
    Pick ActiveEffectsState EtgMultiplayerActiveEffectsState 'activeItemUseSent activeItemUseExecuted activeItemUseReplays activeItemUseUnknown activeItemUseDeferred activeItemUseConflicts activeItemUseDeferredAnswers activeItemAnswerWouldBlock activeItemAnswerReacks activeItemAnswerStaleIdentity activeItemPresentationPlayed activeItemCorpseBlastAccepted corpseBlastScratch corpseBlastPoints corpseBlastFlags corpseBlastDirections corpseBlastSynergyBullets corpseBlastSynergyShieldMissing corpseBlastSynergyUnattributed corpseBlastSynergyBulletsPresented corpseBlastFxSent'
    Pick ActiveEffectsState EtgMultiplayerActiveEffectsState 'activeUseLedger activeItemResendTrace activeItemUseLast activeItemUseLastUnknown activeItemUseLastReject activeItemUseLastReplay activeItemUseOrdinal activeItemUseInFlightBatch activeItemPending activeItemRestoredOrdinal lastActiveItemRequestByProfile activeItemWatermarks activeItemRetiredBits MarkActiveItemRetired IsActiveItemRetired activeItemAnswers activeItemAnswerOrder activeItemAnswerIncarnation activeItemAckPackets activeItemAckOrder activeItemAnswerGeneration activeItemNextAllowed'
    '} internal sealed class ActiveUseLedgerCore {'
    Pick ActiveUseLedgerCore ActiveUseLedgerCore 'activeItemUseLast activeItemUseOrdinal activeItemUseInvalid activeItemStrikeSuppressed activeItemUseInFlightBatch lastActiveItemRequestPacket UseLast UseOrdinal UseInFlightBatch BeginBatch EndBatch NextOrdinal RecordInvalidUse RecordSuppressedStrike RecordUse RecordRequest'
    '}'
    (Source ActiveItemResendTraceCore).Substring((Source ActiveItemResendTraceCore).IndexOf('    internal sealed class ActiveItemResendTraceCore')).TrimEnd().TrimEnd('}').TrimEnd()
    'static class WireProtocol {'
    Consts (Source Protocol) 'Revision|CompatibilityRevision|Magic|MaxPeers'
    '}'
    Span $items 'public class GameManager {' 'static class SpawnManager'
    Span $items 'enum CustomSynergyType' 'public enum CoreDamageTypes'
    Span $terrain 'static class BraveTime {' 'class GameManager {'
    Span $terrain 'public struct IntVector2 :' '    public static readonly Dictionary<IntVector2,DeadlyDeadlyGoopManager>'
@'
    public readonly GoopDefinition goopDefinition=new GoopDefinition();
}
public class GameActor {}
public class AIActor {public Vector2 CenterPosition;}
public class ExplosionData {}
static class SpawnManager {
    public static int attempts,failAt;
    public static void Despawn(GameObject g){if(++attempts==failAt) throw new InvalidOperationException("despawn");}
}
static class Exploder {
    public static int calls,failMask;
    public static void Explode(Vector3 p,ExplosionData d,Vector2 v,Action onBegin,bool ignoreQueues){
        int i=calls++;
        if((failMask & (1<<i))!=0) throw new InvalidOperationException("primary "+i);
    }
}
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    const byte ProtocolRevision=WireProtocol.Revision;
    const uint Magic=WireProtocol.Magic;
    internal class Peer { public int assignedSlot; public Guid incarnationId,participantId; public uint originBinding; }
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
    bool hosting,IsClient,sessionStarted=true,verboseLogs;
    byte mySlot;
    int manualPeer=1;
    bool HasManualPeer {get{return IsClient;}}
    void LogBoth(string message){}
    static bool IsFinite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
'@
    Consts (Source Mod) 'MaxPeers'
    # Unmodified host projection, receiver clock, decoding, native write and real cell codec.
    foreach ($p in 'private struct GoopNativeCell','private struct GoopNativeLightCell','private GoopCellRecord GoopNativeLightToWire(',
        'private static ushort QuantizeSeconds(', 'private void GoopNativeWrite(') {Member $n $p}
    foreach ($p in 'private struct GoopCutSample','private static float GoopAgeCountdown(', 'private float GoopBaselineElapsed(',
        'private static float GoopDecodeCountdown(', 'private bool GoopWireCellToNative(') {Member $b $p}
    foreach ($p in 'internal struct GoopTickClock','internal static float SanitizeGoopFadePeriod(','internal static bool IsFiniteGoopCell(') {Member $g $p}
    'internal struct GoopTransformTiming {'
    Span $g '            public struct Burn' '            public static bool HasBurnAtOrAfter'
    '}'
@'
    uint clientGoopBaselineId=1,clientGoopBaselineBeginTick,clientGoopBaselineSnapshotTick;
    float clientGoopBaselineSampleAt,clientGoopBaselineExtraAge;
    GoopDefinition GoopDefinitionByIndexForClaim(ushort i){return goopState.goopDefinitions[i];}
    void RequestGoopReplay(string s){throw new Exception(s);}
'@
    # Profile 11 only. Keep real request, cached result, replay and client settlement branches.
    Span $a '        private const byte MsgActiveItemUse =' '        private const byte ActiveItemRequestFlagsCheeseEnded'
    Consts $a 'ActiveItemAnswerCapacityPerSlot|ActiveItemAckCapacityPerSlot|ActiveItemRequestFlagsCheeseEnded|MsgCorpseBlastFx|CorpseBlast\w+|ActiveItemRequestFlagsOffset|ActiveItemResult\w+|ActiveItemReason\w+|ActiveItemRequestFlagsReceipt|ActiveItemReceiptRejected|ActiveItemAnswerResendInterval|ActiveItemResendQuota|ActiveItemMinInterval|ActiveItemRetryInterval|ActiveItemGiveUpSeconds'
    Consts (Source ActiveShield) 'ActiveItemRequestFlagsShieldEnded'
    Consts (Source FriendshipCookie) 'ActiveProfileRevive'
    Pick Goop EtgMultiplayerPlugin 'goopState'
    Pick GoopNativeAdapter EtgMultiplayerPlugin 'GoopCellComparer'
    Pick ActiveEffects EtgMultiplayerPlugin 'activeEffectsState'
    Pick ItemSustainedTxns EtgMultiplayerPlugin 'ActiveItemAnswer'
    Pick ActiveEffectFeedback EtgMultiplayerPlugin 'PendingActiveItemRequest PendingActiveUseBatch'
    # Keep host-facing production ports and their current domain bodies. The external
    # inventory/transport and unrelated profiles are the same boundaries as in R29.
    Pick ActiveEffectNativeHooks EtgMultiplayerPlugin 'ActiveItemCorpseBlastPrefix ActiveItemUsePostfix RollbackRejectedActiveItem'
    Pick ActiveEffects EtgMultiplayerPlugin 'AnyCorpseInUserRoom LocalOwnerForActiveItem ExplodeCorpsesInRoom ExecuteAuthoritativeActiveProfile ActiveWorldTeleporters ActiveWorldHitScope ActiveWorldSendRequest ActiveWorldWireId ActiveWorldBroadcast ActiveWorldRevive ActiveWorldWrite32 ActiveWorldWriteDirection ActiveWorldWritePosition'
    Member (Source ActiveEffects) 'private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,'
    Pick ItemSustainedTxns EtgMultiplayerPlugin 'HandleActiveItemUse AuthorityState AuthorityPeerView AuthorityPeers AuthorityIsClient AuthorityHosting AuthoritySessionStarted AuthorityIsManagedActiveProfile AuthorityLogBoth AuthorityIsFinite AuthorityReadActiveItem AuthorityPendingTeleporterResult AuthorityBuildActiveItemUsedPacket AuthorityVerboseLogs AuthorityExecuteAuthoritativeActiveProfile'
    Pick ActiveEffectFeedback EtgMultiplayerPlugin 'BuildActiveItemRequest BuildActiveItemUsedPacket HandleActiveItemUsed ProtocolRollback ProtocolSlot ProtocolHasHost ProtocolSendToHost ProtocolDrillEntered ProtocolRestoreEscape ProtocolForgetEscape'
    Pick ActiveEffectFeedback EtgMultiplayerPlugin 'PutActiveItemFields'
    $w=Source ActiveEffectWorld
    $au=Source ActiveEffectAuthority
    $pr=Source ActiveEffectProtocol
    $flows = @(
        '} internal static class ActiveItemWorldFlow {'
        foreach($p in 'internal static PlayerController LocalOwnerForActiveItem(', 'internal static bool AnyCorpseInUserRoom(', 'internal static void CollectCorpseBlastTargets(', 'internal static int ExplodeCorpsesInRoom(', 'internal static void SendCorpseBlastFx(', 'internal static uint SubmitActiveProfile(EtgMultiplayerPlugin host, PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,'){ Member $w $p }
        'static void FireCorpseSynergyBullet(EtgMultiplayerActiveEffectsState state,CorpseExplodeActiveItem item,Vector2 at,Vector2 dir,PlayerController pc){throw new Exception("unexpected projectile boundary");}'
        $execute=Member $w 'internal static Vector2 ExecuteAuthoritativeActiveProfile('
        Span $execute '        internal static Vector2 ExecuteAuthoritativeActiveProfile(' '                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileDrill)'
        $tail='            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCorpseBlast)'
        if(!$execute.Contains($tail)){throw 'missing corpse branch'}
        $execute.Substring($execute.IndexOf($tail))
        '} static class ActiveItemAuthorityFlow {'
        foreach($p in 'internal static long ActiveItemRateKey(', 'internal static Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(', 'internal static bool EnsureActiveItemAnswerRoom(', 'internal static void PruneActiveItemAnswerOrder(', 'internal static bool ActiveProfileHasSharedHalf(', 'internal static void RejectActiveItemUse(', 'internal static void ReportActiveItemUnknown('){Member $au $p}
        Span $au '        internal static void RememberActiveItemAnswer(' '        // The two answers that carry no outcome'
        'static void RetireActiveItemAnswersForRebind(EtgMultiplayerPlugin h,int slot,Guid id){h.RetireActiveItemAnswersForRebind(slot,id);} static void SendActiveItemAnswerToConsumers(EtgMultiplayerPlugin h,ActiveItemAnswer a,uint ord,bool retry=false,bool only=false){h.SendActiveItemAnswerToConsumers(a,ord,retry,only);} static void AnswerActiveItemDeferred(EtgMultiplayerPlugin h,Peer p,int i,uint o,byte b,Vector2 v){h.AnswerActiveItemDeferred(p,i,o,b,v);} static void AnswerActiveItemIndeterminate(EtgMultiplayerPlugin h,Peer p,int i,uint o,byte b,Vector2 v){h.AnswerActiveItemIndeterminate(p,i,o,b,v);}'
        $handle=Member $au 'internal static void HandleActiveItemUse('
        Span $handle '        internal static void HandleActiveItemUse(' '            if ((requestFlags & V.ActiveItemRequestFlagsReceipt)'
        Span $handle '            Dictionary<uint, ActiveItemAnswer> answers =' '            if (host.AuthorityHandleActiveItemShieldEndRequest'
        Span $handle '            ActiveItemAnswer recorded;' '            CheeseWheelLease lease;'
        '            Vector2 origin=Vector2.zero,effectPoint=point;'
        Span $handle '            long rateKey = ActiveItemRateKey(' '            Func<byte> roomEffect = null;'
        '            Func<byte> roomEffect=null;'
        Span $handle '            host.AuthorityState.MarkActiveItemRetired(connection.assignedSlot, ordinal);' '            if (profile == V.ActiveProfileEscape)'
        '} } static class ActiveItemProtocolFlow {'
        Pick ActiveEffectProtocol ActiveItemProtocolFlow 'Capture Begin Supersede Settle'
        'internal static bool EncodeLineAim(Vector2 v,out byte f,out byte l){throw new NotSupportedException();} internal static bool ResolveLineAim(byte f,byte l,Vector2 p,Vector2 o,out Vector2 a){throw new NotSupportedException();}'
        foreach($p in 'internal static byte[] BuildActiveItemRequest(', 'internal static byte[] BuildActiveItemUsedPacket(', 'internal static void SendActiveItemReceipt(', 'internal static byte[] ActiveItemAckLookup(', 'internal static bool RememberActiveItemAck('){Member $pr $p}
        'static int ActiveItemWireId(EtgMultiplayerPlugin h,int id){return h.ActiveItemWireId(id);} static PlayerItem ReadActiveItem(EtgMultiplayerPlugin h,int id){return h.ReadActiveItem(id);}'
        $receive=Member $pr 'internal static void HandleActiveItemUsed('
        Span $receive '        internal static void HandleActiveItemUsed(' '            if (host.ProtocolHandledEnd('
        Span $receive '            bool ordinaryRejection =' '            // Shared answers reach other peers'
        Span $receive '            bool ackPending = false;' '                // A first answer can also arrive'
        '            } if(ackPending && ackOwnerSlot==host.ProtocolSlot) SendActiveItemReceipt(host,ackFrom,1); } }'
    ) -join [Environment]::NewLine
    $flows
    'public partial class EtgMultiplayerPlugin {'
    Pick Combat EtgMultiplayerPlugin 'StatsBytes'
    'internal class TeleporterUse { public PlayerItem Item; }'
    foreach($type in 'AuthorityValues','ActiveWorldValues','ActiveItemProtocolLimits'){
        $alias=@{AuthorityValues='V';ActiveWorldValues='ActiveWorldValues';ActiveItemProtocolLimits='Limits'}[$type]
        $unit=@{AuthorityValues='ItemSustainedTxns';ActiveWorldValues='ActiveEffects';ActiveItemProtocolLimits='ActiveEffectFeedback'}[$type]
        $names=@([regex]::Matches($flows,('\b(?:'+$alias+'|'+$type+')\.(\w+)'))|% {$_.Groups[1].Value}|Sort-Object -Unique)
        "internal static class $type {"
        $parent=Pick $unit EtgMultiplayerPlugin $type
        foreach($name in $names){$m=[regex]::Match($parent,('internal const \w+ '+$name+' = [^;]+;'));if(!$m.Success){throw "Missing $type.$name"};$m.Value}
        '}'
    }
    'internal static class EconomyPacketAccess {internal const byte MsgActiveItemUsed=EtgMultiplayerPlugin.MsgActiveItemUsed;} internal static class PacketValidationValues {internal static bool IsFinite(float v){return EtgMultiplayerPlugin.IsFinite(v);}}'
    'internal sealed class CombatHitScopeCore {'
    Pick CombatHitScopeCore CombatHitScopeCore 'applyingEffectSlot applyingEffectCause EffectFrame CaptureEffect BeginEffect DescribeEffect RestoreEffect'
    '} readonly CombatHitScopeCore combatHitScope=new CombatHitScopeCore();'

    $edges=Span $items '    readonly Dictionary<uint,TeleporterUse> teleporterUses' '    // The stub explosion'
    # Allow namespace-level services to reach the existing fixture I/O boundaries.
    $edges -creplace '(?m)^    (void (?:RetireActiveItemAnswersForRebind|SendActiveItemAnswerToConsumers|AnswerActiveItemDeferred|AnswerActiveItemIndeterminate)|int ActiveItemWireId|PlayerItem ReadActiveItem)\(', '    internal $1(' -creplace '(?m)^    short QuantiseCorpse','    static short QuantiseCorpse'
    Span $items '    static GameObject Corpse(' '    static void Contest()'
@'
    const int Iterations=8192;
    readonly DeadlyDeadlyGoopManager manager=new DeadlyDeadlyGoopManager();
    readonly DeadlyDeadlyGoopManager.GoopPositionData cell=new DeadlyDeadlyGoopManager.GoopPositionData();
    readonly byte[] bytes=new byte[GoopWire.CellRecordSize];
    GoopCutSample sample;
    static bool Near(float x,float y){return Math.Abs(x-y)<.00001f;}
    GoopCellRecord Restore(int pin,int lag){
        clientGoopBaselineSnapshotTick=unchecked(sample.sampleTick+(uint)pin);
        clientGoopBaselineBeginTick=unchecked(clientGoopBaselineSnapshotTick+(uint)lag);
        clientGoopBaselineSampleAt=BraveTime.ScaledTimeSinceStartup;
        var at=sample.At(clientGoopBaselineSnapshotTick,manager.goopDefinition.fadePeriod);
        GoopWire.EncodeCell(at,bytes,0);
        var wire=GoopWire.DecodeCell(bytes,0);
        GoopNativeCell native;
        if(!GoopWireCellToNative(wire,out native))throw new Exception("decode");
        GoopNativeWrite(cell,native,manager,new IntVector2(0,0),true);
        return wire;
    }
    void Freeze(){
        goopState.goopDefinitions.Add(manager.goopDefinition);
        sample=new GoopCutSample {sampleTick=100,wire=GoopNativeLightToWire(new GoopNativeLightCell{
            occupied=true,isFrozen=true,remainingFreezeTimer=3f,remainingLifespan=1.1f},0)};
        // Native 1211-44: spent freeze starts the fade. UVs and neighboring
        // colors (1530-48, 1722-39) still depend on IsFrozen until removal.
        foreach(int pin in new[]{0,10,149,150,151,175,199,200,225})
        foreach(int lag in new[]{0,1,10,25,49,50,100,150,175,190,199,200,230}){
            var at=Restore(pin,lag);
            int age=pin+lag;
            string split=" pin="+pin+" lag="+lag;
            Check(((at.stateFlags & GoopCellFlags.Frozen)!=0)==(pin<200)
                && at.freezeTimer==Math.Max(0,150-pin) && at.remainingLife==(pin<150?55:Math.Max(0,200-pin)),"pin"+split);
            Check(cell.IsFrozen==(age<200) && Near(cell.remainingFreezeTimer,Math.Max(0,150-age)/50f)
                && Near(cell.remainingLifespan,(age<150?55:Math.Max(0,200-age))/50f),"restore"+split);
            if(age>=150 && age<200)Check(cell.hasBeenFrozen==1 && !cell.unfrozeLastFrame,"fade marker"+split);
        }
        for(int pin=0;pin<=199;pin++){
            Restore(pin,199-pin);
            Check(cell.IsFrozen && Near(cell.remainingLifespan,.02f),"last live tick pin="+pin);
            Restore(pin,200-pin);
            Check(!cell.IsFrozen && cell.remainingLifespan==0f,"exact expiry pin="+pin);
        }
        var original=sample;
        sample.sampleTick=uint.MaxValue-60;
        sample.wire.remainingLife=20;
        Restore(155,10);
        Check(cell.IsFrozen && cell.hasBeenFrozen==1 && Near(cell.remainingLifespan,.1f),"wrapped short tail");
        Restore(160,10);
        Check(!cell.IsFrozen && cell.remainingLifespan==0f,"short tail ends");
        sample.wire.remainingLife=ushort.MaxValue;
        Restore(175,0);
        Check(!cell.IsFrozen && cell.remainingLifespan==float.MaxValue,"eternal has no finite fade");
        Restore(0,175);
        Check(!cell.IsFrozen && cell.remainingLifespan==float.MaxValue,"eternal on delayed write");
        sample=original;
        sample.wire.stateFlags=0;
        Restore(10,10);
        Check(!cell.IsFrozen && Near(cell.remainingLifespan,.7f),"inactive freeze never synthesized");
        sample=original;
        manager.goopDefinition.fadePeriod=0f;
        Restore(149,1);
        Check(!cell.IsFrozen && cell.remainingLifespan==0f,"zero fade");
        manager.goopDefinition.fadePeriod=1f;
        sample.wire.freezeTimer=0;
        sample.wire.remainingLife=25;
        Restore(5,10);
        Check(cell.IsFrozen && cell.hasBeenFrozen==1 && Near(cell.remainingLifespan,.2f),"sample inside fade never renews");
        sample=original;
    }
    static void Blast(int targets,int mask,int expected,bool throwFx){
        var h=Host(); var c=Client(1);
        var registry=StaticReferenceManager.AllCorpses;
        var player=GameManager.Instance.PrimaryPlayer;
        player.activeItems.Clear();registry.Clear();
        var other=Corpse(new RoomHandler());var missing=new GameObject();
        registry.Add(other);
        for(int i=0;i<Math.Max(1,targets);i++)registry.Add(Corpse(player.CurrentRoom));
        registry.Add(missing);
        byte[] use=c.Press();
        if(targets==0)registry.RemoveAt(1); // Another activation already took the only target.
        Exploder.calls=SpawnManager.attempts=UnityEngine.Object.destroys=0;
        Exploder.failMask=mask;
        SpawnManager.failAt=mask==5?1:0; // Separate fallback cleanup case from the single primary throw.
        h.throwFx=throwFx;
        byte[] result=h.Apply(use);
        string label=" count="+targets+" mask="+mask+" fxThrow="+throwFx;
        Check(Exploder.calls==targets && SpawnManager.attempts==targets && UnityEngine.Object.destroys==(mask==5?1:0)
            && registry.Count==2 && registry[0]==other && registry[1]==missing && h.activeEffectsState.corpseBlastScratch.Count==0,"cleanup"+label);
        Check(h.combatHitScope.CaptureEffect().Slot==-1 && h.combatHitScope.CaptureEffect().Cause=="none" && h.activeEffectsState.activeItemCorpseBlastExploded==expected,"count and scope"+label);
        bool unknown=mask!=0 || throwFx;
        bool success=targets!=0 && !unknown;
        Check(h.sends==(success?1:0) && h.activeEffectsState.corpseBlastFxSent==(success?targets:0)
            && (success?h.fx[6]==targets:h.fx==null),"FX"+label);
        if(mask!=0){
            Check(h.activeEffectsState.corpseBlastPoints.Count==0 && h.activeEffectsState.corpseBlastFlags.Count==0 && h.activeEffectsState.corpseBlastDirections.Count==0,"discard incomplete FX"+label);
            Check(h.activeEffectsState.activeItemUseLastUnknown.Contains((targets-expected)+" target(s)") && h.activeEffectsState.activeItemUseLastUnknown.Contains("primary "),
                "aggregate primary failures"+label);
        }
        Check(result[5]==(success?ActiveItemResultExecuted:ActiveItemResultRejected)
            && result[6]==(unknown?ActiveItemReasonIndeterminate:success?ActiveItemReasonNone:ActiveItemReasonProfile)
            && h.activeEffectsState.activeItemUseUnknown==(unknown?1:0) && h.activeEffectsState.activeItemUseExecuted==(success?1:0)
            && h.activeEffectsState.activeItemCorpseBlastAccepted==(success?1:0) && h.activeEffectsState.activeItemUseRejected==(targets==0?1:0)
            && h.activeEffectsState.activeItemUseAccepted==(targets==0?0:1) && h.activeEffectsState.activeItemNextAllowed.Count==(targets==0?0:1),"terminal"+label);
        registry.Add(Corpse(player.CurrentRoom));Time.unscaledTime+=1f;
        Check(h.Apply(use)==result && registry.Count==3 && Exploder.calls==targets && h.sends==(success?1:0),"cached replay"+label);
        c.Receive(result);c.Receive(result);
        Check(c.activeEffectsState.activeItemPending.Count==0 && c.activeEffectsState.activeItemAnswerReacks==1 && c.receipt[6]==(unknown?2:success?1:3)
            && c.template.numberOfUses==(targets==0?3:2) && c.template.CurrentDamageCooldown==(targets==0?0:120)
            && c.template.CurrentRoomCooldown==(targets==0?0:3) && c.template.CurrentTimeCooldown==(targets==0?0:8),"refund only no-op"+label);
    }
    void Warm(){
        // Count actual positive and empty core paths, not packet creation, exception/logging or engine work.
        var registry=StaticReferenceManager.AllCorpses;
        var target=Corpse(GameManager.Instance.PrimaryPlayer.CurrentRoom);
        registry.Clear();Exploder.failMask=SpawnManager.failAt=0;
        for(int pass=0;pass<2;pass++){
            int good=0;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<Iterations;i++){
                int pin=(i&1)==0?175:10;
                Restore(pin,175-pin);
                if(cell.IsFrozen && cell.hasBeenFrozen==1 && cell.remainingFreezeTimer==0f && Near(cell.remainingLifespan,.5f))good++;
            }
            long cells=GC.GetAllocatedBytesForCurrentThread()-start;
            int attempted=Exploder.calls,despawns=SpawnManager.attempts;
            start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<Iterations;i++){
                registry.Add(target);
                if(ExplodeCorpsesInRoom(template,Vector2.zero,1,0)==1 && activeEffectsState.corpseBlastPoints.Count==1
                    && ExplodeCorpsesInRoom(template,Vector2.zero,1,0)==0 && activeEffectsState.corpseBlastPoints.Count==0)good++;
            }
            long core=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(good==2*Iterations && Exploder.calls-attempted==Iterations && SpawnManager.attempts-despawns==Iterations,"warm witnesses");
            if(pass==1){
                Console.WriteLine("iterations={0} freezeBytes={1} effectCoreBytes={2} allocatedBytes={3}",Iterations,cells,core,cells+core);
                Check(cells==0 && core==0,"warm allocation");
            }
        }
    }
    static int Main(){
        try{
            Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==410,"protocol");
            var sim=Host();
            sim.Freeze();
            Blast(1,1,0,false); Blast(3,2,2,false); Blast(3,5,1,false); Blast(3,7,0,false);
            Blast(0,0,0,false); Blast(2,0,2,false); Blast(1,0,1,true);
            sim.Warm();
        } catch(Exception e){failures++;Console.WriteLine(e);}
        Console.WriteLine("R32C checks={0} failures={1} wire={2} compat={3} nativeUnityExecution=false",
            checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
) -join [Environment]::NewLine
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
Plain $tempRoot
$repoRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($root))
if ($tempRoot -notmatch '^[A-Za-z]:\\' -or $tempRoot.Equals($repoRoot,[StringComparison]::OrdinalIgnoreCase) -or
    $tempRoot.StartsWith($repoRoot+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'R32C needs local TEMP outside the repo' }
$dir = Join-Path $tempRoot ('etgm-r32c-'+[guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'R32C.cs'
$exe = Join-Path $dir 'R32C.exe'
$oldTmp,$oldTemp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TMP=$env:TEMP=$dir
    [IO.File]::WriteAllText($cs,$code)
    Plain $cs
    & "$fw\csc.exe" /nologo /noconfig /utf8output /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs $wire (Resolve-EtgmSrc $root 'ActiveItemWire.cs') (Resolve-EtgmSrc $root 'EtgMultiplayerGoopReplayTimingRules.cs') (Resolve-EtgmSrc $root 'EtgMultiplayerActiveEffectRetirementRules.cs')
    if ($LASTEXITCODE) {throw "R32C compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if ($LASTEXITCODE) {throw "R32C failed: $LASTEXITCODE"}
} finally {
    $env:TMP,$env:TEMP=$oldTmp,$oldTemp
    Plain $dir
    foreach ($f in $exe,$cs) {
        if (Test-Path -LiteralPath $f) { Plain $f; [IO.File]::Delete($f) }
    }
    [IO.Directory]::Delete($dir,$false)
}
