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
            // Iterate in wire order. Shadow policy belongs to the handshake layout,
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
        private readonly Dictionary<Projectile, Gun> secondaryShotSources = new Dictionary<Projectile, Gun>();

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

        private static void RememberStockShadowGuns(PickupObjectDatabase db)
        {
            if (db == null || db.Objects == null) return;
            int count = System.Math.Min(CompatPickupWireMap.FirstExternal, db.Objects.Count);
            stockShadowGuns = new Gun[count];
            for (int i = 0; i < count; i++) stockShadowGuns[i] = db.Objects[i] as Gun;
        }

        // Observe the gun that actually assigned LastProjectile, not both hands' last
        // values (they can point at the same pooled object). Owner normally fills in
        // CurrentGun; retain only the exceptions without changing gameplay fields.
        public static void RememberFiredShot(Gun __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return;
            PlayerController player = __instance.CurrentOwner as PlayerController;
            if (player != null && player == GameManager.Instance.PrimaryPlayer &&
                (__instance != player.CurrentGun || (__0.PossibleSourceGun != null && __0.PossibleSourceGun != __instance)))
                plugin.secondaryShotSources[__0] = __instance;
            else if (plugin.secondaryShotSources.Count != 0) plugin.secondaryShotSources.Remove(__0);
        }

        public static void ForgetSecondaryShot(Projectile __instance)
        {
            if (Instance != null) Instance.secondaryShotSources.Remove(__instance);
        }

        private Gun PlayerShotSourceGun(Projectile projectile)
        {
            Gun secondary;
            if (secondaryShotSources.TryGetValue(projectile, out secondary)) return secondary;
            BeamController beam = projectile.GetComponent<BeamController>();
            return beam != null && beam.Gun != null ? beam.Gun : projectile.PossibleSourceGun;
        }

        private bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile)
        {
            if (!ShadowPlayerGunsEnabled || player == null || player is PlayerSpaceshipController || pickupWireMap == null) return false;
            Gun source = PlayerShotSourceGun(projectile);
            return source != null && pickupWireMap.ShadowGun(source.PickupObjectId) != null;
        }
    }
}
