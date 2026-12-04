namespace EtgMultiplayer
{
    internal sealed class Dungeon { public static bool IsGenerating; public object data = new object(); }
    internal sealed class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public bool IsLoadingLevel, IsFoyer;
        public Dungeon Dungeon = new Dungeon();
    }

    internal static class CompanionAdmission
    {
        public const byte DeathFlagsSilentRetire = 4;
        public const byte DeathFlagsDisplacerImage = 8;
    }

    internal static class DrawSmoothing { public static void Clear(AIActor actor) { } }

    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<string, AIActor> coldRoomClearPrefabs = new Dictionary<string, AIActor>();
        private readonly List<string> resolvedRoomClearPrefabs = new List<string>();
        private readonly Dictionary<int, string> deadRoomClearGuids = new Dictionary<int, string>();
        private int missingOwnerDescriptorDrops;
        private uint latestClientRoomSequence, clientRoomClearCycle;
        private bool pendingStartSeen;
        private float followLoadTimer = -1f;
        private AIActor roomClearMaterializedActor;
        private bool throwAfterRoomBirth;
        private void ProfileEntityRecords(int count) { }
        private void RememberDeadEnemyGuid(int id, string guid)
        {
            if (!string.IsNullOrEmpty(guid)) deadRoomClearGuids[id] = guid;
        }
        private void BuryEnemyId(int id) { tombstones.Add(id); }
        private void ApplyEnemyTerminal(EnemyState state, long started) { state.clientTerminal = true; }

        private void QueueRoomClearSpawn(int id, string guid, int roomX = 5, uint sampleSeq = 1, bool realBody = false)
        {
            byte[] spawn = BuildEnemyDefinition(id, new EnemyState
            {
                guid = guid, net = new Vector3(roomX, 6, 0), sampleSeq = sampleSeq
            });
            if (realBody) spawn[21 + spawn[8]] = 1;
            HandleEnemySpawn(spawn);
        }

        private void SendRoomClearRemoval(int id, byte flags = 0)
        {
            byte[] removal = new byte[11];
            removal[4] = 0x11;
            removal[6] = 1;
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, removal, 8, 2);
            removal[10] = flags;
            HandleEnemyRemove(removal);
        }

        private void DrainRoomClearForTest(double frameAt = 0)
        {
            workGovernor.BeginFrame(frameAt);
            DrainPendingEnemySpawns();
        }

        private static EtgMultiplayerPlugin NewRoomClearClient(int key, uint sequence)
        {
            var client = new EtgMultiplayerPlugin { canCreate = true };
            client.networkRooms.Add(key, new NetworkRoom { sequence = sequence });
            client.latestClientRoomSequence = sequence;
            client.coldRoomClearPrefabs.Add("cold", new AIActor());
            return client;
        }

        private static void CheckDeferredRoomClear()
        {
            int key = NetworkRoomKey(new IntVector2(5, 6));
            int otherKey = NetworkRoomKey(new IntVector2(8, 6));
            var client = NewRoomClearClient(key, 20);
            NetworkRoom preBirth = client.networkRooms[key];
            var postBirth = new NetworkRoom { sequence = 21 };
            client.QueueRoomClearSpawn(71, "cold");
            client.networkRooms[key] = postBirth;
            client.QueueRoomClearSpawn(71, "cold", roomX: 8, sampleSeq: 2);
            client.SendRoomClearRemoval(71);
            client.SendRoomClearRemoval(71);
            client.QueueRoomClearSpawn(71, "cold");
            Check(client.resolvedRoomClearPrefabs.Count == 0 && client.pendingEnemySpawns.Count == 0
                && client.deadRoomClearGuids[71] == "cold",
                "cold terminal stays off receive, and duplicate removal and late spawn cannot recreate the birth");
            Check(!client.ConsumeClientRoomClear(key, postBirth), "cold removal has no witness before qualification");
            client.canCreate = false;
            client.DrainRoomClearForTest();
            Check(client.resolvedRoomClearPrefabs.Count == 0, "cold terminal waits for the correct room context");
            client.canCreate = true;
            client.DrainRoomClearForTest(16);
            Check(client.resolvedRoomClearPrefabs.Count == 1 && client.resolvedRoomClearPrefabs[0] == "cold"
                && client.materializedDefinition == null, "drain resolves the cold terminal once without creating a replica");
            Check(!client.ConsumeClientRoomClear(key, preBirth) && !client.ConsumeClientRoomClear(otherKey, postBirth)
                && client.ConsumeClientRoomClear(key, postBirth) && !client.ConsumeClientRoomClear(key, postBirth),
                "cold terminal uses original room and pre-birth sequence and produces one clear");
            client.DrainRoomClearForTest(32);
            Check(client.resolvedRoomClearPrefabs.Count == 1, "duplicate terminal leaves no work for later frames");

            CheckQueuedRoomClearCycles(key, postBirth);

            var burst = NewRoomClearClient(key, 20);
            for (int index = 0; index < 530; index++)
            {
                burst.QueueRoomClearSpawn(1000 + index, "cold");
                burst.SendRoomClearRemoval(1000 + index);
            }
            burst.QueueRoomClearSpawn(2000, "cold", roomX: 8);
            burst.SendRoomClearRemoval(2000);
            burst.DrainRoomClearForTest();
            Check(burst.pendingClientRoomClearTerminals.Count == 0 && burst.ConsumeClientRoomClear(key, postBirth)
                && burst.ConsumeClientRoomClear(otherKey, postBirth), "equivalent room terminals share work without losing another room's witness");

            var capped = NewRoomClearClient(key, 20);
            for (int index = 0; index < 530; index++)
            {
                capped.QueueRoomClearSpawn(1000 + index, "cold", roomX: 100 + index);
                capped.SendRoomClearRemoval(1000 + index);
            }
            Check(capped.pendingClientRoomClearTerminals.Count == 512, "terminal queue has bounded admission");
            capped.QueueRoomClearSpawn(3000, "cold");
            capped.DrainRoomClearForTest();
            Check(capped.resolvedRoomClearPrefabs.Count == 16 && capped.pendingClientRoomClearTerminals.Count == 496
                && capped.materializedDefinition != null, "terminal budget is sixteen and does not consume enemy creation quota");

            var ineligible = NewRoomClearClient(key, 20);
            ineligible.coldRoomClearPrefabs.Add("ignored", new AIActor { IgnoreForRoomClear = true });
            ineligible.coldRoomClearPrefabs.Add("harmless", new AIActor { IsHarmlessEnemy = true });
            ineligible.coldRoomClearPrefabs.Add("etgm-orbital-item:7", new AIActor { IgnoreForRoomClear = true });
            int spawnId = 72;
            foreach (string guid in new[] { "ignored", "harmless", "etgm-orbital-item:7", "unknown" })
            {
                ineligible.QueueRoomClearSpawn(spawnId, guid);
                ineligible.SendRoomClearRemoval(spawnId++);
            }
            for (int frame = 0; frame < 4; frame++) ineligible.DrainRoomClearForTest(frame * 16);
            Check(ineligible.resolvedRoomClearPrefabs.Count == 4 && !ineligible.ConsumeClientRoomClear(key, postBirth),
                "ignored, harmless, orbital and unresolved cold templates never qualify");

            var body = NewRoomClearClient(key, 20);
            body.coldRoomClearPrefabs.Add("etgm-dragun-advanced", new AIActor());
            body.coldRoomClearPrefabs.Add("dummy", new AIActorDummy { IgnoreForRoomClear = true, realBody = new AIActor() });
            body.QueueRoomClearSpawn(71, "dummy");
            body.QueueRoomClearSpawn(72, "etgm-dragun-advanced", roomX: 8);
            body.SendRoomClearRemoval(71);
            body.SendRoomClearRemoval(72);
            body.DrainRoomClearForTest();
            Check(!body.ConsumeClientRoomClear(key, postBirth) && body.resolvedRoomClearPrefabs.Count == 2,
                "terminal batch preserves dummy eligibility without spending creation budget");
            body.DrainRoomClearForTest(16);
            Check(body.ConsumeClientRoomClear(otherKey, postBirth), "cold advanced body is qualified via its resource identity");
            body.QueueRoomClearSpawn(73, "dummy");
            body.QueueRoomClearSpawn(73, "dummy", sampleSeq: 3, realBody: true);
            body.QueueRoomClearSpawn(73, "ignored-stale", sampleSeq: 2);
            body.SendRoomClearRemoval(73);
            body.DrainRoomClearForTest(32);
            Check(body.ConsumeClientRoomClear(key, postBirth), "newest real-body flag qualifies the native body rather than the dummy");

            var silent = NewRoomClearClient(key, 20);
            silent.QueueRoomClearSpawn(71, "cold");
            silent.SendRoomClearRemoval(71, CompanionAdmission.DeathFlagsSilentRetire);
            silent.SendRoomClearRemoval(71);
            silent.DrainRoomClearForTest();
            Check(silent.resolvedRoomClearPrefabs.Count == 0 && !silent.ConsumeClientRoomClear(key, postBirth),
                "silent removal and following duplicate cannot qualify the cold birth");

            var stale = NewRoomClearClient(key, 20);
            stale.QueueRoomClearSpawn(71, "cold");
            stale.SendRoomClearRemoval(71);
            stale.GetClientRoomClearWitness(key).seenEnemyCount = true;
            Check(stale.ConsumeClientRoomClear(key, postBirth), "authoritative count can consume the earlier room cycle");
            stale.DrainRoomClearForTest();
            Check(stale.resolvedRoomClearPrefabs.Count == 0 && !stale.ConsumeClientRoomClear(key, postBirth),
                "a terminal from the consumed cycle cannot re-arm the room");

            admittedPrefabs["warm"] = new AIActor();
            stale.QueueRoomClearSpawn(72, "cold");
            stale.networkRooms[key] = postBirth;
            stale.QueueRoomClearSpawn(73, "warm");
            stale.SendRoomClearRemoval(73, CompanionAdmission.DeathFlagsSilentRetire);
            stale.SendRoomClearRemoval(72);
            stale.DrainRoomClearForTest(16);
            Check(!stale.ConsumeClientRoomClear(key, postBirth)
                && stale.ConsumeClientRoomClear(key, new NetworkRoom { sequence = 22 }),
                "a deferred terminal cannot overwrite a newer birth watermark");
            admittedPrefabs.Clear();

            var reset = NewRoomClearClient(key, 20);
            reset.QueueRoomClearSpawn(71, "cold");
            reset.SendRoomClearRemoval(71);
            reset.QueueRoomClearSpawn(72, "cold");
            reset.ResetRoomClearForTest();
            reset.SendRoomClearRemoval(72);
            reset.DrainRoomClearForTest();
            Check(reset.resolvedRoomClearPrefabs.Count == 0, "floor reset drops deferred terminals and still-pending births");
            reset.networkRooms[key] = new NetworkRoom { sequence = 1 };
            reset.QueueRoomClearSpawn(71, "cold");
            reset.SendRoomClearRemoval(71);
            reset.DrainRoomClearForTest(16);
            Check(reset.ConsumeClientRoomClear(key, new NetworkRoom { sequence = 2 }),
                "room and enemy IDs can be reused with a lower sequence after floor reset");
        }

        private static void CheckQueuedRoomClearCycles(int key, NetworkRoom firstClear)
        {
            foreach (bool newerBirth in new[] { true, false })
            {
                var client = NewRoomClearClient(key, 20);
                client.QueueRoomClearSpawn(71, "cold");
                client.SendRoomClearRemoval(71);
                if (newerBirth) client.networkRooms[key] = firstClear;
                client.QueueRoomClearSpawn(72, "cold");
                client.SendRoomClearRemoval(72);
                client.networkRooms[key] = firstClear;

                client.DrainRoomClearForTest();
                Check(client.resolvedRoomClearPrefabs.Count == 1 && client.ConsumeClientRoomClear(key, firstClear),
                    "first queued cold terminal consumes open sequence 21 before the next drain");
                client.DrainRoomClearForTest(16);
                Check(!client.ConsumeClientRoomClear(key, firstClear), "second queued terminal cannot consume sequence 21 twice");
                var nextClear = new NetworkRoom { sequence = 22 };
                Check(client.resolvedRoomClearPrefabs.Count == (newerBirth ? 2 : 1)
                    && client.ConsumeClientRoomClear(key, nextClear) == newerBirth,
                    newerBirth ? "birth at sequence 21 survives the local cycle advance and consumes sequence 22"
                               : "birth before sequence 21 is stale and cannot consume sequence 22");
            }
        }

        private static void CheckRoomClearReadiness()
        {
            int key = NetworkRoomKey(new IntVector2(5, 6));
            int otherKey = NetworkRoomKey(new IntVector2(8, 6));
            var clear = new NetworkRoom { sequence = 21 };
            foreach (string context in new[] { "falling", "loading", "room-missing" })
            {
                var client = NewRoomClearClient(key, 20);
                client.canCreate = context == "room-missing";
                GameManager.Instance.IsLoadingLevel = context == "loading";
                FixtureRoomLookup.RoomAvailable = context != "room-missing";
                client.QueueRoomClearSpawn(71, "ignored-first");
                client.QueueRoomClearSpawn(71, "cold", roomX: 8, sampleSeq: 2);
                client.SendRoomClearRemoval(71);
                Check(client.resolvedRoomClearPrefabs.Count == 0 && client.pendingEnemySpawns.Count == 0,
                    context + " removes the deferred spawn without loading or materializing it");
                GameManager.Instance.IsLoadingLevel = false;
                FixtureRoomLookup.RoomAvailable = true;
                client.canCreate = true;
                client.DrainRoomClearForTest();
                int expectedKey = context == "falling" ? key : otherKey;
                Check(client.resolvedRoomClearPrefabs.Count == 1 && client.resolvedRoomClearPrefabs[0] == "cold"
                    && !client.ConsumeClientRoomClear(expectedKey, new NetworkRoom { sequence = 20 })
                    && client.ConsumeClientRoomClear(expectedKey, clear),
                    context + " replays the latest definition after readiness and rejects the old open snapshot");
            }

            var stale = NewRoomClearClient(key, 20);
            FixtureRoomLookup.RoomAvailable = false;
            stale.QueueRoomClearSpawn(72, "cold");
            stale.SendRoomClearRemoval(72);
            FixtureRoomLookup.RoomAvailable = true;
            stale.GetClientRoomClearWitness(key).seenEnemyCount = true;
            Check(stale.ConsumeClientRoomClear(key, clear), "authoritative count can clear before unknown-room resolution");
            stale.DrainRoomClearForTest();
            Check(stale.resolvedRoomClearPrefabs.Count == 0 && !stale.ConsumeClientRoomClear(key, clear),
                "unknown-room terminal does not rearm a clear already consumed after birth");

            var materialized = NewRoomClearClient(key, 20);
            materialized.roomClearMaterializedActor = new AIActor();
            materialized.QueueRoomClearSpawn(73, "cold");
            materialized.networkRooms[key] = clear;
            materialized.DrainRoomClearForTest();
            Check(materialized.clientRoomClearEnemyRooms.ContainsKey(73) && materialized.clientRoomClearWitnesses[key].live == 1,
                "cold spawn that materializes becomes one live witness");
            materialized.SendRoomClearRemoval(73);
            materialized.SendRoomClearRemoval(73);
            materialized.DrainRoomClearForTest(16);
            Check(materialized.resolvedRoomClearPrefabs.Count == 0 && !materialized.enemyStates.ContainsKey(73)
                && materialized.clientRoomClearWitnesses[key].live == 0
                && materialized.ConsumeClientRoomClear(key, clear) && !materialized.ConsumeClientRoomClear(key, clear),
                "materialized death preserves birth sequence and does not enqueue a duplicate terminal");

            admittedPrefabs["warm-failed"] = new AIActor();
            var failed = NewRoomClearClient(key, 20);
            failed.QueueRoomClearSpawn(74, "warm-failed");
            failed.DrainRoomClearForTest();
            Check(!failed.enemyStates.ContainsKey(74) && failed.clientRoomClearWitnesses[key].live == 0
                && !failed.ConsumeClientRoomClear(key, clear), "failed materialization releases the warm witness silently");
            admittedPrefabs.Remove("warm-failed");

            var faulted = NewRoomClearClient(key, 20);
            faulted.roomClearMaterializedActor = new AIActor();
            faulted.throwAfterRoomBirth = true;
            faulted.QueueRoomClearSpawn(75, "cold");
            try { faulted.DrainRoomClearForTest(); } catch (InvalidOperationException) { }
            Check(faulted.enemyStates.ContainsKey(75) && faulted.clientRoomClearEnemyRooms.ContainsKey(75)
                && faulted.clientRoomClearWitnesses[key].live == 1, "late setup failure retains the registered live birth");
        }

        private static void CheckRoomClearRetirements()
        {
            int key = NetworkRoomKey(new IntVector2(5, 6));
            var cleared = new NetworkRoom { sequence = 21 };
            admittedPrefabs["warm"] = new AIActor();
            admittedPrefabs["filler"] = new AIActor { IsHarmlessEnemy = true };
            foreach (string path in new[] { "timeout", "capacity", "transmog" })
            {
                Time.unscaledTime = 1f;
                var client = NewRoomClearClient(key, 20);
                client.QueueRoomClearSpawn(71, "warm");
                Time.unscaledTime = path == "timeout" ? PendingEnemyPoseSeconds + 2f : 2f;
                if (path == "capacity")
                {
                    for (int id = 100; id < 100 + MaxPendingEnemySpawns; id++) client.QueueRoomClearSpawn(id, "filler");
                }
                if (path == "transmog") client.RetireTransmogrifiedReplica(71);
                else client.MaintainEnemyCaches();
                Check(!client.pendingEnemySpawns.ContainsKey(71) && client.clientRoomClearWitnesses[key].live == 0
                    && !client.clientRoomClearEnemyRooms.ContainsKey(71) && !client.ConsumeClientRoomClear(key, cleared),
                    path + " releases the warm queued birth without supplying a terminal");
                client.QueueRoomClearSpawn(72, "warm");
                client.SendRoomClearRemoval(72);
                Check(client.ConsumeClientRoomClear(key, cleared), path + " no longer blocks the next real terminal");
            }

            var cold = NewRoomClearClient(key, 20);
            cold.QueueRoomClearSpawn(71, "cold");
            cold.RetireTransmogrifiedReplica(71);
            cold.SendRoomClearRemoval(71);
            cold.DrainRoomClearForTest();
            Check(cold.resolvedRoomClearPrefabs.Count == 0 && !cold.ConsumeClientRoomClear(key, cleared),
                "transmog discards cold birth data before a late terminal arrives");
            admittedPrefabs.Clear();
        }
    }
}
