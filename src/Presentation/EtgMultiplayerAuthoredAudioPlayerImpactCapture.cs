using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : global::EtgMultiplayer.PlayerImpactAudioRuntime.IPlayback
    {
        // #250 捕获端：自带 AkSoundEngine.PostEvent prefix 安装（不依赖 #220 gun 形状门、
        // 不改 src/EtgMultiplayerAuthoredAudioCapture.cs）。判定顺序=常量名形状→Projectile 组件
        // →Owner==GameManager.Instance.PrimaryPlayer；命中后才取位置/入队。
        private const int PlayerImpactStreamLimit = 256;
        private const int PlayerImpactSendQueueLimit = 64;
        private const float PlayerImpactSendStaleSeconds = 0.25f;

        private sealed class PlayerImpactStream
        {
            internal uint shotId;
            internal ushort ordinal;
            internal float lastSeen;
            internal UnityEngine.Object projectile;
        }

        private struct PlayerImpactPending
        {
            internal uint shotId;
            internal ushort ordinal;
            internal ushort generation;
            internal byte ownerSlot;
            internal uint sourceMillis;
            internal float x, y, z;
            internal float enqueuedAt;
            internal string token;
        }

        private sealed class AuthoredAudioPlayerImpactCaptureTailState
        {
            internal readonly Dictionary<UnityEngine.Object, PlayerImpactStream> playerImpactStreams
                = new Dictionary<UnityEngine.Object, PlayerImpactStream>();
            internal uint playerImpactNextShotId;
            internal Guid playerImpactCaptureWire;
            internal uint playerImpactCaptureEpoch;
            internal int playerImpactCaptureFloor;
            internal long playerImpactSendOriginChange;
        }
        private readonly AuthoredAudioPlayerImpactCaptureTailState impactCaptureTail
            = new AuthoredAudioPlayerImpactCaptureTailState();

        private readonly Queue<PlayerImpactPending> playerImpactSendQueue
            = new Queue<PlayerImpactPending>();
        private ushort playerImpactGeneration;
        private bool playerImpactOriginKnown;
        private int playerImpactCaptureSlot;
        private long playerImpactCaptured, playerImpactOwnerRejected, playerImpactOriginRejects;
        private long playerImpactNameRejected;
        private long playerImpactStreamEvicted, playerImpactOrdinalExhausted, playerImpactCaptureFailures;
        private long playerImpactSendQueueFull, playerImpactSendStale;
        private long playerImpactCaptureTicks;
        private static bool playerImpactHooksReady, playerImpactCaptureReady;
        // 自有等价 playback-depth 守卫（O-v3-1：不引用 Capture.cs 私有符号）。
        [ThreadStatic] private static int playerImpactNativePlaybackDepth;

        // W-7 由 Mod.cs 安装点调用；内部自行 try/catch，失败只经 LogBoth 诊断，不影响启动。
        private sealed class ProjectileAudioBorrow
        {
            internal Projectile projectile;
            internal bool audienceFrozen;
            internal uint shot, generation, seq, binding;
            internal int destroyAt = -1, createdAt;
            internal byte slot;
            internal float x,y,z;
            internal object scope;
            internal List<AuthoredAudioDeliveryWire.Frame> pending;
        }
        private struct ProjectileAudioPost
        {
            internal Projectile projectile; internal object scope; internal int slot; internal uint binding; internal long ticket;
            internal AuthoredAudioDeliveryWire.Frame frame;
        }
        private readonly Stack<List<AuthoredAudioDeliveryWire.Frame>> projectileAudioPendingPool=new Stack<List<AuthoredAudioDeliveryWire.Frame>>();
        private readonly List<Projectile> projectileAudioPosts = new List<Projectile>();
        private uint projectileAudioGeneration;
        private readonly Dictionary<Projectile, ProjectileAudioBorrow> projectileAudioBorrows = new Dictionary<Projectile, ProjectileAudioBorrow>();
        private readonly Queue<AuthoredAudioDeliveryWire.Frame> projectileAudioOutgoing = new Queue<AuthoredAudioDeliveryWire.Frame>();
        private readonly List<Projectile> projectileAudioExpired = new List<Projectile>();
        private static Projectile ProjectileAudioSource(GameObject emitter)
        {
            if (emitter == null) return null;
            Projectile root = emitter.GetComponent<Projectile>();
            if (root != null) return root;
            root = emitter.GetComponentInParent<Projectile>();
            return root != null && root.spriteAnimator != null && root.spriteAnimator.AudioBaseObject == emitter ? root : null;
        }
        private ProjectileAudioBorrow ProjectileAudioGet(Projectile p)
        {
            if (p == null || AuthoredAudioPrimaryPlayer() == null || !ReferenceEquals(p.Owner, AuthoredAudioPrimaryPlayer())) return null;
            AuthoredAudioOrigin origin = CaptureAuthoredAudioOrigin();
            uint binding=LocalOriginBinding();
            if (origin.plugin == null || binding==0) return null;
            ProjectileAudioBorrow b;
            if (projectileAudioBorrows.TryGetValue(p,out b)) return ReferenceEquals(b.scope,origin.lease) && b.binding==binding ? b : null;
            if (projectileAudioBorrows.Count >= 512 || projectileAudioOutgoing.Count >= 512 || projectileAudioGeneration == uint.MaxValue) return null;
            b = new ProjectileAudioBorrow { projectile=p, generation=++projectileAudioGeneration, scope=origin.lease, binding=binding,
                slot=(byte)(IsClient?mySlot:0), createdAt=Time.frameCount };
            projectileAudioBorrows.Add(p,b); return b;
        }
        private static long projectileDetailTicket;
        private static void SourceEvidence(ProjectileAnimationCall call,string name,GameObject emitter,Projectile root,
            AuthoredAudioDeliveryWire.Frame f,long ticket,string why,uint id) {
            var mod=Instance;if(mod==null || !mod.authoredAudioTransportState.site7.Detailed)return;
            try {
                f.Name=name;f.OwnerSlot=(byte)(mod.IsClient?mod.mySlot:0);
                string detail="call="+ticket+" wrap="+call.active+" depth="+authoredAudioNativePlaybackDepth+"/"+playerImpactNativePlaybackDepth+
                    " animator="+(call.animator==null?0:call.animator.GetInstanceID())+" emitter="+(emitter==null?0:emitter.GetInstanceID())+
                    " root="+(root==null?0:root.GetInstanceID())+" owner="+(root==null||root.Owner==null?0:root.Owner.GetInstanceID())+" "+why;
                mod.authoredAudioTransportState.site7.Detail(!mod.IsClient,f,"ProjectileAudioSource/Before",id,0,detail);
            } catch(Exception) {}
        }
        private static void ProjectileAudioBefore(string __0, GameObject __1, bool __runOriginal, out ProjectileAudioPost __state)
        {
            __state=default(ProjectileAudioPost);
            ProjectileAnimationCall call=projectileAnimationCall;
            if(call.active) projectileAnimationCall.consumed=true; // consume before any guard or callback
            if(Instance==null)return;
            if(Instance.authoredAudioTransportState.site7.Detailed)__state.ticket=++projectileDetailTicket;
            string impactToken;Projectile p=null;string why=null;
            try {
                if(!__runOriginal)why="skipped";
                else if(playerImpactNativePlaybackDepth!=0)why="impact-replay";
                else if(call.active && (!call.eligible || call.consumed || call.depth!=authoredAudioNativePlaybackDepth ||
                    !ReferenceEquals(call.name,__0) || !ReferenceEquals(call.emitter,__1)))why="wrapped-nested-or-mismatch";
                else if(!call.active && authoredAudioNativePlaybackDepth!=0)why="native-replay";
                else if(string.IsNullOrEmpty(__0) || __0.Length>256)why="name";
                else if(PlayerImpactAudioWire.TryExtractToken(__0,out impactToken))why="C9";
                else if((p=ProjectileAudioSource(__1))==null)why="not-projectile";
                else if(p.Owner==null || !ReferenceEquals(p.Owner,AuthoredAudioPrimaryPlayer()))why="not-local-owner";
                else if(IsShadowProjectile(p) || IsShadowPlayer(p.Owner))why="shadow";
                else if(call.active && (call.animator==null || !ReferenceEquals(p.spriteAnimator,call.animator) ||
                    !ReferenceEquals(call.animator.AudioBaseObject,__1) || !ReferenceEquals(call.animator.GetComponentInParent<Projectile>(),p)))why="animator-mismatch";
                else if(!call.active && !ReferenceEquals(p.gameObject,__1))why="unwrapped-child";
                else if(__1.GetComponent<Gun>()!=null || __1.GetComponent<PlayerController>()!=null)why="gun-or-player-emitter";
                else if(!__0.StartsWith("Stop_",StringComparison.Ordinal) && !__0.StartsWith("Play_",StringComparison.Ordinal))why="name-shape";
                if(why!=null)return;
                bool stop=__0.StartsWith("Stop_",StringComparison.Ordinal);
                var origin=Instance.CaptureAuthoredAudioOrigin();
                if(origin.plugin==null || (__state.binding=Instance.LocalOriginBinding())==0){why="scope-or-binding";return;}
                ProjectileAudioBorrow b; Instance.projectileAudioBorrows.TryGetValue(p,out b);
                if (b!=null && (b.seq==uint.MaxValue || (b.destroyAt>=0 && __0!=p.onDestroyEventName))){why="borrow-retired";return;}
                bool destroying=(b!=null && b.destroyAt>=0) || (__0==p.onDestroyEventName && __0!=p.additionalStartEventName);
                Vector3 v=__1.transform.position;
                __state.frame=new AuthoredAudioDeliveryWire.Frame {
                    Site=7, Kind=AuthoredAudioDeliveryWire.Event, EventKind=stop?AuthoredAudioDeliveryWire.StopLoop:
                        (destroying?AuthoredAudioDeliveryWire.DestroyPlay:AuthoredAudioDeliveryWire.StartPlay),
                    X=v.x,Y=v.y,Z=v.z,Guid="projectile",Name=__0,
                    CreatedMs=(uint)(Time.unscaledTime*1000f) };
                if (!stop && !destroying) {
                    if (__0==p.additionalStartEventName && !string.IsNullOrEmpty(p.onDestroyEventName)
                        && p.onDestroyEventName.StartsWith("Stop_",StringComparison.Ordinal))
                        __state.frame.Guid=p.onDestroyEventName;
                    else if (__0.IndexOf("_loop",StringComparison.OrdinalIgnoreCase)>=0)
                        __state.frame.Guid="Stop_"+__0.Substring(5);
                }
                __state.slot=Instance.projectileAudioPosts.Count;
                Instance.projectileAudioPosts.Add(p); __state.projectile=p; __state.scope=origin.lease;
            } catch (Exception) {why="capture-exception";__state=default(ProjectileAudioPost);}
            finally {if(__state.ticket!=0) SourceEvidence(call,__0,__1,p,__state.frame,__state.ticket,why??"admit",0);}
        }
        private static void ProjectileAudioAfter(uint __result, bool __runOriginal, ProjectileAudioPost __state)
        {
            if (ReferenceEquals(__state.projectile,null) || Instance==null) return;
            var pending=Instance.projectileAudioPosts;
            if (__state.slot>=pending.Count) return;
            bool current=ReferenceEquals(pending[__state.slot],__state.projectile);
            pending[__state.slot]=null;
            if(__state.slot==pending.Count-1) pending.RemoveAt(__state.slot);
            var trace=Instance.authoredAudioTransportState.site7;
            if(!current || !__runOriginal || __result==0) {
                if(trace.Detailed)trace.Detail(!Instance.IsClient,__state.frame,"After",__result,0,"call="+__state.ticket+
                    (!current?" retired":!__runOriginal?" skipped":" zero-id"));return;
            }
            try {
                if(!ReferenceEquals(Instance.CaptureAuthoredAudioOrigin().lease,__state.scope) || Instance.LocalOriginBinding()!=__state.binding) {
                    if(trace.Detailed)trace.Detail(!Instance.IsClient,__state.frame,"After",__result,0,"call="+__state.ticket+" scope-or-binding-changed");return;
                }
                ProjectileAudioBorrow b=Instance.ProjectileAudioGet(__state.projectile);
                if(b==null || b.seq==uint.MaxValue) {
                    if(trace.Detailed)trace.Detail(!Instance.IsClient,__state.frame,"After",__result,0,"call="+__state.ticket+" borrow-rejected");return;
                }
                var f=__state.frame; f.OwnerSlot=b.slot; f.BorrowGen=b.generation; f.SourcePostSeq=++b.seq;
                f.OwnerLease=b.binding; f.ShotWireId=b.shot;
                if(trace.Detailed)trace.Detail(!Instance.IsClient,f,"After",__result,0,"call="+__state.ticket+(b.shot==0?" pending-birth":" bound"));
                Instance.authoredAudioTransportState.site7.Record(!Instance.IsClient,f,Site7AudioTrace.Stage.Captured);
                b.x=f.X; b.y=f.Y; b.z=f.Z;
                PlayerShot visual;
                if(b.shot==0 && Instance.localPlayerShots.TryGetValue(b.projectile,out visual) && visual!=null)
                    Instance.ProjectileAudioBirth(b.projectile,visual.frame.id);
                if(!Instance.IsClient) Instance.ProjectileAudioQueue(b,f);
                else if(b.shot==0) {
                    if(b.pending==null) b.pending=Instance.projectileAudioPendingPool.Count!=0 ? Instance.projectileAudioPendingPool.Pop() : new List<AuthoredAudioDeliveryWire.Frame>();
                    if(b.pending.Count<16) b.pending.Add(f);
                    else Instance.authoredAudioTransportState.site7.Record(false,f,Site7AudioTrace.Stage.Full);
                }
                else Instance.ProjectileAudioQueue(b,f);
            } catch (Exception) { }
        }
        private void ProjectileAudioQueue(ProjectileAudioBorrow b, AuthoredAudioDeliveryWire.Frame f)
        {
            f.ShotWireId=b.shot; f.OwnerLease=b.binding;
            authoredAudioTransportState.site7.Detail(!IsClient,f,"Queue");
            if(!IsClient) {StageProjectileHost(b,f,Time.realtimeSinceStartup);return;}
            if (projectileAudioOutgoing.Count<512 || f.Kind==AuthoredAudioDeliveryWire.End) projectileAudioOutgoing.Enqueue(f);
            else authoredAudioTransportState.site7.Record(false,f,Site7AudioTrace.Stage.Full);
        }
        private uint ProjectileAudioReservedWire(Projectile p)
        {
            ProjectileAudioBorrow b;
            if(!projectileAudioBorrows.TryGetValue(p,out b) || b.shot==0
                || !ReferenceEquals(b.scope,CaptureAuthoredAudioOrigin().lease) || b.binding!=LocalOriginBinding()) return 0;
            return b.shot;
        }
        private void ProjectileAudioBirth(Projectile p,uint shot)
        {
            ProjectileAudioBorrow b;
            if(!projectileAudioBorrows.TryGetValue(p,out b) || b.shot!=0)return;
            if(shot==0) {
                if(playerShotLifecycleCounters.CurrentId==uint.MaxValue) return;
                shot=playerShotLifecycleCounters.AllocateShotId();
            }
            b.shot=shot;
            if(b.pending!=null) {
                foreach(var f in b.pending) ProjectileAudioQueue(b,f);
                b.pending.Clear(); projectileAudioPendingPool.Push(b.pending); b.pending=null;
            }
        }
        private void ProjectileAudioDestroyGrace(Projectile p)
        {
            ProjectileAudioBorrow b;
            if(!ReferenceEquals(p,null) && projectileAudioBorrows.TryGetValue(p,out b) && b.destroyAt<0) b.destroyAt=Time.frameCount;
        }
        private void ProjectileAudioRetire(Projectile p)
        {
            ProjectileAudioBorrow b;
            if(ReferenceEquals(p,null))return;
            for(int i=0;i<projectileAudioPosts.Count;i++) if(ReferenceEquals(projectileAudioPosts[i],p)) projectileAudioPosts[i]=null;
            if(!projectileAudioBorrows.TryGetValue(p,out b))return;
            if(b.shot==0) ProjectileAudioBirth(p,0);
            projectileAudioBorrows.Remove(p);
            if(b.shot!=0 && b.seq!=0 && b.seq<uint.MaxValue) ProjectileAudioQueue(b,new AuthoredAudioDeliveryWire.Frame {
                Site=7,Kind=AuthoredAudioDeliveryWire.End,EventKind=AuthoredAudioDeliveryWire.StopLoop,OwnerSlot=b.slot,
                BorrowGen=b.generation,SourcePostSeq=++b.seq,Guid="projectile",Name="End",X=b.x,Y=b.y,Z=b.z });
        }
        // Audience is frozen at successful capture, even before an audio-only shot is born.
        private sealed class ProjectileHostLane
        {
            internal const int Capacity=64;
            internal const float Lifetime=2f;
            internal struct Entry { internal AuthoredAudioDeliveryWire.Frame frame; internal Ticket ticket; internal float at; internal ulong order; }
            // Reserve a bound terminal before admitting a borrow. Retirement transfers the
            // reservation to ends, so later starts cannot fill the space owed to a playing loop.
            internal const int TerminalLimit=512;
            internal sealed class Ticket {
                internal object key; internal ulong identity; internal ProjectileAudioBorrow direct;
                internal AuthoredAudioUplinkEndpoint source; internal object epoch; internal int queued; internal bool handed;
            }
            internal readonly Dictionary<object,Ticket> reserved=new Dictionary<object,Ticket>();
            internal readonly Queue<Entry> ends=new Queue<Entry>();
            internal ulong order;
            internal bool HasPending {get{return count!=0 || ends.Count!=0;}}
            internal bool EndFirst {get{return ends.Count!=0 && (count==0 || ends.Peek().order<queue[first].order);}}
            internal readonly Entry[] queue=new Entry[Capacity];
            internal Peer peer; internal uint binding; internal int first,count;
            internal void Pop() {queue[first]=default(Entry);first=(first+1)%Capacity;count--;}
        }
        private readonly ProjectileHostLane[] projectileHostLanes=new ProjectileHostLane[MaxPeers+1];
        private int projectileHostPending;
        private void DropProjectileHostLane(ProjectileHostLane lane,Site7AudioTrace.Stage why)
        {
            while(lane.count!=0) {
                var e=lane.queue[lane.first];if(e.ticket.direct!=null)e.frame.ShotWireId=e.ticket.direct.shot;
                authoredAudioTransportState.site7.Record(true,e.frame,why);lane.Pop();projectileHostPending--;
            }
            while(lane.ends.Count!=0) {
                var e=lane.ends.Dequeue();authoredAudioTransportState.site7.Record(true,e.frame,why);projectileHostPending--;
            }
            lane.reserved.Clear();lane.peer=null;lane.binding=0;lane.order=0;
        }
        private void StageProjectileHost(ProjectileAudioBorrow borrow,AuthoredAudioDeliveryWire.Frame frame,float now)
        {
            if(frame.OwnerSlot!=0 || frame.OwnerLease==0 || frame.OwnerLease>uint.MaxValue) return;
            bool fresh=!borrow.audienceFrozen;
            if(fresh && (frame.Kind==AuthoredAudioDeliveryWire.End || frame.EventKind==AuthoredAudioDeliveryWire.StopLoop))return;
            borrow.audienceFrozen=true;
            StageProjectileAudience(borrow,borrow,null,frame,now,fresh);
        }
        // One active generation per authenticated source/shot. Retired identities survive an
        // uplink stream change; the bounded high-water window never reopens an evicted shot.
        private bool StageProjectileRelay(AuthoredAudioUplinkEndpoint source,AuthoredAudioDeliveryWire.Frame frame,float now)
        {
            uint id=frame.ShotWireId;
            object key;bool fresh=!source.projectileAudience.TryGetValue(id,out key);
            if(fresh) {
                if(source.projectileRetired[id%512]==id || (id<=source.projectileHigh && source.projectileHigh-id>=512))return false;
                if(frame.Kind==AuthoredAudioDeliveryWire.End){CloseProjectileShot(source,id);return false;}
                if(frame.EventKind==AuthoredAudioDeliveryWire.StopLoop)return false;
                if(source.projectileAudience.Count>=ProjectileHostLane.TerminalLimit) {authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Full);CloseProjectileShot(source,id);return false;}
                key=frame;source.projectileAudience.Add(id,key);
            } else if(((AuthoredAudioDeliveryWire.Frame)key).BorrowGen!=frame.BorrowGen) {
                authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Origin);return false;
            }
            StageProjectileAudience(key,null,source,frame,now,fresh);
            if(frame.Kind==AuthoredAudioDeliveryWire.End) {source.projectileAudience.Remove(id);CloseProjectileShot(source,id);}
            return true;
        }
        private static void CloseProjectileShot(AuthoredAudioUplinkEndpoint source,uint id)
        {
            if(id>source.projectileHigh)source.projectileHigh=id;
            if(source.projectileHigh-id<512)source.projectileRetired[id%512]=id;
        }
        private void RetireProjectileRelay(AuthoredAudioUplinkEndpoint source)
        {
            // An old ordinary frame cannot cross the stream change. A receiver that already
            // received that borrow still needs its exact End, on its original binding only.
            foreach(object key in source.projectileAudience.Values) {
                var end=(AuthoredAudioDeliveryWire.Frame)key;
                end.Kind=AuthoredAudioDeliveryWire.End;end.EventKind=AuthoredAudioDeliveryWire.StopLoop;
                end.Guid="projectile";end.Name="End";
                StageProjectileAudience(key,null,source,end,Time.realtimeSinceStartup,false);
                CloseProjectileShot(source,end.ShotWireId);
            }
            source.projectileAudience.Clear();source.projectileEpoch=new object();
        }
        private void StageProjectileAudience(object key,ProjectileAudioBorrow borrow,AuthoredAudioUplinkEndpoint source,
            AuthoredAudioDeliveryWire.Frame frame,float now,bool fresh)
        {
            ulong identity=(frame.OwnerLease<<32)|frame.BorrowGen;
            if(frame.Kind==AuthoredAudioDeliveryWire.End) {
                foreach(var lane in projectileHostLanes) {
                    ProjectileHostLane.Ticket ticket;
                    if(lane==null || !lane.reserved.TryGetValue(key,out ticket) || ticket.identity!=identity)continue;
                    lane.reserved.Remove(key);
                    lane.ends.Enqueue(new ProjectileHostLane.Entry{frame=frame,ticket=ticket,at=now,order=++lane.order});
                    projectileHostPending++;
                }
                return;
            }
            bool found=false;
            foreach(var pair in peers) {
                Peer peer=pair.Value;
                if(peer==null || peer.assignedSlot<=0 || peer.assignedSlot>MaxPeers || peer.originBinding==0 || peer.assignedSlot==frame.OwnerSlot || (fresh && peer.lastRx>=PeerTimeout)) continue;
                if(fresh && source!=null && !ProjectileRecipientReady(peer,PeerTimeout))continue;
                found=true;int slot=peer.assignedSlot;var lane=projectileHostLanes[slot];
                if(lane==null) projectileHostLanes[slot]=lane=new ProjectileHostLane();
                if(!ReferenceEquals(lane.peer,peer) || lane.binding!=peer.originBinding) {
                    DropProjectileHostLane(lane,Site7AudioTrace.Stage.TargetChanged);lane.peer=peer;lane.binding=peer.originBinding;
                }
                ProjectileHostLane.Ticket ticket;bool known=lane.reserved.TryGetValue(key,out ticket);
                if(!known && !fresh)continue;
                if(known && ticket.identity!=identity) {authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Origin);continue;}
                if(!known && lane.reserved.Count+lane.ends.Count>=ProjectileHostLane.TerminalLimit) {
                    authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Full);continue;
                }
                if(lane.count==ProjectileHostLane.Capacity) {
                    var head=lane.queue[lane.first];
                    if(now>=head.at && now-head.at<ProjectileHostLane.Lifetime) {authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Full);continue;}
                    // Expired debt cannot occupy the last available slot before this frame's flush.
                    if(head.ticket.direct!=null)head.frame.ShotWireId=head.ticket.direct.shot;
                    ForgetUnsent(lane,head.ticket);
                    authoredAudioTransportState.site7.Record(true,head.frame,Site7AudioTrace.Stage.Expired);lane.Pop();projectileHostPending--;
                }
                int tail=(lane.first+lane.count)%ProjectileHostLane.Capacity;
                if(!known) {
                    ticket=new ProjectileHostLane.Ticket{key=key,identity=identity,direct=borrow,source=source,epoch=source==null?null:source.projectileEpoch};
                    lane.reserved.Add(key,ticket);
                } else if(!lane.reserved.ContainsKey(key))lane.reserved.Add(key,ticket);
                ticket.queued++;
                lane.queue[tail]=new ProjectileHostLane.Entry{frame=frame,ticket=ticket,at=now,order=++lane.order};lane.count++;projectileHostPending++;
            }
            if(!found) authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.NoAudience);
        }
        private static void ForgetUnsent(ProjectileHostLane lane,ProjectileHostLane.Ticket ticket)
        {
            if(--ticket.queued==0 && !ticket.handed)lane.reserved.Remove(ticket.key);
        }
        private int projectileHostCursor;
        private void FlushProjectileHost(float now)
        {
            uint origin=projectileHostPending==0?0:LocalOriginBinding();
            int first=projectileHostCursor;projectileHostCursor=(first+1)%MaxPeers;
            for(int offset=0;offset<MaxPeers;offset++) {int slot=1+(first+offset)%MaxPeers;
                var lane=projectileHostLanes[slot];if(lane==null || lane.peer==null) continue;
                Peer current;
                if(!peers.TryGetValue(lane.peer.handle,out current) || !ReferenceEquals(current,lane.peer) ||
                    current.assignedSlot!=slot || current.originBinding!=lane.binding ||
                    (current.lastRx>=PeerTimeout && current.lastRx>=EffectivePeerTimeout(current))) {
                    DropProjectileHostLane(lane,Site7AudioTrace.Stage.TargetChanged);continue;
                }
                AuthoredAudioPeerDelivery dst;
                if(!authoredAudioPeers.TryGetValue(current.handle,out dst) || !ReferenceEquals(dst.connection,current) || dst.binding!=lane.binding)dst=null;
                if(dst!=null)dst.projectileWaiting=false;
                int handed=0;
                for(int i=0;i<32 && lane.HasPending;i++) {
                    bool end=lane.EndFirst;
                    var entry=end?lane.ends.Peek():lane.queue[lane.first];var frame=entry.frame;var ticket=entry.ticket;if(ticket.direct!=null)frame.ShotWireId=ticket.direct.shot;
                    Peer src;
                    if(!end && (now<entry.at || now-entry.at>=ProjectileHostLane.Lifetime))
                        authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Expired);
                    else if(end && !ticket.handed) { } // No matching ordinary frame reached the sender.
                    else if(ticket.source!=null && ((!end && !ReferenceEquals(ticket.epoch,ticket.source.projectileEpoch)) || !peers.TryGetValue(ticket.source.handle,out src) || !ticket.source.Matches(src)))
                        authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Origin);
                    else if(ticket.source!=null && (!remotePlayers.TryGetValue(ticket.source.slot,out src) || !RemoteIdentityAdmitted(ticket.source.slot,ticket.source.binding,src)))break;
                    else if(ticket.direct!=null && origin==0) break; // Unknown authority is not a proven departure; original TTL still applies.
                    else if(ticket.direct!=null && frame.OwnerLease!=origin)
                        authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Origin);
                    else {
                        if(frame.ShotWireId==0 || !ProjectileRecipientReady(current,PeerTimeout) ||
                            dst==null || handed>=4 || !dst.ProjectileSlot(end)) break;
                        frame.Stream=dst.sender.Stream;frame.Sequence=dst.sender.NextSequence;
                        var bytes=AuthoredAudioDeliveryWire.Encode(frame,ProtocolRevision);
                        if(bytes==null) {authoredAudioTransportState.site7.Record(true,frame,Site7AudioTrace.Stage.Invalid);if(end)break;}
                        else {if(!dst.sender.EnqueueOwned(bytes))break;dst.projectileTurn=false;ticket.handed=true;handed++;}
                    }
                    if(end) lane.ends.Dequeue();else {ForgetUnsent(lane,ticket);lane.Pop();}projectileHostPending--;
                }
                if(dst!=null && !lane.HasPending)dst.projectileWaiting=false;
                if(!lane.HasPending && lane.reserved.Count==0) {lane.peer=null;lane.binding=0;lane.order=0;}
            }
        }
        partial void ReadProjectileHostBinding(ref uint binding) {if(!IsClient) binding=LocalOriginBinding();}
        partial void ReadProjectileSessionTimeout(Peer peer,ref float timeout) {timeout=EffectivePeerTimeout(peer);}
        private void ProjectileAudioTick()
        {
            projectileAudioExpired.Clear();
            foreach(var kv in projectileAudioBorrows) {
                var b=kv.Value;
                if (b.shot==0 && Time.frameCount>b.createdAt && kv.Key!=null) ProjectileAudioBirth(kv.Key,0);
                if ((b.destroyAt>=0 && Time.frameCount>b.destroyAt) || kv.Key==null || (b.shot==0 && Time.frameCount-b.createdAt>2))
                    projectileAudioExpired.Add(kv.Key);
            }
            foreach(var p in projectileAudioExpired) ProjectileAudioRetire(p);
            if(projectileAudioOutgoing.Count==0 && projectileHostPending==0) {
                // Start may already have left the lane; retire its reserved End only on actual departure.
                if(!IsClient) FlushProjectileHost(Time.realtimeSinceStartup);
                return;
            }
            if(CaptureAuthoredAudioOrigin().plugin==null || !EnsureAuthoredAudioDeliveryScope()) return;
            if(!IsClient) {FlushProjectileHost(Time.realtimeSinceStartup);return;}
            if(!EnsureAuthoredAudioUplinkScope()) return;
            for(int i=0;i<32 && projectileAudioOutgoing.Count!=0;i++) {
                var frame=projectileAudioOutgoing.Peek();
                uint origin=LocalOriginBinding();
                if(!AuthoredAudioDeliveryWire.MatchesProjectileOrigin(frame,IsClient?mySlot:0,origin)) { authoredAudioTransportState.site7.Record(false,frame,Site7AudioTrace.Stage.Origin); projectileAudioOutgoing.Dequeue(); continue; }
                var sender=authoredAudioUplinkSender;
                if(sender==null || !sender.CanEnqueue) break;
                frame.Stream=sender.Stream;frame.Sequence=sender.NextSequence;
                var bytes=AuthoredAudioDeliveryWire.Encode(frame,ProtocolRevision);
                if(bytes==null) {authoredAudioTransportState.site7.Record(false,frame,Site7AudioTrace.Stage.Invalid);projectileAudioOutgoing.Dequeue();continue;}
                if(!sender.EnqueueOwned(bytes)) break;
                projectileAudioOutgoing.Dequeue();
            }
        }
        partial void ClearProjectileAudioScope()
        {
            foreach(var b in projectileAudioBorrows.Values) if(b.pending!=null) { b.pending.Clear(); projectileAudioPendingPool.Push(b.pending); }
            for(int i=1;i<projectileHostLanes.Length;i++) if(projectileHostLanes[i]!=null) DropProjectileHostLane(projectileHostLanes[i],Site7AudioTrace.Stage.TargetChanged);
            projectileAudioBorrows.Clear();
            projectileAudioOutgoing.Clear();
            projectileAudioExpired.Clear();
        }
        private void PlayerImpactAudioInstall(Action<string> log)
        {
            playerImpactHooksReady = false;
            playerImpactCaptureReady = false;
            try
            {
                MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                    new Type[] { typeof(string), typeof(GameObject) });
                if (post == null || !post.IsStatic || post.ReturnType != typeof(uint))
                    throw new MissingMemberException("AkSoundEngine.PostEvent(string,GameObject)");
                Harmony harmony = new Harmony("etgm.player-impact-audio");
                harmony.Patch(post,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerImpactAudioPostPrefix"));
                harmony.Patch(post, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileAudioBefore"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileAudioAfter"));
                playerImpactHooksReady = true;
                playerImpactCaptureReady = true;
                if (log != null) log("Player impact audio capture installed");
            }
            catch (Exception e)
            {
                playerImpactHooksReady = false;
                playerImpactCaptureReady = false;
                if (log != null)
                {
                    try { log("Player impact audio install failed: " + e.Message); }
                    catch (Exception) { }
                }
            }
        }

        // Harmony prefix：绝不允许抛异常穿透到原生 PostEvent 调用。
        private static void PlayerImpactAudioPostPrefix(string __0, GameObject __1)
        {
            if (playerImpactNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (!playerImpactHooksReady || !playerImpactCaptureReady) return;
                string eventName = __0;
                GameObject emitter = __1;
                if (emitter == null) return;
                string token;
                if (!PlayerImpactAudioWire.TryExtractToken(eventName, out token))
                {
                    if (PlayerImpactAudioWire.HasImpactNameShape(eventName)) plugin.playerImpactNameRejected++;
                    return;
                }
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                Projectile projectile = ProjectileAudioSource(emitter);
                if (projectile == null) return;
                GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController primary = manager == null ? null : manager.PrimaryPlayer;
                if (primary == null || !object.ReferenceEquals(projectile.Owner, primary))
                {
                    plugin.playerImpactOwnerRejected++;
                    return;
                }
                plugin.PlayerImpactCaptureImpact(token, emitter, projectile);
                plugin.playerImpactCaptureTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            }
            catch (Exception)
            {
                EtgMultiplayerPlugin failed = Instance;
                if (failed != null) failed.playerImpactCaptureFailures++;
            }
        }

        // 发送侧 origin 世代：session/wire/epoch/floor/slot 变更 → generation+1 并清空发送队列+流表。
        private bool PlayerImpactRefreshOrigin()
        {
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0) return false;
            if (IsClient)
            {
                if (mySlot <= 0 || !HasManualPeer) return false;
            }
            else if (!hosting) return false;
            int slot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (playerImpactOriginKnown && impactCaptureTail.playerImpactCaptureWire == wireSessionId
                && impactCaptureTail.playerImpactCaptureEpoch == sessionEpoch
                && impactCaptureTail.playerImpactCaptureFloor == floor && playerImpactCaptureSlot == slot) return true;
            PlayerImpactClearCaptureState();
            playerImpactOriginKnown = true;
            impactCaptureTail.playerImpactCaptureWire = wireSessionId;
            impactCaptureTail.playerImpactCaptureEpoch = sessionEpoch;
            impactCaptureTail.playerImpactCaptureFloor = floor;
            playerImpactCaptureSlot = slot;
            playerImpactGeneration = unchecked((ushort)(playerImpactGeneration + 1));
            return true;
        }

        // session/floor/wire/epoch 变化或会话结束时清空发送队列+流表（RF-4），丢弃如实计数。
        private void PlayerImpactClearCaptureState()
        {
            int dropped = playerImpactSendQueue.Count;
            playerImpactSendQueue.Clear();
            impactCaptureTail.playerImpactStreams.Clear();
            playerImpactOriginKnown = false;
            if (dropped > 0) impactCaptureTail.playerImpactSendOriginChange += dropped;
        }

        private void PlayerImpactCaptureImpact(string token, GameObject emitter, Projectile projectile)
        {
            if (!PlayerImpactRefreshOrigin())
            {
                playerImpactOriginRejects++;
                return;
            }
            PlayerImpactStream stream = PlayerImpactStreamFor(projectile);
            if (stream == null) return;
            if (stream.ordinal == ushort.MaxValue)
            {
                playerImpactOrdinalExhausted++;
                return;
            }
            float now = Time.unscaledTime;
            stream.ordinal = unchecked((ushort)(stream.ordinal + 1));
            stream.lastSeen = now;
            // 发送队列有界：满则丢最旧（计数），不阻塞捕获路径。
            if (playerImpactSendQueue.Count >= PlayerImpactSendQueueLimit)
            {
                playerImpactSendQueue.Dequeue();
                playerImpactSendQueueFull++;
            }
            Vector3 position = emitter.transform.position;
            PlayerImpactPending pending;
            pending.shotId = stream.shotId;
            pending.ordinal = stream.ordinal;
            pending.generation = playerImpactGeneration;
            pending.ownerSlot = (byte)playerImpactCaptureSlot;
            pending.sourceMillis = (uint)(now * 1000f);
            pending.x = position.x;
            pending.y = position.y;
            pending.z = position.z;
            pending.enqueuedAt = now;
            pending.token = token;
            playerImpactSendQueue.Enqueue(pending);
            playerImpactCaptured++;
        }

        private PlayerImpactStream PlayerImpactStreamFor(Projectile projectile)
        {
            PlayerImpactStream stream;
            if (impactCaptureTail.playerImpactStreams.TryGetValue(projectile, out stream))
            {
                stream.lastSeen = Time.unscaledTime;
                return stream;
            }
            if (impactCaptureTail.playerImpactStreams.Count >= PlayerImpactStreamLimit) PlayerImpactEvictStream();
            if (impactCaptureTail.playerImpactNextShotId == uint.MaxValue)
            {
                playerImpactCaptureFailures++;
                return null;
            }
            stream = new PlayerImpactStream();
            stream.shotId = ++impactCaptureTail.playerImpactNextShotId;
            stream.projectile = projectile;
            stream.lastSeen = Time.unscaledTime;
            impactCaptureTail.playerImpactStreams[projectile] = stream;
            return stream;
        }

        private void PlayerImpactEvictStream()
        {
            UnityEngine.Object oldestKey = null;
            float oldest = float.MaxValue;
            foreach (KeyValuePair<UnityEngine.Object, PlayerImpactStream> pair in impactCaptureTail.playerImpactStreams)
            {
                if (pair.Value == null) continue;
                if (pair.Value.lastSeen < oldest)
                {
                    oldest = pair.Value.lastSeen;
                    oldestKey = pair.Key;
                }
            }
            if (oldestKey != null)
            {
                impactCaptureTail.playerImpactStreams.Remove(oldestKey);
                playerImpactStreamEvicted++;
            }
            else impactCaptureTail.playerImpactStreams.Clear();
        }

        // 每帧捕获侧：origin 失效丢弃队列；发送前清 >250ms 的滞留记录（无 ACK、不重传）。
        private void PlayerImpactTickCapture()
        {
            if (!PlayerImpactRefreshOrigin())
            {
                if (playerImpactSendQueue.Count > 0)
                {
                    int dropped = playerImpactSendQueue.Count;
                    playerImpactSendQueue.Clear();
                    impactCaptureTail.playerImpactSendOriginChange += dropped;
                }
                return;
            }
            float now = Time.unscaledTime;
            while (playerImpactSendQueue.Count > 0)
            {
                PlayerImpactPending head = playerImpactSendQueue.Peek();
                if (now - head.enqueuedAt <= PlayerImpactSendStaleSeconds) break;
                playerImpactSendQueue.Dequeue();
                playerImpactSendStale++;
            }
        }

        // The transport service is owned by the existing per-plugin state box.
        private const int AuthoredAudioPeerLimit = 3, AuthoredAudioLeaseLimit = 2048;
        // 死亡当帧租约的宽限秒数。与 #368 死亡表同量级（8 s）取 1 s：只需要覆盖
        // 「同一帧捕获、同一帧或下一帧发出」这一小段，不需要跟着死亡演出走。
        private const float AuthoredAudioDyingGraceSeconds = 1f;
        private const float AuthoredAudioLeasePruneInterval = 0.2f;
        internal struct AuthoredAudioPositionTracker
        {
            private float nextPositionAt, nextActivityAt;
            private bool dormant;

            internal void Observe(float now)
            {
                nextActivityAt = now + 1f;
                dormant = false;
            }

            internal bool Poll(float now, GameObject emitter)
            {
                if (dormant || now < nextPositionAt) return false;
                nextPositionAt = now + 0.1f;
                if (now >= nextActivityAt)
                {
                    uint count = 0;
                    if (AkSoundEngine.GetPlayingIDsFromGameObject(emitter, ref count, null) == AKRESULT.AK_Success)
                        dormant = count == 0;
                    nextActivityAt = now + 0.5f;
                }
                return !dormant;
            }

            internal static bool Moved(AuthoredAudioDeliveryWire.Frame frame, Vector3 position)
            {
                float dx = position.x - frame.X, dy = position.y - frame.Y;
                return dx * dx + dy * dy >= 0.25f * 0.25f;
            }
        }
        internal sealed class AuthoredAudioPeerDelivery
        {
            internal Peer connection;
            internal uint binding;
            internal AuthoredAudioDeliverySender sender;
            internal readonly Dictionary<ulong, AuthoredAudioTrackedEmitter> emitters
                = new Dictionary<ulong, AuthoredAudioTrackedEmitter>();
            internal readonly Queue<ulong> lifecycle = new Queue<ulong>();
            // Bounded local handoff only; the existing sender still owns wire order and retry.
            internal readonly Queue<AuthoredAudioDeliveryWire.Frame> ordinary=new Queue<AuthoredAudioDeliveryWire.Frame>();
            // Account for future inverse operations at admission. Queued inverses consume
            // those same credits until transferred into the existing reliable sender.
            private const int TerminalLimit = 4 * AuthoredAudioPlaybackEmitterLimit;
            private readonly Dictionary<ulong, HashSet<string>> obligations = new Dictionary<ulong, HashSet<string>>();
            private int reserved, queuedTerminals;
            // A single ACK slot is shared in alternating turns while both lanes have work.
            // Retain the two idle-lane slots for spontaneous ordinary/terminal arrivals.
            internal bool projectileWaiting, projectileTurn;
            internal bool ProjectileSlot(bool end)
            {
                projectileWaiting=true;
                return sender.CanEnqueue && (ordinary.Count==0 || projectileTurn) &&
                    (end || ordinary.Count!=0 || sender.Count<AuthoredAudioDeliverySender.Capacity-2);
            }
            private bool OrdinaryTurn { get { return !projectileWaiting || !projectileTurn; } }
            internal static bool Inverse(AuthoredAudioDeliveryWire.Frame f)
            {
                return f.Kind == AuthoredAudioDeliveryWire.End || (f.Kind == AuthoredAudioDeliveryWire.Event &&
                    ((f.Site == 5 && f.Name.StartsWith("Stop_WPN_", StringComparison.Ordinal)) ||
                    (f.Site == 6 && f.Name == AuthoredAudioDuckStop)));
            }
            private static string SoundKey(AuthoredAudioDeliveryWire.Frame f)
            {
                if (f.Kind != AuthoredAudioDeliveryWire.Event) return null;
                if (f.Site == 6) return AuthoredAudioDuckStop;
                // A receiver owes one Cease per open firing cycle on this emitter lease, not per Wwise name.
                // A handed Play opens it, the first handed Stop closes it, and End discards the tenure.
                if (f.Site == 5 && (f.Name.StartsWith("Play_WPN_", StringComparison.Ordinal) ||
                    f.Name.StartsWith("Stop_WPN_", StringComparison.Ordinal))) return "Site5FireCycle";
                return null;
            }
            internal bool CanHandoff(AuthoredAudioDeliveryWire.Frame f)
            {
                HashSet<string> sounds;
                bool known = obligations.TryGetValue(f.EmitterLease, out sounds);
                string key = SoundKey(f);
                int used = reserved + queuedTerminals;
                if (Inverse(f)) return (known && (f.Kind == AuthoredAudioDeliveryWire.End ||
                    (key != null && sounds.Contains(key))));
                if (ordinary.Count >= AuthoredAudioDeliverySender.Capacity) return false;
                return used + (known ? 0 : 1) + (key != null && (!known || !sounds.Contains(key)) ? 1 : 0) <= TerminalLimit;
            }
            internal bool HandoffOrdinary(AuthoredAudioDeliveryWire.Frame frame,byte[] packet)
            {
                if (!CanHandoff(frame)) return false;
                bool inverse = Inverse(frame);
                if (ordinary.Count == 0 && sender.CanEnqueue && OrdinaryTurn) {
                    if (!sender.EnqueueOwned(packet)) return false;
                    projectileTurn=true;
                }
                else { ordinary.Enqueue(frame); if (inverse) queuedTerminals++; }
                HashSet<string> sounds;
                bool known = obligations.TryGetValue(frame.EmitterLease, out sounds);
                if (frame.Kind == AuthoredAudioDeliveryWire.End) {
                    if (known) { reserved -= 1 + sounds.Count; obligations.Remove(frame.EmitterLease); }
                } else {
                    string key = SoundKey(frame);
                    if (!known && !inverse) { obligations.Add(frame.EmitterLease, sounds = new HashSet<string>()); reserved++; }
                    if (key != null && sounds != null) {
                        if (inverse) { if (sounds.Remove(key)) reserved--; }
                        else if (sounds.Add(key)) reserved++;
                    }
                }
                return true;
            }
            internal void FlushOrdinary(byte revision)
            {
                for(int i=0;i<8 && ordinary.Count!=0 && sender.CanEnqueue && OrdinaryTurn;i++) {
                    var frame=ordinary.Peek();frame.Stream=sender.Stream;frame.Sequence=sender.NextSequence;
                    if(!sender.EnqueueOwned(AuthoredAudioDeliveryWire.Encode(frame,revision)))break;
                    projectileTurn=true;
                    if (Inverse(frame)) queuedTerminals--;
                    ordinary.Dequeue();
                }
            }
        }
        internal sealed class AuthoredAudioTrackedEmitter
        {
            internal AuthoredAudioDeliveryWire.Frame frame;
            internal AuthoredAudioPositionTracker position;
            internal TransportObservation.OwnerView owner;
            internal TransportObservation.EmitterView emitter;
            // #220: Site 5/6 entries track a gun tenure instead of an enemy roster entry.
            // Relayed entries belong to another machine's stream and only reserve a receiver
            // emitter slot; their Position/End frames are forwarded, never generated here.
            internal byte sourceKind;
            internal TransportObservation.GunView gun;
            internal bool relayed;
            internal byte sourceSlot;
        }
        internal struct AuthoredAudioEmitterKey : IEquatable<AuthoredAudioEmitterKey>
        {
            internal object owner, emitter;
            public bool Equals(AuthoredAudioEmitterKey other)
            { return object.ReferenceEquals(owner, other.owner) && object.ReferenceEquals(emitter, other.emitter); }
            public override bool Equals(object other)
            { return other is AuthoredAudioEmitterKey && Equals((AuthoredAudioEmitterKey)other); }
            public override int GetHashCode()
            { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(owner)
                ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(emitter); }
        }
        internal sealed class AuthoredAudioLeaseIdentity
        {
            internal ulong id;
            internal TransportObservation.OwnerView owner;
            internal TransportObservation.EmitterView emitter;
            internal TransportObservation.GunView gun;
            // 死亡当帧的租约宽限到什么时候（`unscaledTime`）。0 = 不适用（活体或非敌人）。
            // 见 `PruneAuthoredAudioLeaseIdentities` 的说明：没有这个界限，一局里死掉的每一个敌人
            // 都会把租约永久留在表里，直到吃满 `AuthoredAudioLeaseLimit`（2048）而拒绝此后所有音效。
            internal float dyingUntil;
        }
        // Host relay: the source's (slot, binding, ownerLease, emitterLease) identity maps onto
        // host-namespace wire ids so relayed frames never collide with the host's own leases.
        internal struct AuthoredAudioRelayKey : IEquatable<AuthoredAudioRelayKey>
        {
            internal int slot;
            internal uint binding;
            internal ulong owner, emitter;
            public bool Equals(AuthoredAudioRelayKey other)
            { return slot == other.slot && binding == other.binding && owner == other.owner && emitter == other.emitter; }
            public override bool Equals(object other)
            { return other is AuthoredAudioRelayKey && Equals((AuthoredAudioRelayKey)other); }
            public override int GetHashCode()
            { return slot * 397 ^ (int)binding ^ (int)owner ^ ((int)(owner >> 32) << 1) ^ (int)emitter ^ ((int)(emitter >> 32) << 2); }
        }
        internal sealed class AuthoredAudioRelayIdentity
        {
            internal ulong ownerLease, emitterLease;
            internal AuthoredAudioDeliveryWire.Frame frame;
        }
        internal sealed class AuthoredAudioUplinkEndpoint
        {
            internal PeerHandle handle;
            internal Peer connection;
            internal int slot;
            internal uint binding;
            internal readonly Dictionary<ulong,object> projectileAudience=new Dictionary<ulong,object>();
            internal readonly uint[] projectileRetired=new uint[512]; internal uint projectileHigh;
            internal object projectileEpoch=new object();
            internal readonly AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
            internal readonly Dictionary<ulong, bool> relayed = new Dictionary<ulong, bool>();
            internal readonly AuthoredAudioUplinkLane lane = new AuthoredAudioUplinkLane();
            internal ulong stalledSequence;
            internal int stalledCount;

            // A retained seat can be rebound in place, with the same Peer and handle.
            internal bool Matches(Peer peer)
            {
                return object.ReferenceEquals(connection, peer) && slot == peer.assignedSlot && binding == peer.originBinding;
            }
        }
        internal sealed class AuthoredAudioUplinkTracked
        {
            internal AuthoredAudioDeliveryWire.Frame frame;
            internal TransportObservation.GunView gun;
            internal GameObject emitter;
            internal AuthoredAudioPositionTracker position;
        }
        private readonly Dictionary<PeerHandle, AuthoredAudioPeerDelivery> authoredAudioPeers
            = new Dictionary<PeerHandle, AuthoredAudioPeerDelivery>();
        private readonly Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioOwnerIds
            = new Dictionary<object, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioEmitterIds
            = new Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioGunOwnerIds
            = new Dictionary<object, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioGunEmitterIds
            = new Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity>();
        private bool authoredAudioSackEnabled = false;
        private readonly AuthoredAudioDeliveryInbox authoredAudioInbox = new AuthoredAudioDeliveryInbox();
        internal sealed class AuthoredAudioBaselineDebtCore
        {
            private bool authoredAudioDeliveryNeedsBaseline;
            internal bool NeedsBaseline { get { return authoredAudioDeliveryNeedsBaseline; } }

            internal void RequireBaseline() { authoredAudioDeliveryNeedsBaseline = true; }
            internal void ObserveSource(bool needsBaseline)
            {
                if (needsBaseline) RequireBaseline();
            }
        }

        private readonly AuthoredAudioBaselineDebtCore authoredAudioBaselineDebt = new AuthoredAudioBaselineDebtCore();
        private bool authoredAudioHostDeliveryBusy;
        private Guid authoredAudioDeliveryWire;
        private uint authoredAudioDeliveryEpoch;
        private object authoredAudioDeliveryCaptureLease;
        private object authoredAudioDeliveryLease = new object();
        // #220 host: one bounded uplink inbox per connected client, relayed atomically to the
        // other peers and then watched by the host's own local playback lane.
        private readonly Dictionary<PeerHandle, AuthoredAudioUplinkEndpoint> authoredAudioUplinks
            = new Dictionary<PeerHandle, AuthoredAudioUplinkEndpoint>();
        private readonly Dictionary<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity> authoredAudioRelayLeases
            = new Dictionary<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity>();
        // #220 client: one bounded uplink sender to the host.
        private AuthoredAudioDeliverySender authoredAudioUplinkSender;
        private readonly Dictionary<object, AuthoredAudioUplinkTracked> authoredAudioUplinkTracked
            = new Dictionary<object, AuthoredAudioUplinkTracked>();

        internal sealed class AuthoredAudioTransportState
        {
            internal readonly global::EtgMultiplayer.AuthoredAudioTransport Transport = new global::EtgMultiplayer.AuthoredAudioTransport();
            internal ulong authoredAudioNextStream, authoredAudioNextLease;
            internal float authoredAudioLeasePruneAt;
            internal bool authoredAudioDeliveryScopeSet, authoredAudioDeliveryClient;
            internal int authoredAudioDeliveryFloor;
            internal PeerHandle authoredAudioDeliveryHost;
            internal int authoredAudioUplinkRoundRobin;
            internal bool authoredAudioUplinkScopeSet;
            internal Guid authoredAudioUplinkWire;
            internal uint authoredAudioUplinkEpoch;
            internal int authoredAudioUplinkFloor, authoredAudioUplinkSlot;
            internal PeerHandle authoredAudioUplinkHost;
            internal readonly Queue<object> authoredAudioUplinkLifecycle = new Queue<object>();
            internal readonly List<PeerHandle> authoredAudioExpiredPeers = new List<PeerHandle>(AuthoredAudioPeerLimit);
            internal readonly List<AuthoredAudioPeerDelivery> authoredAudioDestinations = new List<AuthoredAudioPeerDelivery>(AuthoredAudioPeerLimit);
            internal readonly List<byte[]> authoredAudioPackets = new List<byte[]>(AuthoredAudioPeerLimit);
            internal readonly List<AuthoredAudioPeerDelivery> authoredAudioSendPeers = new List<AuthoredAudioPeerDelivery>(AuthoredAudioPeerLimit);
            internal readonly List<object> authoredAudioExpiredOwners = new List<object>();
            internal readonly List<AuthoredAudioEmitterKey> authoredAudioExpiredEmitters = new List<AuthoredAudioEmitterKey>();
            internal readonly List<AuthoredAudioUplinkEndpoint> authoredAudioEndpoints = new List<AuthoredAudioUplinkEndpoint>(AuthoredAudioPeerLimit);
            internal readonly Site7AudioTrace site7=new Site7AudioTrace();
            internal readonly List<AuthoredAudioRelayKey> authoredAudioRetiredRelays = new List<AuthoredAudioRelayKey>();
        }

        private readonly AuthoredAudioTransportState authoredAudioTransportState = new AuthoredAudioTransportState();

        partial void ReadProjectileHostBinding(ref uint binding);
        partial void ReadProjectileSessionTimeout(Peer peer,ref float timeout);
        static partial void CheckProjectileRecipient(Peer peer,float timeout,ref bool ready);
        internal static bool ProjectileRecipientReady(Peer peer,float timeout)
        { bool ready=false; CheckProjectileRecipient(peer,timeout,ref ready);return ready; }
        partial void LookupRetiredProjectile(int slot,ulong binding,ref bool retired);
        internal struct AuthoredAudioTransportPort
        {
            internal readonly global::EtgMultiplayer.EtgMultiplayerPlugin Plugin;
            internal AuthoredAudioTransportPort(global::EtgMultiplayer.EtgMultiplayerPlugin plugin) { Plugin = plugin; }
            internal bool IsCurrent { get { return object.ReferenceEquals(Instance, Plugin); } }
            internal bool StageProjectileRelay(AuthoredAudioUplinkEndpoint source,AuthoredAudioDeliveryWire.Frame frame,float now) {return Plugin.StageProjectileRelay(source,frame,now);}
            internal void RetireProjectileRelay(AuthoredAudioUplinkEndpoint source) {Plugin.RetireProjectileRelay(source);}
            internal bool HasCaptureOrigin() { return Plugin.CaptureAuthoredAudioOrigin().plugin != null; }
            internal bool HasEnemy(int id) { return Plugin.enemyStates.ContainsKey(id); }
            internal bool JournalNeedsBaseline { get { return Plugin.authoredAudioJournal.NeedsBaseline; } }
            internal int JournalCount { get { return Plugin.authoredAudioJournal.Count; } }
            internal bool TryPeek(out ulong sequence, out TransportObservation observation)
            { return TransportObservation.TryPeek(Plugin, out sequence, out observation); }
            internal void Acknowledge(ulong sequence) { Plugin.authoredAudioJournal.Acknowledge(sequence); }
            internal bool HasPostsInFlight { get { return Plugin.authoredAudioPostScope.HasPostsInFlight; } }
            internal void ClearUplinkBinding() { Plugin.authoredAudioPostScope.ClearUplinkBinding(); }
            internal bool MatchesUplinkBinding(uint binding) { return Plugin.authoredAudioPostScope.MatchesUplinkBinding(binding); }
            internal void BindUplink(uint binding) { Plugin.authoredAudioPostScope.BindUplink(binding); }
            internal void ClearAuthoredAudioPlayback() { Plugin.ClearAuthoredAudioPlayback(); }
            internal void DrainAuthoredAudioPlaybackCleanup() { Plugin.DrainAuthoredAudioPlaybackCleanup(); }
            internal void AuthoredAudioValidateGunTenures() { Plugin.AuthoredAudioValidateGunTenures(); }
            internal void TickAuthoredAudioPlayback() { Plugin.TickAuthoredAudioPlayback(); }
            internal bool RetiredProjectile(int slot,ulong binding) { bool retired=false; Plugin.LookupRetiredProjectile(slot,binding,ref retired); return retired; }
            internal bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer) { return Plugin.RemoteIdentityAdmitted(slot, binding, peer); }
            internal global::EtgMultiplayer.SendResult TrySendWorldPacketToPeer(byte[] packet, global::EtgMultiplayer.PeerHandle peer)
            { return Plugin.TrySendWorldPacketToPeer(packet, peer); }
            internal global::UnityEngine.GameObject AuthoredAudioGunObject(global::UnityEngine.Object gun)
            { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioGunObject(gun); }
            internal int AuthoredAudioPluginLocalSlot() { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPluginLocalSlot(); }
            internal void ClearAuthoredAudioUplinkLane(global::EtgMultiplayer.AuthoredAudioUplinkLane lane) { Plugin.ClearAuthoredAudioUplinkLane(lane); }
            internal bool ApplyAuthoredAudioUplinkHead(AuthoredAudioUplinkEndpoint endpoint,
                global::EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame, byte[] packet, out bool consumed, out bool held)
            { return Plugin.ApplyAuthoredAudioUplinkHead(endpoint, frame, packet, out consumed, out held); }

            internal byte ProtocolRevision { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.ProtocolRevision; } }
            internal byte AuthoredAudioSourceEnemy { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioSourceEnemy; } }
            internal byte AuthoredAudioSourceGun { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioSourceGun; } }
            internal byte AuthoredAudioSourceDuck { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioSourceDuck; } }
            internal int AuthoredAudioPeerLimit { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPeerLimit; } }
            internal int AuthoredAudioLeaseLimit { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioLeaseLimit; } }
            internal int AuthoredAudioPlaybackBudget { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPlaybackBudget; } }
            internal int AuthoredAudioPlaybackEmitterLimit { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPlaybackEmitterLimit; } }
            internal int AuthoredAudioPlaybackHoldBudget { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPlaybackHoldBudget; } }
            internal int AuthoredAudioPlaybackRetryLimit { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPlaybackRetryLimit; } }
            internal float PeerTimeout { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.PeerTimeout; } }
            internal float SessionPeerTimeout(Peer peer) {float timeout=PeerTimeout;Plugin.ReadProjectileSessionTimeout(peer,ref timeout);return timeout;}
            internal float AuthoredAudioLeasePruneInterval { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioLeasePruneInterval; } }
            internal float AuthoredAudioDyingGraceSeconds { get { return global::EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioDyingGraceSeconds; } }
            internal bool IsClient { get { return Plugin.IsClient; } }
            internal bool sessionStarted { get { return Plugin.sessionStarted; } }
            internal bool hosting { get { return Plugin.hosting; } }
            internal uint sessionEpoch { get { return Plugin.sessionEpoch; } }
            internal global::System.Guid wireSessionId { get { return Plugin.wireSessionId; } }
            internal global::EtgMultiplayer.PeerHandle manualPeer { get { return Plugin.manualPeer; } }
            internal int myFloor { get { return Plugin.myFloor; } }
            internal int hostFloorCounter { get { return Plugin.hostFloorCounter; } }
            internal uint ProjectileHostBinding() {uint binding=0;Plugin.ReadProjectileHostBinding(ref binding);return binding;}
            internal uint localOriginBinding { get { return Plugin.localOriginBinding; } }
            internal object authoredAudioCaptureLease { get { return Plugin.authoredAudioCaptureLease; } }
            internal global::System.Collections.Generic.Dictionary<global::EtgMultiplayer.PeerHandle, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer> peers { get { return Plugin.peers; } }
            internal global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer> remotePlayers { get { return Plugin.remotePlayers; } }
            internal global::System.Collections.Generic.Dictionary<global::EtgMultiplayer.PeerHandle, AuthoredAudioPeerDelivery> authoredAudioPeers { get { return Plugin.authoredAudioPeers; } }
            internal global::System.Collections.Generic.Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioOwnerIds { get { return Plugin.authoredAudioOwnerIds; } }
            internal global::System.Collections.Generic.Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioEmitterIds { get { return Plugin.authoredAudioEmitterIds; } }
            internal global::System.Collections.Generic.Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioGunOwnerIds { get { return Plugin.authoredAudioGunOwnerIds; } }
            internal global::System.Collections.Generic.Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioGunEmitterIds { get { return Plugin.authoredAudioGunEmitterIds; } }
            internal bool authoredAudioSackEnabled { get { return Plugin.authoredAudioSackEnabled; } }
            internal global::EtgMultiplayer.AuthoredAudioDeliveryInbox authoredAudioInbox { get { return Plugin.authoredAudioInbox; } }
            internal AuthoredAudioBaselineDebtCore authoredAudioBaselineDebt { get { return Plugin.authoredAudioBaselineDebt; } }
            internal bool authoredAudioHostDeliveryBusy { get { return Plugin.authoredAudioHostDeliveryBusy; } set { Plugin.authoredAudioHostDeliveryBusy = value; } }
            internal global::System.Guid authoredAudioDeliveryWire { get { return Plugin.authoredAudioDeliveryWire; } set { Plugin.authoredAudioDeliveryWire = value; } }
            internal uint authoredAudioDeliveryEpoch { get { return Plugin.authoredAudioDeliveryEpoch; } set { Plugin.authoredAudioDeliveryEpoch = value; } }
            internal object authoredAudioDeliveryCaptureLease { get { return Plugin.authoredAudioDeliveryCaptureLease; } set { Plugin.authoredAudioDeliveryCaptureLease = value; } }
            internal object authoredAudioDeliveryLease { get { return Plugin.authoredAudioDeliveryLease; } set { Plugin.authoredAudioDeliveryLease = value; } }
            internal global::System.Collections.Generic.Dictionary<global::EtgMultiplayer.PeerHandle, AuthoredAudioUplinkEndpoint> authoredAudioUplinks { get { return Plugin.authoredAudioUplinks; } }
            internal global::System.Collections.Generic.Dictionary<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity> authoredAudioRelayLeases { get { return Plugin.authoredAudioRelayLeases; } }
            internal global::EtgMultiplayer.AuthoredAudioDeliverySender authoredAudioUplinkSender { get { return Plugin.authoredAudioUplinkSender; } set { Plugin.authoredAudioUplinkSender = value; } }
            internal global::System.Collections.Generic.Dictionary<object, AuthoredAudioUplinkTracked> authoredAudioUplinkTracked { get { return Plugin.authoredAudioUplinkTracked; } }
            internal AuthoredAudioTransportState authoredAudioTransportState { get { return Plugin.authoredAudioTransportState; } }

        }

        // Typed value views retain capture identity without boxing or per-tick delegates.
        internal struct TransportObservation
        {
            private AuthoredAudioObservation value;
            internal static bool TryPeek(global::EtgMultiplayer.EtgMultiplayerPlugin plugin, out ulong sequence, out TransportObservation result)
            {
                AuthoredAudioObservation observation;
                bool found = plugin.authoredAudioJournal.TryPeek(out sequence, out observation);
                result = new TransportObservation { value = observation };
                return found;
            }
            internal bool Current(global::EtgMultiplayer.EtgMultiplayerPlugin plugin) { return plugin.AuthoredAudioObservationCurrent(value); }
            internal ulong sequence { get { return value.sequence; } }
            internal byte site { get { return value.site; } }
            internal byte sourceKind { get { return value.sourceKind; } }
            internal byte frameKind { get { return value.frameKind; } }
            internal string eventName { get { return value.eventName; } }
            internal uint createdMs { get { return value.createdMs; } }
            internal float x { get { return value.x; } }
            internal float y { get { return value.y; } }
            internal float z { get { return value.z; } }
            internal bool positionKnown { get { return value.positionKnown; } }
            internal global::UnityEngine.GameObject emitter { get { return value.emitter; } }

            internal OwnerView owner { get { return OwnerView.From(this); } }
            internal EmitterView emitterOwner { get { return EmitterView.From(this); } }
            internal GunView gunSource { get { return GunView.From(this); } }

            internal struct OwnerView
            {
                private AuthoredAudioEnemyOwner value;
                internal static OwnerView From(TransportObservation observation) { return new OwnerView { value = observation.value.owner }; }
                internal global::UnityEngine.Object source { get { return value.source; } }
                internal global::UnityEngine.Transform sourceParent { get { return value.sourceParent; } }
                internal string childSlot { get { return value.childSlot; } }
                internal int id { get { return value.id; } }
                internal int site { get { return value.site; } }
                internal int floor { get { return value.floor; } }
                internal string guid { get { return value.guid; } }
                internal object lease { get { return value.lease; } }
                internal global::AIActor actor { get { return value.actor; } }
                internal bool HasActorState { get { return value.state != null && object.ReferenceEquals(value.state.actor, value.actor); } }
                internal bool Current(global::EtgMultiplayer.EtgMultiplayerPlugin plugin)
                { return plugin.AuthoredAudioEnemyOwnerCurrent(value, value.source, value.site); }
                internal bool HasCurrentLease(global::EtgMultiplayer.EtgMultiplayerPlugin plugin, object key)
                {
                    EnemyState current;
                    return plugin.enemyStates.TryGetValue(value.id, out current) && object.ReferenceEquals(current, value.state)
                        && object.ReferenceEquals(current.actor, value.actor) && object.ReferenceEquals(current.authoredAudioLease, key);
                }
            }

            internal struct EmitterView
            {
                private AuthoredAudioEmitterOwner value;
                internal static EmitterView From(TransportObservation observation) { return new EmitterView { value = observation.value.emitterOwner }; }
                internal global::UnityEngine.GameObject emitter { get { return value.emitter; } }
                internal object lease { get { return value.lease; } }
                internal bool Current() { return AuthoredAudioEmitterOwnerCurrent(value, value.emitter); }
            }

            internal struct GunView
            {
                private AuthoredAudioGunSource value;
                internal static GunView From(TransportObservation observation) { return new GunView { value = observation.value.gunSource }; }
                internal global::UnityEngine.Object gun { get { return value.gun; } }
                internal int slot { get { return value.slot; } }
                internal ushort gunId { get { return value.gunId; } }
                internal object ownerLease { get { return value.ownerLease; } }
                internal object emitterLease { get { return value.emitterLease; } }
                internal string guid { get { return value.guid; } }
                internal bool Current(global::EtgMultiplayer.EtgMultiplayerPlugin plugin) { return plugin.AuthoredAudioGunSourceCurrent(value); }
            }
        }

        private void ClearAuthoredAudioTransport()
        { authoredAudioTransportState.Transport.ClearAuthoredAudioTransport(new AuthoredAudioTransportPort(this)); }

        private bool EnsureAuthoredAudioDeliveryScope()
        { return authoredAudioTransportState.Transport.EnsureAuthoredAudioDeliveryScope(new AuthoredAudioTransportPort(this)); }

        private void TickAuthoredAudioTransport()
        { authoredAudioTransportState.Transport.TickAuthoredAudioTransport(new AuthoredAudioTransportPort(this)); }

        private bool OutsideAuthoredAudioRange(Peer destination, byte site, byte kind, string name, float x, float y)
        { return authoredAudioTransportState.Transport.OutsideAuthoredAudioRange(new AuthoredAudioTransportPort(this), destination, site, kind, name, x, y); }

        private void TickAuthoredAudioHostDelivery()
        { authoredAudioTransportState.Transport.TickAuthoredAudioHostDelivery(new AuthoredAudioTransportPort(this)); }

        private bool TryFlushAuthoredAudioPacket(global::EtgMultiplayer.AuthoredAudioDeliverySender sender, global::EtgMultiplayer.PeerHandle target, float now)
        { return authoredAudioTransportState.Transport.TryFlushAuthoredAudioPacket(new AuthoredAudioTransportPort(this), sender, target, now); }

        private void TickAuthoredAudioEmitterLifecycle(AuthoredAudioPeerDelivery peer)
        { authoredAudioTransportState.Transport.TickAuthoredAudioEmitterLifecycle(new AuthoredAudioTransportPort(this), peer); }

        private void PruneAuthoredAudioLeaseIdentities()
        { authoredAudioTransportState.Transport.PruneAuthoredAudioLeaseIdentities(new AuthoredAudioTransportPort(this)); }

        private void HandleAuthoredAudioDelivery(byte[] packet)
        { authoredAudioTransportState.Transport.HandleAuthoredAudioDelivery(new AuthoredAudioTransportPort(this), packet); }

        private void FlushAuthoredAudioAck(global::EtgMultiplayer.AuthoredAudioDeliveryInbox inbox, global::EtgMultiplayer.PeerHandle target)
        { authoredAudioTransportState.Transport.FlushAuthoredAudioAck(new AuthoredAudioTransportPort(this), inbox, target); }

        private void TrySendAuthoredAudioAck(global::EtgMultiplayer.AuthoredAudioDeliveryInbox inbox, ulong sequence, global::EtgMultiplayer.PeerHandle target)
        { authoredAudioTransportState.Transport.TrySendAuthoredAudioAck(new AuthoredAudioTransportPort(this), inbox, sequence, target); }

        private void HandleAuthoredAudioDeliveryAck(byte[] packet, Peer connection)
        { authoredAudioTransportState.Transport.HandleAuthoredAudioDeliveryAck(new AuthoredAudioTransportPort(this), packet, connection); }

        private void ClearAuthoredAudioUplinkSend()
        { authoredAudioTransportState.Transport.ClearAuthoredAudioUplinkSend(new AuthoredAudioTransportPort(this)); }

        private bool EnsureAuthoredAudioUplinkScope()
        { return authoredAudioTransportState.Transport.EnsureAuthoredAudioUplinkScope(new AuthoredAudioTransportPort(this)); }

        private void TickAuthoredAudioUplinkSend()
        { authoredAudioTransportState.Transport.TickAuthoredAudioUplinkSend(new AuthoredAudioTransportPort(this)); }

        private void TickAuthoredAudioUplinkLifecycle()
        { authoredAudioTransportState.Transport.TickAuthoredAudioUplinkLifecycle(new AuthoredAudioTransportPort(this)); }

        private void FlushAuthoredAudioUplinkSender(int budget)
        { authoredAudioTransportState.Transport.FlushAuthoredAudioUplinkSender(new AuthoredAudioTransportPort(this), budget); }

        private void HandleAuthoredAudioUplinkAck(byte[] packet)
        { authoredAudioTransportState.Transport.HandleAuthoredAudioUplinkAck(new AuthoredAudioTransportPort(this), packet); }

        private void ClearAuthoredAudioUplinks()
        { authoredAudioTransportState.Transport.ClearAuthoredAudioUplinks(new AuthoredAudioTransportPort(this)); }

        private void HandleAuthoredAudioUplink(byte[] packet, Peer connection)
        { authoredAudioTransportState.Transport.HandleAuthoredAudioUplink(new AuthoredAudioTransportPort(this), packet, connection); }

        private void RetireAuthoredAudioUplink(global::EtgMultiplayer.PeerHandle handle)
        { authoredAudioTransportState.Transport.RetireAuthoredAudioUplink(new AuthoredAudioTransportPort(this), handle); }

        private void RetireAuthoredAudioRelays(AuthoredAudioUplinkEndpoint endpoint)
        { authoredAudioTransportState.Transport.RetireAuthoredAudioRelays(new AuthoredAudioTransportPort(this), endpoint); }

        private void TickAuthoredAudioUplinkEndpoints()
        { authoredAudioTransportState.Transport.TickAuthoredAudioUplinkEndpoints(new AuthoredAudioTransportPort(this)); }

        private int TickAuthoredAudioUplinkEndpoint(AuthoredAudioUplinkEndpoint endpoint, int budget)
        { return authoredAudioTransportState.Transport.TickAuthoredAudioUplinkEndpoint(new AuthoredAudioTransportPort(this), endpoint, budget); }

        private bool TryRelayAuthoredAudioFrame(AuthoredAudioUplinkEndpoint endpoint, global::EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame, out bool relayed)
        { return authoredAudioTransportState.Transport.TryRelayAuthoredAudioFrame(new AuthoredAudioTransportPort(this), endpoint, frame, out relayed); }

        private void SendAuthoredAudioRelayEnd(AuthoredAudioRelayKey key)
        { authoredAudioTransportState.Transport.SendAuthoredAudioRelayEnd(new AuthoredAudioTransportPort(this), key); }

        private const float PlayerImpactDiagnosticSeconds = 10f;
        private readonly PlayerImpactAudioRuntime.State impactRuntime = new PlayerImpactAudioRuntime.State(MaxPeers);

        private readonly GameObject[] playerImpactEmitters
            = new GameObject[PlayerImpactAudioRuntime.PlayerImpactPlaybackEmitterLimit];
        private long playerImpactSent, playerImpactPackets;
        private long playerImpactSendFailed;
        private long playerImpactSendTicks;
        private long playerImpactRecv, playerImpactPlayed;
        private long playerImpactRecvDup, playerImpactRecvOutOfOrder;
        private long playerImpactRecvOldBinding, playerImpactRecvOwnSlot, playerImpactRecvStale;

        // W-8 每帧入口：cheap return（无会话/无 hooks/无状态时不遍历任何表）。
        private void TickPlayerImpactAudio(float dt)
        {
            ProjectileAudioTick();
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactAudioRuntime.Clear(impactRuntime);
                if (playerImpactOriginKnown || playerImpactSendQueue.Count > 0)
                    PlayerImpactClearCaptureState();
                return;
            }
            if (IsClient && mySlot <= 0)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactAudioRuntime.Clear(impactRuntime);
                return;
            }
            if (!playerImpactHooksReady && !impactRuntime.playerImpactRuntimeActive) return;
            if (!PlayerImpactRuntimeScopeCurrent())
            {
                PlayerImpactAudioRuntime.Clear(impactRuntime);
            }
            impactRuntime.playerImpactRuntimeActive = true;
            PlayerImpactTickCapture();
            PlayerImpactFlushSends();
            PlayerImpactAudioRuntime.TickPlayback(impactRuntime, this, ref playerImpactPlayed, ref playerImpactRecvStale);
            PlayerImpactTickDiagnostics();
        }

        private bool PlayerImpactRuntimeScopeCurrent()
        {
            if (IsClient && mySlot <= 0) return false;
            int slot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            return PlayerImpactAudioRuntime.ScopeCurrent(impactRuntime, wireSessionId, sessionEpoch, floor, slot);
        }

        // client 收 host 广播（W-5 分发）。
        private void HandlePlayerImpactAudio(byte[] data)
        {
            if (!IsClient) return;
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            if (packet.ownerSlot == mySlot)
            {
                playerImpactRecvOwnSlot += packet.records.Length;
                return;
            }
            PlayerImpactAcceptPacket(packet, packet.ownerSlot);
        }

        // host 收 client 上行（W-3 分支）：本地播放 + 广播给全部 client（保留源 ownerSlot）。
        private void HandlePlayerImpactAudioUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            int sourceSlot = connection.assignedSlot;
            if (sourceSlot <= 0)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            // 源槽取连接分配结果，不信包内自称。
            if (packet.ownerSlot != sourceSlot)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAcceptPacket(packet, sourceSlot);
            if (!BroadcastWorldPacket(data)) playerImpactSendFailed++;
        }

        private void PlayerImpactAcceptPacket(PlayerImpactAudioPacket packet, int slotIndex)
        {
            // These per-plugin counters are also read by the existing playback probes.
            PlayerImpactAudioRuntime.Accept(impactRuntime, packet, slotIndex, this, ref playerImpactRecv,
                ref playerImpactRecvDup, ref playerImpactRecvOutOfOrder, ref playerImpactRecvOldBinding);
        }

        // 发送侧：每 tick 每源槽最多 1 包、≤15 记录；无 ACK、不重传，失败/过龄如实计数。
        private void PlayerImpactFlushSends()
        {
            if (playerImpactSendQueue.Count == 0) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = playerImpactSendQueue.Count < PlayerImpactAudioWire.MaxRecords
                ? playerImpactSendQueue.Count : PlayerImpactAudioWire.MaxRecords;
            PlayerImpactAudioRecord[] records = new PlayerImpactAudioRecord[count];
            for (int i = 0; i < count; i++)
            {
                PlayerImpactPending pending = playerImpactSendQueue.Dequeue();
                records[i].shotId = pending.shotId;
                records[i].ordinal = pending.ordinal;
                records[i].sourceMillis = pending.sourceMillis;
                records[i].x = pending.x;
                records[i].y = pending.y;
                records[i].z = pending.z;
                records[i].token = pending.token;
            }
            byte[] packet = PlayerImpactAudioWire.Encode((byte)playerImpactCaptureSlot,
                playerImpactGeneration, records, 0, count, ProtocolRevision);
            if (packet == null)
            {
                playerImpactSendFailed += count;
                return;
            }
            bool sent = false;
            if (IsClient)
            {
                if (!HasManualPeer) impactRuntime.playerImpactSendNotConnected += count;
                else
                {
                    SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                    if (result == SendResult.Sent) sent = true;
                    else if (result == SendResult.NotConnected) impactRuntime.playerImpactSendNotConnected += count;
                    else if (result == SendResult.WouldBlock || result == SendResult.BufferConsumed)
                        impactRuntime.playerImpactSendWouldBlock += count;
                    else playerImpactSendFailed += count;
                }
            }
            else
            {
                sent = BroadcastWorldPacket(packet);
                if (!sent) impactRuntime.playerImpactSendNotConnected += count;
            }
            if (sent)
            {
                playerImpactSent += count;
                playerImpactPackets++;
                impactRuntime.playerImpactBytes += packet.Length;
            }
            playerImpactSendTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        uint PlayerImpactAudioRuntime.IPlayback.NowMillis
        {
            get { return (uint)(Time.unscaledTime * 1000f); }
        }

        bool PlayerImpactAudioRuntime.IPlayback.Play(PlayerImpactAudioRecord entry)
        {
            GameObject emitter = PlayerImpactNextEmitter();
            if (emitter == null)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
                return false;
            }
            string eventName = PlayerImpactAudioWire.BuildEventName(entry.token);
            if (string.IsNullOrEmpty(eventName)) return false;
            emitter.transform.position = new Vector3(entry.x, entry.y, entry.z);
            try
            {
                if (AkSoundEngine.SetObjectPosition(emitter, entry.x, entry.y, entry.y,
                    0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) return false;
                playerImpactNativePlaybackDepth++;
                try { AkSoundEngine.PostEvent(eventName, emitter); }
                finally { playerImpactNativePlaybackDepth--; }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private GameObject PlayerImpactNextEmitter()
        {
            if (!impactRuntime.playerImpactEmittersAttempted)
            {
                impactRuntime.playerImpactEmittersAttempted = true;
                for (int i = 0; i < playerImpactEmitters.Length; i++) PlayerImpactEnsureEmitter(i);
            }
            int index = impactRuntime.playerImpactEmitterCursor;
            impactRuntime.playerImpactEmitterCursor = (impactRuntime.playerImpactEmitterCursor + 1) % playerImpactEmitters.Length;
            if (playerImpactEmitters[index] == null) PlayerImpactEnsureEmitter(index);
            return playerImpactEmitters[index];
        }

        private void PlayerImpactEnsureEmitter(int index)
        {
            if (playerImpactEmitters[index] != null) return;
            try
            {
                GameObject emitter = new GameObject("EtgmImpactAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    impactRuntime.playerImpactEmitterPoolExhausted++;
                    UnityEngine.Object.Destroy(emitter);
                    return;
                }
                emitter.AddComponent<OwnedAudioEmitter>();
                playerImpactEmitters[index] = emitter;
            }
            catch (Exception)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
            }
        }

        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value)
        {
            OwnedAudioEmitter.MarkRegistered(target, value);
        }

        // 固定周期诊断行（T-6 analyze 按字段名读）。
        private void PlayerImpactTickDiagnostics()
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (impactRuntime.playerImpactDiagnosticAt >= 0f && now - impactRuntime.playerImpactDiagnosticAt < PlayerImpactDiagnosticSeconds) return;
            impactRuntime.playerImpactDiagnosticAt = now;
            LogBoth("[impact-audio] captured=" + playerImpactCaptured
                + " sent=" + playerImpactSent
                + " recv=" + playerImpactRecv
                + " played=" + playerImpactPlayed
                + " bytes=" + impactRuntime.playerImpactBytes
                + " packets=" + playerImpactPackets
                + " queueFull=" + playerImpactSendQueueFull
                + " stale=" + (playerImpactSendStale + playerImpactRecvStale)
                + " capacity=" + impactRuntime.playerImpactRecvCapacity
                + " dup=" + playerImpactRecvDup
                + " outOfOrder=" + playerImpactRecvOutOfOrder
                + " oldBinding=" + playerImpactRecvOldBinding
                + " ownSlot=" + playerImpactRecvOwnSlot
                + " nameRejected=" + playerImpactNameRejected
                + " ownerRejected=" + playerImpactOwnerRejected
                + " originRejects=" + playerImpactOriginRejects
                + " streamEvicted=" + playerImpactStreamEvicted
                + " ordinalExhausted=" + playerImpactOrdinalExhausted
                + " captureFailures=" + playerImpactCaptureFailures
                + " captureTicks=" + playerImpactCaptureTicks
                + " sendTicks=" + playerImpactSendTicks
                + " playTicks=" + impactRuntime.playerImpactPlayTicks
                + " frameDrops=" + impactRuntime.playerImpactFrameDrops
                + " pumpOverflow=" + pumpOverflow
                + " notConnected=" + impactRuntime.playerImpactSendNotConnected
                + " wouldBlock=" + impactRuntime.playerImpactSendWouldBlock
                + " sendFailed=" + playerImpactSendFailed
                + " emitterPoolExhausted=" + impactRuntime.playerImpactEmitterPoolExhausted
                + " playFailures=" + impactRuntime.playerImpactPlayFailures + authoredAudioTransportState.site7.Summary());
        }
    }
}
