// #368 data-driven enemy roster phase (the shared fixture the #368-#371 enemy presentation umbrellas
// ask for: spawn every listed GUID, let its own behaviours run, compare both ends).
//
// Enabled only when the environment variable ETGM_PROBE_ENEMY_ROSTER names a roster file (one
// "guid<TAB>label[<TAB>buddyGuid[<TAB>N|S|E|W]]" per line, '#' comments allowed); without it the
// floor-progression run is unchanged. A buddy is spawned first and left alive during the dwell, for enemies
// whose named VFX only play when they have an ally to buff or summon for; it is cleared with the other
// leftovers. N/S/E/W places the entry on that side of the host player (cardinal-aligned, for charge and
// directional attacks that only start on an aligned target) instead of on the ring around the room centre.
// An optional fifth column holds ';'-separated options for that entry: dwell=SECONDS overrides the dwell;
// ghost lets other rigidbodies pass through the host's players and their companions during the dwell (so a
// charge that is aimed at the player goes through the player and its followers);
// steps=N lands N non-lethal hits of 40% max health spread over the dwell (for enemies whose later attacks
// unlock at health thresholds); nounseal turns the entry's native KillOnRoomUnseal off during the dwell (a
// reinforcement such as GrimReaper otherwise kills itself as soon as it has spawned in the unsealed
// entrance room); lane (N/S entries) first moves the host player along its row to a column whose vertical
// rays end on the tilemap on both sides, so a vertical charge through the player ends on a wall (the start
// column has a Candle 2.9 units up and the remote player's target proxy beside the player).
// wall chooses two floor cells below a north wall and uses the integer native spawn overload, retaining
// ConfigureOnPlacement's wall alignment. replay=CLIP temporarily drives three native Once cycles on one
// child animator, restarting inside AnimationCompleted (no sampled Playing=0 between cycles). Every flag
// is restored before the kill and the player is moved back after the entry.
// It runs once, on floor 1, after the floor's peer exchange and before any clearing:
//   * Role A spawns each roster GUID through the native AIActor.Spawn in its current (entrance) room,
//     wakes the behaviour speculator / shooter / bullet bank against the host player, keeps the
//     players alive, dwells, then kills it through the native HealthHaver.ApplyDamage path (so the
//     death-time VFX and OnPreDeath run natively) along the host player's line of fire (player -> enemy,
//     so directional death variants follow the side the enemy stands on) and removes any leftovers it
//     caused (split children, summons) before the next entry, falling back to the native EraseFromExistence.
//   * Role B only waits for A's done marker while keeping its own players alive.
// The fixture never touches product state. The evidence is the product's own [enemy-vfx] trace on
// both ends (ETGM_ENEMY_VFX_TRACE=1); this file only logs the roster identity and per-entry times on
// the same Environment.TickCount clock the product trace uses.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const float EnemyRosterDwellDefault = 9f;
    private const float EnemyRosterPostDeathSeconds = 2.5f;
    private const float EnemyRosterSpawnRadius = 4f;

    private static string EnemyRosterPath
    {
        get { return Environment.GetEnvironmentVariable("ETGM_PROBE_ENEMY_ROSTER"); }
    }

    private bool EnemyRosterRequested { get { return !string.IsNullOrEmpty(EnemyRosterPath); } }

    private static uint EnemyRosterClock() { return unchecked((uint)Environment.TickCount); }

    private IEnumerator RunEnemyRoster()
    {
        string path = EnemyRosterPath;
        List<string> guids = new List<string>();
        List<string> labels = new List<string>();
        List<string> buddies = new List<string>();
        List<string> places = new List<string>();
        List<string> options = new List<string>();
        string hash = "-";
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            using (SHA256 sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split('\t');
                guids.Add(parts[0].Trim());
                labels.Add(parts.Length > 1 ? parts[1].Trim().Replace(' ', '_') : "-");
                buddies.Add(parts.Length > 2 && parts[2].Trim().Length > 0 ? parts[2].Trim() : null);
                places.Add(parts.Length > 3 && parts[3].Trim().Length > 0 ? parts[3].Trim().ToUpperInvariant() : null);
                options.Add(parts.Length > 4 ? parts[4].Trim() : "");
            }
        }
        catch (Exception error)
        {
            Log("ROSTER-FAIL read path=" + path + " " + error.GetType().Name + ": " + error.Message);
        }
        float dwell = EnemyRosterDwellDefault;
        float parsed;
        string dwellText = Environment.GetEnvironmentVariable("ETGM_PROBE_ENEMY_ROSTER_DWELL");
        if (dwellText != null && float.TryParse(dwellText, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
            && parsed >= 2f && parsed <= 60f) dwell = parsed;
        Log("ROSTER begin role=" + role + " entries=" + guids.Count + " sha256=" + hash
            + " dwell=" + dwell.ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
        string donePath = Path.Combine(root, "A-enemy-roster-done.ok");
        if (role != "A")
        {
            float budget = 180f;
            for (int i = 0; i < guids.Count; i++)
                budget += EnemyRosterOptionFloat(options[i], "dwell", dwell, 2f, 120f) + EnemyRosterPostDeathSeconds + 6f;
            yield return Wait("enemy roster host done", delegate
            {
                EnemyRosterKeepPlayersAlive();
                return File.Exists(donePath);
            }, budget);
            Log("ROSTER end role=" + role + " tc=" + EnemyRosterClock());
            yield break;
        }

        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player == null ? null : player.CurrentRoom;
        if (player == null || room == null)
        {
            Log("ROSTER-FAIL no native player/room on the host");
            File.WriteAllText(donePath, "no-room");
            yield break;
        }
        HashSet<int> baseline = new HashSet<int>();
        foreach (AIActor existing in StaticReferenceManager.AllEnemies)
            if (existing != null) baseline.Add(existing.GetInstanceID());
        Log("ROSTER room=" + room.GetRoomName() + " baselineEnemies=" + baseline.Count);
        int spawned = 0, missing = 0, killed = 0, erased = 0;
        for (int i = 0; i < guids.Count; i++)
        {
            AIActor prefab = null;
            try { prefab = EnemyDatabase.GetOrLoadByGuid(guids[i]); }
            catch (Exception) { prefab = null; }
            if (prefab == null)
            {
                missing++;
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " label=" + labels[i] + " reason=prefab");
                continue;
            }
            if (buddies[i] != null)
            {
                AIActor buddyPrefab = null;
                try { buddyPrefab = EnemyDatabase.GetOrLoadByGuid(buddies[i]); }
                catch (Exception) { buddyPrefab = null; }
                AIActor buddy = null;
                if (buddyPrefab != null)
                {
                    try
                    {
                        buddy = AIActor.Spawn(buddyPrefab, EnemyRosterSpawnPoint(room, player, i + 31, buddyPrefab), room,
                            true, AIActor.AwakenAnimationType.Default, true);
                    }
                    catch (Exception) { buddy = null; }
                }
                if (buddy != null) EnemyRosterWake(buddy, player, i);
                Log("ROSTER-BUDDY idx=" + i + " guid=" + buddies[i] + " spawned=" + (buddy != null ? 1 : 0)
                    + " tc=" + EnemyRosterClock());
            }
            Vector2? laneHome = places[i] != null && EnemyRosterOptionFlag(options[i], "lane")
                ? EnemyRosterLane(room, player, i) : null;
            bool wall = EnemyRosterOptionFlag(options[i], "wall");
            IntVector2? wallCell = wall ? EnemyRosterWallCell(room, player, i) : null;
            if (wall && !wallCell.HasValue)
            {
                missing++;
                if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " reason=wall-precondition");
                continue;
            }
            Vector2 at = wallCell.HasValue ? wallCell.Value.ToCenterVector2()
                : places[i] != null ? EnemyRosterSidePoint(room, player, places[i], prefab)
                : EnemyRosterSpawnPoint(room, player, i, prefab);
            AIActor actor = null;
            try
            {
                actor = wallCell.HasValue
                    ? AIActor.Spawn(prefab, wallCell.Value, room, false, AIActor.AwakenAnimationType.Default, true)
                    : AIActor.Spawn(prefab, at, room, true, AIActor.AwakenAnimationType.Default, true);
            }
            catch (Exception error)
            {
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " label=" + labels[i]
                    + " reason=spawn:" + error.GetType().Name);
                actor = null;
            }
            if (actor == null)
            {
                if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
                missing++;
                continue;
            }
            spawned++;
            EnemyRosterWake(actor, player, i);
            Log("ROSTER-SPAWN idx=" + i + " guid=" + guids[i] + " label=" + labels[i] + " name=" + prefab.name
                + (places[i] != null ? " place=" + places[i] : "")
                + " tc=" + EnemyRosterClock() + " at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture)
                + "," + at.y.ToString("0.00", CultureInfo.InvariantCulture)
                + " ai=" + (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled ? 1 : 0));
            string replay = EnemyRosterOptionText(options[i], "replay");
            if (replay != null) yield return EnemyRosterReplay(actor, i, replay);
            float entryDwell = EnemyRosterOptionFloat(options[i], "dwell", dwell, 2f, 120f);
            bool ghost = EnemyRosterOptionFlag(options[i], "ghost");
            int steps = (int)EnemyRosterOptionFloat(options[i], "steps", 0f, 0f, 4f);
            List<SpeculativeRigidbody> ghosted = ghost ? EnemyRosterGhost(player, i) : new List<SpeculativeRigidbody>();
            KillOnRoomUnseal unsealKill = EnemyRosterOptionFlag(options[i], "nounseal")
                ? actor.GetComponent<KillOnRoomUnseal>() : null;
            if (unsealKill != null) unsealKill.enabled = false;
            if (options[i].Length > 0)
                Log("ROSTER-OPTIONS idx=" + i + " dwell=" + entryDwell.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ghost=" + (ghost ? 1 : 0) + " ghosted=" + ghosted.Count + " steps=" + steps
                    + " nounseal=" + (unsealKill != null ? 1 : 0));
            float started = Time.realtimeSinceStartup;
            float until = started + entryDwell;
            int landed = 0;
            while (Time.realtimeSinceStartup < until)
            {
                EnemyRosterKeepPlayersAlive();
                if (landed < steps && Time.realtimeSinceStartup >= started + entryDwell * (landed + 1) / (steps + 1))
                {
                    landed++;
                    EnemyRosterStep(actor, i, landed);
                }
                yield return null;
            }
            for (int g = 0; g < ghosted.Count; g++)
                if (ghosted[g] != null) ghosted[g].CollideWithOthers = true;
            if (unsealKill != null) unsealKill.enabled = true;
            Vector2 fire = Vector2.up;
            try
            {
                Vector2 line = actor.CenterPosition - player.CenterPosition;
                if (line.sqrMagnitude > 0.01f) fire = line.normalized;
            }
            catch (Exception) { fire = Vector2.up; }
            bool dead = EnemyRosterKill(actor, "etgm-roster-" + i, fire);
            if (dead) killed++;
            Log("ROSTER-KILL idx=" + i + " guid=" + guids[i] + " tc=" + EnemyRosterClock() + " dead=" + (dead ? 1 : 0)
                + " dir=" + fire.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                + fire.y.ToString("0.00", CultureInfo.InvariantCulture));
            // #371：形态状态（0xD4）两端计数，按主机 ROSTER-KILL 窗口归到每个 GUID。
            Log("ROSTER-FORM idx=" + i + " guid=" + guids[i]
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormReceived
                + " applied=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormApplied
                + " unknown=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormUnknown
                + " invalid=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormInvalid);
            // #370：同一具身体的碎片簇事实走既有 0x1B（#205），这里一并读两端计数，让一轮名单同时给出
            // 「附属物」与「碎片」两半的证据；两者都是产品自己的只读出口。
            Log("ROSTER-SHARD idx=" + i + " guid=" + guids[i]
                + " bursts=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxBurstsCaptured
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsReceived
                + " replay=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplays
                + " missing=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayMissing
                + " frameMax=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayFrameMax);
            Log("ROSTER-DROP idx=" + i + " guid=" + guids[i] + " captured="
                + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropCaptured
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReceived
                + " replay=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReplayed
                + " missing=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropMissing);
            float post = Time.realtimeSinceStartup + EnemyRosterPostDeathSeconds;
            while (Time.realtimeSinceStartup < post)
            {
                EnemyRosterKeepPlayersAlive();
                yield return null;
            }
            int leftovers = EnemyRosterClearLeftovers(baseline, false);
            if (leftovers > 0)
            {
                yield return new WaitForSeconds(0.75f);
                int stubborn = EnemyRosterClearLeftovers(baseline, true);
                erased += stubborn;
                Log("ROSTER-CLEAR idx=" + i + " leftovers=" + leftovers + " erased=" + stubborn);
                yield return new WaitForSeconds(0.25f);
            }
            if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
        }
        File.WriteAllText(donePath, "done");
        Log("ROSTER end role=A entries=" + guids.Count + " spawned=" + spawned + " missing=" + missing
            + " killed=" + killed + " erased=" + erased + " tc=" + EnemyRosterClock()
            // #370：死亡附属物事实通道的两端计数（产品自己的出口，只读）。
            + " dropCaptured=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropCaptured
            + " dropSent=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropSent
            + " dropRecv=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReceived
            + " dropReplay=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReplayed
            + " dropMissing=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropMissing
            + " dropDropped=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropDropped
            + " dropInvalid=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropInvalid
            + " shardBursts=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxBurstsCaptured
            + " shardSent=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsSent
            + " shardRecv=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsReceived
            + " shardReplay=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplays
            + " shardMissing=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayMissing
            + " shardFrameMax=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayFrameMax);
    }

    // Deterministic ring around the room centre, at least ~3 units from every local player, snapped to
    // the nearest native floor cell that fits the prefab's clearance.
    private static Vector2 EnemyRosterSpawnPoint(RoomHandler room, PlayerController player, int index, AIActor prefab)
    {
        Vector2 center = room.area.UnitCenter;
        float angle = index * 137.5f * Mathf.Deg2Rad;
        Vector2 wanted = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * EnemyRosterSpawnRadius;
        if (player != null && (wanted - player.CenterPosition).sqrMagnitude < 9f)
            wanted = center - (player.CenterPosition - center).normalized * EnemyRosterSpawnRadius;
        IntVector2? cell = null;
        try { cell = room.GetNearestAvailableCell(wanted, prefab.Clearance, CellTypes.FLOOR); }
        catch (Exception) { cell = null; }
        return cell.HasValue ? cell.Value.ToCenterVector2() : wanted;
    }

    private void EnemyRosterWake(AIActor actor, PlayerController player, int index)
    {
        try
        {
            if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true;
            actor.PlayerTarget = player;
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = true;
            if (actor.aiShooter != null) actor.aiShooter.enabled = true;
            if (actor.bulletBank != null) actor.bulletBank.enabled = true;
        }
        catch (Exception error)
        {
            Log("ROSTER-WAKE idx=" + index + " failed " + error.GetType().Name);
        }
    }

    // 两个相邻地板格上方都必须是墙；不满足就拒绝，不能退回房中间触发原生错误。
    private IntVector2? EnemyRosterWallCell(RoomHandler room, PlayerController player, int index)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2? best = null;
        float distance = float.MaxValue;
        for (int y = 0; y < room.area.dimensions.y; y++)
            for (int x = 0; x + 1 < room.area.dimensions.x; x++)
            {
                IntVector2 cell = room.area.basePosition + new IntVector2(x, y);
                IntVector2 right = cell + IntVector2.Right;
                if (!data.CheckInBoundsAndValid(cell) || !data.CheckInBoundsAndValid(right)
                    || !data.CheckInBoundsAndValid(cell + IntVector2.Up)
                    || !data.CheckInBoundsAndValid(right + IntVector2.Up)) continue;
                if (data[cell].type != CellType.FLOOR || data[right].type != CellType.FLOOR
                    || !data.isWall(cell + IntVector2.Up) || !data.isWall(right + IntVector2.Up)) continue;
                float candidate = (cell.ToCenterVector2() - player.CenterPosition).sqrMagnitude;
                if (candidate < distance) { best = cell; distance = candidate; }
            }
        Log("ROSTER-WALL idx=" + index + " cell=" + (best.HasValue ? best.Value.ToString() : "none")
            + " northWallPair=" + (best.HasValue ? 1 : 0) + " tc=" + EnemyRosterClock());
        return best;
    }

    // 原生边界回归：完成回调立即重播同一 Once，主机采样看不到短暂的 Playing=0。
    private IEnumerator EnemyRosterReplay(AIActor actor, int index, string clipName)
    {
        tk2dSpriteAnimator selected = null;
        tk2dSpriteAnimationClip clip = null;
        foreach (tk2dSpriteAnimator animator in actor.GetComponentsInChildren<tk2dSpriteAnimator>(true))
        {
            if (animator.transform == actor.transform) continue;
            tk2dSpriteAnimationClip found = animator.GetClipByName(clipName);
            if (found == null || found.frames == null || found.frames.Length < 2 || found.fps <= 0f
                || found.wrapMode != tk2dSpriteAnimationClip.WrapMode.Once) continue;
            selected = animator;
            clip = found;
            break;
        }
        if (selected == null)
        {
            Log("ROSTER-REPLAY-MISS idx=" + index + " clip=" + clipName + " reason=no-once-child");
            yield break;
        }
        AIAnimator[] controllers = actor.GetComponentsInChildren<AIAnimator>(true);
        bool[] enabled = new bool[controllers.Length];
        bool specEnabled = actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled;
        bool animatorEnabled = selected.enabled;
        Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> completed = selected.AnimationCompleted;
        int cycles = 0;
        try
        {
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
            for (int i = 0; i < controllers.Length; i++) { enabled[i] = controllers[i].enabled; controllers[i].enabled = false; }
            selected.enabled = true;
            selected.deferNextStartClip = true;
            selected.AnimationCompleted = delegate(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip ended)
            {
                if (ended != clip) return;
                cycles++;
                Log("ROSTER-REPLAY-CYCLE idx=" + index + " cycle=" + cycles + " clip=" + clipName
                    + " tc=" + EnemyRosterClock());
                if (cycles < 3) { animator.Stop(); animator.Play(clip, 0f, 0f, true); }
            };
            selected.Stop();
            selected.Resume();
            selected.Play(clip, 0f, 0f, true);
            Log("ROSTER-REPLAY-BEGIN idx=" + index + " clip=" + clipName + " frames=" + clip.frames.Length
                + " fps=" + clip.fps.ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
            float until = Time.realtimeSinceStartup + 3f * (clip.frames.Length / clip.fps + 1f) + 2f;
            while (selected != null && cycles < 3 && Time.realtimeSinceStartup < until)
            {
                EnemyRosterKeepPlayersAlive();
                yield return null;
            }
            Log("ROSTER-REPLAY-END idx=" + index + " cycles=" + cycles + " tc=" + EnemyRosterClock());
        }
        finally
        {
            if (selected != null) { selected.AnimationCompleted = completed; selected.enabled = animatorEnabled; }
            for (int i = 0; i < controllers.Length; i++) if (controllers[i] != null) controllers[i].enabled = enabled[i];
            if (actor != null && actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = specEnabled;
        }
    }

    private const float EnemyRosterSideDistance = 6f;

    // ghost: every host-side player body and companion body that collides with other rigidbodies stops doing
    // so for the dwell. Returns exactly the bodies it turned off, so only those are turned back on; the log
    // gives each companion's offset from the host player.
    private List<SpeculativeRigidbody> EnemyRosterGhost(PlayerController host, int index)
    {
        List<SpeculativeRigidbody> bodies = new List<SpeculativeRigidbody>();
        string offsets = "";
        GameManager manager = GameManager.Instance;
        PlayerController[] players = manager != null && manager.AllPlayers != null
            ? manager.AllPlayers : new PlayerController[] { host };
        for (int p = 0; p < players.Length; p++)
        {
            PlayerController candidate = players[p];
            if (candidate == null) continue;
            EnemyRosterGhostBody(candidate.specRigidbody, bodies);
            if (candidate.companions == null) continue;
            for (int c = 0; c < candidate.companions.Count; c++)
            {
                AIActor companion = candidate.companions[c];
                if (companion == null || !EnemyRosterGhostBody(companion.specRigidbody, bodies)) continue;
                Vector2 offset = companion.CenterPosition - host.CenterPosition;
                offsets += (offsets.Length > 0 ? ";" : "") + offset.x.ToString("0.00", CultureInfo.InvariantCulture)
                    + "," + offset.y.ToString("0.00", CultureInfo.InvariantCulture);
            }
        }
        Log("ROSTER-GHOST idx=" + index + " bodies=" + bodies.Count + " companions=" + (offsets.Length > 0 ? offsets : "-"));
        return bodies;
    }

    private static bool EnemyRosterGhostBody(SpeculativeRigidbody body, List<SpeculativeRigidbody> bodies)
    {
        if (body == null || !body.CollideWithOthers) return false;
        body.CollideWithOthers = false;
        bodies.Add(body);
        return true;
    }

    private const float EnemyRosterLaneReach = 8f;
    private static readonly float[] EnemyRosterLaneWidth = { -0.9f, 0f, 0.9f };

    // lane: in #368 passes 2 and 3 every vertical cube charge through the entrance start point stopped on a
    // rigidbody instead of a wall (pass 4 probed that column: a Candle 2.9 units up, and the remote player's
    // EtgmTarget proxy overlapping it), while the horizontal ones reached the walls. This moves the host player (with
    // its followers) to the nearest column of its own row whose rays up and down, cast with the enemy
    // collider's mask over a cube's width, end on the tilemap at least EnemyRosterLaneReach away over floor
    // cells only. Logs what the start column hit; returns where the player stood, or null when it stayed.
    private Vector2? EnemyRosterLane(RoomHandler room, PlayerController player, int index)
    {
        Vector2 start = player.CenterPosition;
        string here;
        if (EnemyRosterLaneClear(start, out here))
        {
            Log("ROSTER-LANE idx=" + index + " stay " + here);
            return null;
        }
        for (int step = 1; step <= room.area.dimensions.x; step++)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector2 candidate = new Vector2(Mathf.Floor(start.x) + 0.5f + sign * step, start.y);
                string detail;
                if (!EnemyRosterLaneClear(candidate, out detail)) continue;
                EnemyRosterWarp(player, candidate);
                Log("ROSTER-LANE idx=" + index + " here " + here + " moved=" + EnemyRosterVec(candidate) + " " + detail);
                return start;
            }
        }
        Log("ROSTER-LANE idx=" + index + " here " + here + " moved=none");
        return null;
    }

    private static void EnemyRosterWarp(PlayerController player, Vector2 center)
    {
        Vector2 offset = player.transform.position.XY() - player.CenterPosition;
        player.WarpToPoint(center + offset, false, true);
    }

    private static string EnemyRosterVec(Vector2 value)
    {
        return value.x.ToString("0.00", CultureInfo.InvariantCulture) + "," + value.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static bool EnemyRosterLaneClear(Vector2 center, out string detail)
    {
        float up = float.MaxValue, down = float.MaxValue;
        string upHit = "-", downHit = "-";
        for (int i = 0; i < EnemyRosterLaneWidth.Length; i++)
        {
            Vector2 origin = center + new Vector2(EnemyRosterLaneWidth[i], 0f);
            string what;
            float distance = EnemyRosterLaneRay(origin, Vector2.up, out what);
            if (distance < up) { up = distance; upHit = what; }
            distance = EnemyRosterLaneRay(origin, -Vector2.up, out what);
            if (distance < down) { down = distance; downHit = what; }
        }
        detail = "up=" + up.ToString("0.0", CultureInfo.InvariantCulture) + ":" + upHit
            + " down=" + down.ToString("0.0", CultureInfo.InvariantCulture) + ":" + downHit;
        return up >= EnemyRosterLaneReach && down >= EnemyRosterLaneReach && upHit == "tile" && downHit == "tile";
    }

    // Distance to the first thing an enemy collider would stop on along the ray: "tile", a rigidbody's
    // name, "none", or the first non-floor cell before the hit ("cell<TYPE>"; charges also stop at pits).
    private static float EnemyRosterLaneRay(Vector2 origin, Vector2 direction, out string what)
    {
        const float range = 40f;
        RaycastResult result;
        bool hit = PhysicsEngine.Instance.Raycast(origin, direction, range, out result, true, true,
            CollisionLayerMatrix.GetMask(CollisionLayer.EnemyCollider), null, false, EnemyRosterLaneExcluded, null);
        float distance = hit && result != null ? result.Distance : range;
        what = !hit || result == null ? "none" : result.SpeculativeRigidbody == null ? "tile" : result.SpeculativeRigidbody.name;
        if (result != null) RaycastResult.Pool.Free(ref result);
        DungeonData data = GameManager.Instance.Dungeon.data;
        for (float s = 0.5f; s < distance - 0.5f; s += 0.5f)
        {
            IntVector2 cell = (origin + direction * s).ToIntVector2(VectorConversions.Floor);
            bool valid = data.CheckInBoundsAndValid(cell);
            if (!valid || data[cell].type != CellType.FLOOR)
            {
                what = "cell" + (valid ? data[cell].type.ToString() : "-");
                return s;
            }
        }
        return distance;
    }

    private static bool EnemyRosterLaneExcluded(SpeculativeRigidbody body)
    {
        return body.GetComponent<PlayerController>() != null
            || (body.aiActor != null && body.aiActor.CompanionOwner != null);
    }

    private static bool EnemyRosterOptionFlag(string options, string name)
    {
        foreach (string option in options.Split(';'))
            if (option.Trim() == name) return true;
        return false;
    }

    private static string EnemyRosterOptionText(string options, string name)
    {
        foreach (string option in options.Split(';'))
        {
            string[] pair = option.Split('=');
            if (pair.Length == 2 && pair[0].Trim() == name && pair[1].Trim().Length > 0) return pair[1].Trim();
        }
        return null;
    }

    private static float EnemyRosterOptionFloat(string options, string name, float fallback, float min, float max)
    {
        foreach (string option in options.Split(';'))
        {
            string[] pair = option.Split('=');
            float value;
            if (pair.Length == 2 && pair[0].Trim() == name
                && float.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && value >= min && value <= max) return value;
        }
        return fallback;
    }

    // One non-lethal native hit of 40% max health (HealthHaver clamps at its own minimumHealth, which is how
    // KaliberController gates each head); logged with the health before and after.
    private void EnemyRosterStep(AIActor actor, int index, int step)
    {
        if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) return;
        HealthHaver health = actor.healthHaver;
        float before = health.GetCurrentHealth();
        try
        {
            health.IsVulnerable = true;
            health.ApplyDamage(health.GetMaxHealth() * 0.4f, Vector2.up, "etgm-roster-step", CoreDamageTypes.None,
                DamageCategory.Normal, true);
        }
        catch (Exception) { }
        Log("ROSTER-STEP idx=" + index + " step=" + step + " health=" + before.ToString("0.0", CultureInfo.InvariantCulture)
            + "->" + health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
    }

    private static Vector2 EnemyRosterSidePoint(RoomHandler room, PlayerController player, string side, AIActor prefab)
    {
        Vector2 offset = side == "N" ? Vector2.up : side == "S" ? -Vector2.up : side == "E" ? Vector2.right : -Vector2.right;
        Vector2 wanted = player.CenterPosition + offset * EnemyRosterSideDistance;
        IntVector2? cell = null;
        try { cell = room.GetNearestAvailableCell(wanted, prefab.Clearance, CellTypes.FLOOR); }
        catch (Exception) { cell = null; }
        return cell.HasValue ? cell.Value.ToCenterVector2() : wanted;
    }

    private static bool EnemyRosterKill(AIActor actor, string source, Vector2 direction)
    {
        if (actor == null || actor.healthHaver == null) return false;
        HealthHaver health = actor.healthHaver;
        if (health.IsDead) return true;
        try
        {
            health.IsVulnerable = true;
            health.PreventAllDamage = false;
            health.ApplyDamage(1000000f, direction, source, CoreDamageTypes.None, DamageCategory.Unstoppable, true);
        }
        catch (Exception) { }
        return health.IsDead;
    }

    // Removes enemies that were not present when the roster began (the entry itself, split children,
    // summons). First pass uses the native lethal damage path; the second pass erases whatever is
    // still there (invulnerable bodies, intro states) through the native EraseFromExistence.
    private int EnemyRosterClearLeftovers(HashSet<int> baseline, bool erase)
    {
        List<AIActor> extra = new List<AIActor>();
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
            if (actor != null && !baseline.Contains(actor.GetInstanceID())
                && actor.healthHaver != null && !actor.healthHaver.IsDead)
                extra.Add(actor);
        for (int i = 0; i < extra.Count; i++)
        {
            try
            {
                if (erase) extra[i].EraseFromExistence(true);
                else EnemyRosterKill(extra[i], "etgm-roster-clear", Vector2.up);
            }
            catch (Exception) { }
        }
        return extra.Count;
    }

    private static void EnemyRosterKeepPlayersAlive()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.AllPlayers == null) return;
        for (int i = 0; i < manager.AllPlayers.Length; i++)
        {
            PlayerController candidate = manager.AllPlayers[i];
            if (candidate == null || candidate.healthHaver == null || candidate.healthHaver.IsDead) continue;
            float maximum = candidate.healthHaver.GetMaxHealth();
            if (candidate.healthHaver.GetCurrentHealth() < maximum * 0.5f)
                candidate.healthHaver.ForceSetCurrentHealth(maximum);
        }
    }
}
