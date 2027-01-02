namespace EtgMultiplayer
{
    // Unity ports for the room-object branch of the environment replay tests.
    enum VectorConversions { Floor }
    class RoomHandler
    {
        public readonly HashSet<FlippableCover> registered = new HashSet<FlippableCover>();
        public RoomHandler area { get { return this; } }
        public string PrototypeRoomName = "boss";
        public void RegisterInteractable(FlippableCover cover) { registered.Add(cover); }
        public void DeregisterInteractable(FlippableCover cover) { registered.Remove(cover); }
    }
    class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance = true;
        public GameManager Dungeon { get { return this; } }
        public GameManager data { get { return this; } }
        public RoomHandler room = new RoomHandler();
        public RoomHandler GetAbsoluteRoomFromPosition(Vector2 cell) { return room; }
    }
    class SpeculativeRigidbody
    {
        public bool initialized, overlap;
        public void Initialize() { initialized = true; }
    }
    class PhysicsEngine
    {
        public static PhysicsEngine Instance = new PhysicsEngine();
        public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { body.overlap = true; }
    }
    class FoldingTableItem
    {
        public int PickupObjectId = 644;
        public FlippableCover TableToSpawn = new GameObject().cover;
    }
    class FlippableCover : Component
    {
        public GameObject gameObject;
        public string name { get { return gameObject.name; } }
        public object sprite, spriteAnimator;
        public RoomHandler room;
        public bool IsFlipped;
        public byte DirectionFlipped;
        public void ConfigureOnPlacement(RoomHandler target) { room = target; }
        public void Start() { sprite = spriteAnimator = new object(); }
        public T GetComponentInChildren<T>() where T:class { return gameObject.GetComponentInChildren<T>(); }
    }
    class GameObject
    {
        public string name = "native";
        public FlippableCover cover = new FlippableCover();
        public SpeculativeRigidbody body = new SpeculativeRigidbody();
        public MajorBreakable major = new MajorBreakable();
        public GameObject() { cover.gameObject = this; }
        public T GetComponent<T>() where T:class { return cover as T; }
        public T GetComponentInChildren<T>() where T:class { return body as T ?? major as T; }
    }
    class Quaternion { public static Quaternion identity = new Quaternion(); }
    namespace UnityEngine
    {
        class Object
        {
            public static GameObject Instantiate(GameObject source, Vector2 position, Quaternion rotation)
            {
                var go = new GameObject();
                go.cover.position = go.major.position = position;
                return go;
            }
            public static void Destroy(GameObject go) { go.cover.room = null; }
        }
    }
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        const float EnvironmentIndexRebuildSeconds = 1;
        readonly EnvironmentTableReplayCore tableReplay = new EnvironmentTableReplayCore();
        readonly List<byte[]> sent = new List<byte[]>();
        struct TableFlipOrigin { public byte slot; public uint binding; }
        Dictionary<int,TableFlipOrigin> tableFlipOrigins = new Dictionary<int,TableFlipOrigin>();
        int flips;
        bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        FlippableCover FindTable(int id,Vector2 position,byte source)
        {
            return FindEnvironmentObject(id,EnvironmentTableSpawn,position,source) as FlippableCover;
        }
        bool TryApplyTableFlip(FlippableCover cover, Vector2 position, byte direction)
        {
            flips++;
            cover.IsFlipped = true;
            cover.DirectionFlipped = direction;
            cover.position = position;
            return true;
        }
        Vector2 TableWorldPosition(FlippableCover cover) { return cover.position; }
        void WriteTableFlipOrigin(byte[] packet,int id) { packet[27] = 1; }
        void ReindexTableAfterMove(FlippableCover cover) { IndexEnvironmentObject(TableId(cover),cover); }
        int ActiveItemWireId(int item) { return item; }
        object ReadActiveItem(int wire) { return wire == 644 ? new FoldingTableItem() : null; }
        bool EnvironmentIndexRebuild(byte kind,float cooldown) { return true; }
        bool EnvironmentScanAllowed() { return true; }
        void OnTeleportedObstacleReinitialized(SpeculativeRigidbody body) { body.overlap = true; }
        static int ComputeEnvironmentId(byte kind,Component component)
        {
            return kind * 100000 + (int)Math.Round(component.position.x * 2) * 100 + (int)Math.Round(component.position.y * 2);
        }
        int EnvironmentId(byte kind,Component component) { return ComputeEnvironmentId(kind,component); }
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        void SendSellPitSnapshot(EnvironmentState state,byte[] packet) { throw new Exception(); }
        static EtgMultiplayerPlugin Client(byte slot)
        {
            Instance = new EtgMultiplayerPlugin { clientRecoveryRequired = false, mySlot = slot };
            Instance.environmentState.environmentKindWarm[EnvironmentTableSpawn] = true;
            GameManager.Instance.room = new RoomHandler();
            return Instance;
        }
        static void FoldingTableReplay(R1FaultPlan weak)
        {
            var host = Instance = new EtgMultiplayerPlugin { IsClient = false };
            var item = new FoldingTableItem();
            var point = new Vector2(7, 8);
            // The host's native postfix publishes an existing table. Client requests
            // enter through authoritative creation using the same cell and its neighbours.
            var first = UnityEngine.Object.Instantiate(item.TableToSpawn.gameObject,point,Quaternion.identity).cover;
            host.PublishFoldingTable(first,644);
            for (int n=1; n<96; n++)
                host.SpawnFoldingTableAuthoritative(new Vector2(n<3 ? 7 : n+5,8),item);
            var births = host.sent.ToArray();
            Check(host.environmentState.environmentStates.Count==96 && host.environmentState.environmentFrozenIdByInstance.Count==96,
                "host retains every birth and freezes the child identity");
            var ids = new HashSet<int>();
            var majors = new HashSet<int>();
            foreach (var birth in births)
            {
                ids.Add(BitConverter.ToInt32(birth,8));
                majors.Add(BitConverter.ToInt32(birth,36));
            }
            Console.WriteLine("Folding births={0} ids={1} majors={2}", births.Length,ids.Count,majors.Count);
            Check(ids.Count==96 && majors.Count==96 && !majors.Contains(0),"each placement has independent table and damage state");
            first.IsFlipped = true;
            first.DirectionFlipped = 1;
            first.position = new Vector2(9,10);
            host.PublishTableFlip(first);
            var flip = host.sent[host.sent.Count-1];
            int firstId = BitConverter.ToInt32(births[0],8);
            int firstMajor = BitConverter.ToInt32(births[0],36);
            var broken = host.BuildEnvironmentStatePacket(new EnvironmentState {
                id = firstMajor, kind = EnvironmentMajor, revision = 1, position = first.position }, EnvironmentBroken);
            foreach (byte slot in new byte[]{1,2})
            {
                var client = Client(slot);
                if (slot==1) client.HandleTableFlip(flip);
                foreach (var birth in births) client.HandleEnvironmentState(birth);
                client.HandleTableFlip(flip);
                client.HandleTableFlip(flip);
                foreach (var birth in births) client.HandleEnvironmentState(birth);
                var room = GameManager.Instance.room;
                Console.WriteLine("slot={0} registered={1}",slot,room.registered.Count);
                Check(room.registered.Count==96 && client.flips==1 && client.environmentState.pendingTableFlips.Count==0,
                    "issuer and observer replay once, flip before/after birth");
                foreach (var cover in room.registered)
                {
                    Check(cover.room==room && cover.sprite!=null && cover.spriteAnimator!=null && cover.gameObject.body.initialized
                        && cover.gameObject.body.overlap,"room interaction, sprite and collision setup");
                    var child = cover.gameObject.major;
                    FrozenEnvironmentId frozen;
                    Check(client.environmentState.environmentFrozenIdByInstance.TryGetValue(child.GetInstanceID(),out frozen)
                        && frozen.kind==EnvironmentMajor && majors.Contains(frozen.id)
                        && client.environmentState.environmentIndex[frozen.id]==child,"child stays individually addressable");
                }
                client.HandleEnvironmentState(broken);
                client.HandleEnvironmentState(broken);
                client.HandleEnvironmentState(births[0]);
                var target = client.FindTable(firstId,point,0);
                Check(target!=null && target.IsFlipped && target.gameObject.major.breaks==1 && room.registered.Count==96,
                    "moved table breaks exactly once");
            }
            var late = Client(1);
            late.HandleTableFlip(flip);
            late.HandleEnvironmentState(broken);
            late.HandleEnvironmentState(births[0]);
            late.HandleEnvironmentState(births[0]);
            var nextFlip = (byte[])flip.Clone();
            ProjectileWire.WriteUInt32(nextFlip,12,2);
            late.HandleTableFlip(nextFlip);
            Check(GameManager.Instance.room.registered.Count==0 && late.Empty() && late.receipts.Count==1
                && late.environmentState.pendingTableFlips.Count==0,"break before birth retires the pending flip and prevents placement");
            late.HandleEnvironmentState(births[1]);
            Check(GameManager.Instance.room.registered.Count==1,"reuse of a destroyed cell");
            var recovery = Client(2);
            recovery.clientRecoveryRequired = true;
            recovery.HandleEnvironmentState(births[0]);
            Check(GameManager.Instance.room.registered.Count==0,"no placement while held");
            recovery.clientRecoveryRequired = false;
            GameManager.Instance.room = null;
            recovery.HandleEnvironmentState(births[0]);
            GameManager.Instance.room = new RoomHandler();
            Time.unscaledTime += 1;
            recovery.DrainEnvironmentReplays(1);
            Check(GameManager.Instance.room.registered.Count==1,"resend after recovery and deferred room");
            GameManager.Instance.room = null;
            recovery.HandleEnvironmentState(births[1]);
            recovery.myFloor++;
            GameManager.Instance.room = new RoomHandler();
            Time.unscaledTime += 1;
            recovery.DrainEnvironmentReplays(1);
            Check(GameManager.Instance.room.registered.Count==0 && recovery.Empty(),"discard prior floor placement");
            var nearby = Client(1);
            var native = new GameObject().cover;
            native.position = new Vector2(8,8);
            nearby.environmentState.tableList.Add(native);
            nearby.HandleEnvironmentState(births[0]);
            Check(GameManager.Instance.room.registered.Count==1 && nearby.environmentState.tableList.Count==2,
                "an adjacent scene table cannot absorb a birth");
            var legacy = Client(1);
            var oldPacket = (byte[])births[0].Clone();
            Array.Clear(oldPacket,36,4);
            legacy.HandleEnvironmentState(oldPacket);
            Check(GameManager.Instance.room.registered.Count==1,"prior host birth without a child ID");
            var impaired = Client(1);
            var scheduler = new R1FaultScheduler(weak,892748981);
            scheduler.Arm("tables",true,0);
            int initial = 0, reordered = 0;
            long last = 0;
            for (int round=0; round<4; round++)
            {
                foreach (var birth in births) scheduler.Accept(birth,"B","h2c",1000*round);
                foreach (var delivery in scheduler.Drain(1000*round+500))
                {
                    if (delivery.streamOrdinal < last) reordered++;
                    last = delivery.streamOrdinal;
                    impaired.HandleEnvironmentState(delivery.packet);
                }
                if (round==0) initial = GameManager.Instance.room.registered.Count;
            }
            int final = GameManager.Instance.room.registered.Count;
            Console.WriteLine("Weak80 drops={0} duplicates={1} initial={2} final={3} reordered={4}",
                scheduler.Drops,scheduler.Duplicates,initial,final,reordered);
            Check(initial<96 && final==96 && reordered>0 && scheduler.Duplicates>0,"loss, jitter, duplicates and snapshot repair");
        }
    }
}
