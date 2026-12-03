using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
        public static int frameCount;
    }
}

public static class BraveTime
{
    public static float ScaledTimeSinceStartup;
}

public sealed class AIActor
{
    public string EnemyGuid = "2b6854c0849b4b8fb98eb15519d7db1c";
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting = true, sessionStarted = true;
        private bool IsClient { get { return !hosting; } }
        private int hostFloorCounter;
        private int enemyChildQueued, enemyChildObserveAt;
        private static int enemyChildObserveFrames = 1;
        private long enemyVfxDyingNoted;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<ushort, EnemyChildEntity> enemyChildEntities = new Dictionary<ushort, EnemyChildEntity>();
        private readonly Dictionary<string, EnemyChildSlotTable> enemyChildTables = new Dictionary<string, EnemyChildSlotTable>();
        private readonly HashSet<ushort> hostEnemyChildAnimatorCandidates = new HashSet<ushort>();
        private readonly List<ushort> enemyChildStale = new List<ushort>();
        private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();
        private readonly List<ushort> enemyVfxDyingStale = new List<ushort>();
        private readonly List<string> sampled = new List<string>();
        private readonly List<ushort> observed = new List<ushort>();
        private sealed class EnemyState { public AIActor actor; public string guid; public int floor; }
        private sealed class EnemyChildEntity { public int seenFrame; }
        private sealed class EnemyChildSlotTable { public string[] paths; public string excluded; }
        private static int checks, failures;

        private bool SampleEnemyChild(ushort id, AIActor actor, string guid, bool dying, int frame)
        {
            sampled.Add(id + ":" + dying);
            enemyChildEntities[id] = new EnemyChildEntity { seenFrame = frame };
            return true;
        }

        private void RegisterDyingBody(ushort id, AIActor actor)
        {
            NoteEnemyVfxDying(id, actor);
            TrackHostEnemyChildAnimator(id, actor.EnemyGuid);
        }

        private void ObserveEnemyChild(ushort id, AIActor actor, string guid, int milliseconds)
        {
            observed.Add(id);
        }

        private void RemoveEnemyChildEntity(ushort id) { enemyChildEntities.Remove(id); }
        private void BossLightEnemyDying(AIActor actor) { }
        private void FlushEnemyChildAnimator(int frame) { }
        private void LogEnemyChildSummary() { }
        private static bool EnemyChildTraceOn() { return true; }

        private static void Check(bool condition, string description)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + description);
        }

        private void SampleAt(float wall, float game)
        {
            UnityEngine.Time.unscaledTime = wall;
            BraveTime.ScaledTimeSinceStartup = game;
            UnityEngine.Time.frameCount++;
            sampled.Clear();
            observed.Clear();
            TickEnemyChildAnimator();
        }

        private void NormalThenPaused()
        {
            SampleAt(100f, 100f);
            var actor = new AIActor();
            RegisterDyingBody(4, actor);
            SampleAt(100.2f, 100.2f);
            Check(sampled.Count == 1 && sampled[0] == "4:True", "normal dying child reaches D2 sampler");
            Check(observed.Count == 1 && observed[0] == 4, "normal dying child reaches observation");
            SampleAt(112f, 100.2f);
            Check(EnemyVfxDyingBodyFor(4) == actor, "paused death body remains owned by game clock");
            Check(sampled.Count == 1 && sampled[0] == "4:True", "pause does not drop dying child sampling");
            Check(observed.Count == 1 && observed[0] == 4, "pause does not drop dying child observation");
            Check(enemyChildEntities.ContainsKey(4), "pause does not retire the still-owned child entity");
            SampleAt(112.1f, 100.3f);
            Check(sampled.Count == 1 && observed.Count == 1, "unpausing continues the remaining death clip");
        }

        private void EarlierPauseBeforeDeath()
        {
            SampleAt(300f, 200f);
            var actor = new AIActor();
            RegisterDyingBody(7, actor);
            Check(enemyVfxDying[7].until == 208f, "registration deadline is eight game seconds");
            SampleAt(300.01f, 200.01f);
            Check(EnemyVfxDyingBodyFor(7) == actor, "fresh death body lookup succeeds after earlier pause");
            Check(sampled.Count == 1 && sampled[0] == "7:True", "earlier pause cannot suppress fresh death sampling");
            Check(observed.Count == 1 && observed[0] == 7, "earlier pause cannot suppress fresh death observation");
        }

        private void SlowGameAndExpiry()
        {
            SampleAt(400f, 400f);
            var actor = new AIActor();
            RegisterDyingBody(9, actor);
            SampleAt(409f, 400.09f);
            Check(EnemyVfxDyingBodyFor(9) == actor, "0.01 speed retains the unfinished Mech child death clip");
            Check(sampled.Count == 1 && observed.Count == 1, "0.01 speed samples and observes after nine wall seconds");
            SampleAt(1200f, 408f);
            Check(sampled.Count == 1 && observed.Count == 1, "exact game deadline retains existing inclusive boundary");
            SampleAt(1200.1f, 408.01f);
            Check(EnemyVfxDyingBodyFor(9) == null, "game deadline expires the owner lookup");
            Check(sampled.Count == 0 && observed.Count == 0, "expired owner is neither sampled nor observed");
            Check(!enemyChildEntities.ContainsKey(9), "expired child entity retires");
            Check(!hostEnemyChildAnimatorCandidates.Contains(9), "expired owner leaves the sampling candidates");
            PruneEnemyVfxDying();
            Check(enemyVfxDying.Count == 0, "existing game-clock prune removes expired owner");
        }

        private void LiveAndDyingOverlap()
        {
            SampleAt(10f, 10f);
            var actor = new AIActor();
            enemyStates[2] = new EnemyState { actor = actor, guid = actor.EnemyGuid, floor = hostFloorCounter };
            TrackHostEnemyChildAnimator(2, actor.EnemyGuid);
            RegisterDyingBody(2, actor);
            SampleAt(10.1f, 10.1f);
            Check(sampled.Count == 1 && sampled[0] == "2:False", "live table wins overlap without double sampling");
            Check(observed.Count == 1, "live table wins overlap without double observation");
            hosting = false;
            SampleAt(10.2f, 10.2f);
            Check(sampled.Count == 0, "client never enters the host sampler");
        }

        private void RegistrationFiltersKnownEmptyTables()
        {
            var actor = new AIActor();
            enemyStates[0] = new EnemyState { actor = actor, guid = actor.EnemyGuid, floor = hostFloorCounter };
            enemyChildTables[actor.EnemyGuid] = new EnemyChildSlotTable { paths = new string[0] };
            TrackHostEnemyChildAnimator(0, actor.EnemyGuid);
            SampleAt(10f, 10f);
            Check(sampled.Count == 0, "known empty prefab does not enter the sampler");
            enemyChildTables[actor.EnemyGuid].excluded = "noPrefab";
            TrackHostEnemyChildAnimator(0, actor.EnemyGuid);
            SampleAt(10.1f, 10.1f);
            Check(sampled.Count == 1 && sampled[0] == "0:False", "temporarily missing table remains eligible for retry");
        }

        public static int Main()
        {
            new EtgMultiplayerPlugin().NormalThenPaused();
            new EtgMultiplayerPlugin().EarlierPauseBeforeDeath();
            new EtgMultiplayerPlugin().SlowGameAndExpiry();
            new EtgMultiplayerPlugin().LiveAndDyingOverlap();
            new EtgMultiplayerPlugin().RegistrationFiltersKnownEmptyTables();
            Console.WriteLine("CHILD_DYING_CLOCK checks=" + checks + " failures=" + failures + " game=not-run window=not-used");
            return failures == 0 ? 0 : 1;
        }
    }
}
