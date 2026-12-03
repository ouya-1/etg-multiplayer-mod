using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void RemoteCollisionTests()
        {
            TargetCollisionTests();
            MinorPreCollisionTests();
            KickableObject item;
            EtgMultiplayerPlugin host=Setup(false,out item);
            host.InstallKickableHooks(new HarmonyLib.Harmony());
            SpeculativeRigidbody remote=new SpeculativeRigidbody();
            host.remoteTargetBodies.Add(1,remote);
            Peer peer=new Peer();host.remotePlayers.Add(1,peer);
            CollisionData collision=new CollisionData {
                OtherRigidbody=remote,Normal=new Vector2(-1,0),Contact=new Vector2(1,0)
            };
            PhysicsEngine.SkipCollision=false;
            host.RemoteKickablePreCollision(remote,null,item.specRigidbody,null);
            Check(!PhysicsEngine.SkipCollision,"remote body permits live barrel collision");
            item.specRigidbody.Velocity=new Vector2(5,0);
            KickableMotionPostfix(item);
            KickableEvent rolling;
            Check(host.broadcasts.Count==1 && KickableWire.TryRead(host.broadcasts[0],Magic,ProtocolRevision,false,out rolling)
                && rolling.Flags==KickableWire.Rolling,"native motion publishes rolling before collision");
            Check(!KickablePlayerCollisionPrefix(item,collision),"standing remote is resolved without native PlayerController");
            Check(!item.minor.IsBroken,"standing remote does not shatter barrel");
            typeof(KickableObject).GetMethod("OnCollision",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(item,new object[]{collision});
            Check(item.specRigidbody.Velocity.sqrMagnitude==0,"native barrel collision stops at remote body");
            KickableEvent stopped;
            Check(host.broadcasts.Count==2 && KickableWire.TryRead(host.broadcasts[1],Magic,ProtocolRevision,false,out stopped)
                && stopped.Flags==0,"native stop publishes barrel motion");
            peer.remoteGunState=8;
            KickablePlayerCollisionPrefix(item,collision);
            Check(item.minor.IsBroken && item.minor.BrokenAnimation==item.RollingBreakAnim
                && item.minor.destroyOnBreak && !item.minor.makeParallelOnBreak && !item.minor.explodesOnBreak,
                "remote roll selects native safe break semantics");
            PhysicsEngine.SkipCollision=false;
            host.RemoteKickablePreCollision(remote,null,item.specRigidbody,null);
            Check(PhysicsEngine.SkipCollision,"broken barrel no longer blocks remote");
            PhysicsEngine.SkipCollision=false;
            host.RemoteKickablePreCollision(remote,null,new SpeculativeRigidbody(),null);
            Check(PhysicsEngine.SkipCollision,"ordinary obstacle remains ignored by remote target");
            host=Setup(false,out item);
            Check(KickablePlayerCollisionPrefix(item,collision),"local player keeps native collision callback");
            host.remoteTargetBodies.Add(1,remote);host.remotePlayers.Add(1,peer);
            item.RollingDestroysSafely=false;
            KickablePlayerCollisionPrefix(item,collision);
            Check(!item.minor.IsBroken,"authored unsafe barrel does not become safe");
            host.sessionStarted=false;
            Check(KickablePlayerCollisionPrefix(item,collision),"offline callback remains native");
            host=Setup(true,out item);
            Check(KickablePlayerCollisionPrefix(item,collision),"client does not decide remote barrel outcome");
        }

        private static void MinorPreCollisionTests()
        {
            foreach (bool remoteFirst in new[] { true,false })
            {
                KickableObject item;
                EtgMultiplayerPlugin host=Setup(false,out item);
                SpeculativeRigidbody remote=new SpeculativeRigidbody();
                host.remoteTargetBodies.Add(1,remote);
                remote.OnPreRigidbodyCollision=host.RemoteKickablePreCollision;
                MinorBreakable scenery=new MinorBreakable();
                SpeculativeRigidbody obstacle=new SpeculativeRigidbody { minor=scenery };
                SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate native=(SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate)
                    Delegate.CreateDelegate(typeof(SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate),scenery,"OnPreCollision");
                obstacle.OnPreRigidbodyCollision=native;
                PhysicsEngine.RunNativePreCollision(remoteFirst?remote:obstacle,new PixelCollider(),
                    remoteFirst?obstacle:remote,new PixelCollider());
                Check(scenery.IsBroken && PhysicsEngine.SkipCollision,
                    "native second callback breaks scenery despite skip: remoteFirst="+remoteFirst);
                scenery.IsBroken=false;scenery.BreakCalls=0;
                int obstacleCallbacks=0;
                obstacle.OnPreRigidbodyCollision=delegate(SpeculativeRigidbody own,PixelCollider ownCollider,
                    SpeculativeRigidbody other,PixelCollider otherCollider) {
                    obstacleCallbacks++;
                    if (RemoteKickableMinorCollisionPrefix(scenery,other)) native(own,ownCollider,other,otherCollider);
                };
                object result=PhysicsEngine.RunNativePreCollision(remoteFirst?remote:obstacle,new PixelCollider(),
                    remoteFirst?obstacle:remote,new PixelCollider());
                Check(obstacleCallbacks==1 && scenery.BreakCalls==0 && result==null,
                    "remote proxy cannot break non-barrel in either native callback order: remoteFirst="+remoteFirst);
                Check(RemoteKickableMinorCollisionPrefix(item.minor,remote),"registered live barrel preserves native pre collision");
                SpeculativeRigidbody local=new SpeculativeRigidbody { gameActor=new PlayerController() };
                PhysicsEngine.RunNativePreCollision(local,new PixelCollider(),obstacle,new PixelCollider());
                Check(scenery.IsBroken,"local player keeps native scenery break");
                Check(RemoteKickableMinorCollisionPrefix(scenery,new SpeculativeRigidbody { projectile=new Projectile() }),
                    "ordinary projectile keeps native scenery collision");
                host.IsClient=true;
                Check(RemoteKickableMinorCollisionPrefix(scenery,remote),"client keeps existing environment collision authority");
                host.IsClient=false;host.sessionStarted=false;
                Check(RemoteKickableMinorCollisionPrefix(scenery,remote),"offline scenery collision remains native");
            }
        }
    }
}
