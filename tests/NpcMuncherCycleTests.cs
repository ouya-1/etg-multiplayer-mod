using System;
using System.Collections;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public partial class Component { public tk2dBaseSprite sprite { get { return new tk2dBaseSprite(); } } }
    public class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public partial struct Vector2
    {
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(float a, Vector2 b) { return new Vector2(a * b.x, a * b.y); }
    }
    public partial struct Vector3 { public Vector2 XY() { return this; } }
    public struct Bounds { public Vector3 center; }
}
public enum GungeonFlags { MUNCHER_EVIL_COMPLETE }
public class tk2dBaseSprite : Component
{
    public Vector2 WorldCenter;
    public Bounds GetBounds() { return new Bounds(); }
}
public class DebrisObject { public int bounceCount; public Action<DebrisObject> OnGrounded; }
public class FakeFsmBool { public bool Value = true; }
public class FakeFsmVariables
{
    public FakeFsmBool usable = new FakeFsmBool();
    public FakeFsmBool FindFsmBool(string name) { return usable; }
}
public class PlayMakerFSM { public FakeFsmVariables FsmVariables = new FakeFsmVariables(); }
public partial class GunberMuncherController
{
    public bool CanBeReused;
    private GameObject GetItemForPlayer(PlayerController player) { return new Gun(998).gameObject; }
    private void DoSteamOnGrounded(DebrisObject obj) { }
}
public static partial class LootEngine
{
    public static Exception failure;
    public static Action spawning;
    public static int spawned;
    public static DebrisObject SpawnItem(GameObject item, Vector2 position, Vector2 velocity, float force)
    {
        if (spawning != null) spawning();
        if (failure != null) throw failure;
        spawned++;
        return new DebrisObject();
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        partial void ResetNpcMuncherCycles();
        private static void AddCycleGun(PlayerController p, int id)
        {
            Gun gun = new Gun(id);
            p.inventory.Add(gun); p.inventory.m_currentGun = gun;
        }
        private static GunberMuncherController CycleReady(PlayerController p, bool evil)
        {
            GunberMuncherController m = new GunberMuncherController { CanBeReused = true,
                RequiredNumberOfGuns = evil ? 6 : 2, m_gunsTossed = evil ? 5 : 0 };
            m.gameObject.components[typeof(PlayMakerFSM)] = new PlayMakerFSM();
            CyclePay(m, p);
            if (!evil) { AddCycleGun(p, 401); CyclePay(m, p); }
            m.ShouldGiveReward = true;
            return m;
        }
        private static MunchCurrentGun CyclePay(GunberMuncherController m, PlayerController p)
        {
            // HandleObjectPotToss clears the old reward flag before its first yield.
            m.tossing = delegate { m.ShouldGiveReward = false; };
            MunchCurrentGun a = GunAction<MunchCurrentGun>(p, m);
            a.OnEnter();
            m.IsProcessing = false;
            a.OnUpdate(); a.OnExit();
            return a;
        }
        private static bool CycleAllowed(GunberMuncherController m)
        {
            bool allowed = false;
            Instance.CanBeginNpcMuncherPayment(m, ref allowed);
            return allowed;
        }
        private static void CompleteCycle(IEnumerator e)
        {
            for (int i = 0; i < 10; i++) if (!e.MoveNext()) return;
            throw new Exception("fixture cycle failed to terminate");
        }
        private static void TestNpcMuncherCycles()
        {
            Fresh(); PlayerController p = Player(new Gun(400));
            GunberMuncherController m = CycleReady(p, false);
            IEnumerator e = m.DoReward(p);
            Check(!CycleAllowed(m), "factory reserves the exact paid cycle before first yield");
            Check(e.MoveNext() && ((WaitForSeconds)e.Current).seconds == 0.6f && !CycleAllowed(m),
                "initial native yield is not completion");
            m.ShouldGiveReward = false;
            Check(!CycleAllowed(m), "another observer clearing ready flag cannot bypass an owned pending routine");
            m.ShouldGiveReward = true;
            Check(e.MoveNext() && LootEngine.spawned == 1 && m.m_first != null && !CycleAllowed(m),
                "spawn return and second yield are not completion");
            Check(!e.MoveNext() && m.m_first == null && m.m_second == null && m.ShouldGiveReward && CycleAllowed(m),
                "normal native cleanup permits reuse without changing ShouldGiveReward");
            ((IDisposable)e).Dispose();
            Check(CycleAllowed(m), "scheduler disposal after completion preserves permit");
            AddCycleGun(p, 402);
            MunchCurrentGun a = CyclePay(m, p);
            Check(p.inventory.AllGuns.Count == 0 && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "next caller consumes one exact gun and takes native first-contribution branch");
            m.ShouldGiveReward = true;
            Check(!CycleAllowed(m), "new debit cannot borrow preceding completion permit");
            m.ShouldGiveReward = false;
            AddCycleGun(p, 403); CyclePay(m, p); m.ShouldGiveReward = true;
            CompleteCycle(m.DoReward(p));
            Check(LootEngine.spawned == 2 && CycleAllowed(m), "second complete paid cycle permits third cycle");

            Fresh(); p = Player(new Gun(404)); m = CycleReady(p, true);
            CompleteCycle(m.DoReward(p)); AddCycleGun(p, 405);
            CyclePay(m, p); m.ShouldGiveReward = true; CompleteCycle(m.DoReward(p));
            Check(m.m_gunsTossed == 7 && LootEngine.spawned == 2 && CycleAllowed(m),
                "evil quota cycle and subsequent paid reward both finish normally");
            AddCycleGun(p, 450); CyclePay(m, p);
            Check(!m.ShouldGiveReward && CycleAllowed(m), "evil non-winning payment needs no reward coroutine to accept another gun");
            m.ShouldGiveReward = true;
            Check(!CycleAllowed(m), "empty evil slots and a stale ready flag cannot borrow the preceding paid cycle");
            m.ShouldGiveReward = false;
            AddCycleGun(p, 451); CyclePay(m, p); m.ShouldGiveReward = true;
            CompleteCycle(m.DoReward(p));
            Check(m.m_gunsTossed == 9 && LootEngine.spawned == 3 && CycleAllowed(m),
                "evil non-winning payments followed by a winning payment retain reuse");

            Fresh(); p = Player(new Gun(452)); m = CycleReady(p, false); CompleteCycle(m.DoReward(p));
            m.GetComponent<PlayMakerFSM>().FsmVariables.usable.Value = false;
            Check(!CycleAllowed(m), "completion never overrides independently disabled native FSM");
            m.gameObject.components.Remove(typeof(PlayMakerFSM));
            Check(!CycleAllowed(m), "missing native FSM cannot authorize reuse");

            Fresh(); p = Player(new Gun(406)); m = CycleReady(p, false); m.CanBeReused = false;
            CompleteCycle(m.DoReward(p)); m.ShouldGiveReward = false;
            Check(!m.GetComponent<PlayMakerFSM>().FsmVariables.usable.Value && !CycleAllowed(m),
                "single-use native canBeUsed false cannot be reopened by flag clearing");

            for (int kind = 0; kind < 4; kind++)
            {
                Fresh(); p = Player(new Gun(410 + kind)); m = CycleReady(p, kind >= 2);
                e = m.DoReward(p);
                if (kind % 2 == 1) e.MoveNext();
                ((IDisposable)e).Dispose(); CompleteCycle(e);
                Check(!CycleAllowed(m), "disposal before native cleanup never grants normal or evil reuse " + kind);
            }
            Fresh(); p = Player(new Gun(415)); m = CycleReady(p, true); e = m.DoReward(p);
            e.MoveNext(); e.MoveNext(); ((IDisposable)e).Dispose();
            Check(!CycleAllowed(m) && LootEngine.spawned == 1, "spawned reward followed by cancellation is not completion");

            Fresh(); p = Player(new Gun(416)); m = CycleReady(p, false);
            Exception failure = new Exception("native-spawn-failure"); LootEngine.failure = failure;
            e = m.DoReward(p); e.MoveNext();
            Exception caught = Invoke(delegate { e.MoveNext(); });
            LootEngine.failure = null; CompleteCycle(e);
            Check(ReferenceEquals(caught, failure) && !CycleAllowed(m),
                "native exception preserved and later false cannot revive failed cycle");
            Fresh(); p = Player(new Gun(417)); m = CycleReady(p, true);
            LootEngine.failure = failure; e = m.DoReward(p); e.MoveNext();
            caught = Invoke(delegate { e.MoveNext(); });
            LootEngine.failure = null; CompleteCycle(e);
            Check(ReferenceEquals(caught, failure) && !CycleAllowed(m),
                "empty evil slots do not turn a fault followed by false into successful completion");

            for (int kind = 0; kind < 7; kind++)
            {
                Fresh(); p = Player(new Gun(420 + kind)); m = CycleReady(p, false);
                e = m.DoReward(p); e.MoveNext(); e.MoveNext();
                if (kind == 0) Instance.sessionEpoch++;
                if (kind == 1) Instance.myFloor++;
                if (kind == 2) GameManager.Instance.Dungeon = new object();
                if (kind == 3) Instance.ResetNpcMuncherCycles();
                if (kind == 4) Instance.sessionStarted = false;
                if (kind == 5) p.inventory = new GunInventory();
                if (kind == 6) Instance.blocked = true;
                e.MoveNext();
                if (kind == 4) Instance.sessionStarted = true;
                if (kind == 6) Instance.blocked = false;
                Check(!CycleAllowed(m), "stale completion cannot authorize new payment " + kind);
            }
            Fresh(); p = Player(new Gun(430)); m = CycleReady(p, false);
            e = m.DoReward(p); m.DoReward(p); CompleteCycle(e);
            Check(!CycleAllowed(m), "duplicate factory cannot overwrite or inherit cycle");
            Fresh(); p = Player(new Gun(431)); m = CycleReady(p, false);
            e = m.DoReward(new PlayerController()); CompleteCycle(e);
            Check(!CycleAllowed(m), "foreign payer routine cannot certify this contribution");
            Fresh(); p = Player(new Gun(432)); m = CycleReady(p, false);
            m.ShouldGiveReward = false; CompleteCycle(m.DoReward(p));
            Check(!CycleAllowed(m), "factory without native reward-ready state is quarantined");
            Fresh(); p = Player(new Gun(433)); m = CycleReady(p, false);
            CompleteCycle(m.DoReward(p)); m.m_first = new Gun(900) { destroyed = true };
            Check(!CycleAllowed(m), "destroyed object in native slot is not reference-null cleanup");

            Fresh(); p = Player(new Gun(434)); m = CycleReady(p, false); e = m.DoReward(p);
            e.MoveNext(); AddCycleGun(p, 435);
            LootEngine.spawning = delegate { m.TossPlayerEquippedGun(p); };
            CompleteCycle(e);
            Check(p.inventory.AllGuns.Count == 1 && CycleAllowed(m), "native spawn callback cannot debit during MoveNext");
            Fresh(); p = Player(new Gun(436)); m = CycleReady(p, true); e = m.DoReward(p); e.MoveNext();
            LootEngine.spawning = delegate {
                LootEngine.spawning = null;
                object state;
                NpcMuncherCycleMovePrefix(e, out state);
                NpcMuncherCycleMoveFinalizer(state, false, null);
            };
            CompleteCycle(e);
            Check(!CycleAllowed(m), "reentrant observation cannot certify outer completion");

            Fresh(); p = Player(new Gun(437)); m = new GunberMuncherController { CanBeReused = true, ShouldGiveReward = true };
            Check(!CycleAllowed(m), "untracked ready flag does not authorize a debit");
            Instance.npcMuncherCyclesReady = false; m.ShouldGiveReward = false;
            Check(!CycleAllowed(m), "partial hook installation fails admission closed");
            Fresh(); p = Player(new Gun(438)); m = CycleReady(p, false); CompleteCycle(m.DoReward(p));
            m.IsProcessing = true;
            Check(!CycleAllowed(m), "completed permit does not override native processing");
            Fresh(); p = Player(new Gun(439)); Instance.IsClient = false;
            m = CycleReady(p, false); CompleteCycle(m.DoReward(p));
            Check(CycleAllowed(m), "host runtime uses same exact native completion boundary");
            Fresh(); p = Player(new Gun(440)); Instance.sessionStarted = false;
            m = new GunberMuncherController { CanBeReused = true, ShouldGiveReward = true };
            m.TossPlayerEquippedGun(p);
            Check(p.inventory.AllGuns.Count == 0 && Instance.npcMuncherCycles.Count == 0,
                "offline payment remains native without creating multiplayer cycle evidence");
        }
    }
}
