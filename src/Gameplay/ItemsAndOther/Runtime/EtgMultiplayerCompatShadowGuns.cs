using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    internal sealed partial class CompatPickupWireMap
    {
        private readonly Dictionary<int, Gun> shadowGuns = new Dictionary<int, Gun>();

        // Freeze the exact prefab we approved; a later change to Objects[id] cannot
        // substitute a different gun between admission and Instantiate.
        internal Gun ShadowGun(int localId)
        {
            Gun gun;
            return shadowGuns.TryGetValue(localId, out gun) ? gun : null;
        }

        internal void BindShadowGuns(List<PickupObject> items, Gun[] stock, CompatPickupCatalog catalog,
            HashSet<int> declarations)
        {
            // Iterate in wire order. Shadow policy belongs to online negotiation,
            // not the stable catalog used by saved PR05 pickup messages.
            for (int wire = 0; ; wire++)
            {
                int local;
                if (!fromWire.TryGetValue(wire, out local))
                {
                    if (wire >= FirstExternal) break; // External IDs form a contiguous range.
                    continue;
                }
                if (!localGuns.Contains(local)) continue;
                Gun gun = (Gun)items[local];
                string key;
                bool named = catalog.TryGetKey(local, out key) && !key.StartsWith("journal:", System.StringComparison.Ordinal);
                bool original = wire < FirstExternal && stock != null && local < stock.Length && stock[local] == gun;
                if (original || (named && declarations.Contains(local))) shadowGuns.Add(local, gun);
                if (wire < FirstExternal && !original) HasExternal = true;
                if (!original)
                {
                    LayoutStamp = CompatCatalogHello.Mix(LayoutStamp, wire);
                    LayoutStamp = CompatCatalogHello.Mix(LayoutStamp, shadowGuns.ContainsKey(local) ? 1 : 0);
                    if (named && wire < FirstExternal) LayoutStamp = CompatCatalogHello.AddKey(LayoutStamp, key);
                }
            }
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static Gun[] stockShadowGuns;
        // An in-flight shot can outlive the held Unity object (for example, on gun destruction).
        // -1 forces relay for added modules and non-shadow sub-beams. Keep it in the source
        // entry itself so a new firing or pool return cannot leave a second, stale flag.
        private readonly Dictionary<Projectile, int> firedShotSources = new Dictionary<Projectile, int>(256);
        private readonly List<VolleyReplacementSynergyProcessor> synVolleyScratch = new List<VolleyReplacementSynergyProcessor>();
        private readonly List<ModifyProjectileSynergyProcessor> synModScratch = new List<ModifyProjectileSynergyProcessor>();

        internal static int EncodeForcedRelaySource(int localId)
        {
            return localId >= 0 ? -2 - localId : -1;
        }

        internal static int DecodeShotSourceId(int raw)
        {
            if (raw == CloneShotSource820) return -1; // no real gun discharge; resolve art from the projectile
            return raw <= -2 ? -2 - raw : raw;
        }

        internal static bool IsShadowEligibleSource(int raw)
        {
            return raw >= 0;
        }

        private bool NeedsSynergyRelay(Gun g, PlayerController owner, Projectile p, int id)
        {
            if (!ShadowPlayerGunsEnabled || g == null || owner == null || p == null || pickupWireMap == null
                || EffectiveGunPickupId(g) != id || p.GetComponent<BeamController>() != null)
                return false;
            Gun stock = pickupWireMap.ShadowGun(id);
            if (stock == null) return false;
            if (g.RawSourceVolley != null && g.RawSourceVolley != stock.RawSourceVolley)
            {
                synVolleyScratch.Clear();
                g.GetComponents<VolleyReplacementSynergyProcessor>(synVolleyScratch);
                for (int i = 0; i < synVolleyScratch.Count; i++)
                {
                    VolleyReplacementSynergyProcessor v = synVolleyScratch[i];
                    if (v != null && v.isActiveAndEnabled && v.SynergyVolley != null
                        && owner.HasActiveBonusSynergy(v.RequiredSynergy))
                        return true;
                }
            }
            synModScratch.Clear();
            p.GetComponents<ModifyProjectileSynergyProcessor>(synModScratch);
            for (int i = 0; i < synModScratch.Count; i++)
            {
                ModifyProjectileSynergyProcessor m = synModScratch[i];
                if (m != null && m.isActiveAndEnabled && owner.HasActiveBonusSynergy(m.SynergyToCheck))
                    return true;
            }
            return false;
        }

        // Observe the native getter's *cold* bundle load, before it returns the mutable
        // list to content adapters. If some plugin loaded it before us there is no trusted
        // snapshot: don't guess from a slot number, name, or a copied encounter GUID.
        public static IEnumerable<CodeInstruction> ObserveStockPickupLoad(IEnumerable<CodeInstruction> input)
        {
            FieldInfo instance = AccessTools.Field(typeof(PickupObjectDatabase), "m_instance");
            foreach (CodeInstruction instruction in input)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Stsfld && Equals(instruction.operand, instance))
                {
                    yield return new CodeInstruction(OpCodes.Ldsfld, instance);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "RememberStockShadowGuns"));
                }
            }
        }

        private static bool stockPickupPreemptedLogged;

        private static void CheckStockPickupColdLoadPreemption()
        {
            if (stockShadowGuns != null || stockPickupPreemptedLogged) return;
            try
            {
                FieldInfo instanceField = AccessTools.Field(typeof(PickupObjectDatabase), "m_instance");
                if (instanceField != null && instanceField.GetValue(null) != null)
                {
                    stockPickupPreemptedLogged = true;
                    if (Instance != null)
                        Instance.LogBoth("COMPAT-SHADOW-PREEMPTED: PickupObjectDatabase.Instance was loaded by another plugin before EtgMultiplayerPlugin.Awake(); keeping stockShadowGuns fail-closed (null) to avoid unverified prefab guesses. LayoutStamp may differ if peer load order differs.");
                }
            }
            catch (System.Exception) { }
        }

        private static void RememberStockShadowGuns(PickupObjectDatabase db)
        {
            if (db == null || db.Objects == null) return;
            int count = System.Math.Min(CompatPickupWireMap.FirstExternal, db.Objects.Count);
            stockShadowGuns = new Gun[count];
            for (int i = 0; i < count; i++) stockShadowGuns[i] = db.Objects[i] as Gun;
        }

        // Observe each actual setter call in the two native firing methods (including
        // mirrored shots), where arg1 still identifies the module. Preserve the call.
        public static IEnumerable<CodeInstruction> ObserveGunShotModule(IEnumerable<CodeInstruction> input)
        {
            MethodInfo setter = AccessTools.PropertySetter(typeof(Gun), "LastProjectile");
            foreach (CodeInstruction instruction in input)
            {
                yield return instruction;
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && Equals(instruction.operand, setter))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "RememberFiredShot"));
                }
            }
        }

        // The approved shadow prefab has no passive items. Classify the *whole*
        // discharge before the first setter: a modified base module belongs on 0x77
        // just like its clones. A one-element modifiedVolley alone is not evidence:
        // PlayerStats builds one even for a plain, unmodified single-module gun.
        private static bool CanShadowDirectShot(Gun gun, Gun stock, ProjectileModule module, bool alternate)
        {
            if (stock == null || gun.IsHeroSword || module.IsDuctTapeModule || module.isExternalAddedModule
                || module.CloneSourceIndex >= 0 || module.mirror
                || (module.shootStyle != ProjectileModule.ShootStyle.SemiAutomatic
                    && module.shootStyle != ProjectileModule.ShootStyle.Automatic)) return false;
            ProjectileVolleyData live = gun.Volley;
            if (live != null && (live.projectiles.Count != 1 || live.projectiles[0] != module)) return false;
            if (live == null && gun.singleModule != module) return false;
            // Select the same prefab form as the receiver's descriptor bit.
            ProjectileVolleyData original = alternate && stock.IsTrickGun ? stock.alternateVolley : stock.RawSourceVolley;
            if (original != null && original.projectiles.Count != 1) return false;
            ProjectileModule basis = original == null ? stock.singleModule : original.projectiles[0];
            if (basis == null || basis.shootStyle != module.shootStyle || basis.mirror
                || basis.angleFromAim != module.angleFromAim || basis.angleVariance != module.angleVariance
                || basis.alternateAngle != module.alternateAngle || basis.inverted != module.inverted
                || basis.positionOffset != module.positionOffset) return false;
            // The receiver runs its own module selector. Neither its RNG nor its
            // ordered/final-shot cursor is part of the discharge pulse.
            Projectile template = SingleShadowTemplate(module);
            return template != null && (basis == module || template == SingleShadowTemplate(basis));
        }

        private static Projectile SingleShadowTemplate(ProjectileModule module)
        {
            Projectile template = null;
            if (module.projectiles == null) return null;
            for (int i = 0; i < module.projectiles.Count; i++)
            {
                Projectile p = module.projectiles[i];
                if (p == null) return null;
                if (template != null && template != p) return null;
                template = p;
            }
            if (module.usesOptionalFinalProjectile && (module.finalProjectile == null || module.finalProjectile != template)) return null;
            return template;
        }

        // Owner fills PossibleSourceGun from CurrentGun even for an item-spawned shot.
        // Only the firing event is evidence. Added modules aren't on the shadow prefab;
        // a derived beam's inherited Gun is a visual hint, not evidence it will be drawn.
        public static void RememberFiredShot(Gun gun, ProjectileModule module)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            PlayerController player = gun.CurrentOwner as PlayerController;
            if (player != null && player == GameManager.Instance.PrimaryPlayer)
            {
                Projectile lastProj = gun.LastProjectile;
                int source = module.IsDuctTapeModule || module.isExternalAddedModule ? -1 : gun.PickupObjectId;
                if (lastProj == null) return;
                if (source < 0 || module.shootStyle == ProjectileModule.ShootStyle.Beam)
                {
                    plugin.firedShotSources[lastProj] = source;
                    return;
                }
                // Until positively confirmed, retain the source for template resolution
                // but never skip a real projectile (including final/reload volleys).
                plugin.firedShotSources[lastProj] = EncodeForcedRelaySource(source);
                if (!plugin.ShadowPlayerGunsEnabled || plugin.pickupWireMap == null
                    || !CanShadowDirectShot(gun, plugin.pickupWireMap.ShadowGun(source), module,
                        gun.IsTrickGun && plugin.IsLocalTrickGunAlternate(gun))
                    || plugin.NeedsSynergyRelay(gun, player, lastProj, source)) return;
                if (gun == player.CurrentGun) plugin.weaponsState.primaryShot.Begin(gun, lastProj);
                else if (gun == player.CurrentSecondaryGun) plugin.weaponsState.secondaryShot.Begin(gun, lastProj);
            }
        }

        private void ConfirmDirectShadowShot(Projectile projectile)
        {
            int source;
            if (!firedShotSources.TryGetValue(projectile, out source)
                || source > -2 || source == CloneShotSource820) return;
            PlayerController owner = projectile.Owner as PlayerController;
            if (owner == null || owner != GameManager.Instance.PrimaryPlayer || owner is PlayerSpaceshipController) return;
            if (weaponsState.primaryShot.Confirm(owner.CurrentGun, projectile)
                || weaponsState.secondaryShot.Confirm(owner.CurrentSecondaryGun, projectile))
                firedShotSources[projectile] = DecodeShotSourceId(source);
        }

        public static void ForgetFiredShot(Projectile __instance)
        {
            if (Instance == null) return;
            Instance.weaponsState.primaryShot.Forget(__instance);
            Instance.weaponsState.secondaryShot.Forget(__instance);
            Instance.firedShotSources.Remove(__instance);
        }

        // Batch 2 (#12/#10): propagate source gun ownership to derived beams without blindly
        // marking synergy/free-fire sub-beams as shadow-eligible (which would make them invisible).
        private void InheritDerivedBeamSource(BeamController parent, BeamController child, bool isSynergyOrFreeFire)
        {
            if (child == null || child.projectile == null) return;
            int source = isSynergyOrFreeFire || parent == null || parent.projectile == null
                ? -1 : PlayerShotSourceId(parent.projectile);
            firedShotSources[child.projectile] = source >= 0 && pickupWireMap != null
                && pickupWireMap.ShadowGun(source) != null ? source : -1;
        }

        private int PlayerShotSourceId(Projectile projectile)
        {
            int localId;
            if (!firedShotSources.TryGetValue(projectile, out localId)) return -1;
            return DecodeShotSourceId(localId);
        }

        private bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile)
        {
            if (!ShadowPlayerGunsEnabled || player == null || player is PlayerSpaceshipController
                || projectile == null || pickupWireMap == null) return false;
            int source;
            if (!firedShotSources.TryGetValue(projectile, out source)) return false;
            return IsShadowEligibleSource(source) && pickupWireMap.ShadowGun(source) != null
                && !ShadowShotRequiresAuthoritativeRelay(projectile);
        }
    }
}
