namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void UpdateProjectileReflectionLeasePrefetch()
        {
            if (!IsClient || remoteProjectiles.Count == 0) return;
            GameManager manager = GameManager.Instance;
            PlayerController player = manager == null ? null : manager.PrimaryPlayer;
            reflectionLeasePrefetch = player != null && PlayerCanReflectProjectiles(player);
            if (!reflectionLeasePrefetch && player != null && manager.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
            {
                PlayerController partner = manager.GetOtherPlayer(player);
                reflectionLeasePrefetch = partner != null && PlayerCanReflectProjectiles(partner);
            }
        }

        private static bool PlayerCanReflectProjectiles(PlayerController player)
        {
            if (player.HasActiveBonusSynergy(CustomSynergyType.ELDER_BLANK_BULLETS)) return true;
            foreach (PassiveItem item in player.passiveItems)
            {
                if (item == null || !item.PickedUp || item.Owner != player) continue;
                BlankModificationItem blank = item as BlankModificationItem;
                if (item is PassiveReflectItem || (blank != null && blank.BlankReflectsEnemyBullets)) return true;
            }
            foreach (PlayerItem item in player.activeItems)
            {
                if (item == null || item.LastOwner != player) continue;
                if (item is ReflectShieldPlayerItem
                    || (item is ActiveShieldItem && player.HasActiveBonusSynergy(CustomSynergyType.MIRROR_SHIELD))
                    || (item is KnifeShieldItem && player.HasActiveBonusSynergy(CustomSynergyType.LIGHTKNIVES))) return true;
            }
            if (GunCanReflectProjectiles(player.CurrentGun) || GunCanReflectProjectiles(player.CurrentSecondaryGun)) return true;
            if (player.inventory != null)
                foreach (Gun held in player.inventory.AllGuns)
                    if (held != player.CurrentGun && held != player.CurrentSecondaryGun && GunCanReflectProjectiles(held)) return true;
            return player.GetComponentInChildren<KnifeShieldEffect>() != null;
        }

        private static bool GunCanReflectProjectiles(Gun gun)
        {
            if (gun == null) return false;
            if ((gun.IsHeroSword && gun.HeroSwordDoesntBlank) || (gun.blankDuringReload && gun.reflectDuringReload)) return true;
            ProjectileVolleyData volley = gun.Volley;
            if (volley == null)
            {
                if (ModuleCanReflectProjectiles(gun.DefaultModule)) return true;
            }
            else
                foreach (ProjectileModule module in volley.projectiles)
                    if (ModuleCanReflectProjectiles(module)) return true;
            ProjectileVolleyData reload = gun.OptionalReloadVolley;
            if (reload != null)
                foreach (ProjectileModule module in reload.projectiles)
                    if (ModuleCanReflectProjectiles(module)) return true;
            return false;
        }

        private static bool ModuleCanReflectProjectiles(ProjectileModule module)
        {
            if (module != null && module.chargeProjectiles != null)
                foreach (ProjectileModule.ChargeProjectile charge in module.chargeProjectiles)
                    if (charge != null && charge.ReflectsIncomingBullets && charge.MegaReflection) return true;
            return false;
        }
    }
}
