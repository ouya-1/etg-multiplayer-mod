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
            Check(!KickablePlayerCollisionPrefix(item,collision),"standing remote is resolved without native PlayerController");
            Check(!item.minor.IsBroken,"standing remote does not shatter barrel");
            typeof(KickableObject).GetMethod("OnCollision",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(item,new object[]{collision});
            Check(item.specRigidbody.Velocity.sqrMagnitude==0,"native barrel collision stops at remote body");
            Check(host.broadcasts.Count>0,"native stop publishes barrel motion");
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
    }
}
