using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeEnemyGun
        {
            public bool flipped, resolved;
            public Vector3 normal, alternate;
            public List<PlayerHandController> hands;
        }

        private static readonly Dictionary<Gun, NativeEnemyGun> NativeEnemyGuns = new Dictionary<Gun, NativeEnemyGun>();
        private static readonly System.Reflection.FieldInfo EnemyGunNormalPosition = AccessTools.Field(typeof(AIShooter), "attachPointCachedPosition");
        private static readonly System.Reflection.FieldInfo EnemyGunFlippedPosition = AccessTools.Field(typeof(AIShooter), "attachPointCachedFlippedPosition");

        private static NativeEnemyGun EnemyGunCache(Gun gun)
        {
            NativeEnemyGun cache;
            if (!NativeEnemyGuns.TryGetValue(gun, out cache)) NativeEnemyGuns.Add(gun, cache = new NativeEnemyGun());
            return cache;
        }

        public static void EnemyGunDestroyed(Gun __instance) { NativeEnemyGuns.Remove(__instance); }

        public static void EnemyGunFlipPrefix(Gun __instance, bool flipped)
        {
            AIActor actor = __instance.CurrentOwner as AIActor;
            if (actor == null) return;
            if ((actor.aiShooter == null || actor.aiShooter.CurrentGun != __instance)
                && __instance.GetComponentInParent<GunHandController>() == null) return;
            EnemyGunCache(__instance).flipped = flipped;
        }

        private static NativeEnemyGun ResolveEnemyGun(Gun gun, AIShooter shooter)
        {
            NativeEnemyGun cache = EnemyGunCache(gun);
            if (!cache.resolved)
            {
                cache.normal = (Vector3)EnemyGunNormalPosition.GetValue(shooter);
                cache.alternate = (Vector3)EnemyGunFlippedPosition.GetValue(shooter);
                cache.hands = AttachedReplicaHands(shooter);
                cache.resolved = true;
            }
            return cache;
        }

        private static EnemyGunPose SampleEnemyGunPose(AIActor actor)
        {
            AIShooter shooter = actor.aiShooter;
            Gun gun = shooter != null ? shooter.CurrentGun : null;
            if (gun == null) return new EnemyGunPose();
            tk2dBaseSprite sprite = gun.GetSprite();
            NativeEnemyGun cache = ResolveEnemyGun(gun, shooter);
            EnemyGunPose pose = new EnemyGunPose();
            pose.flags = (byte)(EnemyGunPose.Present | (cache.flipped ? EnemyGunPose.FlipInput : 0)
                | (shooter.gunAttachPoint.localPosition == cache.alternate && cache.alternate != cache.normal ? EnemyGunPose.Alternate : 0)
                | (sprite.FlipY ? EnemyGunPose.FlipY : 0)
                | (cache.hands != null && cache.hands.Count > 0 && cache.hands[0].sprite.HeightOffGround == 0.15f ? EnemyGunPose.HandsHigh : 0));
            pose.rotation = (short)Mathf.RoundToInt(Mathf.DeltaAngle(0f, gun.transform.parent.localEulerAngles.z) * 16f);
            float height = sprite.HeightOffGround;
            pose.heightTier = height == -0.075f ? EnemyGunPose.GunLow : height == 0.875f ? EnemyGunPose.GunHigh
                : height == 0.25f ? EnemyGunPose.GunFlat : (byte)0;
            return pose;
        }

        private void ApplyReplicaEnemyGunPose(ReplicaStackView view, EnemyState state, bool handVisible)
        {
            AIShooter shooter = view.shooter;
            Gun gun = shooter != null ? shooter.CurrentGun : null;
            EnemyGunPose pose = state.gunPose;
            if (gun == null || (pose.flags & EnemyGunPose.Present) == 0) return;
            NativeEnemyGun cache = ResolveEnemyGun(gun, shooter);
            tk2dBaseSprite sprite = gun.GetSprite();
            bool first = view.posedGun != gun;
            if (first || view.lastGunPose.rotation != pose.rotation)
            {
                gun.transform.parent.localRotation = Quaternion.Euler(0f, 0f, pose.rotation / 16f);
                sprite.ForceRotationRebuild();
            }
            if (first || view.lastGunPose.flags != pose.flags)
            {
                shooter.gunAttachPoint.localPosition = (pose.flags & EnemyGunPose.Alternate) != 0 ? cache.alternate : cache.normal;
                gun.HandleSpriteFlip((pose.flags & EnemyGunPose.FlipInput) != 0);
                sprite.FlipY = (pose.flags & EnemyGunPose.FlipY) != 0;
            }
            if (pose.heightTier != 0)
                sprite.HeightOffGround = pose.heightTier == EnemyGunPose.GunHigh ? 0.875f : pose.heightTier == EnemyGunPose.GunFlat ? 0.25f : -0.075f;
            view.posedGun = gun;
            view.lastGunPose = pose;
            sprite.UpdateZDepth();
            List<PlayerHandController> attachedHands = cache.hands;
            if (attachedHands != null && attachedHands.Count != view.handCount)
            {
                view.hands = BuildReplicaHands(attachedHands, view);
                view.handCount = attachedHands.Count;
            }
            for (int index = 0; index < view.hands.Length; index++)
            {
                ReplicaHand hand = view.hands[index];
                PlayerHandController controller = hand.controller;
                controller.handHeightFromGun = (pose.flags & EnemyGunPose.HandsHigh) != 0 ? 0.15f : 0.05f;
                controller.sprite.HeightOffGround = controller.handHeightFromGun;
                bool attached = controller.attachPoint != null && controller.attachPoint.gameObject.activeSelf;
                if (attached) controller.transform.position = BraveUtility.QuantizeVector(controller.attachPoint.position, 16f);
                else controller.transform.localPosition = hand.restPosition;
                if (hand.renderer != null) hand.renderer.enabled = handVisible && attached;
                for (int outline = 0; outline < hand.outlines.Length; outline++)
                    if (hand.outlines[outline] != null && hand.outlines[outline].renderer != null)
                        hand.outlines[outline].renderer.enabled = handVisible && attached;
                controller.sprite.UpdateZDepth();
            }
        }
    }
}
