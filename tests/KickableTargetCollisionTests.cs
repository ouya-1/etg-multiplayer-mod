using System;
using System.Collections.Generic;
using UnityEngine;

public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers)
    { int result=0;foreach(CollisionLayer layer in layers)result|=1<<(int)layer;return result; }
}
public partial class PixelCollider
{
    public enum PixelColliderGeneration { Manual }
    public CollisionLayer CollisionLayer;
    public PixelColliderGeneration ColliderGenerationMode;
    public int CollisionLayerIgnoreOverride,CollisionLayerCollidableOverride;
    public bool Enabled=true,IsTileCollider,IsTrigger;
    private List<PixelCollider> m_frameSpecificCollisionExceptions=new List<PixelCollider>();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PlayerVitals { public byte flags;public float health=3,armor; }
        private readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        private static void TargetCollisionTests()
        {
            PixelCollider ground=NewRemoteGroundCollider();
            foreach(CollisionLayer layer in Enum.GetValues(typeof(CollisionLayer))) {
                bool allowed=ground.CanCollideWith(new PixelCollider { CollisionLayer=layer });
                Check(allowed==(layer==CollisionLayer.LowObstacle||layer==CollisionLayer.HighObstacle),
                    "native layer matrix limits remote ground to barrel obstacle layers: "+layer);
            }
            ground.Enabled=false;
            Check(!ground.CanCollideWith(new PixelCollider { CollisionLayer=CollisionLayer.LowObstacle }),"falling ground collider cannot block barrel");
            var plugin=new EtgMultiplayerPlugin();var peer=new Peer();Time.unscaledTime=1;
            plugin.playerVitals.Add(1,new PlayerVitals());
            Check(plugin.IsRemoteTargetEligible(1,peer),"living current peer has collision target");
            plugin.playerVitals[1].flags=1;
            Check(!plugin.IsRemoteTargetEligible(1,peer),"ghost/downed peer has no collision target");
            plugin.playerVitals[1].flags=0;plugin.playerVitals[1].health=0;
            Check(!plugin.IsRemoteTargetEligible(1,peer),"dead peer has no collision target");
            plugin.playerVitals[1].armor=1;peer.floor=2;
            Check(!plugin.IsRemoteTargetEligible(1,peer),"wrong floor has no collision target");
            peer.floor=1;Time.unscaledTime=2;
            Check(!plugin.IsRemoteTargetEligible(1,peer),"stale peer has no collision target");
            peer.lastPacketTime=2;peer.hasPos=false;
            Check(!plugin.IsRemoteTargetEligible(1,peer),"missing pose has no collision target");
        }
    }
}
