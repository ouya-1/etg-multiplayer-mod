using System;
using System.Globalization;
using System.Text;
using UnityEngine;

// 左侧详情只读取选中物件的实际数据；Wiki 只作为字段参考，不写死另一版数值。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static string DropInfoNumber(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private string DropInfoItemType(PickupObject pickup)
        {
            if (pickup is Gun) return DropInfoTextTypeGun();
            if (pickup is PlayerItem) return DropInfoTextTypeActive();
            if (pickup is PassiveItem) return DropInfoTextTypePassive();
            return DropInfoTextTypePickup();
        }

        // 光束的 baseData.damage 是每秒伤害（BasicBeamController.FrameUpdate 乘 DeltaTime），
        // 不再乘开火次数；其他武器的估算包含原生的连射与换弹间隔。
        private string DropInfoGunDamageText(ProjectileModule module, out float damagePerShot)
        {
            StringBuilder text = new StringBuilder();
            float total = 0f;
            float explosion = 0f;
            float averageDamage = 0f;
            int damageCount = 0;
            bool beam = module.shootStyle == ProjectileModule.ShootStyle.Beam;
            if (module.shootStyle == ProjectileModule.ShootStyle.Charged)
            {
                for (int i = 0; i < module.chargeProjectiles.Count; i++)
                {
                    Projectile projectile = module.chargeProjectiles[i].Projectile;
                    if (projectile == null || projectile.baseData == null) continue;
                    float damage = projectile.baseData.damage;
                    averageDamage += damage;
                    damageCount++;
                    if (!beam) damage *= projectile.BossDamageMultiplier;
                    if (text.Length > 0) text.Append('/');
                    text.Append(DropInfoNumber(damage));
                    total = Mathf.Max(total, damage);
                    ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
                    if (explosive != null && explosive.doExplosion && explosive.explosionData != null
                        && explosive.explosionData.doDamage)
                        explosion = Mathf.Max(explosion, explosive.explosionData.damage);
                }
            }
            else
            {
                for (int i = 0; i < module.projectiles.Count; i++)
                {
                    Projectile projectile = module.projectiles[i];
                    if (projectile == null || projectile.baseData == null) continue;
                    float damage = projectile.baseData.damage;
                    averageDamage += damage;
                    damageCount++;
                    if (!beam) damage *= projectile.BossDamageMultiplier;
                    if (text.Length > 0) text.Append('/');
                    text.Append(DropInfoNumber(damage));
                    total += damage;
                    ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
                    if (explosive != null && explosive.doExplosion && explosive.explosionData != null
                        && explosive.explosionData.doDamage)
                        explosion = Mathf.Max(explosion, explosive.explosionData.damage);
                }
            }
            damagePerShot = total;
            if (beam && damageCount > 0)
            {
                damagePerShot = averageDamage / damageCount;
                if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                    damagePerShot *= GameManager.Instance.PrimaryPlayer.stats.GetStatValue(
                        PlayerStats.StatType.RateOfFire);
            }
            if (beam) text.Append(DropInfoTextPerSecond());
            if (explosion > 0f)
                text.Append(' ').Append(DropInfoTextExplosion()).Append(' ').Append(DropInfoNumber(explosion));
            return text.ToString();
        }

        private void AppendDropInfoGunStats(StringBuilder stats, Gun gun)
        {
            ProjectileModule defaultModule = gun.DefaultModule;
            if (defaultModule == null) return;
            float defaultDamage;
            stats.Append(DropInfoTextGunClass(gun.gunClass)).Append(" | DPS ")
                .Append(DropInfoNumber(DropInfoEstimatedDps(gun))).Append(" (").Append(DropInfoTextEstimated()).Append(')')
                .Append(" | ").Append(DropInfoTextDamage()).Append(' ')
                .Append(DropInfoGunDamageText(defaultModule, out defaultDamage));
            stats.Append('\n').Append(DropInfoTextMagazine()).Append(' ')
                .Append(gun.ClipCapacity).Append(" | ").Append(DropInfoTextReserveAmmo()).Append(' ')
                .Append(gun.InfiniteAmmo ? DropInfoTextInfinite() : DropInfoNumber(gun.AdjustedMaxAmmo))
                .Append(" | ").Append(DropInfoTextReload()).Append(' ')
                .Append(DropInfoNumber(gun.AdjustedReloadTime)).Append('s');
            float speed = 0f, range = 0f, force = 0f, spread = 0f;
            int projectileCount = 0;
            for (int i = 0; i < defaultModule.projectiles.Count; i++)
            {
                Projectile projectile = defaultModule.projectiles[i];
                if (projectile == null || projectile.baseData == null) continue;
                speed += projectile.baseData.speed;
                range += projectile.baseData.range;
                force += projectile.baseData.force;
                spread += defaultModule.angleVariance;
                projectileCount++;
            }
            if (projectileCount > 0)
            {
                float count = projectileCount;
                speed /= count;
                range /= count;
                force /= count;
                spread /= count;
            }
            stats.Append('\n').Append(DropInfoTextFireInterval()).Append(' ')
                .Append(DropInfoNumber(defaultModule.cooldownTime)).Append('s');
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Burst)
                stats.Append(" | ").Append(DropInfoTextBurst()).Append(' ')
                    .Append(defaultModule.burstShotCount).Append(" | ")
                    .Append(DropInfoTextBurstInterval()).Append(' ')
                    .Append(DropInfoNumber(defaultModule.burstCooldownTime)).Append('s');
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Charged)
                stats.Append(" | ").Append(DropInfoTextCharge()).Append(' ')
                    .Append(DropInfoNumber(defaultModule.LongestChargeTime)).Append('s');
            stats.Append(" | ").Append(DropInfoTextProjectileSpeed()).Append(' ').Append(DropInfoNumber(speed));
            stats.Append('\n').Append(DropInfoTextRange()).Append(' ').Append(DropInfoNumber(range));
            stats.Append(" | ").Append(DropInfoTextKnockback()).Append(' ').Append(DropInfoNumber(force));
            stats.Append(" | ").Append(DropInfoTextSpread()).Append(' ').Append(DropInfoNumber(spread));
            if (gun.Volley != null && gun.Volley.projectiles.Count > 1)
                stats.Append('\n').Append(DropInfoTextModules()).Append(' ').Append(gun.Volley.projectiles.Count);
        }

        private float DropInfoEstimatedDps(Gun gun)
        {
            ProjectileModule defaultModule = gun.DefaultModule;
            if (defaultModule == null) return 0f;
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Beam)
            {
                float damage;
                DropInfoGunDamageText(defaultModule, out damage);
                return damage;
            }
            if (gun.Volley != null && !gun.Volley.ModulesAreTiers)
            {
                float total = 0f;
                for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                {
                    ProjectileModule module = gun.Volley.projectiles[i];
                    if (module == null) continue;
                    float damage;
                    DropInfoGunDamageText(module, out damage);
                    total += damage * module.GetEstimatedShotsPerSecond(gun.AdjustedReloadTime);
                }
                return total;
            }
            float singleDamage;
            DropInfoGunDamageText(defaultModule, out singleDamage);
            return singleDamage * defaultModule.GetEstimatedShotsPerSecond(gun.AdjustedReloadTime);
        }

        // 地面物品通常无主；商店模板被本地玩家持有时，读取实际加成后的弹匣/备弹/换弹。
        private int DropInfoGunStatsSignature(Gun gun)
        {
            if (gun == null) return 0;
            ProjectileModule module = gun.DefaultModule;
            if (module == null) return 0;
            int signature = module.GetHashCode();
            signature = signature * 31 + gun.ClipCapacity;
            signature = signature * 31 + gun.AdjustedMaxAmmo;
            signature = signature * 31 + gun.AdjustedReloadTime.GetHashCode();
            signature = signature * 31 + (gun.Volley != null ? gun.Volley.GetHashCode() : 0);
            signature = signature * 31 + (gun.InfiniteAmmo ? 1 : 0);
            if (gun.Volley != null)
                for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                {
                    ProjectileModule item = gun.Volley.projectiles[i];
                    if (item == null) continue;
                    signature = signature * 31 + item.cooldownTime.GetHashCode();
                    signature = signature * 31 + item.GetHashCode();
                }
            return signature;
        }
    }
}
