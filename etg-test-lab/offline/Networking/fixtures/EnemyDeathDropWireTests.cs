using System;
using EtgMultiplayer;

// #370 离线：0xD3 死亡附属物事实包的布局、量化与校验（真源 src/EtgMultiplayerEnemyDeathDropWire.cs）。
public static class EnemyDeathDropWireTests
{
    private const byte Revision = 146;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static EnemyDeathDropWire.Record Helmet()
    {
        EnemyDeathDropWire.Record record = new EnemyDeathDropWire.Record();
        record.id = 0xBEEF;
        record.kind = EnemyDeathDropWire.KindHelmet;
        record.index = 0;
        record.forceX = -32000;
        record.forceY = 32000;
        record.forceZ = -150;
        record.additionalHeightBoost = -3000;
        record.spawnX = -32768;
        record.spawnY = 32767;
        record.height = 60000;
        record.spin = -32000;
        record.hostFrame = 0xFFFFFFFEu;
        record.hostUtcMs = 1234567890u;
        record.nameHash = EnemyDeathDropWire.NameHash("HelmetGold");
        return record;
    }

    private static EnemyDeathDropWire.Record Debris(byte index)
    {
        EnemyDeathDropWire.Record record = new EnemyDeathDropWire.Record();
        record.id = 7;
        record.kind = EnemyDeathDropWire.KindDebris;
        record.index = index;
        record.forceX = 0;
        record.forceY = 0;
        record.spawnX = 16;
        record.spawnY = -16;
        record.height = 500;
        record.spin = 100;
        record.hostFrame = 1;
        record.hostUtcMs = 2;
        record.nameHash = EnemyDeathDropWire.NameHash("ShardPiece");
        return record;
    }

    public static int Main()
    {
        // 头/记录尺寸与容量的算术一致（容量由真源常量推出来，不在这里另抄一份）。
        Check(EnemyDeathDropWire.HeaderSize == 8, "header size");
        Check(EnemyDeathDropWire.RecordSize == 32, "record size");
        Check(EnemyDeathDropWire.MaxRecords ==
            (WireProtocol.MaxInnerPayload - EnemyDeathDropWire.HeaderSize) / EnemyDeathDropWire.RecordSize,
            "max records derives from the datagram budget");
        Check(EnemyDeathDropWire.MaxRecords >= 36, "max records is a full burst");

        // 往返：每个字段逐位相等（含负值边界）。
        EnemyDeathDropWire.Record[] one = new EnemyDeathDropWire.Record[] { Helmet() };
        byte[] packet = EnemyDeathDropWire.Build(Revision, one, 0, 1);
        Check(packet != null && packet.Length == EnemyDeathDropWire.HeaderSize + EnemyDeathDropWire.RecordSize,
            "one record packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xD3, "message id");
        Check(packet[5] == 1, "count");
        Check(packet[6] == Revision, "revision");
        Check(packet[7] == 0, "reserved byte is zero");
        Check(EnemyDeathDropWire.Valid(packet, Revision), "own packet validates");
        EnemyDeathDropWire.Record back;
        Check(EnemyDeathDropWire.TryRead(packet, 0, out back), "read back");
        Check(back.id == one[0].id, "id round trip");
        Check(back.kind == EnemyDeathDropWire.KindHelmet, "kind round trip");
        Check(back.index == one[0].index, "index round trip");
        Check(back.forceX == one[0].forceX && back.forceY == one[0].forceY
            && back.forceZ == one[0].forceZ, "force round trip");
        Check(back.spawnX == one[0].spawnX && back.spawnY == one[0].spawnY, "spawn round trip");
        Check(back.height == one[0].height && back.additionalHeightBoost == one[0].additionalHeightBoost,
            "height and signed boost round trip");
        Check(back.spin == one[0].spin, "spin round trip");
        Check(back.hostFrame == one[0].hostFrame, "frame round trip");
        Check(back.hostUtcMs == one[0].hostUtcMs, "utc round trip");
        Check(back.nameHash == one[0].nameHash, "prefab name hash round trip");

        // 多记录与起始偏移。
        EnemyDeathDropWire.Record[] many = new EnemyDeathDropWire.Record[3];
        many[0] = Debris(0);
        many[1] = Debris(1);
        many[2] = Debris(2);
        byte[] three = EnemyDeathDropWire.Build(Revision, many, 1, 2);
        Check(three != null && three.Length == EnemyDeathDropWire.HeaderSize + 2 * EnemyDeathDropWire.RecordSize,
            "start/count slice length");
        Check(three[5] == 2, "slice count");
        EnemyDeathDropWire.Record second;
        Check(EnemyDeathDropWire.TryRead(three, 0, out second) && second.index == 1, "slice first is record 1");
        EnemyDeathDropWire.Record third;
        Check(EnemyDeathDropWire.TryRead(three, 1, out third) && third.index == 2, "slice second is record 2");
        EnemyDeathDropWire.Record overflow;
        Check(!EnemyDeathDropWire.TryRead(three, 2, out overflow), "index past count is refused");
        Check(!EnemyDeathDropWire.TryRead(three, -1, out overflow), "negative index is refused");

        // 严格形状：长度、count、revision、保留字节、kind 白名单任一不符都整包拒绝。
        Check(!EnemyDeathDropWire.Valid(null, Revision), "null packet refused");
        Check(!EnemyDeathDropWire.Valid(new byte[EnemyDeathDropWire.HeaderSize - 1], Revision), "short header refused");
        byte[] truncated = new byte[packet.Length - 1];
        Array.Copy(packet, truncated, truncated.Length);
        Check(!EnemyDeathDropWire.Valid(truncated, Revision), "truncated body refused");
        byte[] padded = new byte[packet.Length + 1];
        Array.Copy(packet, padded, packet.Length);
        Check(!EnemyDeathDropWire.Valid(padded, Revision), "padded body refused");
        byte[] wrongRevision = (byte[])packet.Clone();
        wrongRevision[6] = 145;
        Check(!EnemyDeathDropWire.Valid(wrongRevision, Revision), "old revision refused");
        byte[] reserved = (byte[])packet.Clone();
        reserved[7] = 1;
        Check(!EnemyDeathDropWire.Valid(reserved, Revision), "non-zero reserved refused");
        byte[] zeroCount = (byte[])packet.Clone();
        zeroCount[5] = 0;
        Check(!EnemyDeathDropWire.Valid(zeroCount, Revision), "count zero refused");
        byte[] wrongKind = (byte[])packet.Clone();
        wrongKind[EnemyDeathDropWire.HeaderSize + 2] = 7;
        Check(!EnemyDeathDropWire.Valid(wrongKind, Revision), "unknown kind refused");
        byte[] wrongMagic = (byte[])packet.Clone();
        wrongMagic[0] = 0;
        Check(!EnemyDeathDropWire.Valid(wrongMagic, Revision), "wrong magic refused");
        byte[] wrongMessage = (byte[])packet.Clone();
        wrongMessage[4] = 0xD2;
        Check(!EnemyDeathDropWire.Valid(wrongMessage, Revision), "wrong message id refused");
        // 身份哈希缺失的记录等于「随便挑一个预制体」，整包拒绝。
        byte[] noIdentity = (byte[])packet.Clone();
        for (int i = 0; i < 4; i++) noIdentity[EnemyDeathDropWire.HeaderSize + 28 + i] = 0;
        Check(!EnemyDeathDropWire.Valid(noIdentity, Revision), "missing prefab identity refused");
        // 名字哈希：区分、稳定、空名不合法。
        Check(EnemyDeathDropWire.NameHash("HelmetGold") != EnemyDeathDropWire.NameHash("helmetgold"),
            "name hash is case sensitive");
        Check(EnemyDeathDropWire.NameHash("HelmetGold") == EnemyDeathDropWire.NameHash("HelmetGold"),
            "name hash is stable");
        Check(EnemyDeathDropWire.NameHash("") == 0u, "empty name has no identity");
        Check(EnemyDeathDropWire.NameHash(null) == 0u, "null name has no identity");
        Check(EnemyDeathDropWire.NameHash("a") != 0u, "one-char name has an identity");

        // 构造侧拒绝：空/越界/非法 kind 一律返回 null，不产出半包。
        Check(EnemyDeathDropWire.Build(Revision, null, 0, 1) == null, "null records refused");
        Check(EnemyDeathDropWire.Build(Revision, one, 0, 0) == null, "zero count refused");
        Check(EnemyDeathDropWire.Build(Revision, one, 1, 1) == null, "start past end refused");
        Check(EnemyDeathDropWire.Build(Revision, one, 0, 2) == null, "count past end refused");
        EnemyDeathDropWire.Record bad = Helmet();
        bad.kind = 7;
        Check(EnemyDeathDropWire.Build(Revision, new EnemyDeathDropWire.Record[] { bad }, 0, 1) == null,
            "illegal kind refused on build");
        EnemyDeathDropWire.Record[] full = new EnemyDeathDropWire.Record[EnemyDeathDropWire.MaxRecords];
        for (int i = 0; i < full.Length; i++) full[i] = Debris((byte)i);
        EnemyDeathDropWire.Record bone = Debris(0);
        bone.kind = EnemyDeathDropWire.KindSpawnBones;
        bone.nameHash = EnemyDeathDropWire.NameHash("DraGun_Finger_Debris");
        byte[] bonePacket = EnemyDeathDropWire.Build(Revision,
            new EnemyDeathDropWire.Record[] { bone }, 0, 1);
        Check(bonePacket != null && EnemyDeathDropWire.Valid(bonePacket, Revision),
            "dragun spawnbones record validates");
        EnemyDeathDropWire.Record boneBack;
        // TryRead 的第二参是**记录下标**，不是字节偏移。
        Check(EnemyDeathDropWire.TryRead(bonePacket, 0, out boneBack)
            && boneBack.kind == EnemyDeathDropWire.KindSpawnBones
            && boneBack.nameHash == bone.nameHash, "dragun spawnbones kind round trips");
        byte[] oldKind = (byte[])bonePacket.Clone();
        oldKind[8 + 2] = 7;
        Check(!EnemyDeathDropWire.Valid(oldKind, Revision), "kind 7 is still refused end to end");
        byte[] fullPacket = EnemyDeathDropWire.Build(Revision, full, 0, full.Length);
        Check(fullPacket != null && EnemyDeathDropWire.Valid(fullPacket, Revision), "capacity packet validates");
        Check(fullPacket.Length <= WireProtocol.MaxInnerPayload, "capacity packet fits the payload budget");
        Check(EnemyDeathDropWire.Build(Revision, full, 0, full.Length + 1) == null, "over capacity refused");

        // 量化：包围、NaN、正负对称、反量化往返误差在半步之内。
        Check(EnemyDeathDropWire.QuantizeForce(1f) == 100, "force unit scale");
        Check(EnemyDeathDropWire.QuantizeForce(-1f) == -100, "force sign");
        Check(EnemyDeathDropWire.QuantizeForce(Single.NaN) == 0, "force NaN");
        Check(EnemyDeathDropWire.QuantizeForce(1e9f) == 32000, "force high clamp");
        Check(EnemyDeathDropWire.QuantizeForce(-1e9f) == -32000, "force low clamp");
        float forceWorst = 0f;
        for (float v = -9.5f; v <= 9.5f; v += 0.137f)
        {
            float error = Math.Abs(EnemyDeathDropWire.ForceOf(EnemyDeathDropWire.QuantizeForce(v)) - v);
            if (error > forceWorst) forceWorst = error;
        }
        Check(forceWorst <= 0.0051f, "force round trip within half a step");
        Check(EnemyDeathDropWire.QuantizeSpawn(1f) == 16, "spawn unit scale");
        Check(EnemyDeathDropWire.QuantizeSpawn(1e9f) == 32000, "spawn clamp");
        float spawnWorst = 0f;
        for (float v = -9.5f; v <= 9.5f; v += 0.137f)
        {
            float error = Math.Abs(EnemyDeathDropWire.SpawnOf(EnemyDeathDropWire.QuantizeSpawn(v)) - v);
            if (error > spawnWorst) spawnWorst = error;
        }
        Check(spawnWorst <= 0.0313f, "spawn round trip within half a step");
        Check(EnemyDeathDropWire.QuantizeHeight(0.5f) == 500, "height unit scale");
        Check(EnemyDeathDropWire.QuantizeHeight(-1f) == 0, "negative height clamps to zero");
        Check(EnemyDeathDropWire.QuantizeHeight(float.MaxValue) == 60000, "height high clamp");
        Check(EnemyDeathDropWire.QuantizeHeight(Single.NaN) == 0, "height NaN");
        Check(EnemyDeathDropWire.QuantizeAdditionalHeightBoost(-3f) == -3000, "native negative boost");
        Check(EnemyDeathDropWire.QuantizeAdditionalHeightBoost(32f) == 32000, "boost high clamp");
        Check(EnemyDeathDropWire.QuantizeAdditionalHeightBoost(-32f) == -32000, "boost low clamp");
        Check(EnemyDeathDropWire.QuantizeAdditionalHeightBoost(Single.NaN) == 0, "boost NaN");
        Check(EnemyDeathDropWire.QuantizeSpin(1f) == 100, "spin unit scale");
        Check(EnemyDeathDropWire.QuantizeSpin(-1e9f) == -32000, "spin clamp");

        // kind 是互斥编号。独立改变第二条记录的构造输入和线上字节，避免两端同时放行未知值。
        Check(EnemyDeathDropWire.KindHelmet == 0, "helmet kind value");
        Check(EnemyDeathDropWire.KindDebris == 1, "debris kind value");
        Check(EnemyDeathDropWire.KindSpawnBones == 2, "dragun spawnbones kind value");
        const int offset = 5;
        int secondKind = EnemyDeathDropWire.HeaderSize + EnemyDeathDropWire.RecordSize + 2;
        byte[] framed = new byte[offset + three.Length];
        Array.Copy(three, 0, framed, offset, three.Length);
        for (int kind = 0; kind <= byte.MaxValue; kind++)
        {
            bool defined = kind <= 2;
            many[2].kind = (byte)kind;
            byte[] built = EnemyDeathDropWire.Build(Revision, many, 1, 2);
            Check((built != null) == defined, "build second kind " + kind);
            if (defined)
                Check(EnemyDeathDropWire.TryRead(built, 1, out third) && third.kind == kind,
                    "round trip second kind " + kind);

            three[secondKind] = (byte)kind;
            framed[offset + secondKind] = (byte)kind;
            Check(EnemyDeathDropWire.Valid(three, Revision) == defined, "validate second kind " + kind);
            Check(EnemyDeathDropWire.ValidRange(framed, offset, three.Length, Revision) == defined,
                "validate framed second kind " + kind);
        }

        // 有界常量与逐死亡上限一致。
        Check(EnemyDeathDropWire.PerDeathMax <= EnemyDeathDropWire.ChunkMax * 4, "per-death bound is small");
        Check(EnemyDeathDropWire.ChunkMax <= EnemyDeathDropWire.MaxRecords, "chunk fits one packet");

        Console.WriteLine("OK " + checks + " checks");
        return 0;
    }
}
