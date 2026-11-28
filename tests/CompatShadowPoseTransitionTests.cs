using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // No transport or Unity execution. Admit real identity packets from one bound peer; drive
    // the product sender sample, pose builder, acceptance, clock/history and TickGhosts selection.
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin
    {
        public sealed partial class Peer
        {
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PositionSampleHistory history = new PositionSampleHistory(0.05f);
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public RoomFootprint roomFootprint;
            public PeerHandle handle;
            public Guid participantId;
            public uint originBinding, poseSourceTick;
            public byte claimedSlot, clipIndex, clipFrame, clipFlags, presClipFlags;
            public ushort floor;
            public bool transportRecoveryPending, contentVerified, recoveryRequired, hasIdentity, hasPos,
                hasPoseSourceTick, hasLifeOrbReleasePose, flipX, remoteBodyHidden, remoteStealthed, remoteMetalSkin, remotePetting;
            public float lastRx, lastPoseRenderTime, lastPacketTime, poseUpdatedAt, sprLocalX;
            public Vector2 velocity;
            public Vector3 prevNetPos, netPos;
        }
        const byte ProtocolRevision = WireProtocol.Revision;
        enum LinkState { Connected }
        LinkState link;
        bool sessionStarted = true, hosting = true, IsClient, hasRosterRevision;
        byte mySlot;
        Guid wireSessionId = Guid.NewGuid();
        uint sessionEpoch = 1, localOriginBinding, lastRosterEpoch, lastRosterRevision;
        PeerHandle manualPeer;
        float sinceLastRx;
        string linkError;
        long poseDropFootprint, poseDropNonFinite, stalePlayerStateRejects, duplicatePlayerSamples, poseSessionRejects,
            poseOriginRejects, sameRevAccepted, positionPacketsIn, poseNamespaceResets, playoutExtrapolatedFrames,
            playoutInterpolatedFrames, playoutLegacyFrames;
        readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        readonly BoolSwitch cfgRemotePlayout = new BoolSwitch(), cfgRemotePlayerArrivalExtrapolation = new BoolSwitch();
        static Vector3 InterpEntityHistory(PositionSampleHistory history, Vector3 a, Vector3 b, float t, float interval) { return b; }
        void ResetLobbyReadiness() { throw new Exception("not in lobby"); }
        void RemoveRemotePlayer(int slot) { throw new Exception("unexpected peer replacement"); }
        void IngestWeaponFooter(Peer p, byte[] data) { }
        void ResetRemoteRoomState(Peer p) { }
        void LogPoseAvailability(Peer p,bool active,string reason,uint seq) { }
        float SampleArrivalTime() { return Time.unscaledTime; }
        bool pendingStartSeen, lastLocalValid;
        float followLoadTimer = -1f;
        long bodyHiddenSamples, bodyHiddenInvulnSamples;
        string poseGate;
        Vector3 lastLocalPos;
        bool ClientFloorEstablished() { return true; }
        byte SampleClip(tk2dSpriteAnimator anim,int character,out byte flags) {
            var local = GameManager.Instance.PrimaryPlayer;
            local.characterIdentity = (PlayableCharacters)character;
            local.sprite = anim.GetComponent<tk2dBaseSprite>();
            byte[] sent = SampleFirstPose(); flags = sent[6]; return sent[7];
        }
        byte SampleClip(tk2dSpriteAnimator anim,int character) { byte ignored; return SampleClip(anim,character,out ignored); }

        Peer Announce(Peer source,byte character,uint sequence) {
            byte[] packet = new byte[IdentityAnnouncementSize];
            ProjectileWire.WriteUInt32(packet,0,Magic); packet[4]=MsgIdentity; packet[5]=1; packet[6]=character; packet[7]=ProtocolRevision;
            Array.Copy(source.participantId.ToByteArray(),0,packet,8,16); ProjectileWire.WriteUInt32(packet,24,source.originBinding);
            Array.Copy(wireSessionId.ToByteArray(),0,packet,28,16); ProjectileWire.WriteUInt32(packet,44,sessionEpoch);
            ProjectileWire.WriteUInt32(packet,48,sequence);
            var cursor=AcceptIdentityAnnouncement(packet,source.handle);
            if (cursor==null) throw new Exception("identity not admitted");
            return cursor.player;
        }
        string CrossAnnouncement(bool identityFirst,bool buffered) {
            cfgRemotePlayout.Value=buffered;
            var source = new Peer {handle=new PeerHandle {id=7}, participantId=Guid.NewGuid(), originBinding=3, contentVerified=true};
            peers.Add(source.handle,source); var p=Announce(source,1,1);
            var pilot=FindBodyAnimator(BraveResources.Table["PlayerVanilla_Pilot"]);
            var convict=FindBodyAnimator(BraveResources.Table["PlayerVanilla_Convict"]);
            SetClipOrder(pilot.Library,"idle","idle_bw","run_right","run_right_bw","death");
            SetClipOrder(convict.Library,"dodge","dodge_bw","dodge_left","dodge_left_bw","idle");
            var sender = new EtgMultiplayerPlugin(); convict.Play("idle");
            byte flags, clip; float now=1;
            for(uint seq=1;seq<=4;seq++) {
                byte poseIdentity=(identityFirst ? seq<=2 : seq==1) ? (byte)1 : (byte)43;
                clip=sender.SampleClip(convict,poseIdentity,out flags);
                byte[] packet=BuildPlayerStatePacket(1,Vector3.zero,flags,clip,0,128,1,seq,seq*50);
                Time.unscaledTime=now; ApplyRemotePose(packet,p,source.handle,source.originBinding);
                now+=0.05f;
                if (seq==2 && identityFirst) {
                    if (Announce(source,43,2)!=p) return "identity replaced position history";
                    // A third (custom) sample is newer than the buffered render time; latest-only tests
                    // deliberately render before that sample arrives.
                    if (!buffered) break;
                }
                if (identityFirst && seq==3) break;
            }
            if (p.playoutHistory.Count < 2) return "pose history not admitted";
            SelectPose(p);
            if (p.presGunPlayed != buffered || (identityFirst && p.presClip != 4) || (!identityFirst && p.presClip != 0))
                return "fixture selected wrong sample or branch: " + p.presClip;
            var ghost=MakeGhost(p); var anim=FindBodyAnimator(ghost);
            DriveGhostAnimation(p,1,ghost);
            if (anim.CurrentClip==null || anim.CurrentClip.name!="idle") return "body="+p.charIdentity+" sampled="+p.presClip+" rendered="+(anim.CurrentClip==null?"none":anim.CurrentClip.name);
            return null;
        }
        string MissingPose(bool authoredDefault) {
            var source=FindBodyAnimator(BraveResources.Table["PlayerVanilla_Convict"]);
            var pilot=FindBodyAnimator(BraveResources.Table["PlayerVanilla_Pilot"]);
            SetClipOrder(source.Library,"mod_only"); SetClipOrder(pilot.Library,"idle","run_right");
            var p=new Peer{charIdentity=43};
#if HAS_COMPAT_SHADOW_CHAR
            if (authoredDefault) {
                var template=MakeCharacterPrefab("NoIdle",(PlayableCharacters)42,true);
                var a=FindBodyAnimator(template); SetClipOrder(a.Library,"death","stand"); a.DefaultClipId=1;
                p.charIdentity=42; CompatApi.RegisterShadowCharacterPrefab(42,template);
            }
#endif
            var ghost=MakeGhost(p); var anim=FindBodyAnimator(ghost);
            var move=source.Library.clips[0]; var loopFrames=new tk2dSpriteAnimationFrame[20];
            for(int i=0;i<loopFrames.Length;i++) loopFrames[i]=move.frames[i%2]; move.frames=loopFrames;
            source.Play(move); source.SetFrame(18,false);
            byte flags; p.presClip=SampleClip(source,p.charIdentity,out flags); p.presClipFlags=flags;
            p.presFrame=(byte)source.CurrentFrame; Time.unscaledTime=2; DriveGhostAnimation(p,1,ghost);
            if(anim.CurrentClip==null || anim.CurrentClip.name!=(authoredDefault?"stand":"idle")) return "instead rendered="+(anim.CurrentClip==null?"none":anim.CurrentClip.name);
            if(anim.CurrentFrame!=0) return "unrelated source frame 18 warped fallback to "+anim.CurrentFrame;
            // At two later render ticks a locally advanced fallback can stay on either frame.
            foreach(int f in new[]{1,0}) { anim.SetFrame(f,false); Time.unscaledTime+=0.3f; DriveGhostAnimation(p,1,ghost);
                if(anim.CurrentFrame!=f) return "unrelated phase nudged local fallback to "+anim.CurrentFrame; }
            return null;
        }
        string FirstCustomPose(bool hasAnimator) {
            var sender = new EtgMultiplayerPlugin();
            var local = GameManager.Instance.PrimaryPlayer;
            var go = new GameObject("SpawningBody"); go.AddComponent<MeshRenderer>();
            local.characterIdentity = (PlayableCharacters)43; local.sprite = go.AddComponent<tk2dSprite>();
            local.sprite.transform.localPosition = new Vector3(2,0,0);
            if (hasAnimator) go.AddComponent<tk2dSpriteAnimator>().Library = Library("Spawning",10);
            local.transform.position = new Vector3(17,4,0);
            var connection = new Peer {handle=new PeerHandle {id=7},participantId=Guid.NewGuid(),originBinding=3,contentVerified=true};
            peers.Add(connection.handle,connection); var p=Announce(connection,1,1); // new identity not announced yet
            SetClipOrder(FindBodyAnimator(BraveResources.Table["PlayerVanilla_Convict"]).Library,"dodge","idle");
            byte[] packet=sender.SampleFirstPose(); if(packet==null) return "missing position sample";
            ApplyRemotePose(packet,p,connection.handle,connection.originBinding); SelectPose(p);
            var ghost=MakeGhost(p); DriveGhostAnimation(p,1,ghost);
            var clip=FindBodyAnimator(ghost).CurrentClip;
            if (!p.hasPos || p.lastPos.x!=17 || clip==null || clip.name!="idle" || packet[6]!=0x40 || packet[7]!=255)
                return "flags="+packet[6]+" clip="+packet[7]+" position="+p.lastPos.x+" rendered="+(clip==null?"none":clip.name);
            if (packet[20]!=0 || packet[21]!=144) return "frame/anchor sampling interrupted";
            local.characterIdentity = PlayableCharacters.Convict;
            byte[] stock=sender.SampleFirstPose();
            local.characterIdentity = (PlayableCharacters)43; sender.ghostWantsShip=true;
            byte[] past=sender.SampleFirstPose();
            int nativeAnchor = hasAnimator ? 128 : 144; // no CurrentClip: native CurrentFrame throws, legacy packet retains default anchor
            return stock[6]==0 && stock[7]==0 && stock[21]==nativeAnchor && past[6]==0 && past[7]==0 && past[21]==nativeAnchor
                ? null : "rewrote stock/Past defaults";
        }
        static void TransitionCases() {
            Check("first-custom-pose-no-animator",delegate {return new EtgMultiplayerPlugin().FirstCustomPose(false);});
            Check("first-custom-pose-no-current-clip",delegate {return new EtgMultiplayerPlugin().FirstCustomPose(true);});
            Check("common-clip-255-is-not-an-action",delegate {
                var end = new EtgMultiplayerPlugin(); var p=new Peer {charIdentity=43};
                var common=FindBodyAnimator(BraveResources.Table["PlayerVanilla_Pilot"]);
                var names=new string[257]; for(int i=0;i<names.Length;i++) names[i]="clip"+i;
                names[0]="idle"; SetClipOrder(common.Library,names);
                var ghost=end.MakeGhost(p); var body=FindBodyAnimator(ghost);
                foreach(int index in new[]{254,255,256}) {
                    common.Play(common.Library.clips[index]);
                    p.presClip=end.SampleClip(common,43,out p.presClipFlags); end.DriveGhostAnimation(p,1,ghost);
                    string want=index==254 ? "clip254" : "idle";
                    if(p.presClip!=(index==254 ? 254 : 255) || body.CurrentClip==null || body.CurrentClip.name!=want)
                        return "source="+index+" wire="+p.presClip+" rendered="+(body.CurrentClip==null?"none":body.CurrentClip.name);
                }
                return null;
            });
            foreach(bool buffered in new[]{true,false}) foreach(bool first in new[]{true,false}) {
                bool h=buffered, i=first;
                Check("order-"+(i?"identity-first":"pose-first")+(h?"-history":"-latest"),delegate {return new EtgMultiplayerPlugin().CrossAnnouncement(i,h);});
            }
            Check("unmatched-custom-source-frame-free-idle",delegate {return new EtgMultiplayerPlugin().MissingPose(false);});
            Check("missing-idle-authored-default-slot",delegate {return new EtgMultiplayerPlugin().MissingPose(true);});
        }
    }
}
