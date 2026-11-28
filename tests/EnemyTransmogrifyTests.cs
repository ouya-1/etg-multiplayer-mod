using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class EnemyTransmogrifyTests
{
    private sealed class MockPrefab
    {
        public string Guid;
        public string PrefabName;
        public string ActorName;
    }

    private sealed class MockReplica
    {
        public int Id;
        public string Guid;
        public string ActorName;
        public float X;
        public float Y;
        public bool IsTransmogrified;
        public bool Retired;
    }

    private sealed class MockClientView : IEnemyTransmogrifyClientView
    {
        public readonly Dictionary<string, MockPrefab> Database = new Dictionary<string, MockPrefab>();
        public readonly Dictionary<int, MockReplica> Replicas = new Dictionary<int, MockReplica>();
        public readonly List<string> PoofVfxLog = new List<string>();
        public readonly List<float> PoofXLog = new List<float>();
        public readonly List<float> PoofYLog = new List<float>();
        public readonly List<string> AudioLog = new List<string>();
        public readonly List<int> RetiredIds = new List<int>();
        public readonly List<string> SwappedGuids = new List<string>();
        public int NativeSpawnCalls;
        public int NativeEraseCalls;

        public void RegisterPrefab(string guid, string prefabName, string actorName)
        {
            MockPrefab p = new MockPrefab();
            p.Guid = guid;
            p.PrefabName = prefabName;
            p.ActorName = actorName;
            Database[guid] = p;
        }

        public void AddReplica(int id, string guid, string actorName, float x, float y, bool transmogrified)
        {
            MockReplica r = new MockReplica();
            r.Id = id;
            r.Guid = guid;
            r.ActorName = actorName;
            r.X = x;
            r.Y = y;
            r.IsTransmogrified = transmogrified;
            Replicas[id] = r;
        }

        public bool TryResolvePrefab(string guid, out string prefabName, out string actorName)
        {
            MockPrefab p;
            if (!Database.TryGetValue(guid, out p))
            {
                prefabName = null;
                actorName = null;
                return false;
            }
            prefabName = p.PrefabName;
            actorName = p.ActorName;
            return true;
        }

        public bool TryGetReplicaForm(int entityId, out bool isTransmogrified, out string actorName)
        {
            MockReplica r;
            if (!Replicas.TryGetValue(entityId, out r) || r.Retired)
            {
                isTransmogrified = false;
                actorName = null;
                return false;
            }
            isTransmogrified = r.IsTransmogrified;
            actorName = r.ActorName;
            return true;
        }

        public void SpawnPoofVfx(string vfxName, float posX, float posY)
        {
            PoofVfxLog.Add(vfxName);
            PoofXLog.Add(posX);
            PoofYLog.Add(posY);
        }

        public void PlayAudio(int entityId, string eventName)
        {
            AudioLog.Add(entityId + ":" + eventName);
        }

        public void SwapReplicaResource(int oldEntityId, int newEntityId, string newGuid, float posX, float posY)
        {
            MockPrefab p = Database[newGuid];
            SwappedGuids.Add(newGuid);
            int targetId = newEntityId >= 0 ? newEntityId : oldEntityId;
            MockReplica replacement = new MockReplica();
            replacement.Id = targetId;
            replacement.Guid = newGuid;
            replacement.ActorName = p.ActorName;
            replacement.X = posX;
            replacement.Y = posY;
            replacement.IsTransmogrified = true;
            Replicas[targetId] = replacement;
        }

        public void RetireOldReplica(int oldEntityId)
        {
            MockReplica old;
            if (Replicas.TryGetValue(oldEntityId, out old))
                old.Retired = true;
            RetiredIds.Add(oldEntityId);
        }
    }

    private const string BulletKinGuid = "01972dee89fc4404a5c408d50007dad5";
    private const string ChickenGuid = "76bc43539fc24648bff4568c75c686d1";
    private const string SnakeGuid = "1386da0f42fb4bcabc5be8feb16a7c38";
    private const string ArrowKinGuid = "05891b158cd542b1a5f3df30fb67a7ff";
    private const string BulletSharkGuid = "72d2f44431da43b8a3bae7d8a114a46d";
    private const string PoofVfx = "VFX_Item_Spawn_Poof";

    private static int checks;
    private static int failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition)
        {
            Console.WriteLine("PASS " + name);
        }
        else
        {
            failures++;
            Console.WriteLine("FAIL " + name);
        }
    }

    private static MockClientView NewView()
    {
        MockClientView view = new MockClientView();
        view.RegisterPrefab(BulletKinGuid, "BulletMan", "Bullet Kin");
        view.RegisterPrefab(ChickenGuid, "Chicken", "Chicken");
        view.RegisterPrefab(SnakeGuid, "Snake", "Snake");
        view.RegisterPrefab(ArrowKinGuid, "ArrowKin", "Arrow Kin");
        view.RegisterPrefab(BulletSharkGuid, "BulletShark", "Bullet Shark");
        return view;
    }

    private static void RunCallerCase(string callerName, EnemyTransmogrifyTracker host,
        EnemyTransmogrifyTracker client, MockClientView view,
        int oldId, int newId, string chosenGuid, string prefabName, float posX, float posY,
        string vfxName, bool expectChickenCluck, string faultMode)
    {
        view.AddReplica(oldId, BulletKinGuid, "Bullet Kin", posX, posY, false);

        int poofsBefore = view.PoofVfxLog.Count;
        int audioBefore = view.AudioLog.Count;
        int swapsBefore = view.SwappedGuids.Count;
        int retiresBefore = view.RetiredIds.Count;

        byte[] packet = null;
        bool built = false;
        if (faultMode == "missing-capture")
        {
            built = false;
        }
        else
        {
            string wireGuid = faultMode == "wrong-guid" ? "deadbeefdeadbeefdeadbeefdeadbeef" : chosenGuid;
            float wirePosX = faultMode == "wrong-position" ? posX + 9.5f : posX;
            float wirePosY = faultMode == "wrong-position" ? posY - 7.25f : posY;
            built = host.TryBuildHostPacket(oldId, newId, wireGuid, prefabName, wirePosX, wirePosY,
                vfxName, WireProtocol.Revision, out packet);
        }

        Check(built && packet != null, callerName + ": host captured and built wire packet");
        if (!built || packet == null) return;

        int expectedLen = EnemyTransmogrifyWire.HeaderSize + chosenGuid.Length
            + (string.IsNullOrEmpty(vfxName) ? 0 : vfxName.Length);
        Check(EnemyTransmogrifyWire.Validate(packet, WireProtocol.Revision) && packet.Length == expectedLen,
            callerName + ": wire exact-length gate");

        EnemyTransmogrifyFrame frame;
        bool readOk = EnemyTransmogrifyWire.TryRead(packet, WireProtocol.Revision, out frame);
        Check(readOk && frame != null, callerName + ": wire decode");
        if (!readOk || frame == null) return;

        EnemyTransmogrifyResult result = client.ApplyClientFrame(frame, view);
        Check(result == EnemyTransmogrifyResult.Applied, callerName + ": client applied");

        bool expectPoof = !string.IsNullOrEmpty(vfxName);
        int poofDelta = view.PoofVfxLog.Count - poofsBefore;
        if (expectPoof)
        {
            Check(poofDelta == 1 && view.PoofVfxLog[poofsBefore] == vfxName,
                callerName + ": poof VFX spawned once with exact name");
            Check(poofDelta == 1
                && Math.Abs(view.PoofXLog[poofsBefore] - posX) < 0.001f
                && Math.Abs(view.PoofYLog[poofsBefore] - posY) < 0.001f,
                callerName + ": poof VFX position matches host CenterPosition");
        }
        else
        {
            Check(poofDelta == 0 && !frame.HasVfx && frame.VfxName == null,
                callerName + ": null EffectVFX skips poof VFX");
        }

        int audioDelta = view.AudioLog.Count - audioBefore;
        if (expectChickenCluck)
        {
            Check(audioDelta == 2
                && view.AudioLog[audioBefore] == oldId + ":" + EnemyTransmogrifyWire.AudioAppearEvent
                && view.AudioLog[audioBefore + 1] == oldId + ":" + EnemyTransmogrifyWire.AudioChickenCluckEvent,
                callerName + ": chicken plays appear + cluck audio");
        }
        else
        {
            Check(audioDelta == 1
                && view.AudioLog[audioBefore] == oldId + ":" + EnemyTransmogrifyWire.AudioAppearEvent,
                callerName + ": non-chicken plays appear audio only");
        }

        MockReplica newRep;
        bool hasNew = view.Replicas.TryGetValue(newId, out newRep);
        Check(view.SwappedGuids.Count - swapsBefore == 1 && hasNew
            && newRep.Guid == chosenGuid && newRep.IsTransmogrified
            && Math.Abs(newRep.X - posX) < 0.001f && Math.Abs(newRep.Y - posY) < 0.001f,
            callerName + ": new replica swapped to host guid at host pos with IsTransmogrified=true");

        MockReplica oldRep = view.Replicas[oldId];
        Check(view.RetiredIds.Count - retiresBefore == 1 && oldRep.Retired
            && view.NativeSpawnCalls == 0 && view.NativeEraseCalls == 0,
            callerName + ": old replica retired via existing path without native Spawn/Erase");
    }

    public static int Main(string[] args)
    {
        string faultMode = "";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--fault=", StringComparison.Ordinal))
                faultMode = args[i].Substring("--fault=".Length);
        }

        EnemyTransmogrifyTracker host = new EnemyTransmogrifyTracker();
        EnemyTransmogrifyTracker client = new EnemyTransmogrifyTracker();
        MockClientView view = NewView();

        // 1. BulletStatusEffectItem -> Chicken with Poof VFX
        RunCallerCase("caller1-BulletStatusEffectItem", host, client, view,
            10, 101, ChickenGuid, "Chicken", 12.5f, 8.25f, PoofVfx, true,
            faultMode == "missing-capture" || faultMode == "wrong-guid" || faultMode == "wrong-position" ? faultMode : "");

        // 2. ChaosBulletsItem -> Snake with Poof VFX
        RunCallerCase("caller2-ChaosBulletsItem", host, client, view,
            11, 102, SnakeGuid, "Snake", -4.0f, 19.75f, PoofVfx, false, "");

        // 3. DevolverModifier -> ArrowKin with Poof VFX
        RunCallerCase("caller3-DevolverModifier", host, client, view,
            12, 103, ArrowKinGuid, "ArrowKin", 31.0f, 44.5f, PoofVfx, false, "");

        // 4. Projectile (random guid selected by host from TransmogrifyTargetGuids)
        string[] targetPool = new string[] { SnakeGuid, BulletSharkGuid, ChickenGuid };
        int hostPickedIndexA = 1; // BulletShark
        RunCallerCase("caller4a-Projectile-random-BulletShark", host, client, view,
            13, 104, targetPool[hostPickedIndexA], "BulletShark", 7.5f, -3.5f, PoofVfx, false, "");
        int hostPickedIndexB = 2; // Chicken
        RunCallerCase("caller4b-Projectile-random-Chicken", host, client, view,
            14, 105, targetPool[hostPickedIndexB], "Chicken", 9.0f, -1.25f, PoofVfx, true, "");

        // 5. TargetedAttackPlayerItem (EffectVFX == null -> no poof, still swaps + audio + IsTransmogrified)
        RunCallerCase("caller5-TargetedAttackPlayerItem-nullVfx", host, client, view,
            15, 106, ChickenGuid, "Chicken", 20.0f, 15.0f, null, true, "");

        // 6. Idempotency: duplicate event for same entity 10 must NOT replay any presentation
        int poofBeforeDup = view.PoofVfxLog.Count;
        int audioBeforeDup = view.AudioLog.Count;
        int swapBeforeDup = view.SwappedGuids.Count;
        int retireBeforeDup = view.RetiredIds.Count;
        byte[] dupPacket;
        host.TryBuildHostPacket(10, 101, ChickenGuid, "Chicken", 12.5f, 8.25f, PoofVfx, WireProtocol.Revision, out dupPacket);
        EnemyTransmogrifyFrame dupFrame;
        EnemyTransmogrifyWire.TryRead(dupPacket, WireProtocol.Revision, out dupFrame);
        EnemyTransmogrifyResult dupRes = client.ApplyClientFrame(dupFrame, view);
        Check(dupRes == EnemyTransmogrifyResult.DuplicateEntity
            && view.PoofVfxLog.Count == poofBeforeDup
            && view.AudioLog.Count == audioBeforeDup
            && view.SwappedGuids.Count == swapBeforeDup
            && view.RetiredIds.Count == retireBeforeDup,
            "idempotency: duplicate event for same entity does not replay");

        // 7. Native IsTransmogrified semantics: (!IsTransmogrified || ActorName != EnemyPrefab.ActorName)
        // Entity 101 is now Chicken (IsTransmogrified=true, ActorName="Chicken").
        // Re-transmogrifying 101 -> Chicken must be blocked; 101 -> Snake must be allowed.
        int poofBeforeSame = view.PoofVfxLog.Count;
        byte[] sameFormPacket;
        host.TryBuildHostPacket(101, 201, ChickenGuid, "Chicken", 12.5f, 8.25f, PoofVfx, WireProtocol.Revision, out sameFormPacket);
        EnemyTransmogrifyFrame sameFormFrame;
        EnemyTransmogrifyWire.TryRead(sameFormPacket, WireProtocol.Revision, out sameFormFrame);
        EnemyTransmogrifyResult sameFormRes = client.ApplyClientFrame(sameFormFrame, view);
        Check(sameFormRes == EnemyTransmogrifyResult.AlreadySameForm
            && view.PoofVfxLog.Count == poofBeforeSame,
            "isTransmogrified: same ActorName blocked when IsTransmogrified=true");

        byte[] diffFormPacket;
        host.TryBuildHostPacket(101, 202, SnakeGuid, "Snake", 12.5f, 8.25f, PoofVfx, WireProtocol.Revision, out diffFormPacket);
        EnemyTransmogrifyFrame diffFormFrame;
        EnemyTransmogrifyWire.TryRead(diffFormPacket, WireProtocol.Revision, out diffFormFrame);
        EnemyTransmogrifyResult diffFormRes = client.ApplyClientFrame(diffFormFrame, view);
        Check(diffFormRes == EnemyTransmogrifyResult.Applied
            && view.Replicas[202].Guid == SnakeGuid
            && view.Replicas[202].IsTransmogrified
            && view.Replicas[101].Retired,
            "isTransmogrified: different ActorName allowed when IsTransmogrified=true");

        // 8. Wire exact-length & malformed packet rejection
        byte[] validPkt;
        host.TryBuildHostPacket(30, 300, SnakeGuid, "Snake", 1f, 2f, PoofVfx, WireProtocol.Revision, out validPkt);
        byte[] truncated = new byte[validPkt.Length - 1];
        Array.Copy(validPkt, truncated, truncated.Length);
        byte[] oversized = new byte[validPkt.Length + 1];
        Array.Copy(validPkt, oversized, validPkt.Length);
        byte[] badRev = (byte[])validPkt.Clone(); badRev[EnemyTransmogrifyWire.RevisionOffset] = 254;
        byte[] badFlags = (byte[])validPkt.Clone(); badFlags[EnemyTransmogrifyWire.FlagsOffset] |= 0x80;
        byte[] badVfxMismatch = (byte[])validPkt.Clone(); badVfxMismatch[EnemyTransmogrifyWire.FlagsOffset] &= unchecked((byte)~EnemyTransmogrifyWire.FlagHasVfx);
        byte[] zeroSeq = (byte[])validPkt.Clone();
        zeroSeq[EnemyTransmogrifyWire.SequenceOffset] = 0;
        zeroSeq[EnemyTransmogrifyWire.SequenceOffset + 1] = 0;
        zeroSeq[EnemyTransmogrifyWire.SequenceOffset + 2] = 0;
        zeroSeq[EnemyTransmogrifyWire.SequenceOffset + 3] = 0;
        Check(!EnemyTransmogrifyWire.Validate(truncated, WireProtocol.Revision)
            && !EnemyTransmogrifyWire.Validate(oversized, WireProtocol.Revision)
            && !EnemyTransmogrifyWire.Validate(badRev, WireProtocol.Revision)
            && !EnemyTransmogrifyWire.Validate(badFlags, WireProtocol.Revision)
            && !EnemyTransmogrifyWire.Validate(badVfxMismatch, WireProtocol.Revision)
            && !EnemyTransmogrifyWire.Validate(zeroSeq, WireProtocol.Revision),
            "wire-gate: malformed/truncated/oversized/bad-rev/bad-flag/zero-seq packets rejected");

        byte[] keyed = EnemyTransmogrifyWire.Build(31, 301, true, SnakeGuid, 2f, 7f,
            "mod:poof", false, 9, WireProtocol.Revision);
        byte[] wrapped = EnvelopeCodec.Write(keyed, WireProtocol.ScopeFloor, 3, 8, Guid.NewGuid(), 2);
        byte[] compatible = EnemyTransmogrifyWire.WithoutRegisteredVfx(wrapped);
        WireEnvelope envelope;
        string why;
        Check(EnvelopeCodec.TryRead(compatible, compatible.Length, out envelope, out why)
            && envelope.Floor == 3 && envelope.InnerLength == EnemyTransmogrifyWire.HeaderSize + SnakeGuid.Length,
            "old recipient receives a complete floor envelope without extension");
        byte[] ordinary = new byte[compatible.Length - WireProtocol.EnvelopeSize];
        Buffer.BlockCopy(compatible, WireProtocol.EnvelopeSize, ordinary, 0, ordinary.Length);
        EnemyTransmogrifyFrame oldView;
        Check(EnemyTransmogrifyWire.TryRead(ordinary, WireProtocol.Revision, out oldView) && !oldView.HasVfx
            && oldView.EntityId == 31 && oldView.NewEntityId == 301 && oldView.NewGuid == SnakeGuid
            && oldView.Sequence == 9 && oldView.PosX == 2f && oldView.PosY == 7f,
            "old format keeps the same entity, position and sequence");
        EnemyTransmogrifyFrame newView;
        Check(EnemyTransmogrifyWire.TryRead(keyed, WireProtocol.Revision, out newView)
            && newView.HasVfx && newView.VfxName == "mod:poof", "capable recipient keeps registered effect");
        keyed[EnemyTransmogrifyWire.FlagsOffset] &= unchecked((byte)~EnemyTransmogrifyWire.FlagRegisteredVfx);
        Check(EnemyTransmogrifyWire.TryRead(keyed, WireProtocol.Revision, out oldView) && !oldView.HasVfx
            && oldView.NewEntityId == 301, "legacy object name is never interpreted as registry key");

        // 9. Floor reset allows entity id reuse on new floor
        client.Reset();
        Check(!client.HasApplied(10), "floor-reset: applied entity ledger cleared");

        // 10. Scope check: 0x1F is floor-scoped
        Check(WireProtocol.ScopeOf(EnemyTransmogrifyWire.Message) == WireProtocol.ScopeFloor,
            "scope: 0x1F is floor-scoped");

        Console.WriteLine("ENEMY-TRANSMOGRIFY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
