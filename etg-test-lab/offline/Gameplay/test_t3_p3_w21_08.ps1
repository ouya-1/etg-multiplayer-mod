#requires -Version 7.0
# Synthetic, in process only. Compile both complete touched files, actual ledgers,
# codecs and host entry points. Transport, native presentation and disk are seams.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$files = @{}
Get-ChildItem (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src) -Recurse -File -Filter '*.cs' | ForEach-Object {
    $files[$_.Name] = @($files[$_.Name] | Where-Object { $_ }) + $_.FullName
}
$parsed = @{}
function Unit($name) {
    if (!$parsed.ContainsKey($name)) {
        if ($files[$name].Count -ne 1) { throw "Missing/ambiguous source: $name" }
        $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($files[$name][0]), $c5)
        $bad = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($bad) { throw "$name : $($bad -join [Environment]::NewLine)" }
        $parsed[$name] = $t.GetRoot()
    }
    $parsed[$name]
}
function Member($node, $name) {
    $hits = @($node.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($hits.Count -ne 1) { throw "Missing/ambiguous member: $($node.Identifier).$name" }
    $hits[0]
}
function Owner($file, $name = 'EtgMultiplayerPlugin') { Member (Unit $file).Members[0] $name }
function Members($node, [string]$names) {
    $seen = @{}
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $m = Member $node $name
        if (!$seen.ContainsKey($m.SpanStart)) { $m.ToString(); $seen[$m.SpanStart] = $true }
    }
}
$claimsUnit = Unit EtgMultiplayerCurrencyClaims.cs
$hostUnit = Unit EtgMultiplayerCoinAttract.cs
$service = Owner EtgMultiplayerCurrencyClaims.cs CurrencyClaimCoordinator
if ($claimsUnit.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $claimsUnit.Members[0].Members.Count -ne 1 -or
    ($service.Modifiers.Text -join ' ') -cne 'internal sealed') { throw 'Claims must be the standalone sealed coordinator' }
if (($hostUnit.Usings.Name -join ';') -cne 'System;System.Collections.Generic;System.Reflection;Dungeonator;HarmonyLib;UnityEngine') { throw 'Harmony host using context changed' }
if (($claimsUnit.Usings.Name -join ';') -cne 'System;System.Collections.Generic;Dungeonator;System.IO;System.Net;System.Text;BepInEx;UnityEngine') { throw 'Claims using context changed' }
$hc = Owner EtgMultiplayerCoinAttract.cs
$oldFields = 'coinAttractScratch coinAttractSnapshot coinAttractLocalState coinAttractErrors'
$direct = @($hc.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and !($_.Modifiers.ValueText -ccontains 'const') } | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText })
if (($direct -join ' ') -cne $oldFields) { throw "New host field or state mirror: $direct" }
$claimsField = Member (Member $hc CoinAttractLocalState) Claims
if (!($claimsField.Modifiers.ValueText -ccontains 'readonly')) { throw 'Per-instance service is not readonly' }
$cu = Owner EtgMultiplayerCurrency.cs
$personalTick = @((Member $cu TickCurrency).Body.Statements | Where-Object { $_.ToString().Contains('TickPersonalCoinCredits(') })
if ($personalTick.Count -ne 1) { throw 'Expected one personal credit retry block' }
$state = Owner EtgMultiplayerCurrencyState.cs EtgMultiplayerCurrencyState
$view = Owner EtgMultiplayerCurrencyWorldView.cs WorldCoinPresentation
$pick = Owner EtgMultiplayerPickups.cs
$rec = Owner EtgMultiplayerRecoveryCompletion.cs
$protocol = Owner EtgMultiplayerProtocol.cs WireProtocol
$runtime = Owner EtgMultiplayerMod.cs
# Select the production state declarations used by the coordinator; field types,
# initializers and especially the ledgers come directly from the source file.
$stateNames = 'coinTerminals clientClaims coinIncomeProgress coinClaimLogBurst coinClaimLogNextAt coinClaimGoneRejects worldCoins coinClaims coinClaimDuplicatesAnswered coinClaimsReceived nextCoinId coinClaimStalePoseAccepts coinCollectRejects coinClaimLateAccepts metaCoinClaimsServed coinClaimMismatched coinClaimTerminalRejects incomeLedger personalCoinsReturned pendingPersonalCoinCredits personalCoinCreditDedup personalCoinsCreditsApplied coinClaimAcceptCount coinClaimAcceptDistanceLast coinClaimAcceptDistanceMax coinClaimAcceptDistances coinClaimAcceptRing coinClaimRejects incomeCoveredDuplicates incomeAppliedCommits pendingIncomeCommits incomeAcksRejected incomeAcksDurable incomeAcksSent coinIdByObject incomeWallets nextCoinClaimId coinRegistration incomeBaselinePersistence incomeBranchAuthority'
$currencyConstants = 'CoinClaimPacketSize CoinGrantPacketSize CoinGrantAckPacketSize CoinResultPacketSize CoinClaimAttemptBudget CoinClaimSlowRetrySeconds CoinClaimRetrySeconds CoinRejectedTouchRetrySeconds CoinClaimPoseFreshSeconds CoinClaimMaxDistanceSq CoinMagnetMaxDistanceSq CoinPhaseCollected CoinPhaseGrounded AckDurable AckInMemory AckNeedBaseline AckRecoverRequired MsgCoinResult MsgCoinGrantAck CoinSpawnResendWindowSeconds CoinSpawnPacketSize MsgCoinClaim MsgCoinGrant MsgCoinSpawn'
$code = @(
    'using System; using System.Net; using System.Collections.Generic; using System.Reflection; using System.Runtime.InteropServices; using UnityEngine; using Dungeonator; using HarmonyLib;'
    'using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin; using Port = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoinViewPort;'
    'namespace BepInEx { }'
    (Unit CoinWire.cs).Members[0].ToString()
    (Unit PickupWire.cs).Members[0].ToString()
    (Unit EtgMultiplayerIncome.cs).Members[0].ToString()
    (Unit EtgMultiplayerPersonalCoinRules.cs).Members[0].ToString()
    (Unit EtgMultiplayerCurrencyPacketAdapters.cs).Members[0].ToString()
    (Unit EtgMultiplayerCoinRegistrationCore.cs).Members[0].ToString()
    (Unit EtgMultiplayerCoinIncomeProgressCore.cs).Members[0].ToString()
    (Unit EtgMultiplayerCoinAnnounceRingRules.cs).Members[0].ToString()
    (Unit EtgMultiplayerIncomeBaselineGateCore.cs).Members[0].ToString()
    (Unit EtgMultiplayerIncomeBaselinePersistenceCore.cs).Members[0].ToString()
    (Unit EtgMultiplayerSharing.cs).Members[0].ToString()
    (Unit EtgMultiplayerProjectileWire.cs).Members[0].ToString()
    'namespace EtgMultiplayer { internal sealed partial class EtgMultiplayerCurrencyState {'
    Members $state $stateNames
    Members $state 'pendingCoinExpirations personalSpawnedCoinIds rejectedCoinObjects'
    '} internal static class WorldCoinPresentation {'
    Members $view 'IsPersonalCoinExpired RetireCoinView'
    ($view.Members | Where-Object { $_.Identifier.ValueText -ceq 'TryExpireWorldCoin' -and $_.ParameterList.Parameters.Count -eq 2 }).ToString()
    '} internal static class WireProtocol {'
    Members $protocol 'CompatibilityRevision Revision BasePacketSize'
    '} internal static class WireSessionKey {'
    Members (Owner EtgMultiplayerProtocol.cs WireSessionKey) ShortId
    '} internal static class EnvelopeCodec {'
    Members (Owner EtgMultiplayerProtocol.cs EnvelopeCodec) ReadGuid
    '} internal sealed class ParticipantIdentityFlow {'
    Members (Owner EtgMultiplayerIdentity.cs ParticipantIdentityFlow) ProtocolRevision
    '} internal static class IncomeJournalDurability {'
    Members (Owner EtgMultiplayerCurrencyDurability.cs IncomeJournalDurability) CommitContentHash
    '}'
    (Owner EtgMultiplayerTransport.cs PeerHandle).ToString()
    'public partial class EtgMultiplayerPlugin {'
    Members $runtime 'Instance Magic PacketSize PluginVersion BuildPacket WritePacketHeader'
    Members (Owner EtgMultiplayerSessionAuthorityAccess.cs) ProtocolRevision
    Members (Owner EtgMultiplayerSession.cs) PeerTimeout
    Members $cu "$currencyConstants currencyState WorldCoin PendingIncomeCommit PendingPersonalCoinCredit CoinNativeWords BuildCoinClaim BuildCoinSpawn BuildCoinGrant CoinWirePose NextCoinClaimId"
    Members $cu 'CoinDeliveryAttemptBudget CoinDeliverySlowRetrySeconds'
    Members $cu CoinPhaseExpired
    'internal struct WorldCoinViewPort {'
    Members (Member (Owner EtgMultiplayerPickupState.cs) WorldCoinViewPort) CoinPhaseExpired
    'internal static void Destroy(GameObject go) { go.SetActive(false); } }'
    "private void RetryCredits(float now) { $($personalTick[0].ToString()) }"
    Members (Owner EtgMultiplayerCombat.cs) 'StatsBytes IsFinite'
    Members $rec 'LocalWallet WalletFor IncomeBranch IncomeApplicationReady CommitContentHash PutIncomeWord32 PutIncomeWord64'
    Members $pick 'NetPickup MsgPickupSpawn PickupWireBytes BuildPickupControl netPickupsById netPickupsByObject pickupOutcomes EquipmentDropAllowedPrefix'
    Members (Owner EtgMultiplayerRecoveryState.cs) recoveryActiveItems
    Members (Owner EtgMultiplayerPedestal.cs) pedestalPickups
    Members (Owner EtgMultiplayerPickupAcquisition.cs) PickupHighlightCandidate
    'internal sealed class Peer {'
    Members (Member (Owner EtgMultiplayerModNetworkHeartbeat.cs) Peer) 'handle assignedSlot floor hasPos lastPos netPos poseUpdatedAt originBinding participantId incarnationId lastRx remoteOccupiedRoom'
    '}'
    @'
    // Outer-envelope admission, the engine objects, transport and disk are not
    // under test. Only already-admitted synthetic inner bodies reach the handlers.
    private bool hosting, IsClient, sessionStarted=true, CheckpointLocalBlocked, clientBossIntro, panelOpen, localDowned, settlementPending, settlementFinalized, pickupHighlightManual;
    private bool pendingStartSeen; private float followLoadTimer=-1f; private object clientLoadingFloor;
    private int myFloor=3; private byte mySlot; private uint currentEnvelopeBinding;
    private Guid participantId, branch;
    private PeerHandle manualPeer=new PeerHandle { id=99 };
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    private sealed class ConfigKey { public KeyCode Value; }
    private ConfigKey cfgShareKey;
    private readonly RecoveryReadiness recoveryReadiness=new RecoveryReadiness();
    private sealed class PickupState {} private sealed class PickupOutcome {}
    private struct SharedKeyChimeClaim {}
    private PickupHighlightCandidate selected;
    private readonly GameManager scene=new GameManager();
    private readonly List<KeyValuePair<PeerHandle,byte[]>> sent=new List<KeyValuePair<PeerHandle,byte[]>>();
    private int rainbows, pedestalShows, flights, persistRequests, removals, sounds;
    private Guid CurrentBranchId() { return branch; }
    private bool LocalVitalsReady(){return true;}
    private int FindLocalRescueTarget(PlayerController p){return -1;}
    private bool IsCoopDown(int slot){return false;}
    private bool TryCoopPosition(int slot,out Vector2 at){
        Peer peer;
        if(slot==mySlot){at=scene.PrimaryPlayer.CenterPosition;return true;}
        if(remotePlayers.TryGetValue(slot,out peer)&&peer.hasPos){at=peer.lastPos;return true;}
        at=Vector2.zero;return false;
    }
    private bool TryGetSelectedPickupHighlight(out PickupHighlightCandidate value){value=selected;return value.native!=null||value.pickup!=null;}
    private static bool PickupPresentationActive(NetPickup e){return e.pickup!=null||e.pedestalVariant!=0;}
    private void CommitRainbowChoice(NetPickup e){rainbows++;}
    private bool EnsurePedestalView(NetPickup e){pedestalShows++;return true;}
    private static void AlignSharedPickup(NetPickup e){}
    private static byte[] BuildPickupMessage(byte type,int id,PickupState state,Vector2 at,Guid owner,byte slot){
        // Asset serialization boundary. Provide a header for the real publisher's variant write.
        byte[] bytes=new byte[40];bytes[4]=type;Array.Copy(BitConverter.GetBytes(id),0,bytes,8,4);return bytes;
    }
    private void LogBoth(string s){}
    private bool droppingGunSoulIntoPile=false;
    private int npcShopPurchasing=0,dropSaves;
    private bool CanBeginLocalEquipmentDrop(PickupObject item,out string reason){reason=null;return true;}
    private void LogDropBlockThrottled(string reason,PickupObject item){throw new Exception(reason);}
    private void PersistClientRecovery(){dropSaves++;}
    private byte failMessage;
    private void SendWorldPacket(byte[] bytes,PeerHandle target){
        if(failMessage!=0 && bytes[4]==failMessage)throw new InvalidOperationException("injected send");
        sent.Add(new KeyValuePair<PeerHandle,byte[]>(target,bytes));
    }
    private void SendRunPacket(byte[] bytes,PeerHandle target){SendWorldPacket(bytes,target);}
    private void BroadcastRunPacket(byte[] bytes){SendWorldPacket(bytes,default(PeerHandle));}
    private bool AcceptCoinPacket(ref byte[] bytes,Peer peer=null,bool acknowledgement=false){
        return bytes!=null&&bytes.Length>=6&&BitConverter.ToUInt32(bytes,0)==Magic&&bytes[5]==ProtocolRevision;
    }
    private byte[] StampCoinPacket(byte[] bytes){return bytes;}
    private bool TryRolloverHostCoins(){return false;}
    private void ResetCoinPickupLatch(CurrencyPickup coin){}
    private void DestroyCoinReplica(uint id){currencyState.worldCoins.Remove(id);}
    private void StartCoinFlight(uint id,byte slot){flights++;}
    private void HostAnnounceCoinRemoval(uint id){removals++;if(failRemoval)throw new InvalidOperationException("injected removal");}
    private CurrencyPickup CoinPickupFromWire(ushort id){return new CurrencyPickup();}
    private static string CoinPickupEventName(int id){return "coin";}
    private string PersonalCoinPickupEventName(uint id,uint revision,byte slot,int amount){return "personal";}
    private void TryPlayCoinAudio(string s,GameObject target){sounds++;}
    private void RequestIncomeBaseline(string reason){}
    private void SendIncomeBaseline(Peer peer,string reason){}
    private void RequestIncomePersist(){persistRequests++;}

    private void Activate(){Instance=this;GameManager.Instance=scene;}
    private static EtgMultiplayerPlugin Endpoint(int slot,Guid run){
        EtgMultiplayerPlugin v=new EtgMultiplayerPlugin();v.mySlot=(byte)slot;v.hosting=slot==0;v.IsClient=slot!=0;
        v.participantId=new Guid(slot+1,0,0,new byte[8]);v.branch=run;v.currencyState.incomeLedger.Reset(run);
        v.currencyState.incomeBaselinePersistence.AdoptAuthoritativeBranch(run);v.currencyState.InstallLocal();
        v.LocalWallet();v.Activate();return v;
    }
    private Peer Attach(EtgMultiplayerPlugin other){
        Peer p=new Peer{assignedSlot=other.mySlot,handle=new PeerHandle{id=100+other.mySlot},
            participantId=other.participantId,incarnationId=new Guid(100+other.mySlot,0,0,new byte[8]),
            originBinding=(uint)(20+other.mySlot),hasPos=true,floor=(ushort)myFloor,poseUpdatedAt=Time.unscaledTime};
        peers.Add(p.handle,p);remotePlayers.Add(p.assignedSlot,p);return p;
    }
    private NetPickup Drop(int id,Guid owner,byte variant){
        NetPickup e=new NetPickup{netId=id,pickupObjectId=8,owner=owner,pickup=new Gun(),position=Vector2.zero,pedestalVariant=variant,state=new PickupState()};
        netPickupsById.Add(id,e);netPickupsByObject.Add(e.pickup.GetInstanceID(),e);return e;
    }
    private WorldCoin Coin(uint id,int amount,int owner,float registered,float live,bool display){
        WorldCoin c=new WorldCoin{coinId=id,amount=amount,phase=CoinPhaseGrounded,floor=myFloor,personalOwnerSlot=owner,
            position=new Vector2(registered,0f),sourceEventId=500UL+id,ordinal=id,pickupObjectId=68};
        if(display){c.pickup=new CurrencyPickup();c.pickup.transform.position=new Vector2(live,0f);}
        if(!currencyState.coinRegistration.TryRegisterGrounded(currencyState.coinTerminals,id))throw new Exception("test setup: grounded");
        c.revision=currencyState.coinTerminals.RevisionOf(id);
        currencyState.worldCoins.Add(id,c);return c;
    }
    private int Sent(byte kind){int n=0;foreach(KeyValuePair<PeerHandle,byte[]> v in sent)if(v.Value[4]==kind)n++;return n;}
    private byte[] Last(byte kind,int receiver){
        for(int i=sent.Count-1;i>=0;i--)if(sent[i].Value[4]==kind&&sent[i].Key.id==receiver)return sent[i].Value;
        throw new Exception("missing packet: "+kind+" to "+receiver);
    }
    private static void Move(Peer p,float x,int floor){p.lastPos=new Vector2(x,0f);p.floor=(ushort)floor;p.poseUpdatedAt=Time.unscaledTime;}
    private void Claim(Peer p,byte[] body){Activate();currentEnvelopeBinding=p.originBinding;HandleCoinClaim(body,p);}
    private int Money {get{return scene.PrimaryPlayer.carriedConsumables.Currency;}}
    private byte[] Ack(bool persisted){
        Activate();WalletApplication w=LocalWallet();
        if(persisted){w.MarkPersistStarted();w.MarkPersistCompleted(w.InMemoryAppliedCommit,w.InMemoryAppliedEarned);}
        SendIncomeAck(w.InMemoryAppliedCommit,WalletAckState());return Last(MsgCoinGrantAck,manualPeer.id);
    }
    private static int checks, negative;
    private static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    private static void Reject(bool ok,string name){Check(ok,name);negative++;}
    private bool failRemoval;
    private static void PersonalReturnCases(Guid run){
        foreach(string scenario in new[]{"replaced","retry","answer","removal","credit","moved","branch","rebind"})
            PersonalReturn(run,scenario);
        var host=Endpoint(0,run);
        var collector=host.Attach(Endpoint(1,run));
        Move(collector,9,3);
        host.Coin(31,6,0,9,9,false);
        host.failRemoval=true;
        byte[] request=host.BuildCoinClaim(31,CoinClaimIdNamespace.Compose(1,51),new Vector2(9,0));
        bool failed=false;
        try{host.Claim(collector,request);}catch(InvalidOperationException error){failed=error.Message=="injected removal";}
        host.failRemoval=false;
        host.Claim(collector,request);
        Check(failed && host.Money==6 && host.currencyState.personalCoinsReturned==1 && host.currencyState.incomeLedger.CommitSeq==0
              && host.currencyState.pendingPersonalCoinCredits.Count==0,"host return before failed removal, no double credit");
    }
    private static void PersonalReturn(Guid run,string scenario){
        var host=Endpoint(0,run);
        var rescuer=Endpoint(1,run);
        var owner=Endpoint(2,run);
        var occupant=Endpoint(2,run);
        occupant.participantId=Guid.NewGuid();
        Peer collector=host.Attach(rescuer);
        Move(collector,9,3);
        WorldCoin coin=host.Coin(21,5,2,9,9,false);
        coin.announcedBy=owner.participantId;
        coin.announced=true;
        bool absent=scenario=="replaced" || scenario=="retry" || scenario=="moved";
        Peer recipient=absent?null:host.Attach(owner);
        if(scenario=="replaced" || scenario=="moved")host.Attach(occupant);
        if(scenario=="moved"){owner.mySlot=3;recipient=host.Attach(owner);}
        byte[] request=host.BuildCoinClaim(21,CoinClaimIdNamespace.Compose(1,50),new Vector2(9,0));
        const byte personal=PersonalCoinRules.MsgCoinPersonalCredit;
        if(scenario=="answer")host.failMessage=MsgCoinResult;
        if(scenario=="credit")host.failMessage=personal;
        host.failRemoval=scenario=="removal";
        bool injected=false;
        try{host.Claim(collector,request);}
        catch(InvalidOperationException error){if(!error.Message.StartsWith("injected"))throw;injected=true;}
        Check(injected==(host.failMessage!=0 || host.failRemoval),scenario+": fault reached");
        host.failRemoval=false;host.failMessage=0;
        Check(host.currencyState.coinTerminals.IsTerminal(21) && !host.currencyState.worldCoins.ContainsKey(21)
              && host.currencyState.pendingPersonalCoinCredits.ContainsKey(21),scenario+": terminal has a pending return");
        PendingPersonalCoinCredit pending=host.currencyState.pendingPersonalCoinCredits[21];
        Reject(pending.ownerParticipantId==owner.participantId && host.Money==0 && host.currencyState.incomeLedger.CommitSeq==0
               && host.Sent(personal)==(recipient!=null && !injected?1:0),scenario+": first send belongs to original participant only");
        host.Claim(collector,request);
        Reject(host.currencyState.personalCoinsReturned==1 && host.flights==1 && host.Last(MsgCoinResult,collector.handle.id)[14]==CoinClaimOutcome.Accepted,
               scenario+": duplicate receipt never pays again");
        if(scenario=="branch"){
            byte[] oldCredit=host.Last(personal,recipient.handle.id);
            owner.Activate();owner.HandleCoinPersonalCredit(oldCredit,null);
            byte[] oldAck=owner.Last(personal,owner.manualPeer.id);
            host.Activate();
            host.currencyState.incomeLedger.Reset(Guid.NewGuid());
            host.branch=host.currencyState.incomeLedger.BranchId;
            host.currencyState.incomeBaselinePersistence.AdoptAuthoritativeBranch(host.branch);
            host.RetryCredits(pending.nextRetryAt);
            Reject(host.currencyState.pendingPersonalCoinCredits.Count==0 && host.Sent(personal)==1,"different branch retires without retry");
            var next=Endpoint(0,host.branch);
            var sameOwner=Endpoint(2,host.branch);
            Peer current=next.Attach(sameOwner);
            WorldCoin reused=next.Coin(21,5,2,9,9,false);
            reused.announcedBy=owner.participantId;
            next.Activate();next.GrantPersonalCoinReturn(reused,1,0,default(PeerHandle));
            byte[] currentCredit=next.Last(personal,current.handle.id);
            Check(reused.revision==pending.revision && current.participantId==owner.participantId,"same coin and owner on a new branch");
            sameOwner.Activate();sameOwner.HandleCoinPersonalCredit(oldCredit,null);
            Reject(sameOwner.Money==0 && sameOwner.Sent(personal)==0,"old branch cannot credit or acknowledge");
            next.Activate();next.HandleCoinPersonalCredit(oldAck,current);
            Reject(next.currencyState.pendingPersonalCoinCredits.ContainsKey(21),"old ACK cannot retire a reused coin id");
            sameOwner.Activate();sameOwner.HandleCoinPersonalCredit(currentCredit,null);
            next.Activate();next.HandleCoinPersonalCredit(sameOwner.Last(personal,sameOwner.manualPeer.id),current);
            Check(sameOwner.Money==5 && next.currencyState.pendingPersonalCoinCredits.Count==0,"new branch pays and retires normally");
            return;
        }
        if(scenario=="retry")host.Attach(occupant);
        if(recipient==null){
            host.RetryCredits(pending.nextRetryAt);
            Reject(host.Sent(personal)==0 && pending.attempts==0,scenario+": never retry to replacement");
            owner.mySlot=3;
            recipient=host.Attach(owner);
        }
        int sends=host.Sent(personal);
        if(sends>0){
            byte[] first=host.Last(personal,recipient.handle.id);
            Check(first[7]==owner.mySlot,"first packet follows current seat");
            owner.Activate();owner.HandleCoinPersonalCredit(first,null);host.Activate();
        }
        float due=pending.nextRetryAt;
        if(scenario=="rebind"){
            recipient.lastRx=PeerTimeout;
            host.RetryCredits(due);
            Reject(host.Sent(personal)==sends && pending.attempts==1,"stale contact is not a retry");
            host.peers.Remove(recipient.handle);host.remotePlayers.Remove(2);
            host.Attach(occupant);
            host.RetryCredits(due);
            Reject(host.Sent(personal)==sends && pending.attempts==1,"unacknowledged credit not redirected to reused seat");
            owner.mySlot=3;recipient=host.Attach(owner);
            pending.attempts=CoinDeliveryAttemptBudget-1;
        }
        host.RetryCredits(due-.001f);
        Reject(host.Sent(personal)==sends,"not before deadline");
        host.RetryCredits(due);
        byte[] credit=host.Last(personal,recipient.handle.id);
        Check(host.Sent(personal)==sends+1 && credit[7]==owner.mySlot && credit[8]==collector.assignedSlot
              && pending.nextRetryAt==due+CoinClaimRetrySeconds,scenario+": due retry follows owner");
        if(scenario=="rebind"){
            host.HandleCoinPersonalCredit(owner.Last(personal,owner.manualPeer.id),recipient);
            Reject(host.currencyState.pendingPersonalCoinCredits.ContainsKey(21),"same participant's ACK for old seat cannot retire new seat");
            due=pending.nextRetryAt;
            host.RetryCredits(due);
            Check(host.Sent(personal)==sends+2 && pending.nextRetryAt==due+CoinDeliverySlowRetrySeconds
                  && ReferenceEquals(credit,host.Last(personal,recipient.handle.id)),"same seat reuses credit and backs off after budget");
        }
        owner.Activate();owner.HandleCoinPersonalCredit(credit,null);owner.HandleCoinPersonalCredit(credit,null);
        byte[] ack=owner.Last(personal,owner.manualPeer.id);
        host.Activate();host.HandleCoinPersonalCredit(ack,recipient);
        Check(owner.Money==5 && host.Money==0 && rescuer.Money==0 && host.currencyState.pendingPersonalCoinCredits.Count==0,
              scenario+": one wallet, one return, ACK retires");
    }
    public static string RunW2108(){
        Guid run=new Guid("d2ac907a-34cc-4b6e-b83d-1021b96ff552");Time.unscaledTime=12f;
        EtgMultiplayerPlugin h=Endpoint(0,run),a=Endpoint(1,run),b=Endpoint(2,run);
        Peer pa=h.Attach(a),pb=h.Attach(b);
        Check(!ReferenceEquals(h.CurrencyClaims,a.CurrencyClaims)&&!ReferenceEquals(a.CurrencyClaims,b.CurrencyClaims),"per-plugin service");
        Check(!ReferenceEquals(h.LocalWallet(),a.LocalWallet())&&!ReferenceEquals(h.currencyState.incomeLedger,a.currencyState.incomeLedger),"no shared authority");
        Check(ProtocolRevision==255,"wire");
        Harmony hooks=new Harmony();h.InstallCoinAttractHook(hooks);
        Check(hooks.Patches==1&&hooks.Target.DeclaringType==typeof(PickupMover)&&hooks.Target.Name=="Update","original attraction target");
        Check(hooks.Postfix.IsStatic&&hooks.Postfix.DeclaringType==typeof(EtgMultiplayerPlugin)&&hooks.Postfix.Name=="CoinAttractPostfix"
            &&hooks.Postfix.GetParameters()[0].Name=="__instance"&&hooks.Postfix.GetParameters()[0].ParameterType==typeof(PickupMover),"original postfix signature");

        NetPickup ea=a.Drop(31,a.participantId,2),eh=h.Drop(31,a.participantId,2);
        a.Activate();a.cfgShareKey=new ConfigKey{Value=KeyCode.TestKey};Input.Held=true;Input.Down=true;
        a.scene.IsPaused=true;a.TickPickupSharingInput();
        Reject(a.Sent(0x58)==0&&!a.shareKeyConsumed,"paused edge not admitted");
        a.scene.IsPaused=false;a.TickPickupSharingInput();
        byte[] ask=a.Last(0x58,a.manualPeer.id);
        Check(ask.Length==24&&BitConverter.ToInt32(ask,8)==31&&Input.LastKey==KeyCode.TestKey&&ea.pendingShare&&a.shareKeyConsumed,"one share request / real edge");
        Reject(!h.shareKeyConsumed&&!b.shareKeyConsumed&&!h.publishedPickupIds.Contains(31),"sharing state does not leak");
        Input.Down=false;for(int i=0;i<32;i++)a.TickPickupSharingInput();
        Reject(a.Sent(0x58)==1&&a.shareKeyConsumed,"held key does not republish");
        var heldGun=new Gun();
        Reject(!EquipmentDropAllowedPrefix(heldGun)&&a.dropSaves==0,"held share press blocks gun drop");
        h.Activate();h.HandlePickupShare(ask,pb.handle);
        Reject(h.Last(0x59,pb.handle.id)[12]==0&&eh.owner==a.participantId&&h.CurrencyClaims.PickupSharesCommitted==0,"wrong pickup owner");
        h.HandlePickupShare(ask,pa.handle);byte[] shared=h.Last(0x59,pa.handle.id);
        Check(shared.Length==24&&shared[12]==1&&h.publishedPickupIds.Contains(31)&&eh.owner==Guid.Empty&&h.CurrencyClaims.PickupSharesCommitted==1&&h.rainbows==1,"authorized publication");
        Check(h.Last(0x51,pa.handle.id)[23]==2&&h.Last(0x51,pb.handle.id)[23]==2&&h.pedestalShows==1,"published variant to both peers");
        a.Activate();a.HandlePickupShareResult(shared);a.publishedPickupIds.Clear();
        Check(!ea.pendingShare&&ea.owner==Guid.Empty&&h.publishedPickupIds.Contains(31),"published id sets are isolated");
        Input.Held=false;a.TickPickupSharingInput();Check(!a.shareKeyConsumed,"release clears latch");
        Input.Held=true;
        Check(EquipmentDropAllowedPrefix(heldGun)&&a.dropSaves==1,"new press without private loot permits gun drop");
        NetPickup e2=a.Drop(32,a.participantId,0);a.pickupHighlightManual=true;a.selected=new PickupHighlightCandidate{pickup=e2.pickup};
        Check(ReferenceEquals(a.PrivatePickupToShare(),e2),"manual selection resolves the selected pickup");
        Reject(!EquipmentDropAllowedPrefix(heldGun)&&a.shareKeyConsumed&&a.dropSaves==1,"drop before share tick consumes press for private loot");
        Input.Held=false;a.TickPickupSharingInput();
        e2.owner=b.participantId;Reject(a.PrivatePickupToShare()==null,"manual highlight cannot select another owner's pickup");

        // Range, floor, live pose and replay all go through the real claim handler.
        WorldCoin coin=h.Coin(1,7,-1,2,50,true);WorldCoin replica=a.Coin(1,7,-1,2,50,true);
        Move(pb,50,4);h.Claim(pb,h.BuildCoinClaim(1,CoinClaimIdNamespace.Compose(2,21),new Vector2(50,0)));
        Reject(h.Last(MsgCoinResult,pb.handle.id)[14]==CoinClaimOutcome.Rejected&&h.Money==0&&h.currencyState.worldCoins.ContainsKey(1)&&h.currencyState.incomeLedger.CommitSeq==0,"wrong floor: no spend or terminal");
        Move(pa,120,3);h.Claim(pa,h.BuildCoinClaim(1,CoinClaimIdNamespace.Compose(1,20),new Vector2(50,0)));
        Reject(h.Last(MsgCoinResult,pa.handle.id)[14]==CoinClaimOutcome.Rejected&&h.Money==0&&h.currencyState.pendingIncomeCommits.Count==0&&!h.currencyState.coinTerminals.IsTerminal(1),"outside both live and registered pose");
        Move(pa,50,3);a.Activate();a.scene.PrimaryPlayer.CenterPosition=new Vector2(50,0);a.BeginLocalCoinClaim(replica,a.scene.PrimaryPlayer);
        byte[] claim=a.Last(MsgCoinClaim,a.manualPeer.id);
        Check(claim.Length==22&&CoinClaimIdNamespace.SlotOf(BitConverter.ToUInt32(claim,10))==1&&replica.pickup.PreventPickup&&a.currencyState.clientClaims.Count==1,"local opens a real latched transaction");
        a.BeginLocalCoinClaim(replica,a.scene.PrimaryPlayer);Reject(a.Sent(MsgCoinClaim)==1&&a.Money==0,"duplicate local touch opens no transaction/mints no income");
        h.Claim(pa,claim);byte[] answer=h.Last(MsgCoinResult,pa.handle.id),grant=h.Last(MsgCoinGrant,0);
        Check(answer.Length==37&&answer[14]==CoinClaimOutcome.Accepted&&BitConverter.ToUInt64(answer,21)==1&&BitConverter.ToInt64(answer,29)==7,"claim result wire fields");
        Check(grant.Length==65&&grant[4]==0x42&&grant[5]==255&&BitConverter.ToUInt32(grant,38)==1&&grant[48]==1&&BitConverter.ToUInt32(grant,61)>0,"grant body");
        Check(h.Money==7&&h.currencyState.incomeLedger.TotalCommitted==7&&h.currencyState.incomeLedger.CommitSeq==1&&h.flights==1&&!h.currencyState.worldCoins.ContainsKey(1),"live pose far from registered: commit once");
        Check(h.currencyState.pendingIncomeCommits[1].deliveries.Count==2&&h.LocalWallet().InMemoryAppliedEarned==7,"existing wallet and two receiver deliveries");
        h.Claim(pa,claim);
        Reject(h.Money==7&&h.currencyState.incomeLedger.CommitSeq==1&&h.Sent(MsgCoinGrant)==1&&h.currencyState.coinClaimDuplicatesAnswered==1
              &&BitConverter.ToString(h.Last(MsgCoinResult,pa.handle.id))==BitConverter.ToString(answer),"duplicate answered from receipt without grant");
        a.Activate();a.HandleCoinResult(answer);Reject(a.Money==0&&a.currencyState.clientClaims.Count==0,"receipt alone grants nothing");
        a.HandleCoinGrant(grant);a.HandleCoinGrant(grant);b.Activate();b.HandleCoinGrant(grant);
        Reject(a.Money==7&&b.Money==7&&a.flights==1&&a.LocalWallet().InMemoryAppliedEarned==7&&a.currencyState.incomeCoveredDuplicates==1,"redelivered grant credits once per wallet");
        byte[] memoryAck=a.Ack(false);h.Activate();h.HandleCoinGrantAck(memoryAck,pa);
        PendingIncomeCommit pending=h.currencyState.pendingIncomeCommits[1];PendingIncomeDelivery d1=null,d2=null;
        foreach(PendingIncomeDelivery d in pending.deliveries){if(d.Slot==1)d1=d;if(d.Slot==2)d2=d;}
        Reject(memoryAck.Length==51&&memoryAck[50]==AckInMemory&&d1.State==DeliveryState.InFlight&&d2.State==DeliveryState.Pending,"memory-only ACK cannot retire");
        byte[] durable=a.Ack(true);h.Activate();
        Peer replaced=new Peer{assignedSlot=1,incarnationId=new Guid(301,0,0,new byte[8])};h.HandleCoinGrantAck(durable,replaced);
        Reject(h.currencyState.incomeAcksRejected==1&&d1.State==DeliveryState.InFlight,"wrong incarnation not accepted");
        h.HandleCoinGrantAck(durable,pa);h.HandleCoinGrantAck(durable,pa);
        Reject(durable[50]==AckDurable&&d1.State==DeliveryState.Durable&&d2.State==DeliveryState.Pending&&h.currencyState.pendingIncomeCommits.ContainsKey(1)
              &&h.Money==7,"first receiver and duplicate ACK cannot retire second receiver");
        byte[] otherAck=b.Ack(true);h.Activate();h.HandleCoinGrantAck(otherAck,pb);h.HandleCoinGrantAck(otherAck,pb);
        Check(h.currencyState.pendingIncomeCommits.Count==0&&h.currencyState.coinIncomeProgress.IncomeDeliveriesRetired==1&&h.Money==7,"both durable, retire once");

        // Registered pose fallback without a display; collector A rescues B's personal coin.
        WorldCoin personal=h.Coin(2,5,2,9,100,false);Move(pa,9,3);
        byte[] rescue=h.BuildCoinClaim(2,CoinClaimIdNamespace.Compose(1,32),new Vector2(9,0));h.Claim(pa,rescue);
        byte[] credit=h.Last(PersonalCoinRules.MsgCoinPersonalCredit,pb.handle.id);
        Check(credit.Length==35&&credit[6]==PersonalCoinRules.SubTypeCredit&&credit[7]==2&&credit[8]==1&&h.Sent(MsgCoinGrant)==1&&h.Money==7
              &&h.currencyState.incomeLedger.TotalCommitted==7&&h.currencyState.pendingPersonalCoinCredits.ContainsKey(2),"personal branch only credits owner");
        h.Claim(pa,rescue);Reject(h.Sent(PersonalCoinRules.MsgCoinPersonalCredit)==1&&h.currencyState.personalCoinsReturned==1,"duplicate personal claim");
        a.Activate();a.HandleCoinPersonalCredit(credit,null);
        Reject(a.Money==7&&a.Sent(PersonalCoinRules.MsgCoinPersonalCredit)==0,"nonowner cannot apply or acknowledge credit");
        b.Activate();b.HandleCoinPersonalCredit(credit,null);b.HandleCoinPersonalCredit(credit,null);
        byte[] personalAck=b.Last(PersonalCoinRules.MsgCoinPersonalCredit,b.manualPeer.id);
        Reject(b.Money==12&&b.currencyState.personalCoinsCreditsApplied==1&&b.sounds==1&&b.Sent(PersonalCoinRules.MsgCoinPersonalCredit)==2,"duplicate credit re-ACKs but pays once");
        h.Activate();h.HandleCoinPersonalCredit(personalAck,pa);
        Reject(h.currencyState.pendingPersonalCoinCredits.ContainsKey(2),"collector cannot retire owner's credit");
        h.HandleCoinPersonalCredit(personalAck,new Peer{assignedSlot=2,participantId=pa.participantId});
        Reject(h.currencyState.pendingPersonalCoinCredits.ContainsKey(2),"same-slot different participant cannot retire");
        byte[] otherRev=(byte[])personalAck.Clone();otherRev[29]^=2;h.HandleCoinPersonalCredit(otherRev,pb);
        Reject(h.currencyState.pendingPersonalCoinCredits.ContainsKey(2),"different revision cannot retire");
        h.HandleCoinPersonalCredit(personalAck,pb);h.HandleCoinPersonalCredit(personalAck,pb);
        Check(!h.currencyState.pendingPersonalCoinCredits.ContainsKey(2)&&b.Money==12&&h.Money==7&&a.Money==7,"matching owner retires exactly its credit");
        WorldCoin fromRegistered=h.Coin(3,2,-1,4,90,true);Move(pb,4,3);
        h.Claim(pb,h.BuildCoinClaim(3,CoinClaimIdNamespace.Compose(2,33),new Vector2(4,0)));
        Check(h.Money==9&&h.currencyState.coinTerminals.IsTerminal(3)&&h.currencyState.incomeLedger.CommitSeq==2,"registered position remains eligible when live moved");
        WorldCoin meta=h.Coin(4,1,-1,0,0,true);meta.isMeta=true;Move(pb,100,3);
        h.Claim(pb,h.BuildCoinClaim(4,CoinClaimIdNamespace.Compose(2,34),new Vector2(100,0)));
        Check(h.Last(MsgCoinResult,pb.handle.id)[14]==CoinClaimOutcome.Accepted&&h.Money==9&&!h.currencyState.coinTerminals.IsTerminal(4)
              &&h.currencyState.metaCoinClaimsServed==1,"meta receipt remains personal and nonterminal");
        PersonalReturnCases(run);
        return checks+" checks ("+negative+" negative); 24/22/37/65/51/35-byte inner bodies; wire 255";
    }
}
internal sealed class RecoveryReadiness {internal bool GameplayAllowed;internal void CancelInstall(string reason){GameplayAllowed=false;}}
internal sealed class RainbowLootGroup {}
}
'@
    @'
namespace HarmonyLib {
    public sealed class HarmonyMethod { public MethodInfo Method; public HarmonyMethod(MethodInfo m){Method=m;} }
    public sealed class Harmony { public int Patches;public MethodInfo Target,Postfix;
        public void Patch(MethodInfo m,HarmonyMethod postfix){Patches++;Target=m;Postfix=postfix.Method;} }
    public static class AccessTools { public static MethodInfo Method(Type t,string name){
        return t.GetMethod(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); } }
}
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 zero{get{return default(Vector2);}}
        public float sqrMagnitude{get{return x*x+y*y;}} public float magnitude{get{return (float)Math.Sqrt(sqrMagnitude);}}
        public Vector2 normalized{get{return magnitude==0?zero:new Vector2(x/magnitude,y/magnitude);}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator *(Vector2 a,float n){return new Vector2(a.x*n,a.y*n);}
        public static float Distance(Vector2 a,Vector2 b){return (a-b).magnitude;}
    }
    public struct Vector3 {public float x,y,z; public static Vector3 zero{get{return default(Vector3);}}
        public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
        public static implicit operator Vector3(Vector2 v){return new Vector3{x=v.x,y=v.y};} }
    public class GameObject {public bool active=true;public void SetActive(bool v){active=v;}}
    public class Renderer {public bool enabled;}
    public static class Time {public static float unscaledTime;public static int frameCount;}
    public static class Mathf {public static int Clamp(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}}
    public enum KeyCode {F,TestKey}
    public static class Input {public static bool Held,Down;public static KeyCode LastKey;
        public static bool GetKeyDown(KeyCode key){LastKey=key;return Down;}public static bool GetKey(KeyCode key){LastKey=key;return Held;} }
}
public interface IPlayerInteractable {}
public enum PlayerInputState {AllInput,NoInput}
public enum ColliderType {HitBox}
public enum VectorConversions {Floor}
public struct IntVector2 {public int x,y;}
public sealed class NativeTransform {public Vector3 position;}
public class NativeBody {public Vector2 Velocity;public Vector2 GetUnitCenter(ColliderType t){return Vector2.zero;}}
public class NativeComponent {
    public GameObject gameObject=new GameObject();public NativeTransform transform=new NativeTransform();public bool enabled=true;
    public NativeBody specRigidbody=new NativeBody();internal object component;
    public T GetComponent<T>() where T:class {return component as T;}
    public int GetInstanceID(){return GetHashCode();}
}
public static class ArkController {public static bool IsResettingPlayers;}
public class PickupObject:NativeComponent {public int PickupObjectId;public bool IsBeingSold;}
public class Gun:PickupObject,IPlayerInteractable {public void RegisterMinimapIcon(){}}
public class CurrencyPickup:PickupObject {public bool PreventPickup;}
public class PickupMover:NativeComponent {private void Update(){}}
public class RewardPedestal:NativeComponent,IPlayerInteractable {}
public class DebrisObject:NativeComponent {}
public class tk2dBaseSprite {}
public class Consumables {public int Currency;}
public class PlayerController:NativeComponent {
    public Vector2 CenterPosition;public RoomHandler CurrentRoom;
    public PlayerInputState CurrentInputState=PlayerInputState.AllInput;public bool IsInputOverridden;
    public Consumables carriedConsumables=new Consumables();
}
public sealed class GameManager {
    public static GameManager Instance;public static bool HasInstance{get{return Instance!=null;}} public static bool IsBossIntro;
    public bool IsFoyer,IsLoadingLevel,IsPaused;public PlayerController PrimaryPlayer=new PlayerController();public Dungeon Dungeon=new Dungeon();
}
public class PrototypeDungeonRoom {public enum RoomCategory {NORMAL,SECRET}}
public static class Coords {
    public static IntVector2 ToIntVector2(this Vector2 v,VectorConversions mode){return new IntVector2{x=(int)Math.Floor(v.x),y=(int)Math.Floor(v.y)};}
    public static RoomHandler GetAbsoluteRoom(this Vector2 v){return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(v.ToIntVector2(VectorConversions.Floor));}
}
namespace Dungeonator {
    public class Dungeon{public DungeonData data=new DungeonData();}
    public class DungeonData{private readonly RoomHandler room=new RoomHandler();public bool CheckInBoundsAndValid(IntVector2 pos){return true;}
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 pos){return room;} }
    public class RoomArea{public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
    public class SecretManager{public bool IsOpen;}
    public class RoomHandler {
        public bool WasEverSecretRoom;public SecretManager secretRoomManager;public RoomArea area;
        public List<RoomHandler> connectedRooms=new List<RoomHandler>();
        public static List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        private readonly List<IPlayerInteractable> things=new List<IPlayerInteractable>();
        public bool IsRegistered(IPlayerInteractable t){return things.Contains(t);} public void RegisterInteractable(IPlayerInteractable t){things.Add(t);}
    }
}
'@
) -join [Environment]::NewLine
# Each touched file remains an independent, complete /langversion:5 syntax tree:
# fixture usings and private member visibility cannot mask production errors.
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($files['EtgMultiplayerCurrencyClaims.cs'][0]), $c5)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($files['EtgMultiplayerCoinAttract.cs'][0]), $c5)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $c5)
)
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$runtimeAssemblies = [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator
foreach ($path in ($runtimeAssemblies | Sort-Object -Unique)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$assembly = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W2108', $trees, $refs, $options)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $assembly.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $plugin = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $result = $plugin.GetMethod('RunW2108').Invoke($null, @())
    "PASS T3-P3-W21-08: 2 complete C#5 source files; $result. Offline synthetic only."
} finally { $stream.Dispose() }
