using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public sealed class BossLeafCooldownRule
    {
        public string ScriptTypeName;
        public float SafeMinCooldown;

        public BossLeafCooldownRule(string scriptTypeName, float safeMinCooldown)
        {
            ScriptTypeName = scriptTypeName;
            SafeMinCooldown = safeMinCooldown;
        }
    }

    public sealed class BossEnhancementEntry
    {
        public string EnemyGuid;
        public string DisplayName;
        public int[] AllowedTilesetIds;
        public bool AllowPatternEnhancement;
        public bool AllowForceJam;
        public ushort HellUnjammedHpBps;
        public BossLeafCooldownRule[] LeafRules;
        public bool ExcludeDoubleBeholsterRoom;

        public bool IsAllowedTileset(int tilesetId)
        {
            return Array.IndexOf(AllowedTilesetIds, tilesetId) >= 0;
        }

        public bool TryGetLeafRule(string scriptTypeName, out BossLeafCooldownRule rule)
        {
            rule = null;
            if (string.IsNullOrEmpty(scriptTypeName) || LeafRules == null) return false;
            int comma = scriptTypeName.IndexOf(',');
            if (comma >= 0) scriptTypeName = scriptTypeName.Substring(0, comma);
            foreach (BossLeafCooldownRule leaf in LeafRules)
            {
                if (scriptTypeName == leaf.ScriptTypeName ||
                    scriptTypeName.EndsWith("." + leaf.ScriptTypeName, StringComparison.Ordinal))
                {
                    rule = leaf;
                    return true;
                }
            }
            return false;
        }
    }

    public static class DifficultyBossRegistry
    {
        private static readonly Dictionary<string, BossEnhancementEntry> Entries =
            new Dictionary<string, BossEnhancementEntry>(StringComparer.Ordinal);
        private static BossEnhancementEntry killPillars;

        static DifficultyBossRegistry()
        {
            DifficultyBossCatalog.RegisterFloor1To3Bosses();
            DifficultyBossCatalog.RegisterExtraBosses();
        }

        // GlobalDungeonData.ValidTilesets is a flags enum, but encounters require one exact floor.
        public static bool IsAllowedCombatTileset(int tilesetId)
        {
            switch (tilesetId)
            {
                case 1:     // GUNGEON
                case 2:     // CASTLEGEON
                case 4:     // SEWERGEON
                case 8:     // CATHEDRALGEON
                case 16:    // MINEGEON
                case 32:    // CATACOMBGEON
                case 64:    // FORGEGEON
                case 128:   // HELLGEON
                case 2048:  // OFFICEGEON
                case 32768: // RATGEON
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsCombatContextEligible(int tilesetId, int levelOverrideState, bool isGlitchDungeon,
            bool isEndTimes, bool isTutorial, bool isGunslingerPast, bool isCoopPast, bool coopPastDuelActive,
            bool isBossRush, bool isPunchoutActive)
        {
            return IsAllowedCombatTileset(tilesetId)
                && (levelOverrideState == 0 || (levelOverrideState == 3 && tilesetId == 32768))
                && !isGlitchDungeon && !isEndTimes && !isTutorial && !isGunslingerPast && !isCoopPast
                && !coopPastDuelActive && !isBossRush && !isPunchoutActive;
        }

        public static float ComputeSafeAttackCooldown(float originalCooldown, float tableSafeMin,
            float maxActiveDodgeRollTime, ushort bossIntervalBps)
        {
            if (originalCooldown <= 0f || bossIntervalBps >= 10000) return originalCooldown;
            float effectiveMin = Math.Max(tableSafeMin, maxActiveDodgeRollTime + 0.10f);
            if (originalCooldown <= effectiveMin) return originalCooldown;
            return Math.Max(effectiveMin, originalCooldown * (bossIntervalBps / 10000f));
        }

        public static void RegisterEntry(BossEnhancementEntry entry)
        {
            Entries.Add(entry.EnemyGuid, entry);
        }

        public static void RegisterKillPillarsEntry(BossEnhancementEntry entry)
        {
            killPillars = entry;
        }

        public static bool TryGetEntry(string enemyGuid, out BossEnhancementEntry entry)
        {
            entry = null;
            return !string.IsNullOrEmpty(enemyGuid) && Entries.TryGetValue(enemyGuid, out entry);
        }

        public static bool TryGetEntryForEncounter(string enemyGuid, int tilesetId, string roomName,
            bool isKillPillars, out BossEnhancementEntry entry)
        {
            entry = null;
            if (!IsAllowedCombatTileset(tilesetId)) return false;
            if (isKillPillars && !string.IsNullOrEmpty(enemyGuid)) return false;
            BossEnhancementEntry candidate = killPillars;
            if (!isKillPillars && !TryGetEntry(enemyGuid, out candidate)) return false;
            if (candidate == null || !candidate.IsAllowedTileset(tilesetId)
                || (candidate.ExcludeDoubleBeholsterRoom && roomName == "DoubleBeholsterRoom01")) return false;
            entry = candidate;
            return true;
        }

        public static ushort GetEffectiveBossHpBps(RunDifficultyRules rules, BossEnhancementEntry entry)
        {
            // Only unjammed actors use this multiplier. The locked floor rules are authoritative.
            return rules.BossHpBps;
        }

        public static bool IsBossExtraJamAllowed(BossEnhancementEntry entry)
        {
            return entry != null && entry.AllowForceJam;
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    using Bullet = Brave.BulletScript.Bullet;
    using Dungeonator;
    using HarmonyLib;
    using UnityEngine;

    public partial class EtgMultiplayerPlugin
    {
        internal void RegisterDifficultyBossPatches(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(BasicAttackBehavior), "UpdateCooldowns", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBossCooldownPostfix"));
            h.Patch(AccessTools.Method(typeof(ShootBehavior), "SpawnProjectiles", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBossShootPostfix"));
        }

        private static bool IsDifficultyBossActor(AIActor actor)
        {
            // A pillar is a child actor; the controller owns the encounter and shared attack.
            return actor.healthHaver != null && (actor.healthHaver.IsBoss || IsDifficultyKillPillar(actor));
        }

        private static bool IsDifficultyKillPillar(AIActor actor)
        {
            if (!string.IsNullOrEmpty(actor.EnemyGuid)) return false;
            BossStatueController statue = actor.GetComponent<BossStatueController>();
            if (statue == null) return false;
            BossStatuesController parent = actor.GetComponentInParent<BossStatuesController>();
            return parent != null && parent.allStatues != null && parent.allStatues.Contains(statue);
        }

        private BossEnhancementEntry DifficultyBossEncounter(AIActor actor)
        {
            GameManager gm = GameManager.Instance;
            Dungeon dungeon = gm.Dungeon;
            if (dungeon == null || dungeon.tileIndices == null) return null;
            int floor = (int)dungeon.tileIndices.tilesetId;
            if (!DifficultyBossRegistry.IsCombatContextEligible(floor, (int)gm.CurrentLevelOverrideState,
                dungeon.IsGlitchDungeon, dungeon.IsEndTimes, dungeon.SetTutorialFlag || gm.InTutorial,
                GameManager.IsGunslingerPast, GameManager.IsCoopPast, CoopPastDuelActive(),
                gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                    || gm.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH,
                PunchoutController.IsActive || IsParallelPunchoutActive()
                    || (minigameAuthority.IsActive && minigameAuthority.Kind == MinigameKind.Punchout)))
                return null;

            bool pillars = IsDifficultyKillPillar(actor);
            RoomHandler room = actor.ParentRoom;
            string roomName = room != null && room.area != null ? room.area.PrototypeRoomName : null;
            BossEnhancementEntry entry;
            DifficultyBossRegistry.TryGetEntryForEncounter(actor.EnemyGuid, floor, roomName, pillars, out entry);
            return entry;
        }

        private sealed class DifficultyBossBinding
        {
            internal BossEnhancementEntry entry;
            internal HealthHaver health;
            internal bool dying;
            internal Action<Vector2> death;
            internal readonly Dictionary<ShootBehavior, Bullet> fired = new Dictionary<ShootBehavior, Bullet>();

            internal void Stop(Vector2 direction) { dying = true; }

            internal void Detach()
            {
                if (health == null) return;
                health.OnPreDeath -= Stop;
                health.OnDeath -= death;
            }
        }

        private readonly Dictionary<AIActor, DifficultyBossBinding> difficultyBosses =
            new Dictionary<AIActor, DifficultyBossBinding>();

        internal void BindDifficultyBossOnFirstActive(AIActor actor)
        {
            if (!sessionStarted || !hosting || actor == null || difficultyBosses.ContainsKey(actor)
                || actor.IsBlackPhantom || actor.healthHaver == null || !actor.healthHaver.IsBoss
                || actor.healthHaver.IsSubboss || actor.healthHaver.IsDead) return;
            RunDifficultyRules rules = GetActiveFloorDifficultyRules();
            if (!rules.HasFlag(RunDifficultyRules.FlagEnhancedBoss)
                || rules.HasFlag(RunDifficultyRules.FlagTurbo) || rules.ChallengeMode != 0) return;
            BossEnhancementEntry entry = DifficultyBossEncounter(actor);
            if (entry == null || !entry.AllowPatternEnhancement) return;
            DifficultyBossBinding binding = new DifficultyBossBinding();
            binding.entry = entry;
            binding.health = actor.healthHaver;
            binding.death = delegate { ReleaseDifficultyBoss(actor); };
            difficultyBosses.Add(actor, binding);
            binding.health.OnPreDeath += binding.Stop;
            binding.health.OnDeath += binding.death;
        }

        private void ReleaseDifficultyBoss(AIActor actor)
        {
            DifficultyBossBinding binding;
            if (!difficultyBosses.TryGetValue(actor, out binding)) return;
            binding.Detach();
            difficultyBosses.Remove(actor);
        }

        private void ClearDifficultyBossBindings()
        {
            foreach (DifficultyBossBinding binding in difficultyBosses.Values) binding.Detach();
            difficultyBosses.Clear();
            difficultyPillarRoots.Clear();
        }

        private static void DifficultyBossShootPostfix(ShootBehavior __instance, AIActor ___m_aiActor,
            BulletScriptSource ___m_bulletSource)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DifficultyBossBinding binding;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || ___m_aiActor == null
                || !plugin.difficultyBosses.TryGetValue(___m_aiActor, out binding)) return;
            if (__instance.IsBulletScript && ___m_bulletSource != null && ___m_bulletSource.RootBullet != null)
                binding.fired[__instance] = ___m_bulletSource.RootBullet;
            else binding.fired.Remove(__instance);
        }

        // The line pattern runs on the parent speculator, even without an AIActor on that object.
        private readonly Dictionary<BehaviorSpeculator, BossStatuesController> difficultyPillarRoots =
            new Dictionary<BehaviorSpeculator, BossStatuesController>();

        private BossEnhancementEntry DifficultyPillarsEncounter(BehaviorSpeculator speculator)
        {
            BossStatuesController controller;
            if (!difficultyPillarRoots.TryGetValue(speculator, out controller))
            {
                controller = speculator.GetComponent<BossStatuesController>();
                if (controller == null) return null;
                difficultyPillarRoots.Add(speculator, controller);
            }
            if (controller == null || controller.allStatues == null || controller.IsTransitioning) return null;
            int aliveCount = 0;
            bool allGrounded = true, queueEmpty = true;
            AIActor first = null;
            foreach (BossStatueController statue in controller.allStatues)
            {
                if (statue == null || statue.healthHaver == null || !statue.healthHaver.IsAlive) continue;
                AIActor actor = statue.aiActor;
                if (actor == null || actor.IsBlackPhantom || actor.IsGone || statue.IsTransforming
                    || !statue.healthHaver.IsVulnerable || actor.ParentRoom == null) return null;
                if (first == null) first = actor;
                if (actor.ParentRoom != first.ParentRoom) return null;
                aliveCount++;
                allGrounded &= statue.IsGrounded;
                queueEmpty &= statue.QueuedBulletScript != null && statue.QueuedBulletScript.Count == 0;
            }
            if (!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(aliveCount, allGrounded, queueEmpty)
                || first == null || BossAssemblyHolding(first.ParentRoom)) return null;
            return DifficultyBossEncounter(first);
        }

        private static void DifficultyBossCooldownPostfix(BasicAttackBehavior __instance,
            AIActor ___m_aiActor, BehaviorSpeculator ___m_behaviorSpeculator)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AIActor actor = ___m_aiActor;
            BehaviorSpeculator speculator = ___m_behaviorSpeculator;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || speculator == null) return;
            bool pillars = __instance is BossStatuesLineBehavior;
            DifficultyBossBinding binding = null;
            if (!pillars)
            {
                if (actor == null || !plugin.difficultyBosses.TryGetValue(actor, out binding)) return;
                ShootBehavior shoot = __instance as ShootBehavior;
                if (shoot != null)
                {
                    // Consume even when a later safety check vetoes shortening. An interrupted
                    // tell never spawned a fresh root, even though the source retains the old one.
                    Bullet fired;
                    if (!binding.fired.TryGetValue(shoot, out fired)) return;
                    binding.fired.Remove(shoot);
                    if (shoot.ShootPoint == null) return;
                    BulletScriptSource source = shoot.ShootPoint.GetComponent<BulletScriptSource>();
                    // ForceStop clears RootBullet; IsEnded alone also reports true for an interrupted attack.
                    if (source == null || !ReferenceEquals(source.RootBullet, fired) || !source.IsEnded
                        || source.BulletScript != shoot.BulletScript) return;
                }
                if (binding.dying || actor.IsBlackPhantom || actor.IsGone || binding.health.IsDead
                    || !binding.health.IsVulnerable || actor.ParentRoom == null) return;
            }
            if (__instance.AttackCooldown <= 0f) return;
            RunDifficultyRules rules = plugin.GetActiveFloorDifficultyRules();
            if (!rules.HasFlag(RunDifficultyRules.FlagEnhancedBoss)
                || rules.HasFlag(RunDifficultyRules.FlagTurbo) || rules.ChallengeMode != 0) return;
            BossEnhancementEntry entry = pillars ? plugin.DifficultyPillarsEncounter(speculator)
                : plugin.DifficultyBossEncounter(actor);
            if (entry == null || !entry.AllowPatternEnhancement || (!pillars && entry != binding.entry)) return;

            // EndContinuousUpdate clears the speculator's active root BEFORE the leaf runs,
            // but each ordinary selector retains CurrentBehavior until its child returns.
            foreach (AttackBehaviorBase root in speculator.AttackBehaviors)
            {
                AttackBehaviorBase leaf = root;
                while (leaf is AttackBehaviorGroup)
                    leaf = ((AttackBehaviorGroup)leaf).CurrentBehavior;
                // SequentialAttackBehaviorGroup and SimultaneousAttackBehaviorGroup are opaque.
                if (leaf != __instance) continue;
                BossLeafCooldownRule rule;
                if (pillars)
                {
                    if (!entry.TryGetLeafRule("BossStatuesLineBehavior", out rule)) return;
                }
                else if (!plugin.TryCompletedBossLeaf(actor, __instance, entry, out rule)) return;
                float longest = 0f;
                foreach (PlayerController player in GameManager.Instance.AllPlayers)
                    if (player != null && !player.IsGhost && player.healthHaver.IsAlive)
                        longest = Math.Max(longest, player.rollStats.GetModifiedTime(player));
                float original = speculator.AttackCooldown;
                float shortened = DifficultyBossRegistry.ComputeSafeAttackCooldown(original,
                    rule.SafeMinCooldown, longest, rules.BossIntervalBps);
                if (shortened < original) speculator.AttackCooldown = shortened;
                return;
            }
        }

        private static float WallCorridorProgress(AIActor actor)
        {
            RoomHandler room = actor.ParentRoom;
            if (room.area == null || actor.specRigidbody == null) return 1f;
            float bottom = room.area.UnitBottomLeft.y, top = room.area.UnitTopRight.y;
            float y = actor.specRigidbody.UnitBottomCenter.y;
            return top > bottom && y >= bottom && y <= top ? (top - y) / (top - bottom) : 1f;
        }

        private static bool HasWallCenterFire(RoomHandler room)
        {
            if (room.area == null) return true;
            if (room.RoomGoops == null) return false;
            float step = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            if (!(step > 0f)) return true;
            float center = room.area.UnitCenter.x;
            foreach (DeadlyDeadlyGoopManager goop in room.RoomGoops)
            {
                if (goop == null) continue;
                for (float y = room.area.UnitBottomLeft.y; y < room.area.UnitTopRight.y; y += step)
                    if (goop.IsPositionOnFire(new Vector2(center, y))
                        || goop.IsPositionOnFire(new Vector2(center - step, y))) return true;
            }
            return false;
        }

        private static bool HasBossResidualThreat(AIActor actor, string script)
        {
            RoomHandler room = actor.ParentRoom;
            foreach (BulletScriptSource source in StaticReferenceManager.AllBulletScriptSources)
            {
                if (source == null || source.IsEnded || !source.gameObject.activeInHierarchy
                    || source.transform.position.GetAbsoluteRoom() != room) continue;
                Bullet root = source.RootBullet;
                if (script == "DraGunFlameBreath2" && root is DraGunFlameBreath2
                    || script == "MegalichSpew1" && root is MegalichSpew1
                    || script == "DemonWallBasicWaves1" && (root is DemonWallSpew1
                        || root is DemonWallLeapLine1 || root is DemonWallBasicLines1)
                    || script == "HighPriestCrossSprinkler1" && (root is HighPriestFaceShoot1
                        || root is HighPriestMergoWall1 || root is HighPriestMergoWave1
                        || root is HighPriestAmuletPulses1
                        || root is HighPriestCircleBurst6)) return true;
            }
            foreach (Projectile shot in StaticReferenceManager.AllProjectiles)
            {
                if (shot == null || !shot.gameObject.activeInHierarchy || shot.Owner is PlayerController
                    || shot.transform.position.GetAbsoluteRoom() != room) continue;
                Bullet bullet = shot.braveBulletScript != null ? shot.braveBulletScript.bullet : null;
                // Native-motion projectiles may not retain their script. Fail closed for this boss.
                if (bullet == null)
                {
                    if (shot.Owner == actor) return true;
                    continue;
                }
                string bank = bullet.BankName;
                switch (script)
                {
                    case "DemonWallBasicWaves1":
                        if (bullet is DemonWallBasicLines1.LineBullet || bank == "leap" || bank == "spew"
                            || bank == "line") return true;
                        break;
                    case "HighPriestCrossSprinkler1":
                        if (bullet is HighPriestFaceShoot1.FastHomingShot || bullet is HighPriestMergoWall1.BigBullet
                            || bank == "quickHoming" || bank == "homing" || bank == "homingPop"
                            || bank == "mergoWall" || bank == "mergoWave") return true;
                        break;
                    case "DraGunFlameBreath2":
                        // FlameBreath2 launches at 14, then slows to 0.33 over 12 ticks at bottom + 21.
                        if ((bullet is DraGunFlameBreath2.FlameBullet || bank == "Breath")
                            && (bullet.Speed < 14f || room.area == null
                                || bullet.Position.y <= room.area.UnitBottomLeft.y + 21f)) return true;
                        break;
                    case "MegalichSpew1":
                        if (bullet is MegalichSpew1.SnakeBullet || bank == "spew") return true;
                        break;
                }
            }
            return false;
        }

        private static readonly System.Reflection.FieldInfo GullSprayRemaining =
            AccessTools.Field(typeof(GatlingGullFanSpray), "m_remainingDuration");

        private bool TryCompletedBossLeaf(AIActor actor, BasicAttackBehavior leaf,
            BossEnhancementEntry entry, out BossLeafCooldownRule rule)
        {
            rule = null;
            // Three native single attacks are BasicAttackBehavior siblings of ShootBehavior.
            if (leaf is GatlingGullFanSpray)
                return (float)GullSprayRemaining.GetValue(leaf) <= 0f
                    && entry.TryGetLeafRule("GatlingGullFanSpray", out rule);

            BeholsterShootBehavior wave = leaf as BeholsterShootBehavior;
            if (wave != null)
            {
                if (wave.BulletScript == null || !entry.TryGetLeafRule(wave.BulletScript.scriptTypeName, out rule)
                    || wave.Tentacle.BulletScriptSource.RootBullet == null) return false;
                BeholsterController eye = actor.GetComponent<BeholsterController>();
                if (eye.LaserActive || eye.FiringLaser) return false;
                foreach (BeholsterTentacleController tentacle in eye.GetComponentsInChildren<BeholsterTentacleController>())
                    if (tentacle.CurrentAdds > 0) return false;
                return true;
            }

            BashelliskShootBehavior burst = leaf as BashelliskShootBehavior;
            if (burst != null)
            {
                if (burst.BulletScript == null || !entry.TryGetLeafRule(burst.BulletScript.scriptTypeName, out rule))
                    return false;
                BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
                int count = burst.SegmentCount > 0 ? burst.SegmentCount
                    : Math.Max(1, Mathf.RoundToInt(burst.SegmentPercentage * (head.Body.Count - 1)));
                if (count != 1 || head.IsMidPickup || actor.GetEffect(head.pickupPrefab.buffEffect.effectIdentifier) != null)
                    return false;
                foreach (BashelliskSegment segment in head.Body)
                    if (segment is BashelliskBodyController && ((BashelliskBodyController)segment).IsShooting)
                        return false;
                return true;
            }

            ShootBehavior shoot = leaf as ShootBehavior;
            if (shoot == null || !shoot.IsBulletScript || !entry.TryGetLeafRule(shoot.BulletScript.scriptTypeName, out rule))
                return false;
            switch (rule.ScriptTypeName)
            {
                case "BulletBrosTridentAttack1":
                case "BulletBrosSweepAttack1":
                    BroController other = BroController.GetOtherBro(actor);
                    DifficultyBossBinding partner;
                    return other != null && other.aiActor.ParentRoom == actor.ParentRoom
                        && difficultyBosses.TryGetValue(other.aiActor, out partner) && !partner.dying
                        && !other.aiActor.IsBlackPhantom && !other.healthHaver.IsDead
                        && other.behaviorSpeculator.ActiveContinuousAttackBehavior == null;
                case "DemonWallBasicWaves1":
                    return DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(
                        WallCorridorProgress(actor), HasWallCenterFire(actor.ParentRoom)
                        || HasBossResidualThreat(actor, rule.ScriptTypeName));
                case "HighPriestCrossSprinkler1":
                    return !actor.ParentRoom.IsDarkAndTerrifying && !HasBossResidualThreat(actor, rule.ScriptTypeName);
                case "DraGunFlameBreath2":
                case "MegalichSpew1":
                    return !HasBossResidualThreat(actor, rule.ScriptTypeName);
                case "GiantPowderSkullEyesSprinkler1":
                    return !actor.ParentRoom.IsDarkAndTerrifying;
                case "TankTreaderGuySpray1":
                case "MineFlayerShoot1":
                    if (actor.ParentRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) > 1)
                        return false;
                    if (rule.ScriptTypeName == "MineFlayerShoot1")
                        foreach (Projectile shot in StaticReferenceManager.AllProjectiles)
                            if (shot != null && shot.Owner == actor) return false;
                    break;
            }
            return true;
        }
    }
}
#endif
