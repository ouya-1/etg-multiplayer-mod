using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class SpecialBossReplicaFlow
    {
        internal static bool ShouldMeduziStoneWaveHit(Vector2 playerCenter, float facingDegrees,
            Vector2 waveCenter, float prevWaveDist, float currentRadius)
        {
            float dist = Vector2.Distance(playerCenter, waveCenter);
            if (dist < prevWaveDist - 0.25f || dist > currentRadius + 0.25f) return false;
            Vector2 delta = playerCenter - waveCenter;
            float angleToPlayer = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            float diff = ((facingDegrees - angleToPlayer) % 360f + 540f) % 360f - 180f;
            return Mathf.Abs(diff) >= 45f;
        }

        internal static bool CanClientBeHitByBeam(PlayerController player)
        {
            return player != null && player.healthHaver != null && player.healthHaver.IsAlive
                && player.healthHaver.IsVulnerable && player.spriteAnimator != null
                && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal;
        }

        internal static DamageCategory ClientBeamDamageCategory(AIActor attacker)
        {
            return attacker != null && attacker.IsBlackPhantom
                ? DamageCategory.BlackBullet : DamageCategory.Normal;
        }

        internal static void ApplyClientBeamDamage(PlayerController player, PixelCollider hitbox,
            Vector2 direction, string sourceName, AIActor attacker)
        {
            player.healthHaver.ApplyDamage(0.5f, direction, sourceName, CoreDamageTypes.None,
                ClientBeamDamageCategory(attacker), false, hitbox, false);
        }

        internal static bool ShouldDemonWallCrushHit(float playerTopY, float playerMinX, float playerMaxX,
            float wallMinY, float wallMinX, float wallMaxX)
        {
            return playerTopY >= wallMinY - 0.05f && playerMaxX >= wallMinX && playerMinX <= wallMaxX;
        }

        internal static bool IsBossArenaMoveBlocked(int prevOffsetY, int offsetY,
            int colliderMinY, int colliderMaxY, bool hasMinY, int minLimitY, bool hasMaxY, int maxLimitY)
        {
            if (hasMinY && offsetY < prevOffsetY && colliderMinY + offsetY < minLimitY) return true;
            if (hasMaxY && offsetY > prevOffsetY && colliderMaxY + offsetY >= maxLimitY) return true;
            return false;
        }

        internal static bool IsWithinGunjurerCatchRadius(Vector2 bulletPos, Vector2 shootPoint, float catchRadius)
        {
            float dx = bulletPos.x - shootPoint.x;
            float dy = bulletPos.y - shootPoint.y;
            float limit = catchRadius + 0.25f;
            return dx * dx + dy * dy <= limit * limit;
        }

        internal static void Track<T>(Dictionary<int, T> map, int id, T value, bool accepted)
        {
            if (accepted) map[id] = value;
            else map.Remove(id);
        }

        internal static bool IsActiveActor(AIActor actor, bool sameFloor)
        {
            return actor != null && sameFloor && actor.gameObject.activeInHierarchy
                && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone;
        }

        internal static void BindRestrictor(ref SpeculativeRigidbody current, SpeculativeRigidbody next,
            SpeculativeRigidbody.MovementRestrictorDelegate callback)
        {
            if (ReferenceEquals(current, next)) return;
            if (current != null)
                current.MovementRestrictor = (SpeculativeRigidbody.MovementRestrictorDelegate)
                    Delegate.Remove(current.MovementRestrictor, callback);
            current = next;
            if (current != null)
                current.MovementRestrictor = (SpeculativeRigidbody.MovementRestrictorDelegate)
                    Delegate.Combine(current.MovementRestrictor, callback);
        }

    }
}
