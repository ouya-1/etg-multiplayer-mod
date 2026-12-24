#requires -Version 7.0
# Offline C# 5: execute production relay, progress delivery, VFX & slot teardown.
# Native restart, transport, stats persistence and Unity objects are stand-ins.
$ErrorActionPreference = 'Stop'
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}

. (Join-Path $PSScriptRoot '../../offline/Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot '../../offline/Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex $src
function SourceType($file, $name = 'EtgMultiplayerPlugin') {
    $source = [IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$file.cs"))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $hit = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hit.Count -ne 1) { throw "Expected one $name in $file" }
    $hit[0]
}
function Pick($type, [string[]]$names) {
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $names) {
        $hit = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($hit.Count -ne 1) { throw "Expected one $name" }
        if ($seen.Add($hit[0].SpanStart)) { $hit[0].ToString() }
    }
}

# The fixture observes record identity/counters. Widen only these two access modifiers in
# its generated assembly; keep both collections private in production and run the real service.
$service = (SourceType GunPresentation RemoteGunPresentationService).ToString().
    Replace('private sealed class RemoteGunPresentation', 'internal sealed class RemoteGunPresentation').
    Replace('private readonly Dictionary<int, RemoteGunPresentation> remoteGunPresentations',
        'internal readonly Dictionary<int, RemoteGunPresentation> remoteGunPresentations')
$cfg = [int]$env:GIT_CONFIG_COUNT
$offline = [ordered]@{ "GIT_CONFIG_KEY_$cfg"='protocol.allow'; "GIT_CONFIG_VALUE_$cfg"='never'; GIT_CONFIG_COUNT=[string]($cfg+1) }
$saved = @{}
try {
    foreach ($name in $offline.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name,$offline[$name])
    }
    $wire403 = Get-B09Wire403
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name,$saved[$name]) }
}
$protocol = SourceType Protocol WireProtocol
$types = @(
    $wire403
    $service
    (SourceType RosterAnnouncementLedgerCore RosterAnnouncementLedgerCore).ToString()
    'internal sealed class WeaponOperationReplayCore {'
    Pick (SourceType WeaponOperationReplayCore WeaponOperationReplayCore) @('remoteGunOperationResets','RecordOperationReset')
    '}'
    'internal sealed class EtgMultiplayerWeaponsState {'
    Pick (SourceType WeaponsState EtgMultiplayerWeaponsState) @('operationReplay','remoteGunVisualsDisposed','remoteGunVfxRetire',
        'remoteGunVisuals','remoteGunOperations','remoteSecondaryGunVisuals','remoteSecondarySamples',
        'scratchGunSlots','scratchSecondaryGunSlots','scratchChargeSlots','remoteChargeStates','gunVisualResources',
        'remoteSecondaryVisualsDisposed','remoteSecondaryRetired','remoteChargeRetires','remoteChargeLastRetire')
    '}'
    # Extract real ownership/cleanup with the minimum engine-facing surface.
    'internal sealed class RemoteWeaponVisualRuntime {'
    $visual = SourceType WeaponRemoteVisual RemoteWeaponVisualRuntime
    foreach ($member in (Pick $visual @('gunPresentation','DescribeRemoteGunPresentation','DisposeRemoteGunVisual',
        'DisposeRemoteSecondaryGunVisual','PruneRemoteGunVisuals','ReleaseRemoteCharge','RetireRemoteCharge'))) {
        $member.Replace('private readonly RemoteGunPresentationService gunPresentation',
            'internal readonly RemoteGunPresentationService gunPresentation').
            Replace('private void DisposeRemoteGunVisual(', 'internal void DisposeRemoteGunVisual(')
    }
    '}'
    'internal static class RemoteGunOperationPlayback {'
    Pick (SourceType WeaponRemoteOperation RemoteGunOperationPlayback) 'PruneRemoteGunOperations'
    '}'
    (SourceType CoordinatedRestartFlagsCore CoordinatedRestartFlagsCore).ToString()
    (SourceType IdentityRosterCore IdentityRosterCore).ToString()
    (SourceType IdentityAnnouncements IdentityAnnouncementCursor).ToString()
    'internal static class IdentityAnnouncementAdmission {'
    Pick (SourceType IdentityAnnouncements IdentityAnnouncementAdmission) @('State','IdentityAnnouncementSequenceCore',
        'ContextCurrent','Current','Admitted')
    '}'
    (SourceType Protocol WireSessionKey).ToString()
    (SourceType Transport PeerHandle).ToString()
    (SourceType PacketSlice PacketSlice).ToString()
    'public static class WireProtocol {'
    Pick $protocol @('Revision','CompatibilityRevision')
    '}'
)
$members = @(
    foreach ($file in 'GunslingerRelay','BossFlagProgress') {
        foreach ($member in (SourceType $file).Members) {
            if ($member.Identifier.ValueText -notmatch 'Transpiler$|^InstallGunslingerRelayHooks$') {
                $member.ToString()
            }
        }
    }
    Pick (SourceType SessionAuthorityAccess) @('identityAdmission','identityAnnouncements','retiredIdentityBindings',
        'identityRosterCore','RemoteIdentityAdmitted')
    'internal struct IdentityAnnouncementAccess {'
    $access = @((SourceType SessionAuthorityAccess).Members | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementAccess' })
    if ($access.Count -ne 1) { throw 'Expected real IdentityAnnouncementAccess' }
    Pick $access[0] @('owner','IdentityAnnouncementAccess','State','Wire','Epoch','Client','Hosting','LocalSlot',
        'LocalBinding','Host','Peers','Players','Announcements','RosterEpoch')
    '}'
    Pick (SourceType PlayerMeshes) @('WeaponOwnerForSlot','WeaponDescriptorOriginCurrent','RemoteWeaponDescriptor')
    $contact = SourceType ShooterContactCue
    Pick $contact @('remoteWeaponVisuals','RemoteVisualPort','Run','Verbose','OwnerForSlot','OriginCurrent',
        'ResolveGun','SignedAngle','Log','DescribeRemoteGunPresentation','PruneRemoteGunVisuals','RemoteGunVisual',
        'GunVisualResource','RemoteChargeLevel','RemoteChargeState')
    'internal struct RemoteWeaponVisualPort {'
    $visualPort = @($contact.Members | Where-Object { $_.Identifier.ValueText -ceq 'RemoteWeaponVisualPort' })
    if ($visualPort.Count -ne 1) { throw 'Expected one production visual port' }
    Pick $visualPort[0] @('owner','RemoteWeaponVisualPort','FirePhase','State','Presentation','TryGetGhost','PruneOperations')
    '}'
    $shotgun = SourceType BigShotgun
    Pick $shotgun @('RemotePlayback','PruneRemoteGunOperations')
    'internal struct RemoteGunPlaybackHost {'
    $hostPort = @($shotgun.Members | Where-Object { $_.Identifier.ValueText -ceq 'RemoteGunPlaybackHost' })
    if ($hostPort.Count -ne 1) { throw 'Expected one production playback port' }
    Pick $hostPort[0] @('plugin','RemoteGunPlaybackHost','State','Session','Epoch','Owner','HasGhost')
    '}'
    'internal sealed class RemoteGunOperation {'
    $operation = @($shotgun.Members | Where-Object { $_.Identifier.ValueText -ceq 'RemoteGunOperation' })
    if ($operation.Count -ne 1) { throw 'Expected one production operation record' }
    Pick $operation[0] @('owner','wireSession','epoch','originBinding')
    '}'
    Pick (SourceType Weapons) @('NoRemoteGun','PhaseIdle','PhaseFire','WeaponDescriptorKindGun','FlagFireCaptured','weaponsState')
)
$flags = [regex]::Matches(($members -join ' '), '\bGungeonFlags\.(\w+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$stubs = @'
using System;
using System.Net;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.RemoteWeaponVisualPort;
using Host = EtgMultiplayer.EtgMultiplayerPlugin.RemoteGunPlaybackHost;
using RemoteGunOperation = EtgMultiplayer.EtgMultiplayerPlugin.RemoteGunOperation;
using RemoteChargeState = EtgMultiplayer.EtgMultiplayerPlugin.RemoteChargeState;
using RemoteChargeLevel = EtgMultiplayer.EtgMultiplayerPlugin.RemoteChargeLevel;
using RemoteWeaponDescriptor = EtgMultiplayer.EtgMultiplayerPlugin.RemoteWeaponDescriptor;
using RemoteGunVisual = EtgMultiplayer.EtgMultiplayerPlugin.RemoteGunVisual;
using GunVisualResource = EtgMultiplayer.EtgMultiplayerPlugin.GunVisualResource;
namespace UnityEngine {
    public sealed class Coroutine {}
    public static class Time { public static float unscaledTime; }
    public class Object { public static void Destroy(GameObject go){go.destroyed=true;} }
    public struct Vector2 {
        public float x,y;
        public static Vector2 zero;
        public float sqrMagnitude { get { return x*x+y*y; } }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c){ x=a;y=b;z=c; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject { public Transform transform=new Transform(); public bool activeSelf=true,destroyed; public void SetActive(bool value){activeSelf=value;} }
}
namespace EtgMultiplayer {
    public enum CharacterSpecificGungeonFlags { CLEARED_BULLET_HELL, KILLED_PAST, KILLED_PAST_ALTERNATE_COSTUME }
    public enum PlayableCharacters { Pilot,Convict,Soldier,Guide,Robot,Bullet,Eevee,CoopCultist }
    public enum Achievement { BEAT_A_JAMMED_BOSS, KILL_BOSS_WITH_GLITTER }
    public enum TrackedStats { META_CURRENCY, TIMES_KILLED_PAST }
    public class PlatformInterface { public void AchievementUnlock(Achievement a,int index=0){} }
    public class PlayerController {
        public bool IsTemporaryEeveeForUnlock,IsUsingAlternateCostume,CharacterUsesRandomGuns;
        public PlayableCharacters characterIdentity;
    }
    public class GameStats { public void SetFlag(CharacterSpecificGungeonFlags f,bool v){} }
    public class GameStatsManager {
        public static GameStatsManager Instance = new GameStatsManager();
        public static bool HasInstance=true, SaveOk=true;
        public bool IsInSession=true;
        public int statWrites,personalWrites,unlockWrites;
        public PlayableCharacters credited;
        public Dictionary<PlayableCharacters,GameStats> m_characterStats = new Dictionary<PlayableCharacters,GameStats>();
        public static bool Save(){return SaveOk;}
        public void SetFlag(GungeonFlags flag,bool v){ if(flag==GungeonFlags.FLAG_EEVEE_UNLOCKED) unlockWrites++; }
        public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag,bool v){personalWrites++;}
        public void SetCharacterSpecificFlag(PlayableCharacters c,CharacterSpecificGungeonFlags f,bool v){credited=c;personalWrites++;}
        public void RegisterStatChange(TrackedStats stat,float v){statWrites++;}
    }
    public struct QuickRestartOptions { public int token; public byte ChallengeMode; }
    public class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance=true;
        public enum GameMode { NORMAL,SUPERBOSSRUSH }
        public GameMode CurrentGameMode;
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer = new PlayerController();
        public PlatformInterface platformInterface = new PlatformInterface();
        public int TargetQuickRestartLevel=7,restarts,token,target;
        public void QuickRestart(QuickRestartOptions o){restarts++;token=o.token;target=TargetQuickRestartLevel;}
    }
    class Renderer { public bool enabled; }
    class tk2dBaseSprite { public Renderer renderer; }
    class tk2dSpriteCollectionData {}
    enum VFXPoolType { None,Active }
    class VFXComplex { public object[] effects; }
    class VFXPool {
        public VFXPoolType type; public VFXComplex[] effects;
        public static int spawns,destroyed; public int destroys;
        public void SpawnAtPosition(Vector3 p,float a,Transform t,Vector2 x,Vector2 y,float z,bool b){spawns++;}
        public void DestroyAll(){destroyed++;destroys++;}
    }
    class ProjectileModule { public enum ShootStyle { Beam } public ShootStyle shootStyle; }
    class Volley { public List<ProjectileModule> projectiles; }
    class Gun {
        public bool usesContinuousMuzzleFlash=true,IsTrickGun,preventRotation;
        public ProjectileModule DefaultModule = new ProjectileModule { shootStyle=ProjectileModule.ShootStyle.Beam };
        public Volley alternateVolley;
        public VFXPool muzzleFlashEffects = new VFXPool {type=VFXPoolType.Active,
            effects=new[]{new VFXComplex{effects=new object[]{new object()}}}};
    }
'@
$fixture = @'
    public partial class EtgMultiplayerPlugin : RemoteGunPresentationService.IHost {
        static EtgMultiplayerPlugin Instance;
        const byte ProtocolRevision=WireProtocol.Revision;
        const uint Magic=0x4D475445;
        internal const int MaxPeers=3;
        const int PeerTimeout=20;
        bool hosting=true,sessionStarted=true,IsClient,verboseLogs;
        readonly CoordinatedRestartFlagsCore restartFlags=new CoordinatedRestartFlagsCore();
        bool coordinatedRestart {get{return restartFlags.IsCoordinatingRestart;}}
        bool nextFloorRestartsRun {get{return restartFlags.NextFloorRestartsRun;}}
        RunDifficultyRules lockedRunDifficultyRules=RunDifficultyRules.CreateNormal();
        System.Collections.IEnumerator WaitCoopPastRewardsThenExitCR(bool toFoyer){throw new Exception("unexpected exit wait");}
        Coroutine StartCoroutine(System.Collections.IEnumerator routine){throw new Exception("unexpected exit wait");}
        void StopCoroutine(Coroutine routine){throw new Exception("unexpected exit wait");}
        uint sessionEpoch=51,localOriginBinding=7,currentEnvelopeBinding=7;
        Guid wireSessionId=Guid.NewGuid();
        PeerHandle manualPeer;
        class FloorDescriptor { internal uint epoch; internal bool restart; }
        FloorDescriptor currentFloorDescriptor;
        PlayerController networkRestartLockedPlayer;
        internal class Peer {
            public PeerHandle handle; public int assignedSlot; public uint originBinding;
            public float lastRx; public Guid participantId;
            public bool hasIdentity,contentVerified,transportRecoveryPending,recoveryRequired;
            public byte charIdentity,remotePhase,remoteOperationFlags;
            public ushort remoteOperationId,remoteGunId,remoteGunAngle;
        }
        readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        byte mySlot;
        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore(); uint lastRosterEpoch;
        void Admit(Peer source,PlayableCharacters character){
            int slot=source.assignedSlot;
            source.contentVerified=true;
            Peer player=remotePlayers[slot]=new Peer{handle=source.handle,assignedSlot=slot,hasIdentity=true,
                charIdentity=(byte)character,originBinding=source.originBinding,participantId=source.participantId};
            identityAnnouncements[slot]=new IdentityAnnouncementCursor{wire=wireSessionId,epoch=sessionEpoch,
                slot=slot,participant=source.participantId,binding=source.originBinding,character=player.charIdentity,
                source=source,player=player};
            Check(RemoteIdentityAdmitted(slot,source.originBinding,player),"original character admitted");
        }
        readonly Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();

        internal class RemoteSecondarySample {}
        int myFloor=1,hostFloorCounter=1;
        // Native child/charge object effects pass through the real visual cleanup.

        float BrakeAngle180(float value){return value;}
        GunVisualResource ResolveGunVisual(ushort gun){return weaponsState.gunVisualResources[gun];}

        int sessions,sends,timeouts;
        byte[] sent;
        bool PeerSendable(PeerHandle h){return true;}
        void SendWorldPacket(byte[] packet,PeerHandle h){sent=packet;sends++;}
        int muzzleLogs;
        void LogBoth(string message){
            if(message.Contains("ACK timeout"))timeouts++;
            if(message.StartsWith("REMOTE-GUN-LOOP slot=",StringComparison.Ordinal))muzzleLogs++;
        }
        void ClearEnemies(){}
        void ReleaseRecoveryProtection(){}
        void ResetNpcContributions(){}
        void StartSession(bool native){
            if(!native)throw new Exception("unexpected destination");
            sessions++; sessionEpoch++; hostFloorCounter=0; currentFloorDescriptor=null;
        }
        static int checks;
        static void Check(bool ok,string what){
            checks++;
            if(!ok)throw new InvalidOperationException("R19B FAIL: "+what);
        }
        Peer Join(int s,uint b){
            Peer peer=new Peer{assignedSlot=s,originBinding=b,handle=new PeerHandle{id=s},participantId=Guid.NewGuid()};
            peers.Add(peer.handle,peer);return peer;
        }
        EtgMultiplayerPlugin Client(bool restart){
            EtgMultiplayerPlugin client=new EtgMultiplayerPlugin{IsClient=true,hosting=false,wireSessionId=wireSessionId};
            client.Adopt(this,restart);return client;
        }
        void Adopt(EtgMultiplayerPlugin host,bool restart){
            sessionEpoch=host.sessionEpoch;
            currentFloorDescriptor=new FloorDescriptor{epoch=sessionEpoch,restart=restart};
            RefreshBossFlagProgressRun();
        }
        void Queue(int token){
            Instance=this; QueueGunslingerRelay(GameManager.Instance,new QuickRestartOptions{token=token});
        }
        static byte[] Ack(byte[] packet){
            byte[] ack=new byte[12];Array.Copy(packet,ack,12);ack[4]=MsgBossFlagProgressAck;return ack;
        }
        static void Delivery(){
            Time.unscaledTime=0;
            GameManager gm=GameManager.Instance=new GameManager();
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer p=h.Join(1,7);EtgMultiplayerPlugin c=h.Client(false);
            h.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            byte[] data=h.sent;
            Check(data.Length==20 && data[4]==0xE9 && BossFlagProgressPacketValid(data),"progress shape");
            c.HandleBossFlagProgress(data);
            Check(c.sent.Length==12 && c.sent[4]==0xEA && BossFlagProgressPacketValid(c.sent),"ACK shape");
            Check(GameStatsManager.Instance.statWrites==1,"initial stat");
            h.Queue(11);h.TickGunslingerRelay();
            Check(h.sessions==1 && gm.restarts==1 && h.timeouts==0,"unrelated lost ACK must not block");
            c.Adopt(h,true);Time.unscaledTime=.36f;h.TickBossFlagProgress();
            Check(h.pendingBossFlagProgress.Count==1 && h.sends==2 && ReferenceEquals(data,h.sent),"reuse pending payload");
            c.HandleBossFlagProgress(h.sent);
            Check(c.sends==2 && GameStatsManager.Instance.statWrites==1,"lost ACK cannot double-credit across relay");
            h.HandleBossFlagProgressAck(c.sent,p);
            Check(h.pendingBossFlagProgress.Count==0,"recovered ACK");
            h.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            Check(BitConverter.ToUInt32(h.sent,8)!=BitConverter.ToUInt32(data,8),"fresh event after relay");
            c.HandleBossFlagProgress(h.sent);
            Check(GameStatsManager.Instance.statWrites==2,"fresh stat not deduplicated");
            h.sessionEpoch++;h.TickBossFlagProgress();c.Adopt(h,false);
            Check(h.pendingBossFlagProgress.Count==0 && c.appliedBossFlagProgress.Count==0,"ordinary reset");
            h.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            c.HandleBossFlagProgress(h.sent);
            c.wireSessionId=Guid.NewGuid();h.sessionEpoch++;c.Adopt(h,true);
            Check(c.appliedBossFlagProgress.Count==0,"new wire cannot inherit receipts");
        }

        static void Relay(){
            Time.unscaledTime=10;
            GameManager gm=GameManager.Instance=new GameManager{CurrentGameMode=GameManager.GameMode.SUPERBOSSRUSH};
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer a=h.Join(1,7),b=h.Join(2,8);
            EtgMultiplayerPlugin client=h.Client(false);
            gm.PrimaryPlayer.characterIdentity=PlayableCharacters.Eevee;
            h.Admit(a,gm.PrimaryPlayer.characterIdentity);
            h.PublishBossFlagProgress((int)GungeonFlags.FLAG_EEVEE_UNLOCKED,NormalLichParadoxProgress);
            uint id=h.bossFlagProgressEvent;
            byte[] original=h.pendingBossFlagProgress[id][a.handle].packet;
            h.Queue(21);h.TickGunslingerRelay();
            Check(h.sessions==0 && h.gunslingerRelayPending,"wait for required ACK");
            h.currentEnvelopeBinding=8;h.HandleBossFlagProgressAck(Ack(original),a);
            Check(h.pendingBossFlagProgress[id].Count==2,"wrong binding rejected");
            h.HandleBossFlagProgressAck(Ack(h.pendingBossFlagProgress[id][b.handle].packet),b);
            Check(h.pendingBossFlagProgress[id].Count==1 && h.pendingGunslingerProgress.Count==1,"partial ACK");
            Time.unscaledTime=10.34f;h.TickBossFlagProgress();
            Check(h.sends==2,"retry not early");
            Time.unscaledTime=10.36f;h.TickBossFlagProgress();
            Check(h.sends==3 && ReferenceEquals(original,h.sent),"retry only remaining peer");
            Time.unscaledTime=12.99f;h.Queue(99);h.TickBossFlagProgress();h.TickGunslingerRelay();
            Check(h.sessions==0 && h.timeouts==0,"bounded wait before deadline");
            Time.unscaledTime=13;h.TickGunslingerRelay();h.TickGunslingerRelay();
            Check(h.sessions==1 && h.timeouts==1 && gm.restarts==1 && gm.token==21,"deadline, once, original options");
            Check(h.nextFloorRestartsRun && !h.coordinatedRestart && gm.target==-1 && gm.TargetQuickRestartLevel==7
                && gm.CurrentGameMode==GameManager.GameMode.NORMAL,"native restart routing");
            Check(h.pendingGunslingerProgress.Count==0 && h.pendingBossFlagProgress[id].Count==1,
                "timeout preserves unresolved progress, not wait state");
            int before=h.sends;Time.unscaledTime=13.5f;h.TickBossFlagProgress();
            // Only the first personal carry expands the original 20-byte payload.
            byte[] carry=h.pendingBossFlagProgress[id][a.handle].packet;
            Check(h.sends==before+1 && ReferenceEquals(carry,h.sent) && !ReferenceEquals(original,carry)
                && original.Length==20 && original[6]==0 && carry.Length==25 && carry[6]==BossFlagRelayRetry
                && BitConverter.ToUInt32(carry,20)==client.sessionEpoch && carry[24]==(byte)PlayableCharacters.Eevee
                && BossFlagProgressPacketValid(carry),"timeout recovery retries original character");
            for(int i=0;i<20;i++) if(i!=6)Check(carry[i]==original[i],"carry preserves original payload");
            gm.PrimaryPlayer.IsTemporaryEeveeForUnlock=true;
            client.networkRestartLockedPlayer=gm.PrimaryPlayer;client.Adopt(h,true);
            client.networkRestartLockedPlayer=null;gm.PrimaryPlayer=new PlayerController();
            client.HandleBossFlagProgress(h.sent);client.HandleBossFlagProgress(h.sent);
            Check(GameStatsManager.Instance.unlockWrites==1 && client.sends==2 && !client.NormalLichParadoxReached,
                "old eligibility restored once, new run not marked");
            h.currentEnvelopeBinding=7;h.HandleBossFlagProgressAck(client.sent,a);
            Check(h.pendingBossFlagProgress.Count==0,"late ACK settles");
            client.currentFloorDescriptor.restart=false;
            h.Admit(a,gm.PrimaryPlayer.characterIdentity);
            h.PublishBossFlagProgress((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            h.Queue(22);h.TickGunslingerRelay();
            Check(h.sessions==1,"character progress gates restart");
            h.peers.Remove(b.handle);Time.unscaledTime=13.87f;h.TickBossFlagProgress();
            client.HandleBossFlagProgress(h.sent);h.HandleBossFlagProgressAck(client.sent,a);h.TickGunslingerRelay();
            Check(h.sessions==2 && h.timeouts==1 && h.pendingBossFlagProgress.Count==0,"single loss, departure, early ACK");
            h.PublishBossFlagProgress((int)GungeonFlags.GUNSLINGER_UNLOCKED,0);
            h.Queue(23);h.TickGunslingerRelay();Check(h.sessions==2,"unlock is relevant");
            a.originBinding++;h.TickBossFlagProgress();h.TickGunslingerRelay();
            Check(h.pendingGunslingerProgress.Count==0 && h.pendingBossFlagProgress.Count==0 && h.sessions==3,"rebind clears only old obligation");
        }

        static void CharacterRecovery(){
            Time.unscaledTime=0;
            GameManager gm=GameManager.Instance=new GameManager();
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer p=h.Join(1,7);EtgMultiplayerPlugin c=h.Client(false);
            h.Admit(p,PlayableCharacters.Robot);
            h.PublishBossFlagProgress((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            h.Queue(27);Time.unscaledTime=3;h.TickGunslingerRelay();
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            c.Adopt(h,true);c.networkRestartLockedPlayer=null;
            gm.PrimaryPlayer=new PlayerController{characterIdentity=PlayableCharacters.Soldier};
            h.hostFloorCounter=1;h.TickBossFlagProgress();int writes=GameStatsManager.Instance.personalWrites;
            c.HandleBossFlagProgress(h.sent);c.HandleBossFlagProgress(h.sent);
            Check(GameStatsManager.Instance.credited==PlayableCharacters.Robot && GameStatsManager.Instance.personalWrites==writes+1,
                "missed clear goes to original character after native replacement");
            byte[] carry=h.sent;int sent=h.sends,acks=c.sends;
            h.hostFloorCounter=2;Time.unscaledTime=4;h.TickBossFlagProgress();
            Check(h.sends==sent+1 && ReferenceEquals(h.sent,carry) && h.pendingBossFlagProgress.Count==1,
                "verified carry survives floor change without rebuilding");
            c.HandleBossFlagProgress(h.sent);
            Check(c.sends==acks+1 && GameStatsManager.Instance.personalWrites==writes+1,"cross-floor re-ACK, no duplicate credit");
            h.HandleBossFlagProgressAck(c.sent,p);Check(h.pendingBossFlagProgress.Count==0,"late receipt still usable");
            h.Admit(p,PlayableCharacters.Soldier);
            h.PublishBossFlagProgress((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            h.Queue(28);Time.unscaledTime=7;h.TickGunslingerRelay();
            h.TickBossFlagProgress();
            Check(h.sent.Length==25 && h.sent[24]==(byte)PlayableCharacters.Soldier && BitConverter.ToUInt32(h.sent,20)==c.sessionEpoch,
                "next personal carry targets its own outgoing character");
            c.Adopt(h,true);sent=c.sends;c.HandleBossFlagProgress(h.sent);
            Check(c.sends==sent && GameStatsManager.Instance.personalWrites==writes+1,"missing old character never credits new player");
            p.originBinding++;h.TickBossFlagProgress();Check(h.pendingBossFlagProgress.Count==0,"release retained record on rebind");
            // A stale identity at publication must not become eligible on a later floor.
            h.PublishBossFlagProgress((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            sent=h.sends;h.Queue(29);Time.unscaledTime=10;h.TickGunslingerRelay();
            h.Admit(p,PlayableCharacters.Robot);h.hostFloorCounter=2;h.TickBossFlagProgress();
            Check(h.sessions==3 && h.sends==sent && h.pendingBossFlagProgress.Count==1,"unverified character has no wrong-floor replay");
        }

        static void Lifecycle(){
            Time.unscaledTime=0;
            GameManager gm=GameManager.Instance=new GameManager();
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer p=h.Join(1,7);
            h.Queue(1);h.PublishBossFlagProgress((int)GungeonFlags.GUNSLINGER_PAST_KILLED,0);
            gm.IsLoadingLevel=true;h.TickGunslingerRelay();
            Check(h.sessions==0,"loading guard");
            gm.IsLoadingLevel=false;h.TickGunslingerRelay();
            Check(h.sessions==1 && h.pendingBossFlagProgress.Count==1,"post-queue event not a new gate");
            h.Queue(2);h.TickGunslingerRelay();
            Check(h.sessions==2,"prior delivery cannot gate next relay");
            h.Queue(3);h.sessionEpoch++;h.TickGunslingerRelay();
            Check(!h.gunslingerRelayPending && h.sessions==2,"cancel stale epoch");
            h.Queue(4);h.wireSessionId=Guid.NewGuid();h.TickGunslingerRelay();
            Check(!h.gunslingerRelayPending && h.sessions==2,"cancel stale wire");
            h.PublishCoopPastCultistRewardToParticipant(p.participantId,false);
            h.Queue(5);h.TickGunslingerRelay();int count;
            Check(h.sessions==3 && h.HasPendingCoopPastRewardAcks(out count) && count==1,"directed reward retained without blocking");
            EtgMultiplayerPlugin c=h.Client(false);GameStatsManager.SaveOk=false;c.HandleBossFlagProgress(h.sent);
            Check(c.sends==0,"no ACK before successful Save");
            GameStatsManager.SaveOk=true;c.HandleBossFlagProgress(h.sent);h.HandleBossFlagProgressAck(c.sent,p);
            Check(!h.HasPendingCoopPastRewardAcks(out count),"directed save ACK");
            c.Queue(7);c.TickGunslingerRelay();Check(c.sessions==0 && gm.restarts==3,"client suppressed");
            c.sessionStarted=false;c.Queue(8);Check(gm.restarts==4 && gm.token==8,"offline native fallback");
        }

        RemoteGunVisual Attach(Peer peer,ushort op,byte flags){
            const ushort gun=5;
            peer.remoteGunId=gun;peer.remotePhase=PhaseFire;peer.remoteOperationId=op;peer.remoteOperationFlags=flags;
            remotePlayers[1]=peer;
            if(!weaponsState.gunVisualResources.ContainsKey(gun))weaponsState.gunVisualResources.Add(gun,new GunVisualResource { nativeGun=new Gun() });
            RemoteWeaponDescriptor d=new RemoteWeaponDescriptor {owner=peer,wireSession=wireSessionId,
                originBinding=peer.originBinding,epoch=sessionEpoch,floor=hostFloorCounter,
                present=true,kind=WeaponDescriptorKindGun,gunId=gun};
            GameObject body=ghosts[1]=new GameObject();
            return weaponsState.remoteGunVisuals[1]=new RemoteGunVisual {go=new GameObject(),body=body,origin=d,gunId=gun};
        }
        RemoteGunPresentationService gunPresentation { get { return remoteWeaponVisuals.gunPresentation; } }
        void Present(Peer peer,RemoteGunVisual v){
            gunPresentation.Tick(RemoteVisualPort.Presentation,1,peer,v.origin,v,weaponsState.gunVisualResources,Port.FirePhase,Port.CapturedFire);
        }
        void DisposeRemoteGunVisual(int slot,string reason){remoteWeaponVisuals.DisposeRemoteGunVisual(RemoteVisualPort,slot,reason);}
        void RetireAllRemoteGunPresentations(string reason){gunPresentation.RetireAll(RemoteVisualPort.Presentation,reason);}
        static void Presentation(){
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer a=h.Join(1,7);
            RemoteGunVisual v=h.Attach(a,100,1);h.Present(a,v);
            var first=h.gunPresentation.remoteGunPresentations[1];
            VFXPool pool=first.muzzlePool;
            Check(first.active && first.starts==1 && first.lastOperation==100,"initial VFX");
            VFXPool native=h.weaponsState.gunVisualResources[5].nativeGun.muzzleFlashEffects;
            Check(!ReferenceEquals(pool,native) && !ReferenceEquals(pool.effects[0],native.effects[0])
                && ReferenceEquals(pool.effects[0].effects,native.effects[0].effects),"own wrapper, original effect definitions");
            Check(h.DescribeRemoteGunPresentation(1)=="gunloop=on gun=5 op=100 starts=1 retires=0 dup=0 stale=0 skip=0 fail=0 shared=skip0:late0:deferred0",
                "existing probe entry and text");
            Check(new EtgMultiplayerPlugin().DescribeRemoteGunPresentation(1)=="gunloop=none","isolated plugin instance");
            h.Present(a,v);Check(first.duplicateStarts==1 && first.starts==1,"duplicate start");
            a.remoteOperationId=99;a.remotePhase=PhaseIdle;h.Present(a,v);
            Check(first.active && first.staleOperations==1 && pool.destroys==0,"late stop cannot retire");
            h.DisposeRemoteGunVisual(1,"no-descriptor");h.PruneRemoteGunVisuals();
            Check(!first.active && pool.destroys==1 && v.go.destroyed && ReferenceEquals(first,h.gunPresentation.remoteGunPresentations[1]),"same owner keeps ordering, native visual retired");
            v=h.Attach(a,1,1);h.Present(a,v);
            Check(first.staleOperations==2 && !first.active,"same owner stale start after temporary teardown");
            a.remoteOperationId=100;a.remoteOperationFlags=0;h.Present(a,v);
            Check(first.active && first.starts==2,"same op restores missing VFX");
            a.remoteOperationFlags=FlagFireCaptured;h.Present(a,v);
            Check(first.sharedVfxDeferred && first.muzzlePool==null,"captured deferral");
            h.DisposeRemoteGunVisual(1,"switch");v=h.Attach(a,100,0);h.Present(a,v);
            Check(first.starts==2 && first.sharedVfxDeferred,"temporary switch keeps captured deferral");

            Peer b=new Peer{assignedSlot=1,originBinding=7};
            RemoteGunVisual current=h.Attach(b,1,0);h.Present(b,current);
            var second=h.gunPresentation.remoteGunPresentations[1];
            Check(!ReferenceEquals(first,second) && second.active && !second.sharedVfxDeferred && second.starts==1
                && second.lastOperation==1 && second.staleOperations==0,"replacement Peer with same binding; no start edge");
            h.Present(a,v);Check(ReferenceEquals(second,h.gunPresentation.remoteGunPresentations[1]) && second.active,"late old owner ignored");
            b.remoteOperationId=100;b.remoteOperationFlags=1;h.Present(b,current);pool=second.muzzlePool;
            b.originBinding=9;RemoteGunVisual rebound=h.Attach(b,1,1);h.Present(b,rebound);
            var third=h.gunPresentation.remoteGunPresentations[1];
            Check(pool.destroys==1 && !second.active && third.active && third.binding==9 && third.lastStartOperation==1,
                "same Peer binding reset retires previous pool exactly once");
            h.Present(b,current);Check(third.starts==1 && third.active,"late previous binding ignored");
            h.ghosts.Clear();h.PruneRemoteGunVisuals();
            Check(!third.active && ReferenceEquals(third,h.gunPresentation.remoteGunPresentations[1]),"temporary ghost loss");
            // The visual is already retired; only the operation sweep can remove this lease.
            h.ghosts[1]=new GameObject();
            var liveOperation=new RemoteGunOperation {owner=b,wireSession=h.wireSessionId,epoch=h.sessionEpoch,originBinding=b.originBinding};
            h.weaponsState.remoteGunOperations[1]=liveOperation;
            h.PruneRemoteGunVisuals();
            Check(ReferenceEquals(liveOperation,h.weaponsState.remoteGunOperations[1]),"live operation without visual retained");
            h.remotePlayers.Remove(1);h.PruneRemoteGunVisuals();
            Check(!h.weaponsState.remoteGunOperations.ContainsKey(1),"orphan operation pruned without visual");
            Check(h.gunPresentation.remoteGunPresentations.Count==0,"prune orphan without any visual");
            rebound=h.Attach(b,100,1);h.Present(b,rebound);h.remotePlayers.Remove(1);
            h.DisposeRemoteGunVisual(1,"body-gone");
            Check(h.gunPresentation.remoteGunPresentations.Count==0,"single slot teardown drops departed owner immediately");
            rebound=h.Attach(b,65535,1);h.Present(b,rebound);
            b.remoteOperationId=1;h.Present(b,rebound);
            Check(h.gunPresentation.remoteGunPresentations[1].starts==2 && h.gunPresentation.remoteGunPresentations[1].lastOperation==1,"ushort wrap");
            b.remoteOperationId=100;h.Present(b,rebound);h.sessionEpoch++;
            rebound=h.Attach(b,1,0);h.Present(b,rebound);
            Check(h.gunPresentation.remoteGunPresentations[1].active && h.gunPresentation.remoteGunPresentations[1].starts==1,"epoch replace");
            h.wireSessionId=Guid.NewGuid();h.PruneRemoteGunVisuals();
            Check(h.gunPresentation.remoteGunPresentations.Count==0 && h.weaponsState.remoteGunVisuals.Count==0,"wire change prunes both");
            Check(h.weaponsState.gunVisualResources[5].nativeGun.muzzleFlashEffects.destroys==0 && VFXPool.spawns==VFXPool.destroyed,
                "only wrapper pools destroyed and balanced");
        }

        const int N=8192;
        static Func<long> AllocationCounter(){
            var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            Check(method!=null,"allocation counter required");
            var read=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
            read();
            return read;
        }
        static void PresentationLogs(){
            var allocated=AllocationCounter();
            Time.unscaledTime=0;
            var h=new EtgMultiplayerPlugin(); Peer p=h.Join(1,7);
            RemoteGunVisual v=h.Attach(p,100,1);h.Present(p,v);
            VFXPool pool=h.gunPresentation.remoteGunPresentations[1].muzzlePool;
            p.remoteOperationId=99;p.remotePhase=PhaseIdle; // stale: logs, but must not stop the effect
            for(int mode=0;mode<2;mode++){
                h.verboseLogs=mode==1;
                long before=0;
                for(int i=-256;i<N;i++){
                    if(i==0)before=allocated();
                    h.Present(p,v);
                }
                long bytes=allocated()-before;
                Check(bytes==0 && h.muzzleLogs==mode,"stale logging disabled/throttled allocation="+bytes);
            }
            Time.unscaledTime=4.99f;h.Present(p,v);Check(h.muzzleLogs==1 && pool.destroys==0,"log cooldown");
            Time.unscaledTime=5;h.Present(p,v);Check(h.muzzleLogs==2,"log reservation expires at five seconds");
            h.RetireAllRemoteGunPresentations("reset");h.RetireAllRemoteGunPresentations("reset");
            Check(pool.destroys==1 && h.DescribeRemoteGunPresentation(1)=="gunloop=none","all-reset disposes once");
        }
        static long Warm(){
            Time.unscaledTime=0;
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
            Peer p=h.Join(1,7);RemoteGunVisual v=h.Attach(p,100,1);h.Present(p,v);
            h.PublishBossFlagProgress((int)GungeonFlags.FLAG_EEVEE_UNLOCKED,NormalLichParadoxProgress);
            h.Queue(33);
            EtgMultiplayerPlugin retry=new EtgMultiplayerPlugin();
            retry.Join(1,7);retry.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            var allocated=AllocationCounter();
            long baseline=0;int sends=0;
            for(int i=-2048;i<N;i++){
                if(i==0){sends=retry.sends;baseline=allocated();}
                Time.unscaledTime=(i+2048)*.0002f;
                h.TickBossFlagProgress();h.TickGunslingerRelay();
                h.Present(p,v);h.PruneRemoteGunVisuals();
                Time.unscaledTime=(i+2049)*.5f;retry.TickBossFlagProgress();
            }
            long bytes=allocated()-baseline;
            Check(retry.sends-sends==N && h.sessions==0 && h.gunslingerRelayPending,"warm retry and wait exercised");
            Check(h.gunPresentation.remoteGunPresentations[1].duplicateStarts==N+2048 && h.gunPresentation.remoteGunPresentations[1].starts==1,
                "warm presentation exercised");
            Check(bytes==0,"warm allocatedBytes="+bytes);
            return bytes;
        }
        public static string Run(){
            Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==414,"protocol");
            Delivery();Relay();CharacterRecovery();Lifecycle();Presentation();PresentationLogs();long bytes=Warm();
            return "R19B PASS checks="+checks+" failures=0 warm="+N+" allocatedBytes="+bytes
                +" wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision+" nativeUnityExecution=false";
        }
'@

$program = @($stubs, ('public enum GungeonFlags { '+ ($flags -join ',') +' }')) + $types + @($fixture) + $members + @('}', '}')
Invoke-H2Fixture R19B ($program -join [Environment]::NewLine) @($byLeaf.get_Item("EtgMultiplayerDifficultyRules.cs")) -Library
