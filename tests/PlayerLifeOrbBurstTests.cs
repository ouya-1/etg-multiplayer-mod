using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using EtgMultiplayer;
using Dungeonator;
using UnityEngine;

// #1138 Life Orb burst behaviour fixture.
//
// Everything under test is real product code extracted verbatim from src/ by
// test_lifeorb_burst_temp.ps1: InstallPlayerLifeOrbBurstHooks, the transpiler and
// both adapters, BeforeEnemyDamage/QueueEnemyHit/BuildHitAck, and
// LifeOrbHitAckPrefix/ConfirmLifeOrbHit.  The native side is the decompiled
// LifeOrbGunModifier, patched by that real installer through real Harmony.  This
// file only drives cases and models the Unity/Actor boundary.
public static partial class PlayerLifeOrbBurstTests
{
    private const BindingFlags Hidden =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static int cases, failures, errors;
    public static int Main(string[] args)
    {
#if LIFEORB_BURST_1138
        try
        {
            Harmony harmony = new Harmony("etgm.fixture.lifeorb-burst");
            MethodInfo installer = typeof(EtgMultiplayerPlugin)
                .GetMethod("InstallPlayerLifeOrbBurstHooks", Hidden);
            if (installer == null) throw new MissingMethodException("InstallPlayerLifeOrbBurstHooks");
            installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
        }
        catch (Exception error)
        {
            errors++;
            Console.WriteLine("ERROR harness :: " + error.GetType().Name + ": " + error.Message);
        }
#endif
        if (Array.IndexOf(args, "--wolf-ack-only") >= 0) SectionWolfAck();
        else RunCases();
        Console.WriteLine("LIFEORB_BURST cases=" + cases + " failures=" + failures
            + " errors=" + errors + " nativeUnity=false");
        return errors > 0 ? 2 : failures > 0 ? 1 : 0;
    }

    // ---- fixture plumbing ---------------------------------------------------
    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) failures++;
    }
    private static void Case(string name, Action body)
    {
        cases++;
        try { Reset(); body(); }
        catch (Exception error)
        {
            errors++;
            Console.WriteLine("ERROR " + name + " :: " + error.GetType().Name + ": " + error.Message);
        }
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    // A missing feature (the baseline has no Life Orb burst adapter) is a
    // behavioural failure of that named case, not a harness error.  Harness
    // errors must stay reserved for broken fixture plumbing.
    private static void RequireOrFail(bool condition, string message, string name)
    {
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + name + " :: " + message);
    }
    private static void Reset()
    {
        Time.unscaledTime = 10f;
        FixtureScheduler.Clear();
        SpawnManager.spawned.Clear();
        SpawnManager.despawned.Clear();
        EtgMultiplayerPlugin.ResetFixture();
    }
    private static EtgMultiplayerPlugin Plugin()
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.UseFixtureInstance(plugin);
        return plugin;
    }
    private static PlayerController LocalPlayer(RoomHandler room, Vector2 origin, Gun gun = null)
    {
        GameObject go = new GameObject("player");
        PlayerController player = go.AddComponent<PlayerController>();
        player.CurrentRoom = room;
        player.transform.position = new Vector3(origin.x, origin.y, 0);
        player.CurrentGun = gun ?? LifeOrb(go);
        GameManager.Instance.PrimaryPlayer = player;
        return player;
    }
    private static Gun LifeOrb(GameObject go)
    {
        Gun gun = go.AddComponent<Gun>();
        gun.PickupObjectId = LifeOrbGunId;
        return gun;
    }
    internal const int LifeOrbGunId = 595;
    private static AIActor Enemy(int id, Vector2 center, bool replica, bool normal = true,
        bool gone = false, float health = 100f, bool boss = false)
    {
        GameObject go = new GameObject("enemy-" + id);
        if (replica) go.AddComponent<NetworkEnemyReplica>();
        AIActor actor = go.AddComponent<AIActor>();
        actor.CenterPosition = center;
        actor.IsNormalEnemy = normal;
        actor.IsGone = gone;
        actor.healthHaver = go.AddComponent<HealthHaver>();
        actor.healthHaver.aiActor = actor;
        actor.healthHaver.currentHealth = health;
        actor.healthHaver.IsBoss = boss;
        return actor;
    }
    // A room's real dungeon footprint is its CellArea, not one anchor cell.  Register
    // every cell in [base, base+dimensions) so the adapter's cell -> room lookup
    // answers exactly as the dungeon does for any enemy standing in the room.
    private static RoomHandler World(params object[] roomsAndCorners)
    {
        Dungeon dungeon = new Dungeon();
        RoomHandler first = null;
        for (int i = 0; i < roomsAndCorners.Length; i += 5)
        {
            RoomHandler room = (RoomHandler)roomsAndCorners[i];
            int x0 = (int)roomsAndCorners[i + 1], y0 = (int)roomsAndCorners[i + 2];
            int x1 = x0 + (int)roomsAndCorners[i + 3], y1 = y0 + (int)roomsAndCorners[i + 4];
            for (int x = x0; x < x1; x++)
                for (int y = y0; y < y1; y++)
                    dungeon.data.rooms[new IntVector2(x, y)] = room;
            if (first == null) first = room;
        }
        GameManager game = new GameManager();
        game.Dungeon = dungeon;
        GameManager.Instance = game;
        return first;
    }
    private static int Register(EtgMultiplayerPlugin plugin, int id, AIActor actor, int floor)
    { plugin.RegisterFixtureEnemy(id, actor, floor); return id; }
    // On a client the native burst ApplyDamage is intercepted by the product's
    // BeforeEnemyDamage gate: it queues one 0x10 hit for the host and does not
    // call HealthHaver.ApplyDamage locally.  The fixture therefore asserts on the
    // real pending queue, not on a local damage call that must not happen.
    private static bool BurstQueued(EtgMultiplayerPlugin plugin, int id, float expected)
    {
        uint sequence = plugin.FixtureLastHitSequence();
        if (sequence == 0 || plugin.FixturePendingCount() != 1) return false;
        if ((plugin.FixturePendingFlags(sequence) & 0x10) == 0) return false;
        return Math.Abs(plugin.FixturePendingDamage() - expected) < 1e-3f
            && plugin.FixturePendingTarget() == id;
    }
    private static LifeOrbGunModifier Attach(Gun gun)
    {
        LifeOrbGunModifier modifier = gun.gameObject.AddComponent<LifeOrbGunModifier>();
        // Awake never runs in the fixture; seed the same fields Awake would have
        // set.  m_lastOwner/m_connected are seeded too because Update never runs.
        Set(modifier, "m_gun", gun);
        Set(modifier, "m_lastOwner", GameManager.Instance.PrimaryPlayer);
        Set(modifier, "m_connected", true);
        // Non-null so the native no-soul guard is observable by its own burst
        // VFX spawn, independent of whether a 0-damage hit would be queued.
        Set(modifier, "OnBurstGunVFX", new GameObject("burst-vfx"));
        return modifier;
    }
    // The real compiled handler is invoked directly.  Unity never runs Awake here,
    // so Gun.OnReloadPressed has no subscriber; calling the private method keeps
    // the test on the decompiled body (and therefore on the real transpiler).
    private static void Reload(LifeOrbGunModifier modifier, PlayerController owner)
    {
        MethodInfo handler = AccessTools.Method(typeof(LifeOrbGunModifier), "HandleReloadPressed");
        handler.Invoke(modifier, new object[] { owner, owner.CurrentGun, false });
    }
    private static object Get(object target, string name)
    { return target.GetType().GetField(name, Hidden).GetValue(target); }
    private static void Set(object target, string name, object value)
    { target.GetType().GetField(name, Hidden).SetValue(target, value); }
    // The room adapter is a real product member.  Reflection keeps the pre-fix
    // baseline (where the member does not exist) compiling and makes its absence
    // a named failure.  Current invokes the real body.
    private static bool ProductRoomAdapter(RoomHandler room, Vector2 position, float radius,
        Action<AIActor, float> action, PlayerController owner, out string error)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin)
            .GetMethod("PlayerLifeOrbBurstEnemyAction", Hidden);
        if (method == null)
        {
            error = "PlayerLifeOrbBurstEnemyAction missing";
            return false;
        }
        try
        {
            method.Invoke(null, new object[] { room, position, radius, action, owner });
            error = null;
            return true;
        }
        catch (TargetInvocationException failure)
        {
            error = (failure.InnerException ?? failure).Message;
            return false;
        }
    }
    private static byte[] HitAck(object plugin, uint sequence, int id, float applied, float remaining)
    {
        return EtgMultiplayerPlugin.FixtureBuildHitAck(sequence, id, applied, remaining);
    }
    private static void RunCases()
    {
        SectionReload();
        SectionProcessEnemy();
        SectionAck();
        SectionInstaller();
        SectionWolfAck();
    }

    private static void SectionWolfAck()
    {
#if LIFEORB_BURST_1138
        foreach (byte flags in new byte[] { 0x30, 0x31, 0x32, 0x33 })
        foreach (bool fatal in new[] { false, true })
        {
            string name = "wolf-pending-ack-" + flags.ToString("X2") + "-fatal-" + fatal;
            Case(name, delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                RoomHandler room = new RoomHandler();
                World(room, 0, 0, 128, 128);
                PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
                AIActor actor = Enemy(38, new Vector2(8f, 5.5f), replica: true);
                Register(plugin, 38, actor, 4);
                LifeOrbGunModifier modifier = Attach(player.CurrentGun);
                uint sequence = plugin.FixtureOrdinaryPendingHit(actor, 5f);
                var pending = (System.Collections.IDictionary)Get(plugin, "pendingEnemyHits");
                byte[] packet = (byte[])Get(pending[sequence], "packet");
                Require(packet.Length == WireProtocol.EnvelopeSize + 32
                    && packet[WireProtocol.EnvelopeSize + 6] == 0
                    && BitConverter.ToSingle(packet, WireProtocol.EnvelopeSize + 16) == 5f,
                    "ordinary producer did not create expected pending request");
                packet[WireProtocol.EnvelopeSize + 6] = flags;
                byte[] ack = HitAck(plugin, sequence, 38, 5f, fatal ? 0f : 95f);
                plugin.FixtureApplyAckPrefix(ack);
                bool suppressed = plugin.FixturePendingFlags(sequence) == flags
                    && plugin.FixturePendingCount() == 1 && plugin.FixtureDelivered() == 0
                    && plugin.FixtureDedup() == 0
                    && (float)Get(modifier, "m_totalDamageDealtToLastTarget") == 0f
                    && (float)Get(modifier, "m_storedSoulDamage") == 0f;
                bool dispatched = plugin.FixtureDispatchAck(ack) && plugin.FixturePendingCount() == 0;
                plugin.FixtureApplyAckPrefix(ack);
                bool duplicateIgnored = plugin.FixtureDelivered() == 0 && plugin.FixtureDedup() == 0;
                uint ordinary = plugin.FixtureOrdinaryPendingHit(actor, 7f);
                plugin.FixtureApplyAckPrefix(HitAck(plugin, ordinary, 38, 7f, 0f));
                Check(suppressed && dispatched && duplicateIgnored && ordinary != sequence
                    && plugin.FixtureDelivered() == 1
                    && (float)Get(modifier, "m_storedSoulDamage") == 7f, name);
            });
        }
#endif
    }

    // ---- native HandleReloadPressed (through the real transpiler) ------------
    //
    // Every case here calls the real LifeOrbGunModifier.HandleReloadPressed
    // directly, so the transpiler's replacement of
    // RoomHandler.ApplyActionToNearbyEnemies is what decides selection.  The
    // baseline has no transpiler subscription; its native room list is empty and
    // the cases below fail with no queued hit, which is the expected gap.
    private static void SectionReload()
    {
        Case("native-reload-uses-owner-transform-position", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(50.5f, 50.5f));
            // The actor is inside 100 of owner.transform.position but outside 100
            // of the default owner.CenterPosition (0,0).  Selection therefore
            // proves the native call's XY transform origin was preserved.
            AIActor actor = Enemy(1, new Vector2(120.5f, 50.5f), replica: true);
            Register(plugin, 1, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            // origin 50.5 + 100 -> the replica at 120.5 is selected by the room
            // adapter.  Had the adapter used owner.CenterPosition (0,0 default)
            // the distance would be 130.65 and the replica would be excluded.
            Check(BurstQueued(plugin, 1, 50f), "native-reload-uses-owner-transform-position");
        });
        Case("native-reload-parent-linked-replica-selected", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(45, new Vector2(8f, 5.5f), replica: false);
            GameObject root = new GameObject("replica-root");
            root.AddComponent<NetworkEnemyReplica>();
            actor.transform.SetParent(root.transform);
            Register(plugin, 45, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 20f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(BurstQueued(plugin, 45, 20f),
                "native-reload-parent-linked-replica-selected");
        });
        Case("native-reload-ignores-empty-private-room-list", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            // The room is in the dungeon grid, but its PRIVATE activeEnemies list is
            // empty - exactly the case the native method cannot see.
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(2, new Vector2(20f, 5.5f), replica: true);
            Register(plugin, 2, actor, 4);
            AIActor control = Enemy(46, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 46, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 40f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(room.activeEnemies.Count == 0 && plugin.FixturePendingCount() == 2
                && plugin.FixturePendingTarget() == 46,
                "native-reload-ignores-empty-private-room-list");
        });
        Case("native-reload-replica-in-room-selected", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(3, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 3, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 25f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(BurstQueued(plugin, 3, 25f),
                "native-reload-replica-in-room-selected");
        });
        Case("native-reload-replica-other-room-excluded", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler(), other = new RoomHandler();
            World(room, 0, 0, 8, 16, other, 8, 0, 16, 16);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(4, new Vector2(9.5f, 9.5f), replica: true);
            Register(plugin, 4, actor, 4);
            // Positive control in the selected room proves this run can queue at
            // all; the other-room actor must then stay unselected.
            AIActor control = Enemy(40, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 40, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 30f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingTarget() == 40 && plugin.FixturePendingCount() == 1
                && GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    new IntVector2(9, 9)) == other
                && other != room,
                "native-reload-replica-other-room-excluded");
        });
        Case("native-reload-replica-other-floor-excluded", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            // Same room, same radius, only the registered floor differs.
            AIActor actor = Enemy(5, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 5, actor, 5);
            AIActor control = Enemy(41, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 41, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 30f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingTarget() == 41 && plugin.FixturePendingCount() == 1
                && actor.healthHaver.calls == 0,
                "native-reload-replica-other-floor-excluded");
        });
        Case("native-reload-non-replica-excluded", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(6, new Vector2(8f, 5.5f), replica: false);
            Register(plugin, 6, actor, 4);
            AIActor control = Enemy(42, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 42, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 30f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingTarget() == 42 && plugin.FixturePendingCount() == 1
                && actor.healthHaver.calls == 0,
                "native-reload-non-replica-excluded");
        });
        Case("native-reload-radius-100-holds-strict-boundary", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            // Exactly 100 away is NOT inside; 99.9 is.  Both must be replicas in
            // this room so only the radius decides.
            AIActor edge = Enemy(7, new Vector2(105.5f, 5.5f), replica: true);
            AIActor inside = Enemy(8, new Vector2(105.4f, 5.5f), replica: true);
            Register(plugin, 7, edge, 4);
            Register(plugin, 8, inside, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 30f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingCount() == 1 && plugin.FixturePendingTarget() == 8,
                "native-reload-radius-100-holds-strict-boundary");
        });
        Case("product-room-adapter-callback-gets-linear-distance", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(0f, 0f));
            AIActor actor = Enemy(9, new Vector2(30f, 40f), replica: true);
            Register(plugin, 9, actor, 4);
            float distance = -1f;
            string error;
            bool invoked = ProductRoomAdapter(room, new Vector2(0f, 0f), 100f,
                delegate(AIActor a, float d) { distance = d; }, player, out error);
            RequireOrFail(invoked, error, "product-room-adapter-callback-gets-linear-distance");
            if (!invoked) return;
            Require(distance >= 0f, "the product adapter did not call the callback");
            Check(Math.Abs(distance - 50f) < 1e-3f,
                "product-room-adapter-callback-gets-linear-distance");
        });
        Case("product-room-adapter-negative-radius-unlimited", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            // 120 is beyond the native 100 radius, so only the negative-radius
            // branch can select it; the cell is still inside the room so the
            // room predicate is not the reason for exclusion.
            AIActor actor = Enemy(10, new Vector2(120f, 5.5f), replica: true);
            Register(plugin, 10, actor, 4);
            int selected = 0;
            string error;
            bool invoked = ProductRoomAdapter(room, new Vector2(0f, 0f), -1f,
                delegate(AIActor a, float d) { selected++; }, player, out error);
            RequireOrFail(invoked, error, "product-room-adapter-negative-radius-unlimited");
            if (!invoked) return;
            Check(selected == 1, "product-room-adapter-negative-radius-unlimited");
        });
        Case("native-reload-no-soul-no-burst", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(11, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 11, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 0f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingCount() == 0 && SpawnManager.spawned.Count == 0,
                "native-reload-no-soul-no-burst");
        });
    }

    // ---- native ProcessEnemy (through the real transpiler) ------------------
    private static void SectionProcessEnemy()
    {
        // ProcessEnemy is private; it runs as the room callback, so the same
        // HandleReloadPressed path drives it.  Each case makes exactly one replica
        // the eligible target and varies only the ProcessEnemy predicate.
        Case("native-process-enemy-normal-only", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor normal = Enemy(20, new Vector2(8f, 5.5f), replica: true, normal: true);
            AIActor odd = Enemy(21, new Vector2(8f, 6.5f), replica: true, normal: false);
            Register(plugin, 20, normal, 4);
            Register(plugin, 21, odd, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 10f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            // Both would be in range; only the normal enemy survives the native
            // ProcessEnemy predicate, so exactly one 0x10 hit is queued.
            Check(BurstQueued(plugin, 20, 10f) && plugin.FixturePendingCount() == 1,
                "native-process-enemy-normal-only");
        });
        Case("native-process-enemy-gone-rejected", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor gone = Enemy(22, new Vector2(8f, 5.5f), replica: true, gone: true);
            Register(plugin, 22, gone, 4);
            AIActor control = Enemy(43, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 43, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 10f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            // The room control proves this run queues normally.  The gone actor
            // reaching the adapter is harmless: ProcessEnemy rejects it before
            // ApplyDamage, so it cannot add a hit to the pending queue.
            Check(plugin.FixturePendingTarget() == 43 && plugin.FixturePendingCount() == 1,
                "native-process-enemy-gone-rejected");
        });
        Case("native-process-enemy-no-health-rejected", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(23, new Vector2(8f, 5.5f), replica: true);
            actor.healthHaver = null;
            Register(plugin, 23, actor, 4);
            AIActor control = Enemy(44, new Vector2(6f, 5.5f), replica: true);
            Register(plugin, 44, control, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 10f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            // The health-less replica is not selectable for damage; the control
            // must be the only queued target.
            Check(plugin.FixturePendingTarget() == 44 && plugin.FixturePendingCount() == 1,
                "native-process-enemy-no-health-rejected");
        });
    }

    // ---- client ACK path ----------------------------------------------------
    private static void SectionAck()
    {
        Case("native-burst-inline-ack-no-soul", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(30, new Vector2(8f, 5.5f), replica: true, health: 200f);
            Register(plugin, 30, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint sequence = plugin.FixtureLastHitSequence();
            RequireOrFail(sequence != 0, "the burst did not queue a hit",
                "native-burst-inline-ack-no-soul");
            if (sequence == 0) return;
            byte flags = plugin.FixturePendingFlags(sequence);
            RequireOrFail((flags & 0x10) != 0,
                "the queued hit did not carry the Life Orb burst flag",
                "native-burst-inline-ack-no-soul");
            if ((flags & 0x10) == 0) return;
            plugin.FixtureApplyAckPrefix(HitAck(plugin, sequence, 30, 150f, 50f));
            Check((float)Get(modifier, "m_storedSoulDamage") == 0f
                && plugin.FixtureDelivered() == 0,
                "native-burst-inline-ack-no-soul");
        });
        Case("native-burst-fatal-inline-ack-no-soul", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(31, new Vector2(8f, 5.5f), replica: true, health: 20f);
            Register(plugin, 31, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint sequence = plugin.FixtureLastHitSequence();
            RequireOrFail(sequence != 0 && plugin.FixturePendingCount() == 1,
                "the burst did not queue a hit", "native-burst-fatal-inline-ack-no-soul");
            if (sequence == 0) return;
            plugin.FixtureApplyAckPrefix(HitAck(plugin, sequence, 31, 50f, 0f));
            Check((float)Get(modifier, "m_storedSoulDamage") == 0f
                && plugin.FixtureDelivered() == 0,
                "native-burst-fatal-inline-ack-no-soul");
        });
        Case("native-burst-ack-removes-pending", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(32, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 32, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint sequence = plugin.FixtureLastHitSequence();
            RequireOrFail(plugin.FixturePendingCount() == 1, "expected one pending hit",
                "native-burst-ack-removes-pending");
            if (plugin.FixturePendingCount() != 1) return;
            // The prefix does not remove; the product's own MsgEnemyHitAck branch
            // does.  Call that extracted branch, never a fixture-side Remove.
            Check(plugin.FixtureDispatchAck(HitAck(plugin, sequence, 32, 40f, 60f))
                && plugin.FixturePendingCount() == 0,
                "native-burst-ack-removes-pending");
        });
        Case("native-burst-duplicate-ack-deduped", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(33, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 33, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint sequence = plugin.FixtureOrdinaryPendingHit(actor, 5f);
            RequireOrFail(sequence != 0 && plugin.FixturePendingCount() == 2,
                "the ordinary hit did not queue", "native-burst-duplicate-ack-deduped");
            if (sequence == 0 || plugin.FixturePendingCount() != 2) return;
            byte[] ack = HitAck(plugin, sequence, 33, 40f, 60f);
            plugin.FixtureApplyAckPrefix(ack);
            long delivered = plugin.FixtureDelivered();
            RequireOrFail(delivered == 1, "the ordinary ack was not delivered",
                "native-burst-duplicate-ack-deduped");
            plugin.FixtureApplyAckPrefix(ack);
            Check(plugin.FixtureDelivered() == delivered && plugin.FixtureDedup() == 1,
                "native-burst-duplicate-ack-deduped");
        });
        Case("native-burst-zero-damage-ack-ignored", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(34, new Vector2(8f, 5.5f), replica: true);
            Register(plugin, 34, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint sequence = plugin.FixtureOrdinaryPendingHit(actor, 5f);
            RequireOrFail(sequence != 0 && plugin.FixturePendingCount() == 2,
                "the ordinary hit did not queue", "native-burst-zero-damage-ack-ignored");
            if (sequence == 0 || plugin.FixturePendingCount() != 2) return;
            long delivered = plugin.FixtureDelivered();
            plugin.FixtureApplyAckPrefix(HitAck(plugin, sequence, 34, 0f, 100f));
            Check(plugin.FixturePendingCount() == 2
                && plugin.FixtureDelivered() == delivered
                && plugin.FixtureDedup() == 0,
                "native-burst-zero-damage-ack-ignored");
        });
        Case("native-burst-later-ordinary-hit-stores-soul", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(35, new Vector2(8f, 5.5f), replica: true, health: 100f);
            Register(plugin, 35, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint burst = plugin.FixtureLastHitSequence();
            RequireOrFail(burst != 0 && plugin.FixturePendingCount() == 1,
                "the burst did not queue a hit", "native-burst-later-ordinary-hit-stores-soul");
            if (burst == 0) return;
            plugin.FixtureApplyAckPrefix(HitAck(plugin, burst, 35, 50f, 50f));
            Require((float)Get(modifier, "m_storedSoulDamage") == 0f,
                "the burst ack must not store a soul");
            // A later ordinary hit on the same gun must still accumulate.
            plugin.FixtureOrdinaryHit(actor, 30f);
            uint ordinary = plugin.FixtureLastHitSequence();
            Require(ordinary != burst, "the ordinary hit reused the burst sequence");
            plugin.FixtureApplyAckPrefix(HitAck(plugin, ordinary, 35, 30f, 20f));
            // The native handler accumulates into m_totalDamageDealtToLastTarget
            // and only moves that into m_storedSoulDamage on a fatal hit.  A
            // non-fatal ordinary ACK must therefore leave the stored soul empty
            // but still be delivered (counter incremented).  A fatal ordinary hit
            // is covered separately below so the soul is observed, not inferred.
            Check((float)Get(modifier, "m_storedSoulDamage") == 0f
                && plugin.FixtureDelivered() >= 1,
                "native-burst-later-ordinary-hit-stores-soul");
        });
        Case("native-burst-fatal-ordinary-hit-stores-soul", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(37, new Vector2(8f, 5.5f), replica: true, health: 100f);
            Register(plugin, 37, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 50f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            uint burst = plugin.FixtureLastHitSequence();
            RequireOrFail(burst != 0 && plugin.FixturePendingCount() == 1,
                "the burst did not queue a hit", "native-burst-fatal-ordinary-hit-stores-soul");
            if (burst == 0) return;
            plugin.FixtureApplyAckPrefix(HitAck(plugin, burst, 37, 50f, 50f));
            Require((float)Get(modifier, "m_storedSoulDamage") == 0f,
                "the burst ack must not store a soul");
            // A fatal ordinary hit is the only branch that stores the accumulated
            // soul; drive it through the same real ACK -> native handler path.
            plugin.FixtureOrdinaryHit(actor, 20f);
            uint fatal = plugin.FixtureLastHitSequence();
            Require(fatal != burst, "the fatal ordinary hit reused the burst sequence");
            plugin.FixtureApplyAckPrefix(HitAck(plugin, fatal, 37, 20f, 0f));
            Check((float)Get(modifier, "m_storedSoulDamage") == 20f,
                "native-burst-fatal-ordinary-hit-stores-soul");
        });
        Case("native-burst-boss-stat-not-multiplied", delegate {
            EtgMultiplayerPlugin plugin = Plugin();
            RoomHandler room = new RoomHandler();
            World(room, 0, 0, 128, 128);
            PlayerController player = LocalPlayer(room, new Vector2(5.5f, 5.5f));
            AIActor actor = Enemy(36, new Vector2(8f, 5.5f), replica: true, boss: true);
            Register(plugin, 36, actor, 4);
            LifeOrbGunModifier modifier = Attach(player.CurrentGun);
            Set(modifier, "m_storedSoulDamage", 40f);
            Set(modifier, "m_lastOwner", player);
            Reload(modifier, player);
            Check(plugin.FixturePendingCount() == 1 && plugin.FixturePendingDamage() == 40f,
                "native-burst-boss-stat-not-multiplied");
        });
    }

    private static void SectionInstaller()
    {
        Case("product-installer-patches-real-methods", delegate {
            MethodInfo reload = AccessTools.Method(typeof(LifeOrbGunModifier), "HandleReloadPressed");
            MethodInfo process = AccessTools.Method(typeof(LifeOrbGunModifier), "ProcessEnemy");
            Patches reloadInfo = Harmony.GetPatchInfo(reload);
            Patches processInfo = Harmony.GetPatchInfo(process);
            Check(reloadInfo != null && reloadInfo.Transpilers.Count == 1
                && processInfo != null && processInfo.Transpilers.Count == 1,
                "product-installer-patches-real-methods");
        });
    }
}
