namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private int reflectionLeasePrefetchFrame = -1;
        private bool runtimeObservedReflector;

        private void NoteRuntimeObservedReflector()
        {
            runtimeObservedReflector = true;
        }

        private void UpdateProjectileReflectionLeasePrefetch()
        {
            if (!IsClient || projectilesState.remoteProjectiles.Count == 0) return;
            int frame = UnityEngine.Time.frameCount;
            if (reflectionLeasePrefetchFrame == frame) return;
            reflectionLeasePrefetchFrame = frame;
            if (runtimeObservedReflector)
            {
                SetReflectionLeasePrefetch(true);
                return;
            }
            GameManager manager = GameManager.Instance;
            PlayerController player = manager == null ? null : manager.PrimaryPlayer;
            bool desired = player != null && PlayerCanReflectProjectiles(player);
            if (!desired && player != null && manager.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
            {
                PlayerController partner = manager.GetOtherPlayer(player);
                desired = partner != null && PlayerCanReflectProjectiles(partner);
            }
            SetReflectionLeasePrefetch(desired);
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
            if (ModuleCanReflectProjectiles(gun.singleModule)) return true;
            ProjectileVolleyData volley = gun.Volley;
            if (volley == null)
            {
                if (ModuleCanReflectProjectiles(gun.DefaultModule)) return true;
            }
            else if (volley.projectiles != null)
            {
                for (int i = 0; i < volley.projectiles.Count; i++)
                    if (ModuleCanReflectProjectiles(volley.projectiles[i])) return true;
            }
            ProjectileVolleyData rawVolley = gun.RawSourceVolley;
            if (rawVolley != null && !object.ReferenceEquals(rawVolley, volley) && rawVolley.projectiles != null)
            {
                for (int i = 0; i < rawVolley.projectiles.Count; i++)
                    if (ModuleCanReflectProjectiles(rawVolley.projectiles[i])) return true;
            }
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
                    if (charge != null && charge.ReflectsIncomingBullets) return true;
            return false;
        }
    }
}
