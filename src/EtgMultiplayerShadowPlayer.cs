using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private ConfigEntry<bool> cfgShadowPlayerGuns;

        private bool ShadowPlayerGunsEnabled
        {
            get { return cfgShadowPlayerGuns != null && cfgShadowPlayerGuns.Value; }
        }

        private const string ShadowPlayerActorName = "EtgShadowPlayer";

        private static readonly HashSet<PlayerController> shadowPlayerSet =
            new HashSet<PlayerController>();
        private static readonly HashSet<Projectile> shadowProjectiles =
            new HashSet<Projectile>();
        private static readonly HashSet<BeamController> shadowBeams =
            new HashSet<BeamController>();
        private static int shadowProjectilesCreated;
        private static int shadowBeamsCreated;

        private static bool IsDeadShadowProjectile(Projectile p) { return p == null; }
        private static bool IsDeadShadowBeam(BeamController b) { return b == null; }

        private static void PruneDeadShadowObjects()
        {
            if (shadowProjectiles.Count > 0) shadowProjectiles.RemoveWhere(IsDeadShadowProjectile);
            if (shadowBeams.Count > 0) shadowBeams.RemoveWhere(IsDeadShadowBeam);
        }

        private static readonly List<UnityEngine.Object> shadowEffectFrames =
            new List<UnityEngine.Object>(16);
        private static bool creatingShadowPlayer;
        private static int shadowActionDepth;
        private static int shadowEffectDepth;

        private static readonly FieldInfo ShadowBodyPositionField =
            AccessTools.Field(typeof(SpeculativeRigidbody), "m_position");

        private static readonly FieldInfo ShadowCurrentRoomField =
            AccessTools.Field(typeof(PlayerController), "m_currentRoom");
        private static readonly FieldInfo ShadowInvCurrentGunField =
            AccessTools.Field(typeof(GunInventory), "m_currentGun");
        private static readonly FieldInfo ShadowInvSecondaryGunField =
            AccessTools.Field(typeof(GunInventory), "m_currentSecondaryGun");
        private static readonly FieldInfo ShadowInvGunsField =
            AccessTools.Field(typeof(GunInventory), "m_guns");
        private static readonly FieldInfo ShadowInvStowedField =
            AccessTools.Field(typeof(GunInventory), "m_gunStowedTime");
        private static readonly FieldInfo ShadowStatValuesField =
            AccessTools.Field(typeof(PlayerStats), "StatValues");

        private sealed class ShadowPeerRig
        {
            public PlayerController pc;
            public GameObject root;
            public byte charIdentity;
            public Gun activeGun;
            public ushort activeGunId = NoRemoteGun;
            public bool wasFiring;
            public ushort lastPrimaryShot, lastSecondaryShot;
            public Gun secondaryGun;
            public ushort secondaryGunId = NoRemoteGun;
            public bool secondaryWasFiring;
            public IntVector2 lastRoomCell;
            public bool hasRoomCell;
        }

        private readonly Dictionary<int, ShadowPeerRig> shadowPeers =
            new Dictionary<int, ShadowPeerRig>();
        private readonly HashSet<int> shadowDriveErrorGunIds = new HashSet<int>();

        internal static bool IsShadowPlayer(GameActor actor)
        {
            PlayerController pc = actor as PlayerController;
            return pc != null && shadowPlayerSet.Contains(pc);
        }

        internal static bool IsShadowProjectile(Projectile p)
        {
            return p != null && shadowProjectiles.Contains(p);
        }

        internal static bool IsShadowBeam(BeamController b)
        {
            return b != null && shadowBeams.Contains(b);
        }

        internal static bool ShadowPlayerSuppressesDamage(HealthHaver health, string sourceName)
        {
            if (shadowActionDepth > 0 || shadowEffectDepth > 0 || sourceName == ShadowPlayerActorName)
                return true;
            return health != null && IsShadowPlayer(health.gameActor);
        }

        internal static void ForgetShadowProjectile(Projectile p)
        {
            if (p == null) return;
            shadowProjectiles.Remove(p);
            BeamController beam = p.GetComponent<BeamController>();
            if (beam != null) shadowBeams.Remove(beam);
        }

        private void InstallShadowPlayerHooks(Harmony harmony)
        {
            int count = 0;

            MethodInfo pcStart = AccessTools.Method(typeof(PlayerController), "Start");
            if (pcStart != null)
            {
                harmony.Patch(pcStart, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerStartPrefix")));
                count++;
            }

            MethodInfo allPlayersGet = AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
            if (allPlayersGet != null)
            {
                harmony.Patch(allPlayersGet, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowFilterAllPlayers")));
                count++;
            }

            MethodInfo getInput = AccessTools.Method(typeof(BraveInput), "GetInstanceForPlayer",
                new Type[] { typeof(int) });
            if (getInput != null)
            {
                harmony.Patch(getInput, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowInputPrefix")));
                count++;
            }

            MethodInfo pcDestroy = AccessTools.Method(typeof(PlayerController), "OnDestroy");
            if (pcDestroy != null)
            {
                harmony.Patch(pcDestroy, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerOnDestroyPrefix")));
                count++;
            }

            MethodInfo recalc = AccessTools.Method(typeof(PlayerStats), "RecalculateStats",
                new Type[] { typeof(PlayerController), typeof(bool), typeof(bool) });
            if (recalc == null) recalc = AccessTools.Method(typeof(PlayerStats), "RecalculateStats");
            if (recalc != null)
            {
                harmony.Patch(recalc, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerRecalculateStatsPrefix")));
                count++;
            }

            MethodInfo projOwnerSet = AccessTools.PropertySetter(typeof(Projectile), "Owner");
            if (projOwnerSet != null)
            {
                harmony.Patch(projOwnerSet, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileOwnerSet")));
                count++;
            }

            MethodInfo onRigid = AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (onRigid != null)
            {
                harmony.Patch(onRigid,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            MethodInfo onTile = AccessTools.Method(typeof(Projectile), "OnTileCollision",
                new Type[] { typeof(CollisionData) });
            if (onTile != null)
            {
                harmony.Patch(onTile,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            MethodInfo dieInAir = AccessTools.Method(typeof(Projectile), "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (dieInAir != null)
            {
                harmony.Patch(dieInAir,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            MethodInfo beamEnter = typeof(EtgMultiplayerPlugin).GetMethod("ShadowBeamEffectEnter");
            MethodInfo beamExit = typeof(EtgMultiplayerPlugin).GetMethod("ShadowBeamEffectExit");
            Type[] beamControllers = new Type[] {
                typeof(BasicBeamController), typeof(RaidenBeamController), typeof(ReverseBeamController) };
            string[] beamMethods = new string[] {
                "Update", "LateUpdatePosition", "FrameUpdate", "HandleBeamFrame" };
            for (int c = 0; c < beamControllers.Length; c++)
            {
                for (int m = 0; m < beamMethods.Length; m++)
                {
                    MethodInfo beamMethod = AccessTools.DeclaredMethod(beamControllers[c], beamMethods[m]);
                    if (beamMethod == null) continue;
                    harmony.Patch(beamMethod,
                        prefix: new HarmonyMethod(beamEnter),
                        finalizer: new HarmonyMethod(beamExit));
                    count++;
                }
            }

            MethodInfo contKb = AccessTools.Method(typeof(KnockbackDoer), "ApplyContinuousKnockback",
                new Type[] { typeof(Vector2), typeof(float) });
            if (contKb != null)
            {
                harmony.Patch(contKb, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowKnockbackContinuousPrefix")));
                count++;
            }

            MethodInfo voidPrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowEffectVoidPrefix");
            MethodInfo[] kbMethods = typeof(KnockbackDoer).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < kbMethods.Length; i++)
            {
                if (kbMethods[i].Name == "ApplyKnockback" && kbMethods[i].ReturnType == typeof(void))
                {
                    harmony.Patch(kbMethods[i], prefix: new HarmonyMethod(voidPrefix));
                    count++;
                }
            }

            MethodInfo minorBreak0 = AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes);
            if (minorBreak0 != null) { harmony.Patch(minorBreak0, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo minorBreak1 = AccessTools.Method(typeof(MinorBreakable), "Break", new Type[] { typeof(Vector2) });
            if (minorBreak1 != null) { harmony.Patch(minorBreak1, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo majorDmg = AccessTools.Method(typeof(MajorBreakable), "ApplyDamage");
            if (majorDmg != null) { harmony.Patch(majorDmg, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo goopTimed = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopCircle");
            if (goopTimed != null) { harmony.Patch(goopTimed, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo goopAdd = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopCircle");
            if (goopAdd != null) { harmony.Patch(goopAdd, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo explode = AccessTools.Method(typeof(Exploder), "Explode", new Type[] {
                typeof(Vector3), typeof(ExplosionData), typeof(Vector2), typeof(Action),
                typeof(bool), typeof(CoreDamageTypes), typeof(bool) });
            if (explode != null)
            {
                harmony.Patch(explode, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowExplodePrefix")));
                count++;
            }

            MethodInfo regStat = AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new Type[] { typeof(TrackedStats), typeof(float) });
            if (regStat != null) { harmony.Patch(regStat, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo shake1 = AccessTools.Method(typeof(CameraController), "DoScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Vector2?), typeof(bool) });
            if (shake1 != null) { harmony.Patch(shake1, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo shake2 = AccessTools.Method(typeof(CameraController), "DoScreenShake",
                new Type[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(Vector2?) });
            if (shake2 != null) { harmony.Patch(shake2, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo contShake = AccessTools.Method(typeof(CameraController), "DoContinuousScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Component), typeof(bool) });
            if (contShake != null) { harmony.Patch(contShake, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo gunShake = AccessTools.Method(typeof(CameraController), "DoGunScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Vector2), typeof(Vector2?), typeof(PlayerController) });
            if (gunShake != null)
            {
                harmony.Patch(gunShake, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunShakePrefix")));
                count++;
            }

            MethodInfo gunReload = AccessTools.Method(typeof(Gun), "Reload", Type.EmptyTypes);
            if (gunReload != null)
            {
                harmony.Patch(gunReload, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowReloadPrefix")));
                count++;
            }

            MethodInfo vibPrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowVibrationPrefix");
            MethodInfo[] pcMethods = typeof(PlayerController).GetMethods(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            for (int i = 0; i < pcMethods.Length; i++)
            {
                string mName = pcMethods[i].Name;
                if (mName != "DoVibration" && mName != "DoScreenShakeVibration" && mName != "DoSustainedVibration") continue;
                harmony.Patch(pcMethods[i], prefix: new HarmonyMethod(vibPrefix));
                count++;
            }

            MethodInfo heroSlash = AccessTools.Method(typeof(Gun), "HandleHeroSwordSlash");
            if (heroSlash != null)
            {
                harmony.Patch(heroSlash, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowHeroSwordSlashPrefix")));
                count++;
            }

            LogBoth("ShadowPlayer hooks installed: count=" + count);
        }

        public static void ShadowFilterAllPlayers(ref PlayerController[] __result, ref PlayerController[] ___m_players)
        {
            if (shadowPlayerSet.Count == 0 || __result == null) return;
            for (int i = 0; i < __result.Length; i++)
            {
                if (!shadowPlayerSet.Contains(__result[i])) continue;
                // Remove only our clones. Native AllPlayers orders a real two-player pair primary first.
                int realCount = 0;
                for (int j = 0; j < __result.Length; j++)
                    if (!shadowPlayerSet.Contains(__result[j])) realCount++;
                PlayerController[] filtered = new PlayerController[realCount];
                int dst = 0;
                for (int j = 0; j < __result.Length; j++)
                    if (!shadowPlayerSet.Contains(__result[j])) filtered[dst++] = __result[j];
                if (filtered.Length == 2 && filtered[1] != null && filtered[1].IsPrimaryPlayer)
                {
                    PlayerController swap = filtered[0];
                    filtered[0] = filtered[1];
                    filtered[1] = swap;
                }
                __result = filtered;
                ___m_players = filtered;
                break;
            }
        }

        public static bool ShadowInputPrefix(int __0, ref BraveInput __result)
        {
            if (__0 < 0 && (shadowPlayerSet.Count > 0 || creatingShadowPlayer))
            {
                __result = null;
                return false;
            }
            return true;
        }

        public static bool ShadowGunShakePrefix(PlayerController __3)
        {
            return ShadowEffectVoidPrefix() && !IsShadowPlayer(__3);
        }

        public static bool ShadowVibrationPrefix(PlayerController __instance)
        {
            return ShadowEffectVoidPrefix() && !IsShadowPlayer(__instance);
        }

        public static bool ShadowReloadPrefix(Gun __instance, ref bool __result)
        {
            if (__instance != null && IsShadowPlayer(__instance.CurrentOwner))
            {
                __result = false;
                return false;
            }
            return true;
        }

        public static bool ShadowHeroSwordSlashPrefix(Gun __instance)
        {
            return __instance == null || !IsShadowPlayer(__instance.CurrentOwner);
        }

        public static bool ShadowPlayerStartPrefix(PlayerController __instance)
        {
            if (creatingShadowPlayer || IsShadowPlayer(__instance)) return false;
            return true;
        }

        public static bool ShadowPlayerOnDestroyPrefix(PlayerController __instance)
        {
            if (IsShadowPlayer(__instance))
            {
                shadowPlayerSet.Remove(__instance);
                return false;
            }
            return true;
        }

        private static void CopyBaseStatsToShadow(PlayerStats stats)
        {
            if (stats == null || stats.BaseStatValues == null || ShadowStatValuesField == null) return;
            List<float> values = ShadowStatValuesField.GetValue(stats) as List<float>;
            if (values == null)
            {
                values = new List<float>();
                ShadowStatValuesField.SetValue(stats, values);
            }
            values.Clear();
            for (int i = 0; i < stats.BaseStatValues.Count; i++)
                values.Add(stats.BaseStatValues[i]);
        }

        public static bool ShadowPlayerRecalculateStatsPrefix(PlayerStats __instance, PlayerController __0)
        {
            if (!IsShadowPlayer(__0)) return true;
            CopyBaseStatsToShadow(__instance);
            return false;
        }

        public static void ShadowProjectileOwnerSet(Projectile __instance, GameActor __0)
        {
            if (__instance == null) return;
            if (shadowActionDepth > 0 || IsShadowPlayer(__0))
                NeutralizeShadowProjectile(__instance);
            else if (Instance != null && Instance.firedShotSources.Count != 0 &&
                (!(__0 is PlayerController) || __0 != GameManager.Instance.PrimaryPlayer))
                Instance.firedShotSources.Remove(__instance);
        }

        private static void NeutralizeShadowProjectile(Projectile p)
        {
            if (shadowProjectiles.Add(p)) shadowProjectilesCreated++;
            if (p.baseData != null)
            {
                p.baseData.damage = 0f;
                p.baseData.force = 0f;
            }
            p.collidesWithPlayer = false;
            p.pierceMinorBreakables = false;
            p.AppliesPoison = false;
            p.AppliesFire = false;
            p.AppliesFreeze = false;
            p.AppliesStun = false;
            p.AppliesBleed = false;
            p.AppliesCheese = false;
            p.AppliesCharm = false;

            BeamController beam = p.GetComponent<BeamController>();
            if (beam != null)
            {
                if (shadowBeams.Add(beam)) shadowBeamsCreated++;
                beam.HitsPlayers = false;
                BasicBeamController basic = beam as BasicBeamController;
                if (basic != null) basic.angularKnockback = false;
            }

            BlackHoleDoer bh = p.GetComponent<BlackHoleDoer>();
            if (bh != null)
            {
                bh.affectsBullets = false;
                bh.destroysBullets = false;
                bh.affectsEnemies = false;
                bh.damageToEnemiesPerSecond = 0f;
                bh.affectsPlayer = false;
                bh.damageToPlayerPerSecond = 0f;
                bh.affectsDebris = false;
                bh.destroysDebris = false;
            }

            ExplosiveModifier ex = p.GetComponent<ExplosiveModifier>();
            if (ex != null && ex.explosionData != null)
                ex.explosionData = MakeVisualOnlyExplosion(ex.explosionData);
        }

        private static ExplosionData MakeVisualOnlyExplosion(ExplosionData source)
        {
            ExplosionData copy = new ExplosionData();
            copy.CopyFrom(source);
            copy.doDamage = false;
            copy.doForce = false;
            copy.doDestroyProjectiles = false;
            copy.doScreenShake = false;
            copy.damage = 0f;
            copy.damageToPlayer = 0f;
            copy.breakSecretWalls = false;
            copy.doStickyFriction = false;
            return copy;
        }

        public static void ShadowProjectileEffectEnter(Projectile __instance)
        {
            if (IsShadowProjectile(__instance))
            {
                shadowEffectFrames.Add(__instance);
                shadowEffectDepth++;
            }
        }

        public static void ShadowProjectileEffectExit(Projectile __instance)
        {
            for (int i = shadowEffectFrames.Count - 1; i >= 0; i--)
            {
                if (object.ReferenceEquals(shadowEffectFrames[i], __instance))
                {
                    shadowEffectFrames.RemoveAt(i);
                    if (shadowEffectDepth > 0) shadowEffectDepth--;
                    break;
                }
            }
        }

        public static bool ShadowBeamEffectEnter(BeamController __instance)
        {
            bool shadowOwned = IsShadowBeam(__instance) || (__instance != null && IsShadowPlayer(__instance.Owner));
            if (shadowOwned)
            {
                int beamGunId = __instance != null && __instance.Gun != null ? __instance.Gun.PickupObjectId : -1;
                CompatPickupWireMap map = Instance != null ? Instance.pickupWireMap : null;
                if (!CompatBeamRelayPolicy.AllowShadowBeamFrameUpdate(map, true, beamGunId))
                    return false;
                shadowEffectFrames.Add(__instance);
                shadowEffectDepth++;
            }
            return true;
        }

        public static void ShadowBeamEffectExit(BeamController __instance)
        {
            for (int i = shadowEffectFrames.Count - 1; i >= 0; i--)
            {
                if (object.ReferenceEquals(shadowEffectFrames[i], __instance))
                {
                    shadowEffectFrames.RemoveAt(i);
                    if (shadowEffectDepth > 0) shadowEffectDepth--;
                    break;
                }
            }
        }

        public static bool ShadowEffectVoidPrefix()
        {
            return shadowActionDepth == 0 && shadowEffectDepth == 0;
        }

        public static bool ShadowKnockbackContinuousPrefix(ref int __result)
        {
            if (shadowActionDepth > 0 || shadowEffectDepth > 0)
            {
                __result = -1;
                return false;
            }
            return true;
        }

        public static void ShadowExplodePrefix(ref ExplosionData data)
        {
            if ((shadowActionDepth > 0 || shadowEffectDepth > 0) && data != null)
                data = MakeVisualOnlyExplosion(data);
        }

        private ShadowPeerRig CreateShadowPeerRig(Peer p, GameObject ghost)
        {
            if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)
                return null;
            GameObject prefab = CompatShadowCharacter.ResolvePrefab(p.charIdentity);
            if (prefab == null) return null;

            GameObject go = null;
            PlayerController pc = null;
            creatingShadowPlayer = true;
            shadowActionDepth++;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab);
                if (go == null) return null;
                pc = go.GetComponent<PlayerController>();
                if (pc == null)
                {
                    UnityEngine.Object.Destroy(go);
                    return null;
                }
                shadowPlayerSet.Add(pc);
                pc.enabled = false;
                pc.PlayerIDX = -1; // Never satisfy GameManager.PrimaryPlayer's separate scene lookup.
                go.name = "EtgmShadowPlayer_slot" + p.assignedSlot;
                pc.ActorName = ShadowPlayerActorName;

                AkAudioListener[] listeners = go.GetComponentsInChildren<AkAudioListener>(true);
                for (int i = 0; i < listeners.Length; i++)
                    UnityEngine.Object.Destroy(listeners[i]);

                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                    renderers[i].enabled = false;

                if (PassiveItem.ActiveFlagItems == null)
                    PassiveItem.ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
                PassiveItem.ActiveFlagItems[pc] = new Dictionary<Type, int>();
                pc.passiveItems = new List<PassiveItem>();
                pc.activeItems = new List<PlayerItem>();
                pc.ActiveExtraSynergies = new List<int>();
                pc.ownerlessStatModifiers = new List<StatModifier>();
                pc.carriedConsumables = new PlayerConsumables();
                pc.carriedConsumables.Initialize();

                CopyBaseStatsToShadow(pc.stats);

                pc.inventory = new GunInventory(pc);
                pc.inventory.maxGuns = 4;

                if (pc.healthHaver != null)
                {
                    pc.healthHaver.SetHealthMaximum(6f);
                    pc.healthHaver.ForceSetCurrentHealth(Mathf.Max(6f, pc.healthHaver.GetMaxHealth()));
                    pc.healthHaver.IsVulnerable = false;
                    pc.healthHaver.PreventAllDamage = true;
                    pc.healthHaver.enabled = false;
                }

                if (pc.specRigidbody != null)
                {
                    pc.specRigidbody.Initialize();
                    pc.specRigidbody.CollideWithOthers = false;
                    pc.specRigidbody.CollideWithTileMap = false;
                    pc.specRigidbody.enabled = false;
                    if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(pc.specRigidbody);
                }

                go.transform.position = ghost.transform.position;
                SyncShadowBodyPosition(pc, ghost.transform.position);
            }
            catch
            {
                if (pc != null)
                {
                    shadowPlayerSet.Remove(pc);
                    if (PassiveItem.ActiveFlagItems != null)
                        PassiveItem.ActiveFlagItems.Remove(pc);
                }
                if (go != null) UnityEngine.Object.Destroy(go);
                throw;
            }
            finally
            {
                creatingShadowPlayer = false;
                shadowActionDepth--;
            }

            ShadowPeerRig rig = new ShadowPeerRig();
            rig.pc = pc;
            rig.root = go;
            rig.charIdentity = p.charIdentity;
            return rig;
        }

        private static void SyncShadowBodyPosition(PlayerController pc, Vector3 worldPos)
        {
            if (pc == null || pc.specRigidbody == null || ShadowBodyPositionField == null) return;
            Position pos = pc.specRigidbody.Position;
            pos.UnitX = worldPos.x;
            pos.UnitY = worldPos.y;
            ShadowBodyPositionField.SetValue(pc.specRigidbody, pos);
            pc.specRigidbody.UpdateColliderPositions();
        }

        private void EquipShadowGun(ShadowPeerRig rig, ushort gunId, bool secondary)
        {
            Gun oldGun = secondary ? rig.secondaryGun : rig.activeGun;
            if (oldGun != null)
            {
                shadowActionDepth++;
                try
                {
                    oldGun.CeaseAttack(false, null);
                    if (rig.pc != null && rig.pc.inventory != null)
                    {
                        List<Gun> guns = ShadowInvGunsField != null
                            ? ShadowInvGunsField.GetValue(rig.pc.inventory) as List<Gun> : null;
                        if (guns != null) guns.Remove(oldGun);
                        Dictionary<Gun, float> stowed = ShadowInvStowedField != null
                            ? ShadowInvStowedField.GetValue(rig.pc.inventory) as Dictionary<Gun, float> : null;
                        if (stowed != null) stowed.Remove(oldGun);
                    }
                    UnityEngine.Object.Destroy(oldGun.gameObject);
                }
                finally { shadowActionDepth--; }
            }
            if (secondary)
            {
                rig.secondaryGun = null;
                rig.secondaryGunId = gunId;
                rig.secondaryWasFiring = false;
                if (rig.pc != null && rig.pc.inventory != null && ShadowInvSecondaryGunField != null)
                    ShadowInvSecondaryGunField.SetValue(rig.pc.inventory, null);
            }
            else
            {
                rig.activeGun = null;
                rig.activeGunId = gunId;
                rig.wasFiring = false;
                if (rig.pc != null && rig.pc.inventory != null && ShadowInvCurrentGunField != null)
                    ShadowInvCurrentGunField.SetValue(rig.pc.inventory, null);
            }

            if (gunId == NoRemoteGun || rig.pc == null || rig.root == null || pickupWireMap == null) return;
            Gun prefab = pickupWireMap.ShadowGun(gunId);
            if (prefab == null) return;

            shadowActionDepth++;
            try
            {
                GameObject gunGo = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (gunGo == null) return;
                Gun gun = gunGo.GetComponent<Gun>();
                if (gun == null)
                {
                    UnityEngine.Object.Destroy(gunGo);
                    return;
                }
                // Gun.Initialize caches this parent; HandleAimRotation rotates it, not the gun.
                // Use independent pivots so a missing attach point never rotates the whole shadow.
                if (rig.pc.gunAttachPoint == null || rig.pc.gunAttachPoint == rig.root.transform)
                {
                    rig.pc.gunAttachPoint = new GameObject("EtgmShadowGunPivot").transform;
                    rig.pc.gunAttachPoint.parent = rig.root.transform;
                }
                Transform parent = secondary && rig.pc.SecondaryGunPivot != null
                    ? rig.pc.SecondaryGunPivot : rig.pc.gunAttachPoint;
                gunGo.transform.parent = parent;
                gunGo.transform.localPosition = Vector3.zero;
                gunGo.transform.localRotation = Quaternion.identity;
                gun.Initialize(rig.pc);
                gun.HasBeenPickedUp = true;
                gun.LocalInfiniteAmmo = true;
                gun.blankDuringReload = false;
                gun.reflectDuringReload = false;
                if (!gunGo.activeSelf) gunGo.SetActive(true);
                Renderer[] renderers = gunGo.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].enabled = false;

                if (rig.pc.inventory != null)
                {
                    List<Gun> guns = ShadowInvGunsField != null
                        ? ShadowInvGunsField.GetValue(rig.pc.inventory) as List<Gun> : null;
                    if (guns != null) guns.Add(gun);
                    Dictionary<Gun, float> stowed = ShadowInvStowedField != null
                        ? ShadowInvStowedField.GetValue(rig.pc.inventory) as Dictionary<Gun, float> : null;
                    if (stowed != null) stowed[gun] = 0f;
                    if (secondary)
                    {
                        if (ShadowInvSecondaryGunField != null)
                            ShadowInvSecondaryGunField.SetValue(rig.pc.inventory, gun);
                    }
                    else
                    {
                        if (ShadowInvCurrentGunField != null)
                            ShadowInvCurrentGunField.SetValue(rig.pc.inventory, gun);
                    }
                }

                if (secondary)
                {
                    rig.secondaryGun = gun;
                }
                else
                {
                    rig.activeGun = gun;
                }
            }
            finally { shadowActionDepth--; }
        }

        private void DriveShadowGun(int slot, ShadowPeerRig rig, Gun gun, ref bool wasFiring, ref ushort lastShot,
            Vector3 ghostPos, ushort aimQuant, Vector2 handOffset, byte state, byte phase, ushort operationId)
        {
            if (gun == null) return;
            shadowActionDepth++;
            try
            {
                float degrees = aimQuant * 360f / 65535f;
                float rad = degrees * Mathf.Deg2Rad;
                RemoteGunVisual visual;
                Dictionary<int, RemoteGunVisual> visuals = gun == rig.secondaryGun
                    ? remoteSecondaryGunVisuals : remoteGunVisuals;
                bool mirrored = visuals.TryGetValue(slot, out visual) && visual.drawReady && visual.gunId == gun.PickupObjectId
                    ? visual.mirrored : MirrorGun(gun.sprite != null && gun.sprite.FlipY, degrees);
                Vector3 hand = ghostPos + new Vector3(handOffset.x, handOffset.y, 0f);
                if (gun.transform.parent != null)
                    gun.transform.parent.position = hand;
                if (gun.sprite != null && gun.sprite.FlipY != mirrored) gun.HandleSpriteFlip(mirrored);
                // HandleSpriteFlip restores the prefab's local hand offset. Our sample already
                // includes that offset, so the gun must rotate at the sampled world position.
                gun.transform.localPosition = Vector3.zero;
                Vector3 aimPoint = hand + new Vector3(Mathf.Cos(rad) * 100f, Mathf.Sin(rad) * 100f, 0f);
                rig.pc.unadjustedAimPoint = aimPoint;
                gun.HandleAimRotation(aimPoint, false, 1f);
                if (gun.sprite != null && gun.sprite.renderer != null && gun.sprite.renderer.enabled)
                    gun.sprite.renderer.enabled = false;

                bool held = (state & 1) != 0 || phase == PhaseFire || phase == PhaseCharge || phase == PhaseSlash;
                bool shot = (state & ShadowShotBit) != 0 && operationId != 0 && operationId != lastShot;
                if (shot) lastShot = operationId;
                try
                {
                    if (held || shot)
                    {
                        gun.LocalInfiniteAmmo = true;
                        gun.ammo = Mathf.Max(gun.ammo, Mathf.Max(gun.AdjustedMaxAmmo, 100));
                        if (gun.ClipCapacity > 0 && gun.ClipShotsRemaining <= 1)
                            gun.MoveBulletsIntoClip(gun.ClipCapacity);
                        if (gun.IsReloading) gun.ClearReloadData();
                        if (wasFiring && shot && (!held
                            || (gun.DefaultModule != null && gun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.SemiAutomatic)))
                        {
                            gun.CeaseAttack(false, null);
                            wasFiring = false;
                        }
                        if (!wasFiring || (!gun.IsFiring && gun.HasShootStyle(ProjectileModule.ShootStyle.Beam)))
                            gun.Attack(null, null);
                        else if (held) gun.ContinueAttack(true, null);
                        wasFiring = true;
                    }
                    if (!held && wasFiring)
                    {
                        gun.CeaseAttack(true, null);
                        wasFiring = false;
                    }
                }
                catch (Exception ex)
                {
                    if (shadowDriveErrorGunIds.Add(gun.PickupObjectId))
                        LogBoth("ShadowPlayer DriveShadowGun failed gunId=" + gun.PickupObjectId + ": " + ex);
                    if (!held) wasFiring = false;
                }
            }
            finally { shadowActionDepth--; }
        }

        private void TickShadowPlayer(Peer p, GameObject ghost)
        {
            if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)
            {
                if (p != null) DestroyShadowPeer(p.assignedSlot);
                return;
            }
            if ((Time.frameCount & 63) == 0) PruneDeadShadowObjects();
            int slot = p.assignedSlot;
            ShadowPeerRig rig;
            if (!shadowPeers.TryGetValue(slot, out rig) || rig == null || rig.pc == null
                || rig.root == null || rig.charIdentity != p.charIdentity)
            {
                DestroyShadowPeer(slot);
                rig = CreateShadowPeerRig(p, ghost);
                if (rig == null) return;
                shadowPeers[slot] = rig;
            }

            Vector3 ghostPos = ghost.transform.position;
            rig.root.transform.position = ghostPos;
            SyncShadowBodyPosition(rig.pc, ghostPos);
            if (rig.pc.sprite != null) rig.pc.sprite.FlipX = p.presFlip;

            if (ShadowCurrentRoomField != null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null)
            {
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(ghostPos.x), Mathf.FloorToInt(ghostPos.y));
                if (!rig.hasRoomCell || cell != rig.lastRoomCell)
                {
                    rig.lastRoomCell = cell;
                    rig.hasRoomCell = true;
                    RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                    ShadowCurrentRoomField.SetValue(rig.pc, room);
                }
            }

            RemoteWeaponDescriptor desc = DescriptorFor(slot);
            ushort primaryGunId = p.presGunPlayed ? p.presGunId : p.remoteGunId;
            ushort primaryAim = p.presGunPlayed ? p.presGunAngle : p.remoteGunAngle;
            Vector2 primaryOffset = p.presGunPlayed ? p.presGunOffset : p.remoteGunOffset;
            bool primaryOut = primaryGunId == NoRemoteGun || (p.remoteGunState & (16 | 32)) != 0
                || p.remotePhase == PhaseThrownOut;
            if (primaryOut) primaryGunId = NoRemoteGun;

            if (rig.activeGunId != primaryGunId)
                EquipShadowGun(rig, primaryGunId, false);
            if (rig.activeGun != null)
            {
                if (desc != null && desc.gunId == primaryGunId && primaryOffset.sqrMagnitude < 1e-6f)
                    primaryOffset = desc.handAnchor;
                bool current = primaryGunId == p.remoteGunId;
                DriveShadowGun(slot, rig, rig.activeGun, ref rig.wasFiring, ref rig.lastPrimaryShot,
                    ghostPos, primaryAim, primaryOffset, current ? p.remoteGunState : (byte)0,
                    current ? p.remotePhase : PhaseIdle, p.remoteOperationId);
            }

            ushort secondaryGunId = NoRemoteGun;
            RemoteSecondarySample secSample = default(RemoteSecondarySample);
            bool hasSecSample = remoteSecondarySamples.TryGetValue(slot, out secSample) && secSample.present;
            if (hasSecSample && desc != null && desc.secondaryGunId != NoRemoteGun
                && (secSample.state & (16 | 32)) == 0 && secSample.phase != PhaseThrownOut)
                secondaryGunId = desc.secondaryGunId;
            if (rig.secondaryGunId != secondaryGunId)
                EquipShadowGun(rig, secondaryGunId, true);
            if (rig.secondaryGun != null)
            {
                Vector2 offset = secSample.offset.sqrMagnitude < 1e-6f && desc != null
                    ? desc.secondaryHandAnchor : secSample.offset;
                DriveShadowGun(slot, rig, rig.secondaryGun, ref rig.secondaryWasFiring, ref rig.lastSecondaryShot,
                    ghostPos, secSample.angle, offset, secSample.state, secSample.phase, secSample.operationId);
            }

            if (rig.pc != null && rig.pc.specRigidbody != null
                && rig.pc.specRigidbody.OnPostRigidbodyMovement != null
                && CompatBeamRelayPolicy.CanDriveShadowPostMovement(pickupWireMap,
                    rig.activeGun != null, rig.activeGunId,
                    rig.secondaryGun != null, rig.secondaryGunId))
            {
                shadowActionDepth++;
                try
                {
                    rig.pc.specRigidbody.OnPostRigidbodyMovement(
                        rig.pc.specRigidbody, Vector2.zero, IntVector2.Zero);
                }
                finally { shadowActionDepth--; }
            }
        }

        private void DestroyShadowPeer(int slot)
        {
            ShadowPeerRig rig;
            if (!shadowPeers.TryGetValue(slot, out rig)) return;
            shadowPeers.Remove(slot);
            if (rig == null) return;
            shadowActionDepth++;
            try
            {
                if (rig.activeGun != null)
                {
                    rig.activeGun.CeaseAttack(false, null);
                    UnityEngine.Object.Destroy(rig.activeGun.gameObject);
                }
                if (rig.secondaryGun != null)
                {
                    rig.secondaryGun.CeaseAttack(false, null);
                    UnityEngine.Object.Destroy(rig.secondaryGun.gameObject);
                }
                if (rig.pc != null)
                {
                    if (rig.pc.specRigidbody != null)
                        rig.pc.specRigidbody.OnPostRigidbodyMovement = null;
                    shadowPlayerSet.Remove(rig.pc);
                    if (PassiveItem.ActiveFlagItems != null)
                        PassiveItem.ActiveFlagItems.Remove(rig.pc);
                }
                if (rig.root != null)
                    UnityEngine.Object.Destroy(rig.root);
            }
            finally { shadowActionDepth--; }
        }

        private void ClearShadowPlayers()
        {
            primaryShot = secondaryShot = default(ShadowShotPulse);
            shadowDriveErrorGunIds.Clear();
            if (shadowPeers.Count == 0 && shadowPlayerSet.Count == 0
                && shadowProjectiles.Count == 0 && shadowBeams.Count == 0
                && shadowEffectFrames.Count == 0 && shadowEffectDepth == 0)
                return;
            List<int> slots = new List<int>(shadowPeers.Keys);
            for (int i = 0; i < slots.Count; i++) DestroyShadowPeer(slots[i]);
            shadowPlayerSet.Clear();
            shadowProjectiles.Clear();
            shadowBeams.Clear();
            shadowEffectFrames.Clear();
            shadowEffectDepth = 0;
        }
    }
}
