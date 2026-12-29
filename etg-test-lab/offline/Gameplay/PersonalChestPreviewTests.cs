namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        class PlayerOrbitalFollower { public Chest m_lastPredictedChest; }
        class CompanionController { public Chest m_lastPredictedChest; }
        class AIActor
        {
            public CompanionController companion;
            public T GetComponent<T>() where T : class { return companion as T; }
        }
        partial class PlayerController
        {
            public readonly List<PlayerOrbitalFollower> trailOrbitals = new List<PlayerOrbitalFollower>();
            public readonly List<AIActor> companions = new List<AIActor>();
        }
        partial class Chest
        {
            public int id = 19, source = 700, predictions;
            public bool IsMimic, IsSealed, IsOpen, npc;
            public Transform transform = new Transform();
            public int GetInstanceID() { return GetHashCode(); }
            public List<PickupObject> contents;
            public List<PickupObject> PredictContents(PlayerController owner)
            {
                predictions++;
                UnityEngine.Random.state.draws++;
                contents = new List<PickupObject> { PickupObjectDatabase.GetById(source) };
                return contents;
            }
        }

        enum ContentSource { Normal, EXCLUDED }
        enum GungeonFlags { ITEMSPECIFIC_AMMONOMICON_COMPLETE }
        class GameStatsManager
        {
            public static GameStatsManager Instance = new GameStatsManager();
            public static bool HasInstance = true;
            public bool IsRainbowRun;
            public bool GetFlag(GungeonFlags flag) { return false; }
        }
        class EncounterTrackable { public bool PrerequisitesMet() { return true; } }
        class DungeonPrerequisite { public bool CheckConditionsFulfilled() { return true; } }
        class ContentTeaserGun : Gun {}
        class ContentTeaserItem : PickupObject {}
        class SpiceItem : PickupObject {}
        partial class PickupObject
        {
            public enum ItemQuality { COMMON, D, C, B, A, S, SPECIAL, EXCLUDED }
            public ItemQuality quality = ItemQuality.B;
            public ContentSource contentSource;
            public T GetComponent<T>() where T : class { return null; }
        }
        class WeightedGameObject
        {
            public float weight = 1;
            public GameObject gameObject;
            public DungeonPrerequisite[] additionalPrerequisites;
        }
        partial class GenericLootTable
        {
            public int compilations;
            public int[] candidates = new int[] { 803 };
            public List<WeightedGameObject> GetCompiledRawItems()
            {
                compilations++;
                return candidates.Select(item => new WeightedGameObject {
                    gameObject = PickupObjectDatabase.GetById(item).gameObject }).ToList();
            }
        }
        static class Mathf
        {
            public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(value, max)); }
        }

        class PreviewEnvironment
        {
            public Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
            public List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        }
        readonly PreviewEnvironment environmentState = new PreviewEnvironment();
        uint sessionEpoch = 1, currentEnvelopeBinding = 42, nextRequest;
        uint LocalOriginBinding() { return currentEnvelopeBinding; }
        uint ResolveEnvironmentTransaction() { return ++nextRequest; }
        bool ChestRequestConnectionReady = true;
        static bool IsNpcPersonalReward(Chest chest) { return chest.npc; }
        static int EnvironmentId(byte kind, Chest chest) { return chest.id; }
        bool IsChestCarrySourceTerminal(int id) { return false; }
        Chest hostChest;
        Chest FindChestCarrySource(int id, Vector2 position) { return hostChest.id == id ? hostChest : null; }
        byte[] request, response;
        void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            request = packet;
            RegisterEnvironmentRequest(packet, id, txn, 1f);
        }
        void SendWorldPacket(byte[] packet, int handle)
        {
            Check(handle == peers[packet[5]].handle, "sent preview to another viewer");
            response = packet;
        }

        List<PickupObject> Look(Chest chest, PlayerController player)
        {
            Instance = this;
            List<PickupObject> result = null;
            Check(!ChestPreviewPrefix(chest, player, ref result), "unexpected local prediction");
            return result;
        }

        static void CheckChestPreviews()
        {
            foreach (int source in new int[] { 700, 801, 805 })
            {
                var host = Start(0, 0, 0, 1);
                var client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
                var player = GameManager.Instance.PrimaryPlayer;
                var local = new Chest();
                var remote = host.hostChest = new Chest { source = source };
                var follower = new PlayerOrbitalFollower();
                player.trailOrbitals.Add(follower);
                var other = new Chest { id = 20 };
                var companion = new CompanionController { m_lastPredictedChest = other };
                player.companions.Add(new AIActor { companion = companion });
                List<PickupObject> native = null;
                Check(ChestPreviewPrefix(remote, player, ref native), "host prediction intercepted");
                Check(client.Look(local, player).Count == 0 && local.contents == null, "client predicted ahead of response");
                follower.m_lastPredictedChest = local;
                Check(client.Look(local, player).Count == 0 && client.nextRequest == 1, "coincident followers sent twice");
                int personal = source == 700 ? 807 : source == 801 ? 804 : 806;
                var rewards = GameManager.Instance.RewardManager;
                var table = source == 801 ? rewards.GunsLootTable : rewards.ItemsLootTable;
                table.candidates = new int[] { source == 801 ? 803 : 801, personal };
                var peer = host.peers[1];
                Instance = host;
                peer.originBinding++;
                host.ReceivePreview(client.request, peer);
                Check(remote.predictions == 0 && host.response == null, "stale viewer drew loot");
                peer.originBinding--;
                host.ReceivePreview(client.request, peer);
                host.ReceivePreview(client.request, peer);
                Check(remote.predictions == 1 && UnityEngine.Random.state.draws == 0 && table.compilations == 1,
                    "duplicate preview changed draw or random stream");
                Check(remote.contents[0].PickupObjectId == source && !host.personalSlotSeenPickups.ContainsKey(1)
                    && host.netPickupsById.Count == 0, "preview mutated host item, seen history or publication");
                Instance = client;
                client.currentEnvelopeBinding++;
                client.ReceivePreviewAck(host.response);
                Check(follower.m_lastPredictedChest == local, "accepted stale response");
                client.currentEnvelopeBinding--;
                client.ReceivePreviewAck(host.response);
                client.ReceivePreviewAck(host.response);
                Check(follower.m_lastPredictedChest == null && companion.m_lastPredictedChest == other,
                    "wrong hologram invalidated");
                var shown = client.Look(local, player);
                Check(shown.Count == 1 && shown[0].PickupObjectId == personal && client.nextRequest == 1,
                    "wrong mapped preview or replay");

                Instance = host;
                remote.IsOpen = true;
                var drops = NpcPersonalChestSpewLoot(new List<GameObject> { remote.contents[0].gameObject }, new Vector3(), remote);
                var ground = drops[0].pickup;
                table.candidates = new int[] { source };
                host.RegisterPersonalWorldLoot(ground, CapturePickupState(ground), false);
                host.RegisterPersonalWorldLoot(ground, CapturePickupState(ground), false);
                Check(host.Drop(0) == source && host.Drop(1) == personal && table.compilations == 1
                    && host.personalSlotSeenPickups[1].Contains(personal) && host.outbound.Count == 1,
                    "ground settlement did not reuse preview exactly once");
                host.CheckSpawn(1, personal);
                Check(host.chestDrops.Count == 0 && host.previewedChests.Count == 0, "preview provenance leaked");
            }

            var server = Start(0, 803, 0, 2);
            var viewer = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var owner = GameManager.Instance.PrimaryPlayer;
            var chest = server.hostChest = new Chest();
            var pool = GameManager.Instance.RewardManager.ItemsLootTable;
            pool.candidates = new int[] { 803, 807 };
            Check(server.PreviewChestItem(chest, chest.id, 1) == 912 && server.PreviewChestItem(chest, chest.id, 2) == 803,
                "owned item or another slot's roll selected");
            server.ReleasePersonalLootSlot(1);
            pool.candidates = new int[] { 802 };
            Check(server.PreviewChestItem(chest, chest.id, 1) == 802, "replacement occupant inherited a reservation");
            pool.candidates = new int[] { 807 };
            Check(server.PreviewChestItem(new Chest(), chest.id, 1) == 912, "second chest in same cell inherited the previous roll");
            viewer.Look(new Chest(), owner);
            server.remotePlayers[1].netPos = new Vector2(30, 0);
            server.ReceivePreview(viewer.request, server.peers[1]);
            viewer.ReceivePreviewAck(server.response);
            Check(viewer.clientChestPreview == null && viewer.environmentState.pendingEnvironmentRequests.Count == 0,
                "rejected preview remained pending");
            var waiting = new Chest();
            viewer.Look(waiting, owner);
            viewer.environmentState.pendingEnvironmentRequests.Clear(); // Environment request expired.
            viewer.Look(waiting, owner);
            Check(viewer.nextRequest == 3, "expiry prevented a later look");
            List<PickupObject> ignored = null;
            Check(ChestPreviewPrefix(new Chest { npc = true }, owner, ref ignored)
                && ChestPreviewPrefix(new Chest { IsMimic = true }, owner, ref ignored), "non-world loot intercepted");
            GameStatsManager.Instance.IsRainbowRun = true;
            Check(ChestPreviewPrefix(waiting, owner, ref ignored), "rainbow choice intercepted");
            GameStatsManager.Instance.IsRainbowRun = false;
        }
    }
}
