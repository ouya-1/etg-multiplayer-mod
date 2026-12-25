#requires -Version 7.0
# Offline projections, not Unity/Mono samples. Reuse only the C# literals of
# prior fixtures; no Invoke-Expression, test edits, game assets or sockets.
function UnitPath($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $name" }
    $found[0].FullName
}
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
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
            & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain $name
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
    $inputs = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '..') -File -Recurse -Filter "test_$name.ps1")
    if ($inputs.Count -ne 1) { throw "Expected exactly one migrated fixture: test_$name.ps1" }
    $path=$inputs[0].FullName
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
    $container=(Unit $name).DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class}
    $seen=[Collections.Generic.HashSet[int]]::new()
    foreach($id in $names) {
        $nodes=@($container.Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or $_.Declaration.Variables.Identifier.ValueText -ccontains $id
        })
        if (!$nodes.Count) {throw "Missing $name.$id"}
        foreach($n in $nodes){if($seen.Add($n.SpanStart)){$n.ToString()}}
    }
}
function Run-CS($name,$body,[string[]]$paths=@()) {
    $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $cs=Join-Path $scratch "$name.cs"
    $exe=Join-Path $scratch "$name.exe"
    $extra=@(foreach($path in $paths){Plain $path; $path})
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
    . (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') $src
    . (Join-Path $PSScriptRoot '../../support/t3/Session/R26A.ps1')
    $r26Inputs += Get-T3Path UdpConnectTarget
    $code=@(
        $f[0]
        $r26Guid
        $f[1]
        $r26Namespace
        ('internal static class AuthoredAudioDeliverySender {' + (Get-T3Members AuthoredAudioDelivery Capacity AuthoredAudioDeliverySender) + '}')
        'public partial class EtgMultiplayerPlugin {'
        $r26Members
        Get-T3Members SessionAuthorityAccess 'retiredProjectileOrigins retiredProjectileOrder retiredProjectileWire retiredProjectileEpoch'
        $f[2]
        $r26Assignment
        ($f[3].Replace('var b=new byte[8];ReconnectWrite','encodes++;var b=new byte[8];ReconnectWrite') -replace '(?s)SendResult TrySendWorldPacketToPeer\(byte\[\] p,PeerHandle h\)\{.*?return SendResult\.Sent;\s*\}', '')
        Slice PickupState 'state.damageCooldown = Mathf.Max(0f, active.CurrentDamageCooldown);' 'state.roomCooldown = Math.Max(0, active.CurrentRoomCooldown);'
        $f[4]
        Slice PickupState 'active.CurrentDamageCooldown = state.damageCooldown;' 'active.CurrentRoomCooldown = state.roomCooldown;'
        $f[5]
        $r26Restore
        $r26Timer
        $f[6].Replace('R26A','R28A')
        $r26Answers
        $r26Damage
        '}'
        Part $f[7] 'static Mod Fresh(' 'static void Damage('
        Part $f[7] 'byte[] AckFor(' 'public static int Main('
@'
        static int encodes;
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
            ClientJournalRestore receipt;Check(c.clientJournalRestores.TryGetValue(player,out receipt),"installed receipt");var j=c.pendingClientJournal;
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
            c.SetWalletRestored(false);deny("lost install");c.SetWalletRestored(true);
            j.damageApplied++;deny("changed payload");j.damageApplied--;
            c.clientRecoveryProgress.StageHandshake(old);
            if(retry)c.clientRecoveryProgress.RejectJournalReceipt();
            c.TickReady();
            ClientJournalRestore current;
            Check(c.clientRecoveryApplied&&c.ClientJournalRestoreCommitted(j)&&receipt.binding==12
                &&receipt.floor==floor+1&&c.clientJournalRestores.TryGetValue(player,out current)&&receipt==current,"joint lease");
            Check(c.NoPendingAck()&&c.clientRecoveryHandshake.nonce!=nonce
                &&!c.ClientRecoveryHandshakeMatches(old,c.manualPeer)&&!c.TryRebindClientJournal(j),"one nonce");
            Check(!c.incomeBaselineInstalled&&!c.liveCoinsInstalled&&c.nativeInstalls==1&&player.warps==1,"no replay or synthetic baseline");
            int before=encodes;
            // Independent between-send frames, not the actual serialization boundary.
            Warm("between handshake sends",delegate{c.clientRecoveryProgress.RequestHandshake();c.clientRecoveryProgress.TakeHandshakeRetry(0f);c.TickReady();});
            Check(encodes==before,"hot tick serialized");
            var fresh=c.AckFor(c.handshake);
            j.damageApplied++;
            Check(!c.ClientRecoveryHandshakeMatches(fresh,c.manualPeer),"payload changed before ACK");
            c.handshake=null;c.clientRecoveryProgress.RequestHandshake();c.TickReady();
            Check(c.handshake==null&&encodes>before,"payload changed before send");
            j.damageApplied--;c.clientRecoveryProgress.RequestHandshake();c.TickReady();
            Check(c.handshake!=null&&c.ClientRecoveryHandshakeMatches(c.AckFor(c.handshake),c.manualPeer),"renewed send");
        }
        static void LastCredit(){
            var h=Host();Time.unscaledTime=1;
            var key=new PeerHandle{id=2};var link=h.peers[key];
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
            try {
                Check(Revision==255,"wire");
                Admission();LastCredit();var file=Save();Reconnect(file);Combined(file,false);Combined(file,true);
                Console.WriteLine("R28A session checks="+checks+" failures=0");return 0;
            } catch(Exception ex) {
                Console.Error.WriteLine("R28A session checks="+checks+" failures=1 "+ex);
                return 1;
            }
        }
    }
}
'@
    )
    Run-CS Session $code $r26Inputs
}

function OwnerLease {
    Pick BigShotgun @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime','PlayerShotPeer',
        'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','ShotLeasePort')
    $portNames=@('p','PlayerShotLeasePort','Started','Session','Epoch','Lifetime','Client','Host','Floor','Slot','Blocked','PeerAt','Find')
    $rules=@('PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
    'internal struct PlayerShotLeasePort {'
    $port=(Unit BigShotgun).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotLeasePort' }
    $port.Members | Where-Object { $_.Identifier.ValueText -cin $portNames -or $_.Declaration.Variables.Identifier.ValueText -ccontains 'p' } | ForEach-Object { $_.ToString() }
    '} static class PlayerShotLeasePolicy {'
    (Pick PlayerShotLease $rules PlayerShotLeasePolicy) -creplace '\bLease\b','PlayerShotOwnerLease' -creplace '\bPort\b','PlayerShotLeasePort'
    '}'
}

function Hands-Probe {
    $f=Fixture r26_b_weapons
    $head=(Part $f 'using System;' '    void SpawnRemoteFireCasing(')
    # Nested engine substitutes appear in the signatures of internal weapon types.
    $head=$head -replace '(?m)^    (class|struct) ', '    internal $1 '
    $head=$head.Replace('void RequestWeaponDescriptor(Peer p){}','int requests;void RequestWeaponDescriptor(Peer p){requests++;}')
    $head=$head.Replace('float RemoteGunClipFps(', 'static float RemoteGunClipFps(').Replace('void SpawnRemoteReloadClip(', 'static void SpawnRemoteReloadClip(').Replace('int shells,clips;', 'int shells; static int clips;').Replace('float shellX,clipX;', 'float shellX; static float clipX;')
    # Only the legacy fixture's cleanup sinks used the flattened weapons state.
    $head=$head -creplace '(remoteChargeStates|remoteGunVisuals|remoteSecondaryGunVisuals)\.Remove\(s\)', 'weaponsState.$1.Remove(s)'
    $head=$head.Replace('static class Mathf {','static class Mathf { public static float Min(float a,float b){return Math.Min(a,b);}')
    $head=$head.Replace('public ushort template=7;', 'public ushort template=7; public Vector3 position; public float angle;')
    $head=$head.Replace('public bool shell;', 'public bool shell,derivedVisual;')
    $head=$head.Replace('public GameObject shellCasing=', 'public float AdjustedReloadTime=1f; public GameObject shellCasing=')
    $head=$head.Replace('public string reloadAnimation,emptyReloadAnimation;',
        'public string reloadAnimation,emptyReloadAnimation,shootAnimation; public int shellsToLaunchOnFire=1,shellCasingOnFireFrameDelay=1;')
    $code=@(
        $head
        Part $f 'readonly byte[] pose=' '    EtgMultiplayerPlugin(){'
        Part $f '    EtgMultiplayerPlugin(){' '    void SharedShots(){'
        Pick Identity 'ProtocolRevision' ParticipantIdentityFlow
        Pick Mod @('Magic','PacketSize','MsgWeaponDescriptor','MsgWeaponDescriptorRequest','MaxPeers')
        Pick Session 'PeerTimeout'
        Pick World 'IsWorldSessionEnvelopeReady'
        Pick Blanks 'FindPeerBySlot'
        OwnerLease
        Pick PlayerShots @('RemoteCasingTrigger','CaptureCasingTrigger','CasingTriggerCurrent','RemoteCasingWorldPosition',
            'SpawnRemoteFireCasing','RemoteCasingRoutine','RemoteCasingVolleyRadiusSqr','RemoteCasingVolleyWindow',
            'CasingHands','casingTriggers','lastCasingTime','lastCasingPosition','remoteCasingVolleys','remoteCasingsSpawned')
        Pick Weapons @('NoRemoteGun','PhaseIdle','PhaseFire','PhaseReload','PhaseCharge','PhaseThrownOut','WeaponDescriptorSize',
            'WeaponDescriptorKindGun',
            'WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset',
            'WeaponMuzzleOverrideOffset','WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset',
            'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','HandOffsetScale','SlashLatchSeconds',
            'WeaponFooterValid','IngestWeaponFooter','RemoteGunFireSampleWindow','RemoteAimFlipDebounceSeconds',
            'RemoteReloadLogLimit','RemoteReloadLogSeconds','weaponsState','DescriptorRefusal')
        Pick PlayerMeshes @('FromWireGunId','RemoteWeaponDescriptor','RemoteSecondarySample','ReadQuantised','CollectionHash','SameWeaponIdentity',
            'WeaponOwnerForSlot','WeaponDescriptorOriginCurrent','IngestWeaponDescriptor','PeerForSlot','DescriptorFor','SendWeaponDescriptor')
        'internal struct WeaponDescriptorPort {'
        Pick PlayerMeshes @('owner','WeaponDescriptorPort','Magic','MsgWeaponDescriptor','HandOffsetScale','WireSession','Epoch',
            'FromWireGunId','OriginCurrent','ResolveGun','ResolveForm','ResolveAtlas') WeaponDescriptorPort
        '} static class WeaponDescriptorFlow {'
        (Pick WeaponDescriptorWire @('ReadQuantised','CollectionHash','SameWeaponIdentity','SameWeaponSample','IngestWeaponDescriptor') WeaponDescriptorFlow) -creplace '\bPort\b','WeaponDescriptorPort' -creplace '\bPlugin\b','EtgMultiplayerPlugin'
        '}'
        Pick BigShotgun @('RemoteGunOperation','RemoteReloadOrigin','RemoteGunPlaybackHost','RemotePlayback',
            'IngestRemoteGunOperation','LatchRemoteGunShot','RemoteGunShotSeen','ConsumeRemoteGunOperation','StartRemoteReloadCasings','TakeRemoteReloadLog')
        Pick WeaponReloadScene 'ReloadSceneRoutineCurrent'
        'static class RemoteGunOperationPlayback {'
        (Pick WeaponRemoteOperation @('IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload',
            'ResolveRemoteGunFire','LatchRemoteGunShot','RemoteGunShotSeen','ConsumeRemoteGunOperation','RemoteGunReloadDuration','MirrorGun','BrakeAngle180',
            'StartRemoteReloadCasings','RemoteReloadRoutineCurrent','RemoteReloadCasingRoutine','RemoteReloadContext','TakeRemoteReloadLog') RemoteGunOperationPlayback) -creplace '\bHost\b','RemoteGunPlaybackHost'
        '}'
        Pick ShooterContactCue @('RemoteGunVisual','GunVisualResource')
        'internal struct RemoteWeaponVisualPort {'
        Pick ShooterContactCue @('owner','RemoteWeaponVisualPort','FirePhase','ChargePhase','FlipDebounce','State','DescriptorFor','EnvelopeReady','RequestDescriptor','ConsumeOperation','LogRemoteGun') RemoteWeaponVisualPort
        '}'
        $visual=Pick WeaponRemoteVisual @('UpdateRemoteGunVisual','UpdateRemotePrimaryGunVisual','UpdateRemoteSecondaryGunVisual') RemoteWeaponVisualRuntime
        $visual -creplace '\bPort\b','RemoteWeaponVisualPort' -creplace 'port\.Presentation\.OriginCurrent','WeaponDescriptorOriginCurrent' -creplace 'port\.Presentation\.Log','LogBoth' -creplace 'gunPresentation\.Retire\(port\.Presentation, ','RetireRemoteGunPresentation(' -creplace 'gunPresentation\.Tick\(port\.Presentation, slot, peer, descriptor, visual,\s*weaponsState\.gunVisualResources, RemoteWeaponVisualPort.FirePhase, RemoteWeaponVisualPort.CapturedFire\);','TickRemoteGunPresentation(slot,peer,descriptor,visual);' -creplace '(?<!UpdateRemote(?:Primary|Secondary)GunVisual)\(port, ', '('
        'void UpdateRemoteGunVisual(Peer peer,GameObject ghost){UpdateRemoteGunVisual(new RemoteWeaponVisualPort(this),peer,ghost);}'
        'internal sealed class EtgMultiplayerWeaponsState {'
        Pick WeaponsState @('remoteGunOperations','remoteGunOperationSegments','remoteGunReloadWindows','descriptorAccepted',
            'descriptorLastRefusal','descriptorCollectionUnresolved','descriptorDrawnFromHash','remoteGunDescriptors','remoteWeaponDescriptorHeads',
            'remoteGunVisuals','remoteSecondaryGunVisuals','remoteSecondarySamples','scratchGunSlots',
            'scratchSecondaryGunSlots','scratchChargeSlots','remoteChargeStates','secondaryFooterMisses',
            'remoteSecondarySamplesReceived','remoteSecondaryAwaitingDescriptor','remoteSecondaryCollectionMismatches',
            'remoteGunVisualsCreated','remoteGunOutOfHandFrames','remoteGunSpriteUpdates','gunVisualResources','descriptorGated','descriptorStale',
            'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells','remoteReloadOrigins',
            'gunSwitchedThisSample','operationReplay','publication','WeaponDescriptorPublicationCore','localEquipmentRevision',
            'DescriptorDue','PublishDescriptor','AdvanceEquipmentRevision','RefuseDescriptor','descriptorRefusals',
            'DescriptorRefusalCore','RefuseReceivedHash','RefuseReceivedCollection','RefusePrimaryDrawHash',
            'RefusePrimaryDrawCollection','RefuseSecondaryDrawHash') EtgMultiplayerWeaponsState
        '} internal sealed class WeaponOperationReplayCore {'
        Pick WeaponOperationReplayCore @('remoteGunOperationResets','remoteGunVfxReplay','weaponFailureLogAt','CancelSkips',
            'RecordOperationReset','RecordReloadCancelSkip','Replay','FailureLogAt','RecordFailureLog') WeaponOperationReplayCore
        '}'
@'
    // Shadow rendering and muzzle VFX are sinks, not the hand identity under test.
    void ObservePrimary(Peer p,ushort floor){}
    void ObserveRemoteMuzzlePhases(Peer p,RemoteSecondarySample sample){}
    long remoteCasingRetiredSkips;
    bool TakeRemoteCasingLog(){return false;}
    class WaitForSeconds { public WaitForSeconds(float t){} }
    static class ProjectileWire {
        public static void WriteUInt16(byte[] b,int i,ushort v){Put(b,i,v);}
        public static void WriteUInt32(byte[] b,int i,uint v){Put(b,i,v,4);}
    }
    ushort equippedSecondary;
    uint? overrideTick;
    // The native gun and transport are doubles; the real publication core stamps the tick and deadline.
    void BuildWeaponDescriptor(byte[] pkt){Array.Copy(Packet(weaponsState.localEquipmentRevision,0,equippedSecondary),pkt,pkt.Length);}
    bool BroadcastDescriptor(byte[] pkt){overrideTick=BitConverter.ToUInt32(pkt,28);return true;}
    void LogDescriptor(string message){throw new Exception(message);}
    void LogDescriptorFailure(Exception error){throw error;}
    void Sample(ushort localEquipmentRevision,ushort secondaryGunId,ushort op,byte phase=PhaseIdle,bool active=false) {
        byte[] pkt=pose;
        bool channelReady=true,primarySampled=true,secondarySampled=true,secondaryPresent=true,
            secondarySwitchedThisSample=false;
        equippedSecondary=secondaryGunId;
        if(weaponsState.localEquipmentRevision!=localEquipmentRevision) weaponsState.AdvanceEquipmentRevision();
        if(weaponsState.localEquipmentRevision!=localEquipmentRevision) throw new Exception("unexpected equipment revision");
        weaponsState.gunSwitchedThisSample=false;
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
        Check(ProtocolRevision==255&&WeaponFooterSize==42&&WeaponDescriptorSize==58,"wire");
        for(int i=1;i<ushort.MaxValue;i++) weaponsState.AdvanceEquipmentRevision();
        Check(IngestWeaponDescriptor(body,Packet(65535,1,8)),"first descriptor");Sample(65535,8,1);Drive();
        Check(rig.secondaryGunId==8&&weaponsState.remoteSecondaryGunVisuals.Count==1&&drove==1,"pair A");
        Check((pose[WeaponSecondaryOffset]&1)!=0&&body.remoteMuzzleOverrideAddress==0,"old reader presence + no override");
        Sample(1,9,2,PhaseReload);Drive();
        Check(drove==1&&rig.secondaryGunId==NoRemoteGun&&weaponsState.remoteSecondaryGunVisuals.Count==0&&requests>0,"B pose before B descriptor");
        StartRemoteReloadCasings(1,body,true,8,2);
        Check(routines.Count==0&&!CaptureCasingTrigger(shot.ownerLease,8).Active,"stale A callbacks blocked");
        Check(IngestWeaponDescriptor(body,Packet(1,102,9)),"B revision wrap");
        UpdateRemoteGunVisual(body,ghosts[1]);Drive();
        Check(rig.secondaryGunId==9&&drove==2&&weaponsState.remoteSecondaryGunVisuals[1].gunId==9,"B resumes");
        StartRemoteReloadCasings(1,body,true,9,2);
        Check(routines.Count==1,"B delay");
        IngestWeaponDescriptor(body,Packet(2,103,9));Drive();Finish();
        Check(shells==0&&clips==0&&drove==2,"same gun newer equipment cancels stale routine");
        Sample(2,9,3,PhaseIdle,true);Drive();
        Check(body.remoteMuzzleOverrideAddress==0x12345678u&&overrideTick==103&&drove==3,"exact tick on primary override");
        Sample(2,9,4,PhaseIdle,true);Drive();
        Check(drove==3&&weaponsState.remoteSecondaryGunVisuals.Count==0,"untagged mismatched tick");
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
    Run-CS Hands $code @('Protocol','ReliableStream','WeaponRefactorRules' | ForEach-Object { UnitPath $_ })
}

function Meshes-Probe {
    $t=@(Fixture r27_b_playermeshes)
    $t[1]=$t[1].Replace('class Peer {','internal class Peer {').Replace('enum PeerHandle {','internal enum PeerHandle {')
    $t[1]=$t[1].Replace('void ApplyPlayerMeshVisual(RemotePlayerMesh mesh) { uploads++; }','')
    $p=Join-Path $PSScriptRoot '../Networking/CompatBeamRelayTests.cs'
    Plain $p
    $f=[IO.File]::ReadAllText($p).Replace([string][char]13,'')
    $unity=(Part $f 'using System;' 'namespace EtgMultiplayer').Replace(
        'return a.x == b.x && a.y == b.y && a.z == b.z;', 'return (a-b).sqrMagnitude < 1e-10f;')
    $paths=@(
        Pick PlayerMeshes @('MaxPlayerMeshVertices','meshQueuedSendBytes','localPlayerMeshes','localPlayerTrails',
            'pendingPlayerMeshEnds','unresolvedPlayerMeshes','scratchTrailSnapshot','scratchMeshSnapshot','playerMeshSpriteScratch',
            'PlayerMeshIdCursorCore','playerMeshIdCursor','nextPlayerMeshId','playerMeshTimer','playerMeshIndices','MaxLiveBeamChildren',
            'liveBeamSprites','recycledBeamMeshes','TrackedLocalBeam','LocalBeamDiffCheckIntervalSeconds','MaxPooledPacketBuffersPerSize',
            'LocalBasicBeamSpriteField','LocalRaidenBeamSpriteField','LocalReverseBeamSpriteField','localBeamRegistry','localBeamPruneScratch',
            'meshPacketBufferPool','localBeamDiffCheckAt','PlayerMeshFrame','LocalPlayerMesh','PlayerTrailSource','ReturnPacketBuffer',
            'ReturnSendQueueBuffers','ResolveBeamMainSprite','PrimaryBeamType','RegisterLocalBeamImmediate','ValidQuadPattern',
            'ReadQuadPattern','DiscoverLocalPlayerMeshesFromRegistry','ReconcileBeamSprites','DiscoverLocalPlayerMeshes',
            'SameTrailBinding','CaptureLocalPlayerMesh','CaptureLocalPlayerMeshInternal','ForgetLocalPlayerMesh')
        'void CaptureRegisteredPlayerTrail(PlayerTrailSource source,tk2dBaseSprite sprite){throw new Exception("unexpected registered trail");}'
        Pick BigShotgun 'PlayerShotOwnerLease'
        Pick PlayerShots 'PlayerShotSprite'
        Part $f 'private sealed class NetworkProjectile' '#if !PR14_CANDIDATE'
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
    Run-CS Meshes $code @('PacketSlice','CompatBeamRelay','EnemyReplicaRecoveryCore','PlayerShotLifecycleCountersCore' | ForEach-Object { UnitPath $_ })
}

function Reflections-Probe {
    $f=Fixture plan_2130_reflection_watermark
    $head=Part $f 'using System;' '        bool SendProjectileReflectionResult('
    $head=$head -replace '(?m)^ +(?:class NativeReflectionCallerScope|class ClientReflectionPending|bool HasPendingClientReflectionFor|void AbortClientReflectionPrediction|Projectile ReflectionProjectileOf|void ApplyProjectileVisual).*$', ''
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
        $motion=(Unit ProjectileMotion).Members | Where-Object {$_.Identifier.ValueText -ceq 'ProjectileMotionHistory'}
        $head.Replace('/*MOTION*/',$motion.ToString())
        Pick ProjectileReflectionCallers @('NativeReflectionCallerScope','NativeReflectionDeferredCall','ReflectionCallerStackCore',
            'reflectionCallerStack','nativeReflectionCaller','NativeReflectionCallerCurrent','LeaseSnapshotChanged',
            'LeaseReplicaMaterialized','ApplyProjectileReflectionSnapshot','ApplyProjectileReflectionComponents',
            'ReflectionReplicaAdapter','ProjectileReflectionReplicasState','projectileReflectionReplicasState',
            'NoteReflectionSnapshot','RetireReflectionSnapshot','PublishProjectileReflectionSnapshots','reflectionSnapshotSources',
            'reflectionPublications','reflectionSnapshotsRejected','reflectionReplicaComponentsRestored','ApplyPendingProjectileReflectionSnapshots',
            'HandleProjectileReflectionSnapshot')
        Pick ProjectileReflectionNative @('NativeReflectionInvocation','NativeReflectionMetrics','nativeReflectionMetrics','NativeReflectionSnapshot','NativeReflectionCall','NativeReflectionQuarantine',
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
            'RemoteProjectileExpirySeconds','HostProjectileKeepaliveSeconds')
        Pick PlayerProjectileTargets 'IsProjectileSampleNewer'
        Pick PlayerChainLightningDamage @('ReleaseLeaseChannel','ReflectionTransportDue','ReflectionTransportInbound',
            'ReflectionTransportTickBudget','ReflectionTransportPeer','ReflectionTransportScope','reflectionTransportClock',
            'ArbitrateProjectileReflectionRequest')
        Pick ProjectileTrapBridge @('LeaseSnapshotChanged','LeaseReplicaMaterialized','reflectionLeaseQueries','reflectionLeasePrefetch',
            'ReleaseLeaseChannel','ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth',
            'MarkLeaseTopologyDirty','PendingReflectionLeaseQuery','TierZeroProjectileLeaseFlushCore','tier0LeaseFlush',
            'ReflectionLeases','LeaseDiscoveryClient','LeaseDiscoveryLifetime','LeaseRemoteProjectiles','TryGetLeaseProjectileId',
            'LeasePeerCurrent','IsManualLeasePeer','LeaseQueriesFor','ReadLeaseObjectIdentity','ReadHostProjectileReflectionLease')
        'static class ProjectileSnapshotRouter {'
        Pick ProjectileSnapshotRoute 'IsNewer' ProjectileSnapshotRouter
        '}'
        (Pick ProjectileReflectionTransport @('Queue','Peek','Consume') ReflectionTransportFlow) -creplace 'internal static bool (Queue|Peek|Consume)<[^>]+>\(IPort<TPeer> port, ', 'private bool $1(' -creplace 'where TPeer : PeerState[^\n]*','' -creplace 'Inbound<TPeer>|TInbound','ReflectionTransportInbound' -creplace 'TPeer','ReflectionTransportPeer' -creplace 'port.Peers','reflectionTransportPeers' -creplace 'Current\(port, ','ReflectionTransportPeerCurrent(' -creplace 'bool Queue\(','bool QueueProjectileReflectionMessage('
        Part $f '        ProjectileReflectionGrant Release(' '        ProjectileReflectionReplicaState NextSnapshot('
        (Pick PlayerChainLightningDamage 'Dispatch') -creplace 'ReflectionTransportFlow.IPort<ReflectionTransportPeer>\.Dispatch','Dispatch'
        (Slice ProjectileReplicaLifecycle 'internal void ApplyProjectilePlayerCollision(' 'port.ApplyMeduziProjectileVisual(state.id, projectile);').Replace('Port port, ','').Replace('port.','').Replace('ApplyProjectilePlayerCollision(port, ','ApplyProjectilePlayerCollision(').Replace('internal void','private void')
        '}'
@'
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
        bool hasConsumer=true;
        var budget=new ReflectionTransportTickBudget();
'@
        (Slice ProjectileReflectionTransport 'Inbound<TPeer> inbound;' 'now = port.Now;').Replace('Inbound<TPeer>','ReflectionTransportInbound').Replace('port.HasConsumer','hasConsumer').Replace('port.Dispatch','Dispatch').Replace('Peek(port, ','Peek(').Replace('Consume(port, ','Consume(').Replace('grantDispatch','reflectionTransportGrantDispatch')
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
        var scope=reflectionCallerStack.BeginCaller(this,true);
        scope.immediate=true;scope.deferred=new NativeReflectionDeferredCall{scope=scope};
        try { Check(ForwardClientReflectionRequest(p,new GameActor(),false,1,1,1,0),"forward"); }
        finally { reflectionCallerStack.EndCaller(scope); }
        return state;
    }
    void Run(){
        Time.unscaledTime=1;
        var local=new ProjectileReflectionParticipant(0,incarnation,12);
        var remote=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
        var route=new ProjectileReflectionDeliveryRoute(wireSessionId,branch,incarnation,1,Guid.NewGuid(),local,remote);
        var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false,wireSessionId=this.wireSessionId,branch=this.branch,incarnation=remote.Incarnation};
        var hp=reflectionTransportPeers[1]=new ReflectionTransportPeer { handle=1, ready=true, delivery=new ProjectileReflectionMessageDelivery(route) };
        var cp=c.reflectionTransportPeers[1]=new ReflectionTransportPeer { handle=1, ready=true, delivery=new ProjectileReflectionMessageDelivery(route.Reverse()) };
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
        var hp=reflectionTransportPeers[1]=new ReflectionTransportPeer {handle=1, ready=true, delivery=new ProjectileReflectionMessageDelivery(route)};
        var cp=c.reflectionTransportPeers[1]=new ReflectionTransportPeer {handle=1, ready=true, delivery=new ProjectileReflectionMessageDelivery(route.Reverse())};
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
            'ProjectileReflectionLeaseDiscovery'){
            if ($u -eq 'ProjectileReflectionLeaseDiscovery') {
                'namespace EtgMultiplayer { using NetworkProjectile=EtgMultiplayerPlugin.NetworkProjectile; using PendingReflectionLeaseQuery=EtgMultiplayerPlugin.PendingReflectionLeaseQuery; using ReflectionTransportPeer=ReflectionTransportFlow.PeerState;'
                (Unit $u).Members.ToString()
                '}'
            } else { (Unit $u).ToString() }
        }
        'namespace EtgMultiplayer { static class ReflectionTransportFlow {'
        Pick ProjectileReflectionTransport @('ScopeState','PeerState','Due','TickBudget','Inbound','Arbitrate') ReflectionTransportFlow
        '}}'
    )
    Run-CS Reflections $code
}

$scratch=Join-Path ([IO.Path]::GetTempPath()) ('.r28a-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    $failed=@()
    foreach ($probe in 'Session-Probe','Hands-Probe','Meshes-Probe','Reflections-Probe') {
        try { & $probe }
        catch { $failed+=$probe; Write-Output "FAIL ${probe}: $_" }
    }
    if ($failed.Count) { throw "R28A failed: $($failed -join ', ')" }
    Write-Output 'R28A PASS failures=0 warm=8192 allocatedBytes=0 wire=255 nativeUnityExecution=false network=false'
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
