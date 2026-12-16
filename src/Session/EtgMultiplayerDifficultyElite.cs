#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
#endif

namespace EtgMultiplayer
{
    public enum DifficultyEliteKind : byte
    {
        None = 0,
        Swift = 1,
        Tough = 2
    }

    public static class DifficultyElitePolicy
    {
        public static float GetRoomEliteChance(int floorTier, RunDifficultyRules rules)
        {
            if (!rules.HasFlag(RunDifficultyRules.FlagElites)) return 0f;
            if (rules.EvaluateRewardTier() >= 2)
                return floorTier <= 1 ? 0.15f : (floorTier == 2 ? 0.25f : 0.30f);
            return floorTier <= 1 ? 0.10f : (floorTier == 2 ? 0.15f : 0.20f);
        }

        public static int GetFloorTierForTileset(int tilesetId)
        {
            switch (tilesetId)
            {
                case 1: case 2: return 1;
                case 4: case 8: case 16: case 64: return 2;
                default: return 3;
            }
        }

        public static DifficultyEliteKind RollEliteKind(float roll01)
        {
            return roll01 < 0.5f ? DifficultyEliteKind.Swift : DifficultyEliteKind.Tough;
        }

        public static float GetEliteMoveSpeedMultiplier(DifficultyEliteKind kind)
        {
            return kind == DifficultyEliteKind.Swift ? 1.15f : 1f;
        }

        public static float GetEliteHealthMultiplier(DifficultyEliteKind kind)
        {
            return kind == DifficultyEliteKind.Tough ? 1.20f : 1f;
        }

        public static bool CanAssignEliteInRoom(bool elitesEnabled, bool isRegularCombatRoom,
            bool roomAlreadyRolled, bool isJammed, bool isBoss, bool isSubBoss, bool isSummonOrClone,
            bool isSimpleHealth)
        {
            return elitesEnabled && isRegularCombatRoom && !roomAlreadyRolled && !isJammed
                && !isBoss && !isSubBoss && !isSummonOrClone && !isSimpleHealth;
        }
    }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<RoomHandler> difficultyEliteRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<AIActor, DifficultyEliteKind> difficultyElites =
            new Dictionary<AIActor, DifficultyEliteKind>();

        internal void RegisterDifficultyElitePatches(Harmony h)
        {
            // Both local PlayerEnter and the host's remote-room path invoke OnEntered.
            h.Patch(AccessTools.Method(typeof(RoomHandler), "OnEntered", new[] { typeof(PlayerController) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyEliteRoomEntered"));
            h.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy", System.Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyEliteActorDestroyed"));
        }

        private static void DifficultyEliteRoomEntered(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting) return;
            RunDifficultyRules rules = plugin.GetActiveFloorDifficultyRules();
            if (!rules.HasFlag(RunDifficultyRules.FlagElites) || rules.HasFlag(RunDifficultyRules.FlagTurbo)
                || rules.ChallengeMode != 0 || __instance.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.NORMAL
                || __instance.area.PrototypeRoomNormalSubcategory != PrototypeDungeonRoom.RoomNormalSubCategory.COMBAT)
                return;

            List<AIActor> enemies = __instance.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null || enemies.Count == 0 || !plugin.difficultyEliteRooms.Add(__instance)) return;

            // Snapshot the entry wave, not subsequent summons. Allow newly activated actors
            // to finish Start (including their spawn jam roll and M3 scaling) first.
            Dungeon dungeon = GameManager.Instance.Dungeon;
            dungeon.StartCoroutine(plugin.RollDifficultyElite(__instance, enemies.ToArray(), dungeon.tileIndices.tilesetId, rules));
        }

        private System.Collections.IEnumerator RollDifficultyElite(RoomHandler room, AIActor[] enemies,
            GlobalDungeonData.ValidTilesets tileset, RunDifficultyRules rules)
        {
            yield return null;
            if (!difficultyEliteRooms.Contains(room)) yield break; // Floor/session reset.

            int count = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                AIActor actor = enemies[i];
                if (actor == null || actor.healthHaver == null) continue;
                HealthHaver health = actor.healthHaver;
                if (health.IsBoss || health.IsSubboss) yield break;
                if (health.IsDead || actor.ParentRoom != room || !actor.IsNormalEnemy || actor.IsHarmlessEnemy
                    || actor.IgnoreForRoomClear || !actor.CanTargetPlayers || difficultyElites.ContainsKey(actor)) continue;

                bool summonOrClone = actor.CompanionOwner != null || !actor.CanDropCurrency
                    || actor.AwakenAnimType == AIActor.AwakenAnimationType.Spawn
                    || actor.GetComponent<MirrorImageController>() != null;
                if (DifficultyElitePolicy.CanAssignEliteInRoom(true, true, false, actor.IsBlackPhantom,
                    health.IsBoss, health.IsSubboss, summonOrClone, health.healthIsNumberOfHits))
                    enemies[count++] = actor;
            }
            if (count == 0) yield break;

            // Native ValidTilesets is a bitmask, not the M5 policy ID (e.g. native 64 is Forge).
            int tilesetId;
            switch (tileset)
            {
                case GlobalDungeonData.ValidTilesets.CASTLEGEON: tilesetId = 2; break;
                case GlobalDungeonData.ValidTilesets.SEWERGEON: tilesetId = 1; break;
                case GlobalDungeonData.ValidTilesets.GUNGEON: tilesetId = 4; break;
                case GlobalDungeonData.ValidTilesets.CATHEDRALGEON: tilesetId = 8; break;
                case GlobalDungeonData.ValidTilesets.MINEGEON: tilesetId = 16; break;
                case GlobalDungeonData.ValidTilesets.RATGEON: tilesetId = 64; break;
                default: tilesetId = 32; break;
            }
            int tier = DifficultyElitePolicy.GetFloorTierForTileset(tilesetId);
            if (UnityEngine.Random.value >= DifficultyElitePolicy.GetRoomEliteChance(tier, rules)) yield break;

            AIActor chosen = enemies[UnityEngine.Random.Range(0, count)];
            DifficultyEliteKind kind = DifficultyElitePolicy.RollEliteKind(UnityEngine.Random.value);
            difficultyElites.Add(chosen, kind);
            SetDifficultyEliteModifier(chosen, kind, true);
        }

        private static void SetDifficultyEliteModifier(AIActor actor, DifficultyEliteKind kind, bool apply)
        {
            if (kind == DifficultyEliteKind.Swift)
            {
                float speed = DifficultyElitePolicy.GetEliteMoveSpeedMultiplier(kind);
                actor.MovementSpeed = apply ? actor.MovementSpeed * speed : actor.MovementSpeed / speed;
            }
            else
            {
                float scale = DifficultyElitePolicy.GetEliteHealthMultiplier(kind);
                float maximum = actor.healthHaver.GetMaxHealth();
                float target = apply ? maximum * scale : maximum / scale;
                actor.healthHaver.SetHealthMaximum(target, null, true);
            }
        }

        internal float GetActiveEliteMoveSpeedMultiplier(AIActor actor)
        {
            return DifficultyElitePolicy.GetEliteMoveSpeedMultiplier((DifficultyEliteKind)GetAuthoritativeEnemyEliteKind(actor));
        }

        internal byte GetAuthoritativeEnemyEliteKind(AIActor actor)
        {
            DifficultyEliteKind kind;
            return hosting && sessionStarted && actor != null && !actor.IsBlackPhantom
                && difficultyElites.TryGetValue(actor, out kind) ? (byte)kind : (byte)0;
        }

        internal void RevokeEliteForJam(AIActor actor)
        {
            DifficultyEliteKind kind;
            if (!difficultyElites.TryGetValue(actor, out kind)) return;
            difficultyElites.Remove(actor); // Keep the room spent even if this actor later unjams.
            SetDifficultyEliteModifier(actor, kind, false);
        }

        private static void DifficultyEliteActorDestroyed(AIActor __instance)
        {
            if (Instance != null) Instance.difficultyElites.Remove(__instance);
        }

        internal void ResetDifficultyEliteState()
        {
            difficultyEliteRooms.Clear();
            foreach (KeyValuePair<AIActor, DifficultyEliteKind> pair in difficultyElites)
                if (pair.Key != null) SetDifficultyEliteModifier(pair.Key, pair.Value, false);
            difficultyElites.Clear();
        }
    }
#endif
}
