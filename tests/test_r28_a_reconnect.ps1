#requires -Version 7.0
# Offline projections, not Unity/Mono samples. Reuse only the C# literals of
# prior fixtures; no Invoke-Expression, test edits, game assets or sockets.
function UnitPath($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $name" }
    $found[0].FullName
}
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
function Plain($path) {
    for ($p=Get-Item -LiteralPath $path -Force; $p;) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Link: $path"}
        if ($p.PSIsContainer) {$p=$p.Parent} else {$p=$p.Directory}
    }
}
Plain $PSCommandPath
$src = Join-Path $repo src
Plain $src
$cache=@{}
function Source($name) {
    if (!$cache.ContainsKey($name)) {
        $text=if ($name -in 'Projectiles','ActiveEffects','Weapons') {
            & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source $src -Domain $name
        } else {
            $path=UnitPath $name
            Plain $path
            [IO.File]::ReadAllText($path)
        }
        $cache[$name]=$text.Replace([string][char]13,'')
    }
    $cache[$name]
}
function Part($text,$start,$end) {
    $i=$text.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) {throw "Missing $start"}
    $j=$text.IndexOf($end,$i+$start.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) {throw "Missing $end"}
    $text.Substring($i,$j-$i)
}
function Slice($name,$a,$b) {Part (Source $name) $a $b}
function Member($name,$prefix) {
    $m=[regex]::Matches((Source $name),'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if ($m.Count -ne 1) {throw "Missing or ambiguous $name/$prefix"}
    $m[0].Value
}
function Constants($name,$pattern) {
    [regex]::Matches((Source $name),'(?m)^        (?:private|internal|public) const \w+ (?:'+$pattern+')\s*=[^;]+;') |
        ForEach-Object {$_.Value}
}
function Fixture($name) {
    $path=Join-Path $PSScriptRoot "test_$name.ps1"
    Plain $path
    $text=[IO.File]::ReadAllText($path).Replace([string][char]13,'')
    $ast=[Management.Automation.Language.Parser]::ParseInput($text,[ref]$null,[ref]$null)
    $ast.FindAll({param($x) $x -is [Management.Automation.Language.StringConstantExpressionAst] -and
        $x.StringConstantType -eq 'SingleQuotedHereString'},$true) | ForEach-Object {$_.Value}
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$trees=@{}
function Unit($name) {
    if (!$trees.ContainsKey($name)) {
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $name))
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw "Parse: $name"}
        $trees[$name]=$tree.GetRoot().Members[0]
    }
    $trees[$name]
}
function Pick($name,[string[]]$names,$class='EtgMultiplayerPlugin') {
    $container=(Unit $name).Members | Where-Object {$_.Identifier.ValueText -ceq $class}
    foreach($id in $names) {
        $nodes=@($container.Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or $_.Declaration.Variables.Identifier.ValueText -ccontains $id
        })
        if (!$nodes.Count) {throw "Missing $name.$id"}
        foreach($n in $nodes){$n.ToString()}
    }
}
function Run-CS($name,$body,[string[]]$units=@()) {
    $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $cs=Join-Path $scratch "$name.cs"
    $exe=Join-Path $scratch "$name.exe"
    $extra=@(foreach($u in $units){$path=UnitPath $u; Plain $path; $path})
    [IO.File]::WriteAllText($cs,($body -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $cs
    & "$framework\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /utf8output /codepage:65001 /nowarn:0649,0414,0169,0162,0660,0661,0219 "/r:$framework\System.dll" "/r:$framework\System.Core.dll" "/out:$exe" $cs @extra
    if($LASTEXITCODE){throw "$name C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "$name failed: $LASTEXITCODE"}
}

function Session-Probe {
    $f=@(Fixture r26_a_session)
    $f[3]=$f[3].Replace('class TeleporterUse {','internal class TeleporterUse {').Replace('class PendingActiveUseBatch {','internal class PendingActiveUseBatch {')
    $code=@(
        $f[0]
        Member Protocol 'public static Guid ReadGuid('
        $f[1]
        Constants Protocol 'Revision|CompatibilityRevision|Magic'
        Constants Mod 'MaxPeers|PacketSize'
        Constants Session 'MaxLobbyCharacterIdentity|PeerTimeout'
        Constants ActiveEffects 'ActiveProfile\w+|ActiveItem\w+|MsgActiveItem\w+|MsgDamageCredit|ActiveDamageCreditInterval|DamageCreditSkipLogIntervalSeconds'
        Constants RecoveryState 'MaxRecoveryBytes|RecoveryMagic|RecoveryFormat|HostCheckpointFormat|ClientJournalFormat'
        Member Combat 'private static bool IsFinite(float'
        Member Identity 'private static Guid ReadParticipantId('
        Member Identity 'private Guid ParticipantForSlot('
        Member Identity 'private bool RecoveryIdentityMatches('
        Pick ModNetworkHeartbeat @('connectionState','link')
        Pick MidRunJoin 'midRunCatchUpState'
        Member CurrencyBaseline 'private void OnIncomeRecoveryCancelled('
        # R26 literal fields are per plugin instance, including the two split state projections.
        'Mod currencyState { get { return this; } }'
        'Mod activeEffectsState { get { return this; } }'
        Pick IdentityRosterCore 'IdentityRosterCore'
        Slice IdentityAnnouncements 'private const int IdentityAnnouncementSize' 'private void HandleIdentityAnnouncement('
        Slice ActiveEffects '[StructLayout(LayoutKind.Explicit)]' 'private const int ActiveItemProfileOffset'
        Slice ActiveEffectsState 'internal byte damageCreditGeneration' '// Diagnostic accessor for the fixtures'
        Slice ActiveEffectsState 'internal uint activeItemUseOrdinal' 'internal float activeItemBlockedLogAt'
        Slice ActiveEffectsState 'internal readonly Dictionary<CheeseWheelItem, uint> activeItemLocalCheeses' 'internal readonly List<int> cheeseEatSlotScratch'
        Pick ActiveEffects @('ActiveItemAnswer','DamageCreditDiagnostic','ActiveItemDamageCreditLast')
        foreach ($sig in 'private void ClearActiveItemSlotReceipts(','private void RestoreActiveItemOrdinal(',
            'private void ClearLocalActiveItemBinding(','private void RetireActiveItemAnswersForRebind(',
            'private Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(', 'private bool TryPeerBySlot(',
            'private bool IsActiveItemAnswerSettled(','private static bool ActiveProfileHasSharedHalf(',
            'internal sealed class PendingActiveItemRequest','private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,',
            'private static ulong ActiveItemHealKey(','private void MarkActiveItemHealApplied(',
            'private bool ApplyHealOnThisProcess(','private byte[] BuildActiveItemRequest(',
            'private void SendActiveItemReceipt(','private void SendActiveItemConsumerReceipt(',
            'private byte[] ActiveItemAckLookup(','private bool RememberActiveItemAck(',
            'private void HandleActiveItemAnswerConfirmation(','private byte[] BuildActiveItemUsedPacket(',
            'private void HandleActiveItemUsed(','private void RecordDamageCredit(',
            'private void TickDamageCreditLedger(','private void HandleDamageCredit(') { Member ActiveEffects $sig }
        Member MidRunJoin 'private void NoteMidRunJoinAdmitted('
        Slice MidRunJoin 'private enum ClientGameplayReadiness' 'private const string MidRunHydrateInput'
        Member MidRunJoin 'private ClientGameplayReadiness ComputeClientGameplayReadiness('
        Slice Reconnect '[System.Runtime.InteropServices.StructLayout(' 'private const string RecoveryInput'
        Slice Reconnect 'private ClientRecoveryHandshake clientRecoveryHandshake;' 'private bool ClientRecoveryBlocked'
        Member Reconnect 'private static byte[] BuildRecoveryHandshake('
        Member Reconnect 'private void TickPendingRecoveryHandshake('
        Member RecoveryState 'private static void RequireRecovery('
        Slice RecoveryState 'private static ushort RecoveryBodyFormat(' 'private static readonly RecoveryFileWriter recoveryFileWriter'
        Slice RecoveryCommit 'private const int ClientJournalRestoreCapacity' 'private sealed class RecoveryEscrowSnapshot'
        Slice RecoveryCommit 'private static bool RecoveryBytesSame(' 'private void PrepareClientJournalCommit('
        Pick RecoveryCommit @('InstallClientJournalNative','PublishClientJournalInstallation','RestoreClientJournalTransaction')
        $f[2].Replace('enum LinkState{Connected} LinkState link; string linkError; float sinceLastRx,recoveryHandshakeTimer;', 'float recoveryHandshakeTimer;')
        Slice Session 'bool firstSlotAssignment = mySlot == 0;' 'if (mySlot != data[5])'
        ($f[3].Replace('var b=new byte[8];ReconnectWrite','encodes++;var b=new byte[8];ReconnectWrite') -replace '(?s)SendResult TrySendWorldPacketToPeer\(byte\[\] p,PeerHandle h\)\{.*?return SendResult\.Sent;\s*\}', '')
        Slice PickupState 'state.damageCooldown = Mathf.Max(0f, active.CurrentDamageCooldown);' 'state.roomCooldown = Math.Max(0, active.CurrentRoomCooldown);'
        $f[4]
        Slice PickupState 'active.CurrentDamageCooldown = state.damageCooldown;' 'active.CurrentRoomCooldown = state.roomCooldown;'
        $f[5].Replace('object currentFloorDescriptor=new object(),clientLoadingFloor,clientInventoryPreparation;',
            'class FloorDescriptor{public int generation=4;public uint epoch=5;} FloorDescriptor currentFloorDescriptor=new FloorDescriptor(); object clientLoadingFloor,clientInventoryPreparation;')
        Slice Reconnect 'if (!clientRecoveryApplied && worldReady)' 'GunSoulRecovery savedGunSoul = pendingClientJournal.gunSoul;'
        Slice Reconnect 'recoveryHandshakeTimer -= dt;' 'return;'
        $f[6].Replace('R26A','R28A')
        Slice ActiveEffects 'activeEffectsState.activeItemAnswerGeneration++;' 'activeEffectsState.activeItemUseLastReplay = "none";'
        Slice ActiveEffects 'activeEffectsState.damageCreditGeneration++;' 'activeEffectsState.damageCreditSkipLogAt = 0f;'
        '}'
        Part $f[7] 'static Mod Fresh(' 'static void Damage('
        (Part $f[7] 'byte[] AckFor(' 'public static int Main(').Replace('c.currentFloorDescriptor=new object();',
            'c.currentFloorDescriptor=new FloorDescriptor{generation=c.myFloor};').Replace('c.currentFloorDescriptor=receipt.descriptor;',
            'c.currentFloorDescriptor=(FloorDescriptor)receipt.descriptor;')
@'
        static int encodes;
        enum SendResult { Sent, WouldBlock, BufferConsumed }
        int blocked,consumed;
        int[] sent=new int[4];
        SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle h) {
            int slot=peers[h].assignedSlot;
            if(slot==blocked||(blockedSlot!=0&&slot==blockedSlot))return SendResult.WouldBlock;
            SendWorldPacket(p,h);sent[slot]++;return slot==consumed?SendResult.BufferConsumed:SendResult.Sent;
        }
        static byte[] Save(){
            var c=Instance=new Mod();c.Connect(1,10,false);GameManager.Instance=new GameManager();
            c.HandleDamageCredit(Credit(7,300,40));
            return PackRecoveryFile(2,EncodeClientJournal(c.CaptureClientJournal()));
        }
        static void Combined(byte[] file,bool retry){
            var c=Fresh(file);c.TickReady();
            var player=GameManager.Instance.PrimaryPlayer;
            var receipt=c.clientJournalRestores[player];var j=c.pendingClientJournal;
            var old=c.AckFor(c.handshake);var nonce=c.clientRecoveryHandshake.nonce;
            c.Connect(2,12,true);
            int floor=receipt.floor;c.myFloor++;
            c.currentFloorDescriptor=new FloorDescriptor{generation=c.myFloor,epoch=c.sessionEpoch};
            GameManager.Instance.Dungeon=new GameManager.World();
            Action<string> deny=delegate(string s){
                Check(!c.TryRebindClientJournal(j)&&receipt.binding==11&&receipt.floor==floor
                    &&c.clientRecoveryHandshake.nonce==nonce,s);
            };
            deny("unfollowed generation");c.lastFollowedFloor=c.myFloor;
            c.clientLoadingFloor=new object();deny("loading");c.clientLoadingFloor=null;
            c.myFloor=c.lastFollowedFloor=floor-1;deny("rollback");c.myFloor=c.lastFollowedFloor=floor+1;
            var descriptor=c.currentFloorDescriptor;
            descriptor.generation--;deny("descriptor generation");descriptor.generation++;
            descriptor.epoch++;deny("descriptor epoch");descriptor.epoch--;
            c.currentFloorDescriptor=(FloorDescriptor)receipt.descriptor;
            deny("old descriptor");c.currentFloorDescriptor=descriptor;
            var link=c.peers[c.manualPeer];link.transportRecoveryPending=true;deny("pending link");link.transportRecoveryPending=false;
            c.localOriginBinding=10;deny("old binding");c.localOriginBinding=12;
            c.incomeWalletRestored=false;deny("lost install");c.incomeWalletRestored=true;
            j.damageApplied++;deny("changed payload");j.damageApplied--;
            c.pendingRecoveryHandshakePacket=old;
            if(retry)c.clientRecoveryApplied=false;
            c.TickReady();
            Check(c.clientRecoveryApplied&&c.ClientJournalRestoreCommitted(j)&&receipt.binding==12
                &&receipt.floor==floor+1&&receipt==c.clientJournalRestores[player],"joint lease");
            Check(c.pendingRecoveryHandshakePacket==null&&c.clientRecoveryHandshake.nonce!=nonce
                &&!c.ClientRecoveryHandshakeMatches(old,c.manualPeer)&&!c.TryRebindClientJournal(j),"one nonce");
            Check(!c.incomeBaselineInstalled&&c.nativeInstalls==1&&player.warps==1,"no replay or synthetic baseline");
            int before=encodes;
            // Independent between-send frames, not the actual serialization boundary.
            Warm("between handshake sends",delegate{c.recoveryHandshakeTimer=.3f;c.TickReady();});
            Check(encodes==before,"hot tick serialized");
            var fresh=c.AckFor(c.handshake);
            j.damageApplied++;
            Check(!c.ClientRecoveryHandshakeMatches(fresh,c.manualPeer),"payload changed before ACK");
            c.handshake=null;c.recoveryHandshakeTimer=0;c.TickReady();
            Check(c.handshake==null&&encodes>before,"payload changed before send");
            j.damageApplied--;c.recoveryHandshakeTimer=0;c.TickReady();
            Check(c.handshake!=null&&c.ClientRecoveryHandshakeMatches(c.AckFor(c.handshake),c.manualPeer),"renewed send");
        }
        static void LastCredit(){
            var h=Host();Time.unscaledTime=1;
            var key=new PeerHandle(2);var link=h.peers[key];
            h.RecordDamageCredit(100,false);h.NoteMidRunJoinAdmitted(2);
            link.transportRecoveryPending=true;h.RecordDamageCredit(7,false);h.TickDamageCreditLedger();
            Check(h.sent[1]==1&&h.sent[2]==0&&h.sent[3]==1&&h.damageCreditDirtySlots==4,"dirty slot");
            link.transportRecoveryPending=false;h.blocked=2;Time.unscaledTime+=1;h.TickDamageCreditLedger();
            Check(h.sent[1]==1&&h.sent[2]==0&&h.damageCreditDirtySlots==4,"rejected send");
            h.blocked=0;h.consumed=2;h.peers[key]=new Peer{assignedSlot=2};
            Time.unscaledTime+=1;h.TickDamageCreditLedger();
            Check(h.sent[1]==1&&h.sent[2]==1&&h.sent[3]==1&&h.damageCreditDirtySlots==0
                &&BitConverter.ToSingle(h.outbox[2],12)==7,"last delta recovered without new damage");
            var c=new Mod{mySlot=2};GameManager.Instance=new GameManager();
            c.HandleDamageCredit(h.outbox[2]);c.HandleDamageCredit(h.outbox[2]);
            Check(c.damageCreditAppliedTotal==7,"cumulative dedup");
            link=h.peers[key];link.participantId=Guid.NewGuid();h.participants.Add(link.participantId,link);h.peers.Remove(key);
            h.RecordDamageCredit(3,false);Time.unscaledTime+=1;h.TickDamageCreditLedger();
            Check(h.damageCreditDirtySlots==4,"reserved seat");
            h.peers[key]=link;Time.unscaledTime+=1;h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[2],12)==10&&h.sent[2]==2,"transport replaced");
            Warm("admission retry",delegate{
                h.RecordDamageCredit(1,false);link.lastRx=PeerTimeout;Time.unscaledTime++;h.TickDamageCreditLedger();
                link.lastRx=0;Time.unscaledTime++;h.TickDamageCreditLedger();
            });
            Check(h.sent[2]==2+512+N&&h.damageCreditDirtySlots==0,"warm retry completed");
            h.blocked=2;h.RecordDamageCredit(3,false);Time.unscaledTime++;h.TickDamageCreditLedger();
            h.NoteMidRunJoinAdmitted(2);Check(h.damageCreditDirtySlots==0,"new occupant");
            h.RecordDamageCredit(1,false);Time.unscaledTime++;h.TickDamageCreditLedger();h.FloorReset();
            Check(h.damageCreditDirtySlots==0,"generation reset");
        }
        static int Main(){
            Check(Revision==255&&CompatibilityRevision==410,"wire");
            Admission();LastCredit();var file=Save();Reconnect(file);Combined(file,false);Combined(file,true);
            Console.WriteLine("R28A session checks="+checks+" failures=0");return 0;
        }
    }
}
'@
    )
    Run-CS Session $code @('RecoveryJournal','ConnectionStateCore','MidRunCatchUpState')
}

function Hands-Probe {
    $f=Fixture r26_b_weapons
    $head=(Part $f 'using System;' '    void SpawnRemoteFireCasing(')
    # Nested engine substitutes appear in the signatures of internal weapon types.
    $head=$head -replace '(?m)^    (class|struct) ', '    internal $1 '
    $head=$head.Replace('void RequestWeaponDescriptor(Peer p){}','int requests;void RequestWeaponDescriptor(Peer p){requests++;}')
    $head=$head.Replace('public ushort template=7;', 'public ushort template=7; public Vector3 position; public float angle;')
    $head=$head.Replace('public bool shell;', 'public bool shell,derivedVisual;')
    $head=$head.Replace('public string reloadAnimation,emptyReloadAnimation;',
        'public string reloadAnimation,emptyReloadAnimation,shootAnimation; public int shellsToLaunchOnFire=1,shellCasingOnFireFrameDelay=1;')
    $code=@(
        $head
        Part $f 'readonly byte[] pose=' '    EtgMultiplayerPlugin(){'
        Part $f '    EtgMultiplayerPlugin(){' '    void SharedShots(){'
        Pick Identity 'ProtocolRevision'
        Pick Mod @('Magic','PacketSize','MsgWeaponDescriptor','MsgWeaponDescriptorRequest','MaxPeers')
        Pick Session 'PeerTimeout'
        Pick World 'IsWorldSessionEnvelopeReady'
        Pick Blanks 'FindPeerBySlot'
        Pick PlayerShotLease @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
            'PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
        Pick PlayerShots @('RemoteCasingTrigger','CaptureCasingTrigger','CasingTriggerCurrent','RemoteCasingWorldPosition',
            'SpawnRemoteFireCasing','RemoteCasingRoutine','RemoteCasingVolleyRadiusSqr','RemoteCasingVolleyWindow',
            'CasingHands','casingTriggers','lastCasingTime','lastCasingPosition','remoteCasingVolleys','remoteCasingsSpawned')
        Pick Weapons @('NoRemoteGun','FromWireGunId','PhaseIdle','PhaseFire','PhaseThrownOut','WeaponDescriptorSize',
            'WeaponDescriptorKindGun','RemoteWeaponDescriptor','RemoteGunVisual','RemoteSecondarySample',
            'WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset',
            'WeaponMuzzleOverrideOffset','WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset',
            'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','HandOffsetScale','ReadQuantised',
            'WeaponOwnerForSlot','WeaponDescriptorOriginCurrent','SameWeaponIdentity','SameWeaponSample',
            'IngestWeaponDescriptor','PeerForSlot','DescriptorFor','WeaponFooterValid','IngestWeaponFooter','RemoteGunOperation',
            'RemoteGunFireSampleWindow','IngestRemoteGunOperation','BeginRemoteGunOperation',
            'CloseRemoteGunReload','ResolveRemoteGunFire','LatchRemoteGunShot','RemoteGunShotSeen',
            'ConsumeRemoteGunOperation','RemoteAimFlipDebounceSeconds',
            'UpdateRemoteGunVisual','UpdateRemotePrimaryGunVisual','UpdateRemoteSecondaryGunVisual',
            'PruneRemoteGunVisuals','PruneRemoteGunOperations','CollectionHash','GunVisualResource',
            'StartRemoteReloadCasings','RemoteReloadRoutineCurrent','RemoteReloadCasingRoutine',
            'RemoteReloadContext','TakeRemoteReloadLog','RemoteReloadLogLimit','RemoteReloadLogSeconds',
            'ReloadSceneRoutineCurrent','RemoteReloadOrigin','DescriptorRefusal')
        Pick WeaponsState @('remoteGunOperations','remoteGunOperationSegments','remoteGunReloadWindows','descriptorAccepted',
            'descriptorLastRefusal','descriptorCollectionUnresolved','remoteGunDescriptors','remoteWeaponDescriptorHeads',
            'remoteGunVisuals','remoteSecondaryGunVisuals','remoteSecondarySamples','scratchGunSlots',
            'scratchSecondaryGunSlots','scratchChargeSlots','remoteChargeStates','secondaryFooterMisses',
            'remoteSecondarySamplesReceived','remoteSecondaryAwaitingDescriptor','remoteSecondaryCollectionMismatches',
            'remoteGunVisualsCreated','remoteGunOutOfHandFrames','remoteGunSpriteUpdates',
            'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells','remoteReloadOrigins',
            'localEquipmentRevision','descriptorResendAt','gunSwitchedThisSample') EtgMultiplayerWeaponsState
@'
    EtgMultiplayerPlugin weaponsState {get{return this;}}
    // Shadow rendering and muzzle VFX are sinks, not the hand identity under test.
    void ObservePrimary(Peer p,ushort floor){}
    void ObserveRemoteMuzzlePhases(Peer p,RemoteSecondarySample sample){}
    long remoteCasingRetiredSkips;
    bool TakeRemoteCasingLog(){return false;}
    class WaitForSeconds { public WaitForSeconds(float t){} }
    static class ProjectileWire {
        public static void WriteUInt16(byte[] b,int i,ushort v){Put(b,i,v);}
    }
    uint? overrideTick;
    void SendWeaponDescriptor(uint? tick){overrideTick=tick;}
    void Sample(ushort localEquipmentRevision,ushort secondaryGunId,ushort op,byte phase=PhaseIdle,bool active=false) {
        byte[] pkt=pose;
        bool channelReady=true,primarySampled=true,secondarySampled=true,secondaryPresent=true,
            secondarySwitchedThisSample=false;
        weaponsState.localEquipmentRevision=localEquipmentRevision;
        weaponsState.gunSwitchedThisSample=false;
        weaponsState.descriptorResendAt=Time.unscaledTime+2;
        byte phaseFlags=active?RemoteSecondarySample.PrimaryOverride:(byte)0;
        Put(pkt,28,(uint)op+100,4);pkt[WeaponFooterOffset]=ProtocolRevision;Put(pkt,WeaponFooterOffset+1,7);
        Put(pkt,WeaponPhaseOffset+1,op);pkt[WeaponPhaseOffset+3]=phaseFlags;
        pkt[WeaponSecondaryOffset]=1;pkt[WeaponSecondaryOffset+10]=phase;
        Put(pkt,WeaponSecondaryOffset+11,op);Put(pkt,WeaponMuzzleOverrideOffset,active?0x12345678u:0u,4);
'@
        Part (Member Weapons 'private void WriteWeaponFooter(') 'bool overrideActive =' ([char]10+'        }')
@'
        IngestWeaponFooter(body,pkt);
        UpdateRemoteGunVisual(body,ghosts[1]);
    }
    class Rig {
        public ushort secondaryGunId=NoRemoteGun,lastSecondaryShot;
        public bool secondaryWasFiring,secondaryFireHeld;
        public Gun secondaryGun;
    }
    Rig rig=new Rig();int drove;
    void EquipShadowGun(Rig r,ushort id,bool secondary){r.secondaryGunId=id;r.secondaryGun=id==NoRemoteGun?null:pickupWireMap.ShadowGun(id);}
    void DriveShadowGun(int s,Rig r,Gun g,ref bool firing,ref ushort last,Vector3 pos,ushort aim,Vector2 offset,byte state,byte phase,ushort op){drove++;}
    void Drive(){
        int slot=1;Vector3 ghostPos=Vector3.zero;RemoteWeaponDescriptor desc=DescriptorFor(slot);
'@
        Slice ShadowPlayer '            ushort secondaryGunId = NoRemoteGun;' 'if (rig.pc != null && rig.pc.specRigidbody != null'
@'
    }
    void Probe(){
        Check(ProtocolRevision==255&&WireProtocol.CompatibilityRevision==410&&WeaponFooterSize==42&&WeaponDescriptorSize==58,"wire");
        Check(IngestWeaponDescriptor(body,Packet(65535,1,8)),"first descriptor");Sample(65535,8,1);Drive();
        Check(rig.secondaryGunId==8&&remoteSecondaryGunVisuals.Count==1&&drove==1,"pair A");
        Check((pose[WeaponSecondaryOffset]&1)!=0&&body.remoteMuzzleOverrideAddress==0,"old reader presence + no override");
        Sample(1,9,2,PhaseReload);Drive();
        Check(drove==1&&rig.secondaryGunId==NoRemoteGun&&remoteSecondaryGunVisuals.Count==0&&requests>0,"B pose before B descriptor");
        StartRemoteReloadCasings(1,body,true,8,2);
        Check(routines.Count==0&&!CaptureCasingTrigger(shot.ownerLease,8).Active,"stale A callbacks blocked");
        Check(IngestWeaponDescriptor(body,Packet(1,102,9)),"B revision wrap");
        UpdateRemoteGunVisual(body,ghosts[1]);Drive();
        Check(rig.secondaryGunId==9&&drove==2&&remoteSecondaryGunVisuals[1].gunId==9,"B resumes");
        StartRemoteReloadCasings(1,body,true,9,2);
        Check(routines.Count==1,"B delay");
        IngestWeaponDescriptor(body,Packet(2,103,9));Drive();Finish();
        Check(shells==0&&clips==0&&drove==2,"same gun newer equipment cancels stale routine");
        Sample(2,9,3,PhaseIdle,true);Drive();
        Check(body.remoteMuzzleOverrideAddress==0x12345678u&&overrideTick==103&&drove==3,"exact tick on primary override");
        Sample(2,9,4,PhaseIdle,true);Drive();
        Check(drove==3&&remoteSecondaryGunVisuals.Count==0,"untagged mismatched tick");
        Pose(5,PhaseIdle);Drive();Check(drove==3,"old 402 pose cannot use a stale descriptor");
        Sample(2,9,6);
        Check(body.remoteGunId==7&&link.remoteGunId==0&&shot.ownerLease.owner==link,"separate connection and body");
        SpawnRemoteFireCasing(shot);
        Check(casingTriggers[1].Active&&casingTriggers[1].Body==body&&casingTriggers[1].Operation==6
            &&casingTriggers[1].Owner.owner==link&&routines.Count==1,"first remote primary");
        Finish();Check(shells==1,"delayed primary");
        Time.unscaledTime+=1;SpawnRemoteFireCasing(shot);
        remotePlayers[1]=new Peer{assignedSlot=1,originBinding=17,remoteGunId=7,remoteOperationId=6};
        Finish();Check(shells==1,"replacement slot body cannot inherit coroutine");
        remotePlayers[1]=body;Time.unscaledTime+=1;SpawnRemoteFireCasing(shot);
        Sample(2,9,7);Finish();Check(shells==1,"changed operation");
        body.originBinding++;Check(!CaptureCasingTrigger(shot.ownerLease,7).Active,"wrong binding");body.originBinding--;
        link.transportRecoveryPending=true;Check(!PlayerShotOwnerCurrent(shot.ownerLease),"connection gate");link.transportRecoveryPending=false;
        for(int pass=0;pass<2;pass++){
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++){
                Sample(2,9,7);Drive();
                if(!CaptureCasingTrigger(shot.ownerLease,7).Active||!CaptureCasingTrigger(shot.ownerLease,9).Active)
                    throw new Exception("out-of-hand");
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1){Check(bytes==0,"hands allocation");Console.WriteLine("hands iterations="+N+" allocatedBytes="+bytes);}
        }
    }
    public static int Main(){
        new EtgMultiplayerPlugin().Probe();
        Console.WriteLine("R28A hands checks="+checks+" failures="+failures);return failures;
    }
}
'@
    )
    Run-CS Hands $code @('Protocol','ReliableStream','WeaponRefactorRules')
}

function Meshes-Probe {
    $t=@(Fixture r27_b_playermeshes)
    $t[1]=$t[1].Replace('class Peer {','internal class Peer {').Replace('enum PeerHandle {','internal enum PeerHandle {')
    $p=Join-Path $PSScriptRoot CompatBeamRelayTests.cs
    Plain $p
    $f=[IO.File]::ReadAllText($p).Replace([string][char]13,'')
    $unity=(Part $f 'using System;' 'namespace EtgMultiplayer').Replace(
        'return a.x == b.x && a.y == b.y && a.z == b.z;', 'return (a-b).sqrMagnitude < 1e-10f;')
    $paths=@(
        Slice PlayerMeshes 'private const byte MsgPlayerMesh' 'private static void EnsureMeshShaderProps'
        Slice PlayerMeshes 'private byte[] RentPacketBuffer' 'private void InstallPlayerMeshHooks'
        Slice PlayerMeshes 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void LocalBeamStarted'
        Slice PlayerMeshes '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
        Slice PlayerMeshes 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private int ResolveLocalBeamGunId('
        Slice PlayerMeshes 'private static readonly FieldInfo StraightReflection' 'private static bool SpriteDefMatchesFrameUv'
        Slice PlayerMeshes 'private void OnGenericBeamDirty' 'private void ApplyPlayerMeshVisual'
        Slice PlayerMeshes 'private void RelayPlayerMeshPacket' ([char]10 + "    }" + [char]10 + "}")
        Pick ShadowPlayer @('ReleasePrimaryBeamMesh','primaryBeamMeshes','HiddenShadowPrimaryBeam',
            'hiddenShadowPrimaryBeams','shadowDeadBeamsScratch','RestoreShadowPrimaryBeam')
        Slice PlayerShotLease 'internal sealed class PlayerShotOwnerLease' 'private static bool IsCompletePlayerShotPacket'
        Slice PlayerShotLease 'private Peer PlayerShotPeer' 'private bool TryPlayerShotOwner(byte[]'
        Slice PlayerShotLease 'private bool TryPlayerShotOwner(int slot' 'private void ForceRetirePlayerShotSlot'
        Slice PlayerShots 'private static ulong PlayerShotKey' 'private static bool TryGunShotModule'
        Part $f 'private sealed class NetworkProjectile' 'private sealed class PlayerShotOwnerLease'
        Part $f 'private static byte[] MakeRawGenericBeamPacket' 'private static int totalChecks'
    ) -join [Environment]::NewLine
    $code=@(
        $unity.Replace('public void MarkDynamic()',$t[0])
        (Part $t[1] 'namespace EtgMultiplayer {' '    static byte[] Fragment(').Replace('/*PATHS*/',$paths)
@'
    void BroadcastWorldPacket(byte[] packet){throw new Exception("unexpected broadcast");}
    static int Main() {
        bytes=GC.GetAllocatedBytesForCurrentThread;
        bytes();
        new EtgMultiplayerPlugin().Discovery();
        Console.WriteLine("R28A meshes checks="+checks+" failures="+failures);
        return failures;
    }
}
}
'@
    )
    Run-CS Meshes $code @('PacketSlice','CompatBeamRelay')
}

function Reflections-Probe {
    $f=Fixture plan_2130_reflection_watermark
    $head=Part $f 'using System;' '        bool SendProjectileReflectionResult('
    $head=$head -replace '(?m)^ +(?:class ClientReflectionPending|bool HasPendingClientReflectionFor|void AbortClientReflectionPrediction|Projectile ReflectionProjectileOf|void ApplyProjectileVisual).*$', ''
    $head=$head.Replace('class NativeReflectionCallerScope {}','class NativeReflectionCallerScope { public bool clientDeferred=true, immediate=true; public NativeReflectionDeferredCall deferred=new NativeReflectionDeferredCall(); }')
    $head=$head.Replace('new object(), nativeReflectionCaller;', 'new object(); NativeReflectionCallerScope nativeReflectionCaller;')
    $head=$head.Replace('class ReflectionTransportPeer {','class ReflectionTransportPeer { public Queue<ProjectileReflectionLease> grantRetries=new Queue<ProjectileReflectionLease>();')
    $head=$head.Replace('throw new Exception("unexpected destroy");','destroyed++;')
    $head=$head.Replace('public void UpdateCollisionMask(){}','public bool IsReflectedBySword; public int refresh; public void UpdateCollisionMask(){refresh++;}')
    $head=$head.Replace('public bool enabled=true;', 'public bool enabled=true;public void Reinitialize(){}')
    $head=$head.Replace('public static float unscaledTime;', 'public static float unscaledTime,unscaledDeltaTime=0.016f;')
    $head=$head.Replace('a=new ProjectileReflectionActor();return actor==null;', 'a=actor==null?new ProjectileReflectionActor():new ProjectileReflectionActor(ProjectileReflectionActorKind.Player,0,reflectionTransportPeers[1].delivery.Route.Local);return true;')
    $head=$head.Replace('static class Mathf {',@'
    static class Mathf {
        public static float Exp(float x){return (float)Math.Exp(x);}
        public static float Min(float a,float b){return Math.Min(a,b);}
        public static float Sin(float x){return (float)Math.Sin(x);}
        public static float Cos(float x){return (float)Math.Cos(x);}
'@)
    $head=$head.Replace('public struct Vector2 {',@'
    public struct Vector2 {
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
        public static Vector2 operator *(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}
'@)
    $code=@(
        'using PeerHandle = System.Int32;'
        $motion=(Unit ProjectileMotion).Members | Where-Object {$_.Identifier.ValueText -ceq 'ProjectileMotionHistory'}
        $head.Replace('/*MOTION*/',$motion.ToString())
        Pick ProjectileReflectionNative @('NativeReflectionMetrics','nativeReflectionMetrics','NativeReflectionSnapshot','NativeReflectionCall','NativeReflectionQuarantine',
            'HostProjectileReflection','AdoptedReflectionResult','HostReflectionCurrent','HostReflectionObjectCurrent',
            'EnsureHostProjectileReflection','RetireHostProjectileReflection','ClearHostProjectileReflections',
            'SuspendNativeReflection','ResumeNativeReflection','NativeReflectionQuarantined',
            'FindNativeReflectionQuarantine','QuarantineNativeReflection','QuarantineUnsettledNativeReflection',
            'StopNativeReflectionObject','ReflectionHash','ReflectionReferenceHash','ReflectionFloatHash',
            'CaptureNativeReflection','CaptureNativeReflectionFrame','SetProjectileBlackBullet',
            'ApplyReflectionObservation','ReproduceGrantedClientReflection','FinishProjectileReflection',
            'FindAdoptedReflectionResult','HandleProjectileReflectionApplied','ReleaseLeaseLifetime','CaptureLeaseBirth',
            'InvalidateLeaseBirth','MarkLeaseTopologyDirty','RememberClientReflectionProjection',
            'RememberedClientReflectionProjection','ForgetClientReflectionBirth','NativeReflectionSpawn',
            'ProjectileReflectionSpawnPrefix','ProjectileReflectionSpawnObserveFinalizer','ProjectileReflectionSpawnFinalizer',
            'ClientReflectionPending','clientReflectionPending','clientReflectionResultTrace','clientReflectionReplaying','clientReflectionReplayInProgress','ForwardClientReflectionRequest','ReflectionLeasePeer',
            'HandleProjectileReflectionRequest','ReflectionProjectileOf','TrySendHostReflectionAborted',
            'TrySendPendingProjectileReflectionGrant','SendProjectileReflectionGrant','RetryHostProjectileReflectionGrants',
            'HandleProjectileReflectionGrant','ApplyGrantedClientReflection','RestoreGrantedClientReflection',
            'CaptureGrantedClientReflection','ForgetClientReflectionReport','PruneClientReflectionReports',
            'AbortClientReflectionPrediction','HasPendingClientReflectionFor','TickClientReflectionPrediction',
            'SendProjectileReflectionResult','RememberClientReflectionResultTrace','HandleProjectileReflectionResult',
            'HandleInboundProjectileReflectionClient','HandleInboundProjectileReflectionAuthority','HandleProjectileReflectionReleased')
        Pick Projectiles @('RemoteProjectileCollision','RemoteProjectileExplosion','ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile',
            'IsProjectileSampleNewer','ApplyProjectilePlayerCollision','RemoteProjectileExpirySeconds','HostProjectileKeepaliveSeconds')
        Pick ProjectileReflectionTransport @('ReleaseLeaseChannel','ReflectionTransportDue','ReflectionTransportInbound',
            'ReflectionTransportTickBudget','PeekProjectileReflectionMessage','ConsumeProjectileReflectionMessage',
            'ArbitrateProjectileReflectionRequest','QueueProjectileReflectionMessage')
        Part $f '        ProjectileReflectionGrant Release(' '        ProjectileReflectionReplicaState NextSnapshot('
        Slice Projectiles 'private void ApplyProjectileVisual(' 'ApplyMeduziProjectileVisual(state.id, projectile);'
        '}'
@'
    class NativeReflectionDeferredCall {public bool waiting;}
    class PlayerController {public Health healthHaver=new Health();}
    class Health {public bool IsDead;}
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    enum CollisionLayer {PlayerHitBox}
    static class CollisionMask {public static int LayerToMask(CollisionLayer l){return 1;}}
    int executes,destroyed,ignored,converges;
    bool suppressed,reflectionTransportGrantDispatch;
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p,int value){ignored++;}
    bool IsPredictedTileBlocked(Vector2 position){return false;}
    void BeginClientReflectionConvergence(NetworkProjectile state,Projectile p,ClientReflectionPredictionState pred){converges++;}
    bool ExecuteGrantedClientReflection(ClientReflectionPending pending) {
        executes++; suppressed=ProjectileReflectionAgunimNative.SuppressPredictedAudio;
        pending.projectile.damage+=1; pending.consumed=true; pending.bodyCompleted=true;
        return true;
    }
    ProjectileReflectionMessage lastGrant;
    bool HandleInboundProjectileReflection(ReflectionTransportPeer peer,ProjectileReflectionMessage m){
        if(m.Kind==ProjectileReflectionMessageKind.Grant)lastGrant=m;
        return hosting?HandleInboundProjectileReflectionAuthority(peer,m):HandleInboundProjectileReflectionClient(peer,m);
    }
    int Drain(ReflectionTransportPeer peer) {
        Instance=this;
        object inboundProjectileReflectionAuthority=this,inboundProjectileReflectionGrant=this;
        var budget=new ReflectionTransportTickBudget();
'@
        Slice ProjectileReflectionTransport 'ReflectionTransportInbound inbound;' 'now = Time.unscaledTime;'
@'
        return budget.consumed;
    }
    readonly List<uint> removed=new List<uint>();
    readonly List<NetworkProjectile> live=new List<NetworkProjectile>();
    void Stopped(float now) {
        live.Clear();removed.Clear();
        foreach(var entry in hostProjectiles) {
            Projectile projectile=entry.Value.projectile;
'@
        Slice Projectiles 'if (!projectile.specRigidbody.enabled)' 'ReadHostProjectile(entry.Value);'
@'
        }
    }
    static int checks,failures;
    static void Check(bool ok,string name){checks++;if(!ok){failures++;Console.Error.WriteLine("FAIL "+name);}}
    static void Deliver(ReflectionTransportPeer a,ReflectionTransportPeer b) {
        a.delivery.Flush(Time.unscaledTime,delegate(byte[] bytes) {
            byte[] ack;
            return b.delivery.Receive(bytes,a.delivery.Route.Local,out ack);
        },8);
    }
    HostProjectileReflection Create(uint id) {
        Instance=this;
        var p=new Projectile {collidesWithPlayer=true,damage=5};
        hostProjectileIds.Add(p,id);hostProjectiles.Add(id,new NetworkProjectile{id=id,projectile=p});
        return EnsureHostProjectileReflection(p);
    }
    NetworkProjectile Ask(HostProjectileReflection e) {
        Instance=this;
        var p=new Projectile {collidesWithPlayer=true};
        var state=new NetworkProjectile{id=e.id,projectile=p,flags=2,reflectionLeaseChannel=reflectionTransportPeers[1].delivery,
            reflectionLease=new ProjectileReflectionLeaseLookup(e.id,0UL,ProjectileReflectionLeaseStatus.Available,
                e.authority.CurrentLease,e.authority.Holder)};
        remoteProjectiles[e.id]=state;remoteProjectileIds[p]=e.id;
        nativeReflectionCaller=new NativeReflectionCallerScope();
        Check(ForwardClientReflectionRequest(p,new GameActor(),false,1,1,1,0),"forward");
        nativeReflectionCaller=null;
        return state;
    }
    void Run(){
        Time.unscaledTime=1;
        var local=new ProjectileReflectionParticipant(0,incarnation,12);
        var remote=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
        var route=new ProjectileReflectionDeliveryRoute(wireSessionId,branch,incarnation,1,Guid.NewGuid(),local,remote);
        var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false,wireSessionId=this.wireSessionId,branch=this.branch,incarnation=remote.Incarnation};
        var hp=reflectionTransportPeers[1]=new ReflectionTransportPeer { delivery=new ProjectileReflectionMessageDelivery(route) };
        var cp=c.reflectionTransportPeers[1]=new ReflectionTransportPeer { delivery=new ProjectileReflectionMessageDelivery(route.Reverse()) };
        var gone=Create(8);c.Ask(gone);
        var entry=Create(9);
        var state=c.Ask(entry);var p=state.projectile;
        Instance=this;RetireHostProjectileReflection(gone.projectile);hostProjectiles.Remove(8);hostProjectileIds.Remove(gone.projectile);
        Deliver(cp,hp);
        Check(Drain(hp)==2&&hp.delivery.InboxCount==0&&nativeReflectionMetrics.hostReflectionRequestStale==1,"removed projectile cannot block live request");
        Check(hp.delivery.OutboxCount==2&&nativeReflectionMetrics.hostReflectionGrantsSent==1&&entry.authority.Phase==ProjectileReflectionPhase.AwaitingApplication
            && !entry.endpoint.CanSimulate && !entry.projectile.specRigidbody.enabled,"stopped; aborted + grant queued");
        Stopped(1);Check(live.Count==1&&removed.Count==0,"first stopped update");
        Stopped(1.016f);Check(live.Count==0&&removed.Count==0,"no per-frame force");
        Stopped(1.42f);Check(live.Count==1&&removed.Count==0,"stopped keepalive");
        state.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Hitstop;
        state.reflectionPrediction.FeedbackPlayedMask=1;
        state.reflectionPrediction.TimeoutUnscaledTime=1.24f;
        state.reflectionPrediction.HitstopEndUnscaledTime=1.06f;
        c.ApplyProjectileVisual(state);
        Check(c.TickClientReflectionPrediction(state,p,1.02f,0.02f)&&!p.collidesWithPlayer&&p.refresh==1&&c.ignored==0,"hitstop");
        c.ApplyProjectileVisual(state);
        Check(c.TickClientReflectionPrediction(state,p,1.10f,0.02f)&&!p.collidesWithPlayer&&p.refresh==1
            &&state.reflectionPrediction.Phase==ClientReflectionPredictionPhase.Flying,"flying");
        c.ApplyProjectileVisual(state);
        Check(!p.collidesWithPlayer&&c.ignored==0,"old flags cannot undo predicted mask");
        Time.unscaledTime=1.6f;
        Check(!c.TickClientReflectionPrediction(state,p,1.6f,0.02f)&&p.collidesWithPlayer&&p.refresh==2
            &&!state.reflectionPrediction.Active&&c.HasPendingClientReflectionFor(9,entry.inProgress.ExpectedLease.Version),"visual timeout only");
        c.PruneClientReflectionReports(1.6f,false);
        Check(c.clientReflectionPending.Count==2&&c.executes==0&&!entry.endpoint.CanSimulate,"no unilateral resume");
        Deliver(hp,cp);
        Check(c.Drain(cp)==2&&c.executes==1&&c.nativeReflectionMetrics.clientReflectionApplied==1&&c.nativeReflectionMetrics.clientReflectionReported==1
            &&c.suppressed&&c.converges==0&&c.clientReflectionPending.Count==1,"delayed grant applied once; stale aborted");
        Check(!c.HandleProjectileReflectionGrant(cp,c.lastGrant)&&c.executes==1,"duplicate ignored");
        Deliver(cp,hp);
        Check(Drain(hp)==1&&entry.endpoint.CanSimulate&&entry.authority.Phase==ProjectileReflectionPhase.Stable
            &&entry.projectile.specRigidbody.enabled&&entry.projectile.damage==6&&nativeReflectionMetrics.hostReflectionResultsSent==1,"sole host resume after adoption");
        int before=hp.delivery.OutboxCount;
        var versions=new Dictionary<uint,ulong>();
        PublishProjectileReflectionSnapshots(hp.delivery,versions);
        PublishProjectileReflectionSnapshots(hp.delivery,versions);
        Check(versions.Count==1&&reflectionSnapshotsPublished==1&&hp.delivery.OutboxCount==before+1,"publish once");
        Deliver(hp,cp);
        Check(c.Drain(cp)==2&&c.nativeReflectionMetrics.clientReflectionConfirmed==1&&state.reflection!=null,"confirmation and snapshot");
        state.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Converging;
        p.collidesWithPlayer=false;c.ApplyProjectileVisual(state);Check(p.collidesWithPlayer,"converging uses authority");
        state.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Flying;
        c.ApplyProjectileVisual(state);Check(!p.collidesWithPlayer,"snapshot + flying");
        c.AbortClientReflectionPrediction(state,"exit");Check(p.collidesWithPlayer,"explicit exit");
        c.remoteProjectiles.Remove(9);cp.pendingReflections.Add(9,state.reflection);
        var wait=Create(10);c.Ask(wait);
        Time.unscaledTime=2; Deliver(cp,hp);
        Check(Drain(hp)==1&&!wait.endpoint.CanSimulate,"second transaction");
        for(int pass=0;pass<2;pass++){
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++){
                PublishProjectileReflectionSnapshots(hp.delivery,versions);
                RetryHostProjectileReflectionGrants(hp);
                c.ApplyPendingProjectileReflectionSnapshots(cp);
                c.ApplyProjectilePlayerCollision(state,p);
                Stopped(2.1f);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1){Check(bytes==0,"reflection allocation");Console.WriteLine("reflections iterations=8192 allocatedBytes="+bytes);}
        }
        Check(cp.pendingReflections.Count==1&&reflectionSnapshotsPublished==1&&reflectionSnapshotSources.Count==1,"metadata retry; idle publication");
        Time.unscaledTime=12.1f; Deliver(hp,cp);
        Check(c.Drain(cp)==1&&c.executes==1,"expired before first prune: no replay");
        Stopped(12.1f);
        Check(removed.Count==1&&removed[0]==10&&!wait.endpoint.CanSimulate,"expired stopped object selected for removal");
        RetireHostProjectileReflection(wait.projectile);
        Check(destroyed==1&&wait.authority.StateOf(wait.inProgress)==TxnState.Indeterminate
            && !wait.projectile.specRigidbody.enabled,"expired handoff retired; not resumed");
        c.PruneClientReflectionReports(12.1f,false);
        Check(!c.HasPendingClientReflectionFor(10,wait.inProgress.ExpectedLease.Version),"request bounded");
        RetireHostProjectileReflection(entry.projectile);
        Check(versions.Count==0&&reflectionSnapshotSources.Count==0,"published source retired");
    }
    void Pressure(){
        Time.unscaledTime=22;
        var local=new ProjectileReflectionParticipant(0,incarnation,12);
        var remote=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
        var route=new ProjectileReflectionDeliveryRoute(wireSessionId,branch,incarnation,1,Guid.NewGuid(),local,remote);
        var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false,wireSessionId=this.wireSessionId,branch=this.branch,incarnation=remote.Incarnation};
        var hp=reflectionTransportPeers[1]=new ReflectionTransportPeer {delivery=new ProjectileReflectionMessageDelivery(route)};
        var cp=c.reflectionTransportPeers[1]=new ReflectionTransportPeer {delivery=new ProjectileReflectionMessageDelivery(route.Reverse())};
        int window=ProjectileReflectionDeliveryChannel.Window;
        var first=new Dictionary<uint,ulong>();var second=new Dictionary<uint,ulong>();
        var other=new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(wireSessionId,branch,
            incarnation,1,Guid.NewGuid(),local,new ProjectileReflectionParticipant(2,Guid.NewGuid(),13)));
        for(uint i=100;i<=100+window;i++) {
            var e=Create(i);
            var grant=Release(e,local,1);
            Check(e.endpoint.TryBeginExecution(grant),"local begin");
            ResumeNativeReflection(e);
            FinishProjectileReflection(new NativeReflectionCall {entry=e,grant=grant},true);
        }
        PublishProjectileReflectionSnapshots(other,second);
        Check(second.Count==4,"per-peer publication budget");
        for(int n=0;n<window;n+=4)PublishProjectileReflectionSnapshots(hp.delivery,first);
        Check(first.Count==window&&hp.delivery.OutboxCount==window&&second.Count==4,"independent streams");
        var held=Create(200);c.Ask(held);Deliver(cp,hp);
        Check(Drain(hp)==1&&held.pendingGrant!=null&&hp.grantRetries.Count==1,"grant backpressure");
        for(int pass=0;pass<2;pass++){
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++){
                PublishProjectileReflectionSnapshots(hp.delivery,first);
                RetryHostProjectileReflectionGrants(hp);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1){Check(bytes==0,"full window allocation");Console.WriteLine("full-window iterations=8192 allocatedBytes="+bytes);}
        }
        Check(hp.delivery.Flush(22.1f,delegate(byte[] data){
            byte[] ack,unused;
            return cp.delivery.Receive(data,local,out ack)&&ack!=null&&hp.delivery.Receive(ack,remote,out unused);
        },2)==2,"two acknowledgments");
        RetryHostProjectileReflectionGrants(hp);
        PublishProjectileReflectionSnapshots(hp.delivery,first);
        Check(hp.grantRetries.Count==0&&held.pendingGrant==null&&nativeReflectionMetrics.hostReflectionGrantsSent==1&&first.Count==window+1,
            "pending grant and dirty snapshots resumed");
        uint retired=0;foreach(uint id in second.Keys){retired=id;break;}
        RetireHostProjectileReflection(hostProjectiles[retired].projectile);
        Check(first.Count==window&&second.Count==3,"retire during partial publication");
    }
    static int Main(){
        new EtgMultiplayerPlugin().Run();
        new EtgMultiplayerPlugin().Pressure();
        Console.WriteLine("R28A reflections checks="+checks+" failures="+failures);
        return failures;
    }
} }
'@
        foreach($u in 'Protocol','ReliableStream','ProjectileReflectionHandoff','ProjectileReflectionDelivery',
            'ProjectileReflectionMessages','ProjectileReflectionObservation','ProjectileReflectionState',
            'ProjectileReflectionReplicaState','ProjectileReflectionReplicas','ProjectileReflectionAgunim',
            'ProjectileReflectionLeaseDiscovery'){(Unit $u).ToString()}
    )
    Run-CS Reflections $code
}

$scratch=Join-Path $PSScriptRoot ('.r28a-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    Session-Probe
    Hands-Probe
    Meshes-Probe
    Reflections-Probe
    Write-Output 'R28A PASS failures=0 warm=8192 allocatedBytes=0 wire=255 compat=410 nativeUnityExecution=false network=false'
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $scratch
    if ((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created) {throw 'Scratch changed'}
    foreach ($file in Get-ChildItem -LiteralPath $scratch -Force) {
        if ($file.Name -notmatch '^(Session|Hands|Reflections|Meshes)\.(cs|exe)$') {throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
