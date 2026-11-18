using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

[BepInPlugin("com.local.etg.multiplayer.smoketests", "EtG Multiplayer Smoke Tests", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed partial class RuntimeSmokeTests : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string BulletKinGuid = "01972dee89fc4404a5c408d50007dad5";
    private StreamWriter report;
    private EtgMultiplayerPlugin mod;
    private int failures;
    private int checks;
    private GameObject visibilityProbe;

    private void Awake()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-smoke") < 0) return;
        string isolated = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/smoke-save");
        Directory.CreateDirectory(isolated);
        SaveManager.SavePath = isolated;
        SaveManager.OldSavePath = Path.Combine(isolated, "legacy");
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        Foyer.DoIntroSequence = false;
    }

    private IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-etgm-smoke") < 0) yield break;
        string label = Array.IndexOf(args, "-etgm-smoke-baseline") >= 0 ? "baseline" : "latest";
        string path = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/smoke-" + label + ".log");
        report = new StreamWriter(path, false, Encoding.UTF8);
        report.AutoFlush = true;
        Write("Runtime smoke tests: " + EtgMultiplayerPlugin.PluginVersion);

        float deadline = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (EtgMultiplayerPlugin.Instance != null && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel
                && UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() != null
                && InControl.InputManager.IsSetup)
                break;
            yield return null;
        }
        // Let scene initialization finish before tests request Application.Quit.
        yield return null;
        yield return null;

        mod = EtgMultiplayerPlugin.Instance;
        // Protocol fixtures synthesize sessions; persistent recovery is exercised separately.
        if (mod != null) SetField(mod, "recoveryRuntimeEnabled", false);
        try
        {
            Check(mod != null && GameManager.Instance != null, "game and plugin initialized");
            Check(SaveManager.SavePath == Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/smoke-save"),
                "test uses an isolated save directory");
            if (mod != null && GameManager.Instance != null)
            {
                TestNativeMultiplayerMenu();
                TestFourPlayerSession();
                TestStableParticipantIdentity();
                TestExitGatePolicy();
                TestPickupProtocol();
                TestCoopProtocol();
                TestBossAndRocketProtocol();
                TestConnectTargetParsing();
                TestWorldRecovery();
                // B1 (plan 6.1): the enemy snapshot now carries a per-entity
                // sample sequence; verify per-entity ordering, wrap-around and
                // cross-entity independence as pure logic.
                TestEnemySampleOrdering();
                TestEnemyVisibilityReplication();
                TestDeferredEnemyCreation();
                TestLocalEnemyVisibility();
                TestEnemyLifecycle();
                TestDestroyedActorBroadcast();
                TestPlayerFloorStamp();
                // Batch A of docs/host-stutter-sync-plan-v2.md: pure-logic
                // acceptance for the budget, env-request deadline, removal
                // wire format and terminal-state de-duplication.
                TestEnvironmentRequestDeadline();
                TestEnemyRemovalWireFormat();
                TestWorldEnvelopeBudgetClass();
                TestEnvironmentTerminalAcknowledgesRequest();
                TestRemovalStopsResurrection();
                TestProjectileSequenceOrdering();
                TestProfilerAttribution();
                // Review 2026-09-11, action 1: the soak fixture's accounting
                // rules (clear/descend/valid-play/receive-gate) are pinned by
                // game-free counterexamples; a wall-behind target, a sealed
                // door, a combat timeout, a warp entry, a missing elevator and
                // a normal tier with rxP99=5ms must all fail.
                StutterFixtureCounterexamples.Run(delegate(string message, bool passed) { Check(passed, message); });
                // Review action 2: the Blank transaction ledger is pure logic
                // (src/EtgMultiplayerBlankLedger.cs); 100 retransmissions,
                // interleaving, uint wrap, queue-full retry and reconnect
                // generations are pinned here.
                TransactionCounterexamples.Run(delegate(string message, bool passed) { Check(passed, message); });
            }
        }
        catch (Exception e)
        {
            Check(false, "unexpected exception: " + e);
        }
        yield return null;
        yield return null;
        if (visibilityProbe != null)
        {
            Check(VisibleRendererCount(visibilityProbe) == 0, "local enemy stays hidden after animation updates");
            UnityEngine.Object.Destroy(visibilityProbe);
        }
        yield return StartCoroutine(TestIndependentMovement());
        TestFoyerPartyGate();
        TestSessionControlReplay();
        TestExplicitFloorProtocol();
        // combat and projectile replication need a real gameplay environment:
        // the foyer has no enemy combat, its character-select NPCs are bullet
        // blockers and its Silencer destroys projectiles, so load floor 1.
        yield return StartCoroutine(EnterTestDungeon());
        yield return StartCoroutine(TestNativeRocketCleanup());
        yield return StartCoroutine(TestEnemyProjectileReplication());
        yield return StartCoroutine(TestCombatWithPlayer());
        yield return StartCoroutine(TestSharedGunDrop());
        yield return StartCoroutine(TestNativeCoopDeath());
        TestVitalsProtocol();
        TestNativeVitalsObservation();
        TestRemoteEnemyTargets();
        TestIndependentRoomState();
        TestEnvironmentIndexReuse();
        TestDebugGodModeControl();
        TestBossAssemblyGate();
        TestPrivatePickupSharing();
        TestPlayerShotVisualProtocol();
        TestPlayerMeshProtocol();
        // R5 (plan 8.4/8.6): the two in-flight mesh slots are driven with the
        // directed interleave N fragment 1 -> N+1 fragment 1 -> N fragment 2 ->
        // N+1 fragment 2 and the bounded eviction/timeout/ending matrix, before
        // any real beam traffic is involved.
        TestPlayerMeshTwoSlotInterleave();
        TestPlayerMeshTwoSlotBounds();
        yield return StartCoroutine(TestNativeTrailMeshCapture());
        yield return StartCoroutine(TestWorldLootAndRocketAssets());
        yield return StartCoroutine(TestRecoveryInventory());
        TestRecoveryProtocol();
        TestHostCheckpointState();
        TestHostCheckpointGuards();
        if (mod != null) Invoke("ClearEnemies");
        Write("RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures);
        report.Dispose();
        report = null;
        Application.Quit();
    }

    private void TestLocalEnemyVisibility()
    {
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BulletKinGuid);
        visibilityProbe = UnityEngine.Object.Instantiate(prefab.gameObject);
        // AIActor.Spawn places the clone after OnEnable, undoing the old exile offset.
        visibilityProbe.transform.position = new Vector3(10f, 20f, 20f);
        DumpTree(visibilityProbe.GetComponent<AIActor>());
        int visible = VisibleRendererCount(visibilityProbe);
        Check(visible == 0, "local generation hides body, gun, hand and outline after placement (actual="
            + visible + ")");
    }

    private void TestDeferredEnemyCreation()
    {
        const ushort id = 61000;
        object oldHost = typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        bool oldSession = (bool)typeof(EtgMultiplayerPlugin).GetField("sessionStarted", Hidden).GetValue(mod);
        float oldTimer = (float)typeof(EtgMultiplayerPlugin).GetField("followLoadTimer", Hidden).GetValue(mod);
        try
        {
            SetField(mod, "sessionStarted", true);
            SetField(mod, "followLoadTimer", 1f);
            Spawn(id);
            Check(GetActor(id) == null, "enemy creation is deferred while a floor transition is pending");
            SetField(mod, "sessionStarted", false);
            SetField(mod, "followLoadTimer", -1f);
            Invoke("TickEnemySync", 0.016f);
            Check(GetActor(id) != null, "queued enemy is instantiated when the world is ready");

            object state = States()[(int)id];
            if (state != null)
            {
                state.GetType().GetField("lastPacket").SetValue(state, Time.unscaledTime - 4f);
                SetField(mod, "manualPeer", null);
                Invoke("TickEnemySync", 0.016f);
                Check(States().Contains((int)id), "an idle offline host does not expire its own live enemies");
                SetField(mod, "manualPeer", oldHost);
            }
            Invoke("ClearEnemies");

            SetField(mod, "sessionStarted", true);
            SetField(mod, "followLoadTimer", 1f);
            Spawn(id);
            byte[] remove = Packet(0x11, 11);
            remove[6] = 1;
            Put(remove, 8, BitConverter.GetBytes(id));
            remove[10] = 0;
            Receive(remove);
            SetField(mod, "sessionStarted", false);
            SetField(mod, "followLoadTimer", -1f);
            Invoke("TickEnemySync", 0.016f);
            Check(GetActor(id) == null, "REMOVE cancels a queued spawn before native creation");
        }
        finally
        {
            SetField(mod, "manualPeer", oldHost);
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "followLoadTimer", oldTimer);
            Invoke("ClearEnemies");
        }
    }

    private static int VisibleRendererCount(GameObject gameObject)
    {
        Renderer[] renderers = gameObject.GetComponentsInChildren<Renderer>(true);
        int visible = 0;
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i].enabled && renderers[i].gameObject.activeInHierarchy) visible++;
        return visible;
    }

    private void TestEnemyLifecycle()
    {
        const ushort id = 60000;
        Spawn(id);
        AIActor actor = GetActor(id);
        Check(actor != null, "SPAWN creates a dummy from the real Bullet Kin prefab");
        if (actor == null) return;

        DumpTree(actor);
        Gun[] guns = actor.GetComponentsInChildren<Gun>(true);
        int visibleGuns = 0;
        for (int i = 0; i < guns.Length; i++)
        {
            tk2dBaseSprite sprite = guns[i].GetSprite();
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled
                && guns[i].gameObject.activeInHierarchy) visibleGuns++;
        }
        Check(visibleGuns == 1, "single-gun enemy has exactly one visible gun (actual=" + visibleGuns + ")");

        byte[] snap = Packet(0x10, 8 + 24);
        snap[6] = 1;
        Put(snap, 8, BitConverter.GetBytes(id));
        Put(snap, 10, BitConverter.GetBytes((short)80));
        Put(snap, 12, BitConverter.GetBytes((short)160));
        Put(snap, 18, BitConverter.GetBytes((uint)1));
        Receive(snap);
        object state = States()[(int)id];
        float lastPacket = (float)state.GetType().GetField("lastPacket").GetValue(state);
        Check(lastPacket >= 0f, "one full 24-byte enemy record is accepted");

        byte[] remove = Packet(0x11, 11);
        remove[6] = 1;
        Put(remove, 8, BitConverter.GetBytes(id));
        remove[10] = 0;
        Receive(remove);
        Check(!States().Contains((int)id), "11-byte single-enemy REMOVE is accepted");
        Invoke("ClearEnemies");

        Spawn(id);
        state = States()[(int)id];
        state.GetType().GetField("lastPacket").SetValue(state, Time.unscaledTime - 4f);
        Invoke("TickEnemyGhosts", 0.016f);
        Check(!States().Contains((int)id), "dummy expires after three seconds without a snapshot");
        Invoke("ClearEnemies");

        Spawn(id);
        state = States()[(int)id];
        FieldInfo createdAt = state.GetType().GetField("createdAt");
        Check(createdAt != null, "dummy records creation time before its first snapshot");
        if (createdAt != null)
        {
            createdAt.SetValue(state, Time.unscaledTime - 4f);
            Invoke("TickEnemyGhosts", 0.016f);
            Check(!States().Contains((int)id), "dummy with no first snapshot also expires");
        }
        Invoke("ClearEnemies");

        Spawn(id);
        state = States()[(int)id];
        createdAt = state.GetType().GetField("createdAt");
        if (createdAt != null) createdAt.SetValue(state, Time.unscaledTime - 10f);
        state.GetType().GetField("lastPacket").SetValue(state, Time.unscaledTime);
        Invoke("TickEnemyGhosts", 0.016f);
        Check(States().Contains((int)id), "fresh snapshot keeps an old dummy alive");
        Invoke("ClearEnemies");

        Spawn(id);
        byte[] truncated = Packet(0x11, 24);
        truncated[6] = 9;
        // per-entry size is 3 since the death-flags extension
        Put(truncated, 8, BitConverter.GetBytes(id));
        Receive(truncated);
        Check(States().Contains((int)id), "truncated REMOVE does not partially apply");
        Invoke("ClearEnemies");

        Spawn(id);
        byte[] truncatedSnap = Packet(0x10, 24);
        truncatedSnap[6] = 2;
        Put(truncatedSnap, 8, BitConverter.GetBytes(id));
        Receive(truncatedSnap);
        state = States()[(int)id];
        lastPacket = (float)state.GetType().GetField("lastPacket").GetValue(state);
        Check(lastPacket < -50f, "truncated snapshot does not partially apply");

        byte[] wrongHostRemove = Packet(0x11, 8 + 3);
        wrongHostRemove[6] = 1;
        Put(wrongHostRemove, 8, BitConverter.GetBytes(id));
        Invoke("HandlePacket", wrongHostRemove, new IPEndPoint(IPAddress.Loopback, 17999));
        Check(States().Contains((int)id), "client ignores world state from an endpoint other than its host");
        Invoke("ClearEnemies");
    }

    private void TestDestroyedActorBroadcast()
    {
        const ushort id = 60001;
        Spawn(id);
        AIActor actor = GetActor(id);
        object state = States()[(int)id];
        state.GetType().GetField("actor").SetValue(state, null);
        IDictionary peers = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("peers", Hidden).GetValue(mod);
        object oldHost = typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        using (UdpClient observer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            IPEndPoint endpoint = (IPEndPoint)observer.Client.LocalEndPoint;
            Type peerType = typeof(EtgMultiplayerPlugin).GetNestedType("Peer", BindingFlags.NonPublic);
            object peer = Activator.CreateInstance(peerType, true);
            peerType.GetField("ep").SetValue(peer, endpoint);
            peerType.GetField("assignedSlot").SetValue(peer, 1);
            peers[endpoint] = peer;
            try
            {
                SetField(mod, "manualPeer", null);
                Invoke("BroadcastEnemySnap");
                bool received = observer.Client.Poll(500000, SelectMode.SelectRead);
                byte[] packet = received ? observer.Receive(ref endpoint) : null;
                Check(packet != null && packet.Length == 11 && packet[4] == 0x11
                    && BitConverter.ToUInt16(packet, 8) == id,
                    "destroyed host actor emits a compact REMOVE over a real UDP socket");
                Check(!States().Contains((int)id), "destroyed host actor is removed from tracking");
            }
            finally
            {
                SetField(mod, "manualPeer", oldHost);
                peers.Remove((IPEndPoint)observer.Client.LocalEndPoint);
                if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
                Invoke("ClearEnemies");
            }
        }
    }

    // Protocol 18 (R2): a pose only travels inside the identity envelope and
    // carries a 4-byte source tick after the 4-byte sequence.  A bare or legacy
    // datagram is refused, and an enveloped one is attributed to its origin
    // namespace before it can move anything.
    private void TestPlayerFloorStamp()
    {
        object oldHost = typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        bool oldSession = (bool)typeof(EtgMultiplayerPlugin).GetField("sessionStarted", Hidden).GetValue(mod);
        bool oldHosting = (bool)typeof(EtgMultiplayerPlugin).GetField("hosting", Hidden).GetValue(mod);
        Guid oldWire = (Guid)typeof(EtgMultiplayerPlugin).GetField("wireSessionId", Hidden).GetValue(mod);
        uint oldEpoch = (uint)typeof(EtgMultiplayerPlugin).GetField("sessionEpoch", Hidden).GetValue(mod);
        IDictionary peers = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("peers", Hidden).GetValue(mod);
        IDictionary remotes = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("remotePlayers", Hidden).GetValue(mod);
        long bareBefore = (long)typeof(EtgMultiplayerPlugin).GetField("barePoseRejects", Hidden).GetValue(mod);
        IPEndPoint host = (IPEndPoint)oldHost;
        int insertedSlot = 1;
        try
        {
            byte[] legacy = Packet(0x01, 24);
            Receive(legacy);
            Check(!remotes.Contains(0) && !remotes.Contains(insertedSlot),
                "a 24-byte legacy player state is rejected under protocol 18");

            byte[] bare = Packet(0x01, 32);
            Put(bare, 22, BitConverter.GetBytes((ushort)3));
            Put(bare, 24, BitConverter.GetBytes(5u));
            Receive(bare);
            long bareAfter = (long)typeof(EtgMultiplayerPlugin).GetField("barePoseRejects", Hidden).GetValue(mod);
            Check(bareAfter > bareBefore,
                "a bare pose without the identity envelope is refused instead of applied");

            // A real session with a known peer, then the pose through the same
            // wrapper the plugin uses on the wire.
            Guid wire = Guid.NewGuid();
            SetField(mod, "wireSessionId", wire);
            SetField(mod, "sessionEpoch", 7u);
            SetField(mod, "sessionStarted", true);
            SetField(mod, "hosting", true);
            Type peerType = typeof(EtgMultiplayerPlugin).GetNestedType("Peer", Hidden);
            object connection = Activator.CreateInstance(peerType, true);
            SetField(connection, "assignedSlot", insertedSlot);
            SetField(connection, "originBinding", 0u);
            peers[host] = connection;

            byte[] inner = Packet(0x01, 32);
            inner[5] = (byte)insertedSlot;
            Put(inner, 22, BitConverter.GetBytes((ushort)3));
            Put(inner, 24, BitConverter.GetBytes(5u));
            Put(inner, 28, BitConverter.GetBytes(1000u));
            MethodInfo wrap = typeof(EtgMultiplayerPlugin).GetMethod("WrapPosePacket", Hidden);
            byte[] wirePacket = (byte[])wrap.Invoke(mod, new object[] { inner, (ushort)3 });
            Check(wirePacket.Length == inner.Length + 36,
                "the outgoing pose carries the 36-byte v18 identity envelope");
            Receive(wirePacket);

            object peer = remotes.Contains(insertedSlot) ? remotes[insertedSlot] : null;
            Check(peer != null, "an enveloped pose is attributed and applied");
            if (peer != null)
            {
                FieldInfo floor = peer.GetType().GetField("floor");
                Check(floor != null && (ushort)floor.GetValue(peer) == 3,
                    "player packet records the host floor from reserved bytes 22..23");
                object gate = peer.GetType().GetField("poseGate").GetValue(peer);
                object watermark = gate.GetType().GetField("Watermark").GetValue(gate);
                Check((uint)watermark.GetType().GetField("PoseSeq").GetValue(watermark) == 5u,
                    "the pose watermark adopts the first enveloped packet's sequence");
                Check((bool)watermark.GetType().GetField("HasSourceMs").GetValue(watermark),
                    "the source tick is unwrapped into the pose namespace");

                MethodInfo reset = typeof(EtgMultiplayerPlugin).GetMethod("InvalidateRemoteFloorPosition", Hidden);
                Check(reset != null, "floor transition invalidates remote coordinates without a movement tether");
                if (reset != null)
                {
                    reset.Invoke(mod, null);
                    Check(!(bool)peer.GetType().GetField("hasPos").GetValue(peer),
                        "floor transition invalidates cached host coordinates");
                }
            }

            MethodInfo build = typeof(EtgMultiplayerPlugin).GetMethod("BuildPacket",
                BindingFlags.Static | BindingFlags.NonPublic);
            bool hasFloorArgument = build.GetParameters().Length == 6;
            Check(hasFloorArgument, "outgoing player packet accepts a floor stamp");
            if (hasFloorArgument)
            {
                byte[] encoded = (byte[])build.Invoke(null,
                    new object[] { (byte)0x01, (byte)0, Vector3.zero, (byte)0, (byte)0, (ushort)7 });
                Check(encoded.Length == 24 && BitConverter.ToUInt16(encoded, 22) == 7,
                    "floor stamp preserves the 24-byte player packet");
            }
        }
        finally
        {
            peers.Remove(host);
            remotes.Remove(insertedSlot);
            SetField(mod, "hosting", oldHosting);
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "wireSessionId", oldWire);
            SetField(mod, "sessionEpoch", oldEpoch);
            SetField(mod, "manualPeer", oldHost);
        }
    }

    private IEnumerator TestIndependentMovement()
    {
        Check(typeof(EtgMultiplayerPlugin).GetMethod("TickClientTether", Hidden) == null,
            "the obsolete automatic distance-teleport path is removed");
        bool opened = false;
        try
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(menu, null);
            opened = true;
        }
        catch (Exception e) { Check(false, "could not enter isolated test foyer: " + e); }
        if (!opened) yield break;

        float deadline = Time.realtimeSinceStartup + 25f;
        bool selectedCharacter = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            GameManager current = GameManager.Instance;
            Foyer foyer = Foyer.Instance;
            if (!selectedCharacter && foyer != null && foyer.CurrentSelectedCharacterFlag != null
                && foyer.CurrentSelectedCharacterFlag.CanBeSelected())
            {
                foyer.StartCoroutine(foyer.OnSelectedCharacter(0f, foyer.CurrentSelectedCharacterFlag));
                selectedCharacter = true;
            }
            if (current != null && !current.IsLoadingLevel && current.PrimaryPlayer != null
                && current.PrimaryPlayer.specRigidbody != null && current.PrimaryPlayer.healthHaver != null
                && !current.PrimaryPlayer.IsInputOverridden
                && current.Dungeon != null && current.Dungeon.data != null)
                break;
            yield return null;
        }
        GameManager gm = GameManager.Instance;
        PlayerController player = gm != null ? gm.PrimaryPlayer : null;
        Check(player != null && player.specRigidbody != null, "real player is ready for independent movement checks");
        if (player == null || player.specRigidbody == null) yield break;
        yield return null;

        Vector2 origin = player.transform.position;
        bool wasFoyer = gm.IsFoyer;
        PlayerInputState oldInput = player.CurrentInputState;
        Receive(PlayerPacket(0, origin.x, origin.y));
        object host = HostPeer();
        BepInEx.Configuration.ConfigEntry<bool> legacyFollow = mod.Config.Bind(
            "Gameplay", "FollowHost", true, "Legacy option injected by the regression fixture.");
        bool oldFollow = legacyFollow.Value;
        try
        {
            Vector2 target = origin;
            bool found = false;
            for (int x = Mathf.FloorToInt(origin.x) - 18; x <= origin.x + 18 && !found; x++)
            {
                for (int y = Mathf.FloorToInt(origin.y) - 18; y <= origin.y + 18 && !found; y++)
                {
                    Vector2 candidate = new Vector2(x + 0.5f, y + 0.5f);
                    float distance = (candidate - origin).sqrMagnitude;
                    if (distance > 196f && distance < 324f && gm.Dungeon.data.CheckInBoundsAndValid(x, y)
                        && gm.Dungeon.data[x, y].type == Dungeonator.CellType.FLOOR)
                    {
                        target = candidate;
                        found = true;
                    }
                }
            }
            Check(found, "walkable target farther than 12 units exists");
            if (found)
            {
                SetField(mod, "mySlot", (byte)1);
                SetField(mod, "sessionStarted", true);
                SetField(mod, "myFloor", 1);
                SetField(mod, "lastFollowedFloor", 1);
                SetField(host, "hasPos", true);
                SetField(host, "netPos", new Vector3(target.x, target.y, target.y));
                SetField(host, "lastPacketTime", Time.unscaledTime);
                SetField(host, "floor", (ushort)1);
                player.CurrentInputState = PlayerInputState.AllInput;

                legacyFollow.Value = true;
                gm.IsFoyer = false;
                Invoke("Update");
                Check(((Vector2)player.transform.position - origin).sqrMagnitude < 0.0001f,
                    "a fresh distant host position cannot warp the player even with legacy follow enabled");
                SetField(host, "netPos", new Vector3(target.x + 2f, target.y, target.y));
                Invoke("Update");
                Check(((Vector2)player.transform.position - origin).sqrMagnitude < 0.0001f,
                    "moving the remote host cannot drag the local player");
                Check(player.CurrentInputState == PlayerInputState.AllInput && gm.AllPlayers.Length == 1,
                    "independent movement retains native input and one physical player per process");
            }
        }
        catch (Exception e) { Check(false, "independent movement exception: " + e); }
        finally
        {
            legacyFollow.Value = oldFollow;
            player.WarpToPoint(origin, false, true);
            gm.IsFoyer = wasFoyer;
            player.CurrentInputState = oldInput;
            SetField(mod, "sessionStarted", false);
            SetField(host, "hasPos", false);
            MethodInfo invalidate = typeof(EtgMultiplayerPlugin).GetMethod("InvalidateRemoteFloorPosition", Hidden);
            if (invalidate != null) invalidate.Invoke(mod, null);
        }
    }

    private object HostPeer()
    {
        FieldInfo logical = typeof(EtgMultiplayerPlugin).GetField("remotePlayers", Hidden);
        if (logical != null) return ((IDictionary)logical.GetValue(mod))[0];
        IDictionary peers = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("peers", Hidden).GetValue(mod);
        IPEndPoint endpoint = (IPEndPoint)typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        return peers[endpoint];
    }

    private IEnumerator EnterTestDungeon()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.PrimaryPlayer == null) { Check(false, "dungeon test has a foyer player"); yield break; }
        SetField(mod, "sessionStarted", false);
        SetField(mod, "startLoadTimer", -1f);
        SetField(mod, "followLoadTimer", -1f);
        // diagnostic switch: reproduce a multiplayer floor seed in a session-less
        // process to separate seed-dependent generation from session state
        string[] args = Environment.GetCommandLineArgs();
        int seedArg = Array.IndexOf(args, "-etgm-smoke-seed");
        if (seedArg >= 0 && seedArg + 1 < args.Length)
        {
            int probeSeed;
            if (int.TryParse(args[seedArg + 1], out probeSeed) && probeSeed > 0)
            {
                gm.InitializeForRunWithSeed(probeSeed);
                Write("PROBE forced run seed=" + probeSeed);
            }
        }
        gm.LoadNextLevel();
        float deadline = Time.realtimeSinceStartup + 60f;
        bool ready = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (gm != null && !gm.IsLoadingLevel && gm.Dungeon != null && gm.Dungeon.data != null
                    && gm.PrimaryPlayer != null && gm.PrimaryPlayer.specRigidbody != null
                    && !gm.PrimaryPlayer.IsInputOverridden
                    && (gm.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput
                        || gm.PrimaryPlayer.CurrentInputState == PlayerInputState.FoyerInputOnly)
                    && !gm.PrimaryPlayer.IsFalling && gm.PrimaryPlayer.CurrentRoom != null
                    && gm.Dungeon.data.rooms.Contains(gm.PrimaryPlayer.CurrentRoom))
                {
                    // calling LoadNextLevel directly skips Foyer.OnDepartedFoyer,
                    // which is what normally clears the foyer flag, moves the
                    // player out of FoyerInputOnly and re-arms their gun
                    gm.IsFoyer = false;
                    gm.PrimaryPlayer.CurrentInputState = PlayerInputState.AllInput;
                    gm.PrimaryPlayer.inventory.ForceNoGun = false;
                    if (gm.PrimaryPlayer.CurrentGun != null)
                        gm.PrimaryPlayer.CurrentGun.gameObject.SetActive(true);
                    gm.PrimaryPlayer.ProcessHandAttachment();
                    ready = true;
                    break;
                }
            }
            catch (Exception) { }
            yield return null;
        }
        Check(ready, "combat tests descend into a real dungeon floor");
        if (!ready)
        {
            try
            {
                Write("DIAG dungeon wait: loading=" + gm.IsLoadingLevel + " foyer=" + gm.IsFoyer
                    + " inputOvr=" + gm.PrimaryPlayer.IsInputOverridden
                    + " input=" + gm.PrimaryPlayer.CurrentInputState
                    + " falling=" + gm.PrimaryPlayer.IsFalling
                    + " room=" + (gm.PrimaryPlayer.CurrentRoom != null)
                    + " data=" + (gm.Dungeon != null && gm.Dungeon.data != null));
            }
            catch (Exception e) { Write("DIAG dungeon wait state exception: " + e.Message); }
            yield break;
        }
        Vector2 spot;
        if (FindClearSpot(gm, out spot))
        {
            gm.PrimaryPlayer.WarpToPoint(spot, false, true);
            gm.PrimaryPlayer.specRigidbody.Velocity = Vector2.zero;
            yield return null;
        }
        Check(gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsFalling,
            "combat player stands in a clear dungeon cell");
        Write("dungeon ready: floor=" + gm.CurrentFloor + " player=" + gm.PrimaryPlayer.transform.position);
    }

    private static bool FindClearSpot(GameManager gm, out Vector2 result)
    {
        Dungeonator.DungeonData data = gm.Dungeon.data;
        Dungeonator.RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
        if (room == null) { result = gm.PrimaryPlayer.transform.position; return false; }
        IntVector2 basePos = room.area.basePosition;
        IntVector2 dims = room.area.dimensions;
        for (int x = basePos.x + 1; x < basePos.x + dims.x - 2; x++)
            for (int y = basePos.y + 1; y < basePos.y + dims.y - 2; y++)
            {
                bool clear = true;
                for (int dx = 0; dx < 3 && clear; dx++)
                    for (int dy = 0; dy < 2 && clear; dy++)
                        if (!data.CheckInBoundsAndValid(x + dx, y + dy)
                            || data[x + dx, y + dy].type != Dungeonator.CellType.FLOOR) clear = false;
                if (clear)
                {
                    result = new Vector2(x + 0.5f, y + 0.5f);
                    return true;
                }
            }
        result = gm.PrimaryPlayer.transform.position;
        return false;
    }

    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, Hidden | BindingFlags.Public).SetValue(target, value);
    }

    private void Spawn(ushort id)
    {
        byte[] guid = Encoding.ASCII.GetBytes(BulletKinGuid);
        byte[] packet = Packet(0x13, 9 + guid.Length);
        Put(packet, 6, BitConverter.GetBytes(id));
        packet[8] = (byte)guid.Length;
        Put(packet, 9, guid);
        Receive(packet);
    }

    private void Receive(byte[] packet)
    {
        IPEndPoint host = (IPEndPoint)typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        Invoke("HandlePacket", packet, host);
    }

    private IDictionary States()
    {
        return (IDictionary)typeof(EtgMultiplayerPlugin).GetField("enemyStates", Hidden).GetValue(mod);
    }

    private AIActor GetActor(int id)
    {
        object state = States()[id];
        return state == null ? null : (AIActor)state.GetType().GetField("actor").GetValue(state);
    }

    private object Invoke(string name, params object[] args)
    {
        if (name == "HandlePlayerMesh" || name == "HandlePlayerMeshEnds")
            args = new object[] { args[0], null };
        return typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden).Invoke(mod, args);
    }

    private static byte[] Packet(byte type, int length)
    {
        byte[] packet = new byte[length];
        Put(packet, 0, BitConverter.GetBytes(0x4D475445u));
        packet[4] = type;
        return packet;
    }

    private static void Put(byte[] packet, int offset, byte[] value)
    {
        Array.Copy(value, 0, packet, offset, value.Length);
    }

    private void DumpTree(AIActor actor)
    {
        Transform[] tree = actor.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < tree.Length; i++)
        {
            Transform node = tree[i];
            Gun gun = node.GetComponent<Gun>();
            tk2dBaseSprite sprite = node.GetComponent<tk2dBaseSprite>();
            Write("TREE " + node.name + " parent=" + (node.parent != null ? node.parent.name : "-")
                + " active=" + node.gameObject.activeInHierarchy
                + " sprite=" + (sprite != null ? sprite.spriteId.ToString() : "-")
                + " rendered=" + (sprite != null && sprite.renderer != null && sprite.renderer.enabled)
                + " gun=" + (gun != null ? gun.PickupObjectId.ToString() : "-")
                + " current=" + (gun != null && actor.aiShooter != null && actor.aiShooter.CurrentGun == gun));
        }
    }

    private void Check(bool passed, string message)
    {
        checks++;
        if (!passed) failures++;
        Write((passed ? "PASS " : "FAIL ") + message);
    }

    private void Write(string message)
    {
        report.WriteLine(message);
        Logger.LogInfo(message);
    }
}
