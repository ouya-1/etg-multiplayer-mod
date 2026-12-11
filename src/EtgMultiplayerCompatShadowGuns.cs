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
        private readonly Dictionary<Projectile, int> firedShotSources = new Dictionary<Projectile, int>(256);
        // Batch 2 (#12/#10): per-instance forced 0x79 beam relay set for duct-tape secondary beams,
        // external modules, and synergy/free-fire derived sub-beams that ShadowPlayerGuns cannot draw.
        private readonly HashSet<Projectile> forcedMeshRelayBeams = new HashSet<Projectile>();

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
                plugin.firedShotSources[lastProj] = source;
                if (source < 0 && lastProj != null && lastProj.GetComponent<BeamController>() != null)
                    plugin.forcedMeshRelayBeams.Add(lastProj);
                // A setter in the native volley is evidence of a discharge, not a held trigger.
                if (source < 0 || plugin.pickupWireMap == null || plugin.pickupWireMap.ShadowGun(source) == null
                    || (module.shootStyle != ProjectileModule.ShootStyle.SemiAutomatic
                        && module.shootStyle != ProjectileModule.ShootStyle.Automatic)
                    || gun.HasShootStyle(ProjectileModule.ShootStyle.Charged)
                    || gun.HasShootStyle(ProjectileModule.ShootStyle.Beam)) return;
                if (gun == player.CurrentGun) plugin.primaryShot.Note(gun);
                else if (gun == player.CurrentSecondaryGun) plugin.secondaryShot.Note(gun);
            }
        }

        public static void ForgetFiredShot(Projectile __instance)
        {
            if (Instance != null)
            {
                Instance.firedShotSources.Remove(__instance);
                Instance.forcedMeshRelayBeams.Remove(__instance);
            }
        }

        // Batch 2 (#12/#10): propagate source gun ownership to derived beams without blindly
        // marking synergy/free-fire sub-beams as shadow-eligible (which would make them invisible).
        private void InheritDerivedBeamSource(BeamController parent, BeamController child, bool isSynergyOrFreeFire)
        {
            if (child == null || child.projectile == null) return;
            Projectile childProj = child.projectile;
            if (isSynergyOrFreeFire || parent == null || parent.projectile == null
                || forcedMeshRelayBeams.Contains(parent.projectile))
            {
                forcedMeshRelayBeams.Add(childProj);
                firedShotSources[childProj] = -1;
                return;
            }
            int parentSource = PlayerShotSourceId(parent.projectile);
            if (parentSource >= 0 && pickupWireMap != null && pickupWireMap.ShadowGun(parentSource) != null)
            {
                firedShotSources[childProj] = parentSource;
                forcedMeshRelayBeams.Remove(childProj);
            }
            else
            {
                forcedMeshRelayBeams.Add(childProj);
                firedShotSources[childProj] = -1;
            }
        }

        private int PlayerShotSourceId(Projectile projectile)
        {
            int localId;
            return firedShotSources.TryGetValue(projectile, out localId) ? localId : -1;
        }

        private bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile)
        {
            return ShadowPlayerGunsEnabled && player != null && !(player is PlayerSpaceshipController)
                && projectile != null && !forcedMeshRelayBeams.Contains(projectile)
                && pickupWireMap != null && pickupWireMap.ShadowGun(PlayerShotSourceId(projectile)) != null
                && !ShadowShotRequiresAuthoritativeRelay(projectile);
        }
    }
}
