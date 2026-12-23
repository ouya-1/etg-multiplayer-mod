using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// 左侧详情只读取选中物件的实际数据；Wiki 只作为字段参考，不写死另一版数值。
// 协同来自游戏自己的 AdvancedSynergyDatabase；物品备注可由 dropinfo.json 的 noteKeys/noteTexts 补充。
namespace EtgMultiplayer
{
    internal static class DropInfoDetails
    {
        // Labels are resolved lazily by the calling panel, including its current JSON overrides.
        internal interface IText
        {
            string TypeGun { get; }
            string TypeActive { get; }
            string TypePassive { get; }
            string TypePickup { get; }
            string PerSecond { get; }
            string Explosion { get; }
            string Estimated { get; }
            string Damage { get; }
            string Magazine { get; }
            string ReserveAmmo { get; }
            string Infinite { get; }
            string Reload { get; }
            string FireInterval { get; }
            string Burst { get; }
            string BurstInterval { get; }
            string Charge { get; }
            string ProjectileSpeed { get; }
            string Range { get; }
            string Knockback { get; }
            string Spread { get; }
            string Modules { get; }
            string Synergy { get; }
            string SynergyActive { get; }
            string SynergyMore { get; }
            string SynergyAny { get; }
            string Owned { get; }
            string GunClassName(GunClass gunClass);
            string PickupName(PickupObject pickup);
            string SynergyName(string key);
        }

        // 一件物品可能挂在很多协同上；面板只列前几条，避免把整页正文挤掉。
        private const int DropInfoSynergyLineCap = 6;
        private const int DropInfoSynergyNameCap = 3;

        internal interface ISynergyContext : IText
        {
            void CurrentPlayers(out PlayerController primary, out PlayerController secondary);
        }

        internal static string Number(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        internal static string ItemType(PickupObject pickup, IText labels)
        {
            if (pickup is Gun) return labels.TypeGun;
            if (pickup is PlayerItem) return labels.TypeActive;
            if (pickup is PassiveItem) return labels.TypePassive;
            return labels.TypePickup;
        }

        private static float DropInfoProjectileDamage(Projectile projectile)
        {
            return projectile != null && projectile.baseData != null ? projectile.baseData.damage : 0f;
        }

        // 爆炸是命中时附带的第二次伤害；面板把它和冲击伤害分开写。
        private static float DropInfoProjectileExplosion(Projectile projectile)
        {
            if (projectile == null) return 0f;
            ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
            if (explosive == null || !explosive.doExplosion || explosive.explosionData == null
                || !explosive.explosionData.doDamage) return 0f;
            return explosive.explosionData.damage;
        }

        // 非蓄力模块的 `projectiles` 是**变体池**（原生 GetCurrentProjectile 每次只取一个），
        // 不是一次齐射的全部弹丸；所以这里取平均，不能把每个变体都加进单发伤害。
        private static float DropInfoAverageProjectileDamage(List<Projectile> projectiles, StringBuilder text)
        {
            float total = 0f;
            int count = 0;
            for (int i = 0; i < projectiles.Count; i++)
            {
                Projectile projectile = projectiles[i];
                if (projectile == null || projectile.baseData == null) continue;
                total += projectile.baseData.damage;
                count++;
                if (text != null)
                {
                    if (text.Length > 0) text.Append('/');
                    text.Append(Number(projectile.baseData.damage));
                }
            }
            return count > 0 ? total / count : 0f;
        }

        private static float DropInfoAverageProjectileExplosion(List<Projectile> projectiles)
        {
            float total = 0f;
            int count = 0;
            for (int i = 0; i < projectiles.Count; i++)
            {
                Projectile projectile = projectiles[i];
                if (projectile == null || projectile.baseData == null) continue;
                total += DropInfoProjectileExplosion(projectile);
                count++;
            }
            return count > 0 ? total / count : 0f;
        }

        // 蓄力武器按满蓄力那一档估算 DPS；文本仍列出各档伤害供参考。
        private static Projectile DropInfoFullChargeProjectile(ProjectileModule module)
        {
            Projectile result = null;
            float longest = -1f;
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
            {
                ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[i];
                if (charge == null || charge.Projectile == null || charge.Projectile.baseData == null) continue;
                if (charge.ChargeTime < longest) continue;
                longest = charge.ChargeTime;
                result = charge.Projectile;
            }
            return result;
        }

        // 光速等基础属性：蓄力看满蓄力弹丸，其余取变体池平均。
        private static Projectile DropInfoStatsProjectile(ProjectileModule module)
        {
            if (module.shootStyle == ProjectileModule.ShootStyle.Charged)
                return DropInfoFullChargeProjectile(module);
            return module.projectiles.Count > 0 ? module.projectiles[0] : null;
        }

        // 返回**一次射击**的伤害（变体池平均 + 爆炸平均）；光束的 baseData.damage 本身是每秒值，
        // 同样只取平均，不再乘开火次数。`damagePerShot` 供 DPS 汇总使用。
        private static string DropInfoGunDamageText(IText labels, ProjectileModule module, out float damagePerShot)
        {
            StringBuilder text = new StringBuilder();
            float explosion;
            damagePerShot = DropInfoModuleDamagePerShot(module, text, out explosion);
            if (module.shootStyle == ProjectileModule.ShootStyle.Beam) text.Append(labels.PerSecond);
            if (explosion > 0f)
                text.Append(' ').Append(labels.Explosion).Append(' ').Append(Number(explosion));
            return text.ToString();
        }

        private static float DropInfoModuleDamagePerShot(ProjectileModule module, StringBuilder text,
            out float explosion)
        {
            explosion = 0f;
            if (module.shootStyle == ProjectileModule.ShootStyle.Charged)
            {
                // 文本列出每一档，DPS 用满蓄力那一档。
                for (int i = 0; i < module.chargeProjectiles.Count; i++)
                {
                    Projectile projectile = module.chargeProjectiles[i].Projectile;
                    if (projectile == null || projectile.baseData == null) continue;
                    if (text.Length > 0) text.Append('/');
                    text.Append(Number(projectile.baseData.damage));
                }
                Projectile full = DropInfoFullChargeProjectile(module);
                explosion = DropInfoProjectileExplosion(full);
                return DropInfoProjectileDamage(full) + explosion;
            }
            float average = DropInfoAverageProjectileDamage(module.projectiles, text);
            explosion = DropInfoAverageProjectileExplosion(module.projectiles);
            // 光束的 baseData.damage 是每秒值（BasicBeamController 再乘射击者的 RateOfFire）；
            // 地面上的枪没有射击者，按基础倍率 1 展示，不借用某名玩家当前的攻速加成。
            return average + explosion;
        }

        // 一次射击的总伤害文本。多模块（霰弹/齐射）在一次射击里**同时**发射，所以伤害行给合计，
        // 与 DPS 的汇总口径一致；否则会出现“伤害 3 / DPS 60”这种看起来自相矛盾的卡片。
        private static string DropInfoGunDamageValues(IText labels, Gun gun, ProjectileModule defaultModule)
        {
            if (gun.Volley == null || gun.Volley.ModulesAreTiers || gun.Volley.projectiles.Count <= 1)
            {
                float single;
                return DropInfoGunDamageText(labels, defaultModule, out single);
            }
            float total = 0f;
            bool beam = false;
            for (int i = 0; i < gun.Volley.projectiles.Count; i++)
            {
                ProjectileModule module = gun.Volley.projectiles[i];
                if (module == null) continue;
                float damage;
                DropInfoGunDamageText(labels, module, out damage);
                total += damage;
                if (module.shootStyle == ProjectileModule.ShootStyle.Beam) beam = true;
            }
            return Number(total) + (beam ? labels.PerSecond : "");
        }

        internal static void AppendGunStats(StringBuilder stats, Gun gun, IText labels)
        {
            ProjectileModule defaultModule = gun.DefaultModule;
            if (defaultModule == null) return;
            stats.Append(labels.GunClassName(gun.gunClass)).Append(" | DPS ")
                .Append(Number(DropInfoEstimatedDps(labels, gun))).Append(" (").Append(labels.Estimated).Append(')')
                .Append(" | ").Append(labels.Damage).Append(' ')
                .Append(DropInfoGunDamageValues(labels, gun, defaultModule));
            // 原生 `ClipCapacity` 在 `numberOfShotsInClip <= 0` 时回退成 `AdjustedMaxAmmo`（总上限），
            // 此时再写“弹匣”就等于把同一个数字写两遍，而且“弹匣”这个词是错的；无限弹时更会变成 int.MaxValue。
            stats.Append('\n');
            int shotsInClip = defaultModule.GetModNumberOfShotsInClip(gun.CurrentOwner);
            if (shotsInClip > 0)
                stats.Append(labels.Magazine).Append(' ').Append(shotsInClip).Append(" | ");
            stats.Append(labels.ReserveAmmo).Append(' ')
                // 原生 `maxAmmo` 是“弹匣 + 后备”的总上限（UI 的 ammo/maxAmmo），不是单指后备弹。
                .Append(gun.InfiniteAmmo ? labels.Infinite : Number(gun.AdjustedMaxAmmo))
                .Append(" | ").Append(labels.Reload).Append(' ')
                .Append(Number(gun.AdjustedReloadTime)).Append('s');
            float speed = 0f, range = 0f, force = 0f;
            int projectileCount = 0;
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Charged)
            {
                Projectile full = DropInfoStatsProjectile(defaultModule);
                if (full != null && full.baseData != null)
                {
                    speed = full.baseData.speed;
                    range = full.baseData.range;
                    force = full.baseData.force;
                    projectileCount = 1;
                }
            }
            else
            {
                for (int i = 0; i < defaultModule.projectiles.Count; i++)
                {
                    Projectile projectile = defaultModule.projectiles[i];
                    if (projectile == null || projectile.baseData == null) continue;
                    speed += projectile.baseData.speed;
                    range += projectile.baseData.range;
                    force += projectile.baseData.force;
                    projectileCount++;
                }
            }
            if (projectileCount > 0)
            {
                float count = projectileCount;
                speed /= count;
                range /= count;
                force /= count;
            }
            stats.Append('\n').Append(labels.FireInterval).Append(' ')
                .Append(Number(defaultModule.cooldownTime)).Append('s');
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Burst)
                stats.Append(" | ").Append(labels.Burst).Append(' ')
                    .Append(defaultModule.burstShotCount).Append(" | ")
                    .Append(labels.BurstInterval).Append(' ')
                    .Append(Number(defaultModule.burstCooldownTime)).Append('s');
            if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Charged)
                stats.Append(" | ").Append(labels.Charge).Append(' ')
                    .Append(Number(defaultModule.LongestChargeTime)).Append('s');
            stats.Append(" | ").Append(labels.ProjectileSpeed).Append(' ').Append(Number(speed));
            stats.Append('\n').Append(labels.Range).Append(' ').Append(Number(range));
            // 散布是模块属性，不随变体池里的弹丸条数累加。
            stats.Append(" | ").Append(labels.Knockback).Append(' ').Append(Number(force));
            stats.Append(" | ").Append(labels.Spread).Append(' ').Append(Number(defaultModule.angleVariance));
            if (gun.Volley != null && gun.Volley.projectiles.Count > 1)
                stats.Append('\n').Append(labels.Modules).Append(' ').Append(gun.Volley.projectiles.Count);
        }

        // 原生 `GetEstimatedShotsPerSecond` 只算冷却与换弹；蓄力枪每一发还要按住蓄满，
        // 实际周期 = 蓄力时间 + 冷却，否则 DPS 会明显偏高。
        private static float DropInfoModuleShotsPerSecond(ProjectileModule module, float reloadTime)
        {
            float rate = module.GetEstimatedShotsPerSecond(reloadTime);
            if (module.shootStyle != ProjectileModule.ShootStyle.Charged) return rate;
            float charge = module.LongestChargeTime;
            if (charge <= 0f) return rate;
            return rate > 0f ? 1f / (1f / rate + charge) : 0f;
        }

        // 与 Wiki 口径一致的基础估算：单发伤害（含命中爆炸）× 原生连射/换弹射速；光束按每秒值。
        // 不含玩家属性、协同改写、特殊控制器、反弹或命中率，所以卡片标“基础估算”。
        private static float DropInfoEstimatedDps(IText labels, Gun gun)
        {
            ProjectileModule defaultModule = gun.DefaultModule;
            if (defaultModule == null) return 0f;
            if (gun.Volley == null || gun.Volley.ModulesAreTiers)
            {
                float damage;
                DropInfoGunDamageText(labels, defaultModule, out damage);
                if (defaultModule.shootStyle == ProjectileModule.ShootStyle.Beam) return damage;
                return damage * DropInfoModuleShotsPerSecond(defaultModule, gun.AdjustedReloadTime);
            }
            float total = 0f;
            for (int i = 0; i < gun.Volley.projectiles.Count; i++)
            {
                ProjectileModule module = gun.Volley.projectiles[i];
                if (module == null) continue;
                float damage;
                DropInfoGunDamageText(labels, module, out damage);
                if (module.shootStyle == ProjectileModule.ShootStyle.Beam) total += damage;
                else total += damage * DropInfoModuleShotsPerSecond(module, gun.AdjustedReloadTime);
            }
            return total;
        }

        // 名称来自原生协同表；搭配物分开写“必需 + 可选（任选）”。`已激活` 用原生
        // `SynergyIsActive` 判定，和 PlayerStats 给属性加成时用的是同一条谓词。
        internal static string SynergyText(PickupObject pickup, AdvancedSynergyEntry[] entries,
            PlayerController primary, PlayerController secondary, ISynergyContext labels)
        {
            List<int> active = primary != null ? primary.ActiveExtraSynergies : null;
            StringBuilder text = new StringBuilder();
            int shown = 0, hidden = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                AdvancedSynergyEntry entry = entries[i];
                if (entry == null) continue;
                if (entry.ActivationStatus == SynergyEntry.SynergyActivation.INACTIVE
                    || entry.ActivationStatus == SynergyEntry.SynergyActivation.DEMO) continue;
                if (!DropInfoSynergyContains(entry, pickup.PickupObjectId)) continue;
                string name = DropInfoSynergyName(entry, labels);
                string needs = DropInfoSynergyNeeds(entry, pickup.PickupObjectId, labels);
                if (name.Length == 0 && needs.Length == 0) continue;
                if (shown >= DropInfoSynergyLineCap) { hidden++; continue; }
                if (shown > 0) text.Append('\n');
                text.Append(labels.Synergy).Append(' ');
                if (name.Length > 0) text.Append(name);
                if (needs.Length > 0)
                {
                    if (name.Length > 0) text.Append(' ');
                    text.Append('(').Append(needs).Append(')');
                }
                if (DropInfoSynergyActive(entry, i, active, primary, secondary))
                    text.Append(' ').Append(labels.SynergyActive);
                shown++;
            }
            if (hidden > 0)
                text.Append('\n').Append(labels.SynergyMore).Append(' ').Append(hidden);
            return text.ToString();
        }

        // 原生索引列表 + `SynergyIsActive` 双条件，与 `PlayerStats.RecalculateStatsInternal` 一致：
        // 只“拥有组合”但没拿在手上时不算激活。
        private static bool DropInfoSynergyActive(AdvancedSynergyEntry entry, int index, List<int> active,
            PlayerController primary, PlayerController secondary)
        {
            if (active == null || !active.Contains(index)) return false;
            try { return entry.SynergyIsActive(primary, secondary); }
            catch (Exception) { return false; }
        }

        private static bool DropInfoSynergyContains(AdvancedSynergyEntry entry, int pickupId)
        {
            return DropInfoSynergyListContains(entry.MandatoryGunIDs, pickupId)
                || DropInfoSynergyListContains(entry.MandatoryItemIDs, pickupId)
                || DropInfoSynergyListContains(entry.OptionalGunIDs, pickupId)
                || DropInfoSynergyListContains(entry.OptionalItemIDs, pickupId);
        }

        private static bool DropInfoSynergyListContains(List<int> ids, int pickupId)
        {
            return ids != null && ids.Contains(pickupId);
        }

        private static string DropInfoSynergyName(AdvancedSynergyEntry entry, IText labels)
        {
            if (string.IsNullOrEmpty(entry.NameKey)) return "";
            try
            {
                string name = labels.SynergyName(entry.NameKey);
                if (!string.IsNullOrEmpty(name) && name[0] != '#') return name;
            }
            catch (Exception) { }
            return "";
        }

        // 面板宽度有限：必需项与可选池分开；每类最多列 3 个，其余用省略号。
        private static string DropInfoSynergyNeeds(AdvancedSynergyEntry entry, int ownId, ISynergyContext labels)
        {
            List<int> mandatory = new List<int>();
            DropInfoSynergyAddIds(mandatory, entry.MandatoryGunIDs, ownId);
            DropInfoSynergyAddIds(mandatory, entry.MandatoryItemIDs, ownId);
            List<int> optional = new List<int>();
            DropInfoSynergyAddIds(optional, entry.OptionalGunIDs, ownId);
            DropInfoSynergyAddIds(optional, entry.OptionalItemIDs, ownId);
            PlayerController primary, secondary;
            labels.CurrentPlayers(out primary, out secondary);
            StringBuilder needs = new StringBuilder();
            DropInfoSynergyAppendNames(needs, mandatory, " + ", primary, secondary, labels);
            if (optional.Count > 0)
            {
                if (needs.Length > 0) needs.Append(" | ");
                needs.Append(labels.SynergyAny).Append(' ');
                DropInfoSynergyAppendNames(needs, optional, " / ", primary, secondary, labels);
            }
            return needs.ToString();
        }

        // 返回实际写了几个名字；`separator` 只写在名字之间，空名字不会留下多余分隔符。
        private static int DropInfoSynergyAppendNames(StringBuilder into, List<int> ids, string separator,
            PlayerController primary, PlayerController secondary, IText labels)
        {
            int shown = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                string name = DropInfoSynergyPickupName(ids[i], labels);
                if (name.Length == 0) continue;
                if (shown >= DropInfoSynergyNameCap) { into.Append(" …"); break; }
                if (shown > 0) into.Append(separator);
                into.Append(name);
                if (DropInfoPlayerOwnsPickup(primary, ids[i]) || DropInfoPlayerOwnsPickup(secondary, ids[i]))
                    into.Append(labels.Owned);
                shown++;
            }
            return shown;
        }

        private static bool DropInfoPlayerOwnsPickup(PlayerController player, int pickupId)
        {
            if (player == null || pickupId < 0) return false;
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                List<Gun> guns = player.inventory.AllGuns;
                for (int i = 0; i < guns.Count; i++)
                    if (guns[i] != null && guns[i].PickupObjectId == pickupId) return true;
            }
            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                    if (player.passiveItems[i] != null && player.passiveItems[i].PickupObjectId == pickupId) return true;
            }
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                    if (player.activeItems[i] != null && player.activeItems[i].PickupObjectId == pickupId) return true;
            }
            return false;
        }

        private static void DropInfoSynergyAddIds(List<int> into, List<int> ids, int ownId)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i] != ownId && !into.Contains(ids[i])) into.Add(ids[i]);
        }

        private static string DropInfoSynergyPickupName(int pickupId, IText labels)
        {
            try
            {
                PickupObject pickup = PickupObjectDatabase.GetById(pickupId);
                return pickup != null ? labels.PickupName(pickup) : "";
            }
            catch (Exception) { return ""; }
        }

        // 地面物品通常无主；商店模板被本地玩家持有时，读取实际加成后的弹匣/备弹/换弹。
        // 伤害/DPS 仍按模块基础值，不把某个玩家当前的伤害加成写进“基础估算”。
        internal static int GunStatsSignature(Gun gun)
        {
            if (gun == null) return 0;
            ProjectileModule module = gun.DefaultModule;
            if (module == null) return 0;
            int signature = module.GetHashCode();
            signature = signature * 31 + gun.ClipCapacity;
            signature = signature * 31 + gun.AdjustedMaxAmmo;
            signature = signature * 31 + gun.AdjustedReloadTime.GetHashCode();
            signature = signature * 31 + (int)gun.gunClass;
            // The card omits base prices for these qualities; the native lookup also logs an error.
            if (gun.quality != PickupObject.ItemQuality.SPECIAL && gun.quality != PickupObject.ItemQuality.EXCLUDED)
                signature = signature * 31 + gun.PurchasePrice;
            signature = signature * 31 + (int)module.shootStyle;
            signature = signature * 31 + module.projectiles.Count;
            signature = signature * 31 + module.chargeProjectiles.Count;
            signature = signature * 31 + (gun.Volley != null ? gun.Volley.GetHashCode() : 0);
            signature = signature * 31 + (gun.Volley != null ? gun.Volley.projectiles.Count : 0);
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
