using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class CompatAttachedVfxTests
{
    private const byte Revision = 255;
    private static int passed;
    private static int failed;

    private sealed class FakePrefab
    {
        public readonly string Name;
        public FakePrefab(string name) { Name = name; }
    }

    private sealed class FakeExternalItem
    {
        public readonly ushort WireId;
        public int CallbackInvocations;
        public FakeExternalItem(ushort wireId) { WireId = wireId; }
        public void OnItemCallback() { CallbackInvocations++; }
    }

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            passed++;
        }
        else
        {
            failed++;
            Console.WriteLine("FAIL: " + name);
        }
    }

    private static CompatAttachedVfxWire.Record MakeRecord(ushort wireId, uint seq, string key,
        float ox, float oy, float oz, float rot, byte flags)
    {
        CompatAttachedVfxWire.Record r;
        r.sourceWireItemId = wireId;
        r.eventSeq = seq;
        r.effectKey = key;
        r.offsetX = ox;
        r.offsetY = oy;
        r.offsetZ = oz;
        r.rotationZ = rot;
        r.flags = flags;
        return r;
    }

    private static byte[] Clone(byte[] src)
    {
        byte[] copy = new byte[src.Length];
        Buffer.BlockCopy(src, 0, copy, 0, src.Length);
        return copy;
    }

    public static int Main()
    {
        TestWireConstantsAndRoundTrip();
        TestWireRejections();
        TestLocalResolverAndPr12Hookup();
        TestRelayDownlinkUplinkAndNoItemCallbacks();
        TestReuseExistingEffectDeduplication();
        TestReplayReentrancyNoReforward();
        TestNegativeCaptureAndSpoofedSlot();
        TestQueueOverflowAndReset();
        TestSlotReset();

        Console.WriteLine("SUMMARY: passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }

    private static void TestWireConstantsAndRoundTrip()
    {
        Check(CompatAttachedVfxWire.Message == 0x3B, "opcode is 0x3B");
        Check(CompatAttachedVfxWire.Message < 0x38 || CompatAttachedVfxWire.Message > 0x3A,
            "opcode avoids reserved 0x38-0x3A");
        Check(CompatAttachedVfxWire.HeaderSize == 8, "header size is 8");
        Check(CompatAttachedVfxWire.RecordSize == 96, "record size is 96");
        Check(CompatAttachedVfxWire.KeyMax == 64, "key max is 64");
        Check(CompatAttachedVfxWire.MaxRecords == (WireProtocol.MaxInnerPayload - 8) / 96,
            "max records fits MaxInnerPayload");
        Check(CompatAttachedVfxWire.MaxRecords == 12, "max records is 12");

        CompatAttachedVfxWire.Record[] batch = new CompatAttachedVfxWire.Record[]
        {
            MakeRecord(824, 1, "mod_a:spark_ring", 0.25f, -0.5f, 0.125f, 45.5f,
                CompatAttachedVfxWire.FlagAlreadyMiddleCenter | CompatAttachedVfxWire.FlagFlipX),
            MakeRecord(950, 2, "mod_b:shield-burst_01", -12.5f, 64f, -64f, -360f,
                CompatAttachedVfxWire.FlagUseHitbox | CompatAttachedVfxWire.FlagFlipY)
        };

        byte[] packet = CompatAttachedVfxWire.Build(2, batch, 0, 2, Revision);
        Check(packet != null && packet.Length == 8 + 2 * 96, "build two-record packet");
        Check(CompatAttachedVfxWire.Validate(packet, Revision), "validate two-record packet");

        byte ownerSlot;
        CompatAttachedVfxWire.Record[] back;
        Check(CompatAttachedVfxWire.TryRead(packet, Revision, out ownerSlot, out back), "tryread succeeds");
        Check(ownerSlot == 2 && back != null && back.Length == 2, "owner slot and count preserved");
        Check(back[0].sourceWireItemId == 824 && back[0].eventSeq == 1
            && back[0].effectKey == "mod_a:spark_ring"
            && back[0].offsetX == 0.25f && back[0].offsetY == -0.5f && back[0].offsetZ == 0.125f
            && back[0].rotationZ == 45.5f
            && back[0].flags == (CompatAttachedVfxWire.FlagAlreadyMiddleCenter | CompatAttachedVfxWire.FlagFlipX),
            "record 0 round-trip exact");
        Check(back[1].sourceWireItemId == 950 && back[1].eventSeq == 2
            && back[1].effectKey == "mod_b:shield-burst_01"
            && back[1].offsetX == -12.5f && back[1].offsetY == 64f && back[1].offsetZ == -64f
            && back[1].rotationZ == -360f
            && back[1].flags == (CompatAttachedVfxWire.FlagUseHitbox | CompatAttachedVfxWire.FlagFlipY),
            "record 1 round-trip exact");

        string maxKey = "ab:" + new string('z', 61);
        Check(maxKey.Length == 64, "max key length 64");
        byte[] maxKeyPacket = CompatAttachedVfxWire.Build(0,
            new[] { MakeRecord(65534, 99, maxKey, 0f, 0f, 0f, 360f, 0) }, 0, 1, Revision);
        Check(maxKeyPacket != null && CompatAttachedVfxWire.Validate(maxKeyPacket, Revision),
            "64-byte key and max external wireId 65534 valid");
    }

    private static void TestWireRejections()
    {
        CompatAttachedVfxWire.Record valid = MakeRecord(824, 1, "mod:vfx_one", 1f, 2f, 0f, 90f, 0);
        byte[] good = CompatAttachedVfxWire.Build(1, new[] { valid }, 0, 1, Revision);
        Check(good != null && CompatAttachedVfxWire.Validate(good, Revision), "baseline good packet valid");

        // Build-time rejections
        Check(CompatAttachedVfxWire.Build(4, new[] { valid }, 0, 1, Revision) == null, "slot > 3 rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { valid }, 0, 0, Revision) == null, "count == 0 rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(0, 1, "mod:a", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "wireId 0 rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(73, 1, "mod:a", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "vanilla wireId 73 rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(823, 1, "mod:a", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "wireId 823 below FirstExternal rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(0xFFFF, 1, "mod:a", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "wireId 0xFFFF sentinel rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 0, "mod:a", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "eventSeq 0 rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", float.NaN, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "NaN offsetX rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, float.PositiveInfinity, 0, 0, 0) }, 0, 1, Revision) == null,
            "+Infinity offsetY rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, 0, float.NegativeInfinity, 0, 0) }, 0, 1, Revision) == null,
            "-Infinity offsetZ rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 64.1f, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "offset > MaxOffset rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, -64.1f, 0, 0, 0) }, 0, 1, Revision) == null,
            "offset < -MaxOffset rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, 0, 0, float.NaN, 0) }, 0, 1, Revision) == null,
            "NaN rotation rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, 0, 0, 360.1f, 0) }, 0, 1, Revision) == null,
            "rotation > MaxRotation rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:a", 0, 0, 0, 0, 0x10) }, 0, 1, Revision) == null,
            "invalid upper flag bit rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "empty key rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "nocolon", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "key without colon rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, ":lead", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "leading colon key rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "trail:", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "trailing colon key rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "a:b:c", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "double colon key rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "mod:bad key", 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "space in key rejected");
        Check(CompatAttachedVfxWire.Build(0, new[] { MakeRecord(824, 1, "ab:" + new string('x', 62), 0, 0, 0, 0, 0) }, 0, 1, Revision) == null,
            "65-byte key rejected");

        // Wire tampering / corruption rejections
        byte[] truncated = new byte[good.Length - 1];
        Buffer.BlockCopy(good, 0, truncated, 0, truncated.Length);
        Check(!CompatAttachedVfxWire.Validate(truncated, Revision), "truncated packet rejected");

        byte[] trailing = new byte[good.Length + 1];
        Buffer.BlockCopy(good, 0, trailing, 0, good.Length);
        Check(!CompatAttachedVfxWire.Validate(trailing, Revision), "trailing byte packet rejected");

        byte[] badMagic = Clone(good); badMagic[0] ^= 0xFF;
        Check(!CompatAttachedVfxWire.Validate(badMagic, Revision), "wrong magic rejected");

        byte[] badOpcode38 = Clone(good); badOpcode38[4] = 0x38;
        Check(!CompatAttachedVfxWire.Validate(badOpcode38, Revision), "opcode 0x38 rejected");

        byte[] badRev = Clone(good); badRev[7] = (byte)(Revision - 1);
        Check(!CompatAttachedVfxWire.Validate(badRev, Revision), "wrong revision rejected");

        byte[] badSlot = Clone(good); badSlot[6] = 4;
        Check(!CompatAttachedVfxWire.Validate(badSlot, Revision), "wire slot > 3 rejected");

        byte[] badReserved = Clone(good); badReserved[CompatAttachedVfxWire.HeaderSize + 24] = 1;
        Check(!CompatAttachedVfxWire.Validate(badReserved, Revision), "non-zero reserved byte rejected");

        byte[] badTail = Clone(good); badTail[CompatAttachedVfxWire.HeaderSize + CompatAttachedVfxWire.KeyOffset + 63] = (byte)'x';
        Check(!CompatAttachedVfxWire.Validate(badTail, Revision), "non-NUL key tail rejected");

        byte[] forgedVanilla = Clone(good); forgedVanilla[CompatAttachedVfxWire.HeaderSize] = 73; forgedVanilla[CompatAttachedVfxWire.HeaderSize + 1] = 0;
        Check(!CompatAttachedVfxWire.Validate(forgedVanilla, Revision), "forged vanilla wireId in packet rejected");
    }

    private static void TestLocalResolverAndPr12Hookup()
    {
        CompatAttachedVfxLocalResolver local = new CompatAttachedVfxLocalResolver();
        FakePrefab p1 = new FakePrefab("spark");
        FakePrefab p2 = new FakePrefab("aura");

        Check(local.Register("mod_x:spark", p1), "register p1");
        Check(local.Register("mod_x:spark", p1), "idempotent re-register same prefab");
        Check(!local.Register("mod_x:spark", p2), "duplicate key different prefab rejected");
        Check(!local.Register("mod_x:spark_alias", p1), "duplicate prefab different key rejected");
        Check(!local.Register("badkey", p2), "invalid key rejected on register");
        Check(!local.Register("mod_x:null", null), "null prefab rejected on register");

        string resolvedKey;
        object resolvedPrefab;
        Check(local.TryResolveEffectKey(p1, out resolvedKey) && resolvedKey == "mod_x:spark",
            "resolve key by prefab");
        Check(local.TryResolvePrefab("mod_x:spark", out resolvedPrefab) && ReferenceEquals(resolvedPrefab, p1),
            "resolve prefab by key");

        // Pluggable PR12 delegate hookup (including zero-alloc key-bytes fallback)
        FakePrefab pr12Prefab = new FakePrefab("pr12_burst");
        int stringFallbackCalls = 0;
        local.ExternalKeyLookup = delegate(object obj) { return ReferenceEquals(obj, pr12Prefab) ? "pr12:burst" : null; };
        local.ExternalPrefabLookup = delegate(string k) { stringFallbackCalls++; return k == "pr12:burst" ? pr12Prefab : null; };
        local.ExternalKeyBytesLookup = delegate(byte[] buf, int off, int len, out string key, out object prefab)
        {
            const string expected = "pr12:burst";
            key = null;
            prefab = null;
            if (len != expected.Length) return false;
            for (int i = 0; i < len; i++)
                if (buf[off + i] != (byte)expected[i]) return false;
            key = expected;
            prefab = pr12Prefab;
            return true;
        };
        Check(local.TryResolveEffectKey(pr12Prefab, out resolvedKey) && resolvedKey == "pr12:burst",
            "external delegate resolves key");
        Check(local.TryResolvePrefab("pr12:burst", out resolvedPrefab) && ReferenceEquals(resolvedPrefab, pr12Prefab),
            "external delegate resolves prefab");
        byte[] pr12KeyBytes = System.Text.Encoding.ASCII.GetBytes("pr12:burst");
        int beforeFallbackCalls = stringFallbackCalls;
        Check(local.TryResolveKeyBytes(pr12KeyBytes, 0, pr12KeyBytes.Length, out resolvedKey, out resolvedPrefab)
            && resolvedKey == "pr12:burst" && ReferenceEquals(resolvedPrefab, pr12Prefab)
            && stringFallbackCalls == beforeFallbackCalls,
            "external key-bytes delegate resolves without string fallback");

        // CompatApi swap and restore
        CompatApi.SetAttachedVfxResolver(local);
        Check(ReferenceEquals(CompatApi.AttachedVfxResolver, local), "CompatApi swaps to custom resolver");
        CompatApi.SetAttachedVfxResolver(null);
        Check(!ReferenceEquals(CompatApi.AttachedVfxResolver, local), "CompatApi null restores default resolver");
    }

    private static void TestRelayDownlinkUplinkAndNoItemCallbacks()
    {
        CompatAttachedVfxLocalResolver clientResolver = new CompatAttachedVfxLocalResolver();
        CompatAttachedVfxLocalResolver hostResolver = new CompatAttachedVfxLocalResolver();
        CompatAttachedVfxLocalResolver peer2Resolver = new CompatAttachedVfxLocalResolver();

        FakePrefab clientPrefab = new FakePrefab("client_spark");
        FakePrefab hostPrefab = new FakePrefab("host_spark");
        FakePrefab peer2Prefab = new FakePrefab("peer2_spark");

        clientResolver.Register("ext_mod:charge_flash", clientPrefab);
        hostResolver.Register("ext_mod:charge_flash", hostPrefab);
        peer2Resolver.Register("ext_mod:charge_flash", peer2Prefab);

        CompatAttachedVfxRelay clientRelay = new CompatAttachedVfxRelay(clientResolver);
        CompatAttachedVfxRelay hostRelay = new CompatAttachedVfxRelay(hostResolver);
        CompatAttachedVfxRelay peer2Relay = new CompatAttachedVfxRelay(peer2Resolver);

        FakeExternalItem item = new FakeExternalItem(900);

        // Client (slot 1) captures external attached VFX
        bool captured = clientRelay.TryCapture(1, item.WireId, clientPrefab, 0.5f, 1.25f, 0f, 30f,
            CompatAttachedVfxWire.FlagFlipX, true);
        Check(captured && clientRelay.CapturedCount == 1 && clientRelay.QueuedCount == 1,
            "client captured registered external attached VFX");

        byte[] wirePacket;
        int recordCount;
        Check(clientRelay.TryBuildNextPacket(1, Revision, out wirePacket, out recordCount) && recordCount == 1,
            "client built wire packet");
        byte[] packetCopy = Clone(wirePacket);

        // Host receives uplink from slot 1: replays visually locally and forwards to peer 2
        List<CompatAttachedVfxPlaybackRequest> hostPlayed = new List<CompatAttachedVfxPlaybackRequest>();
        List<byte[]> forwarded = new List<byte[]>();
        bool uplinkOk = hostRelay.HandleUplink(packetCopy, Revision, 1,
            delegate(CompatAttachedVfxPlaybackRequest req) { hostPlayed.Add(req); },
            delegate(byte[] fwd) { forwarded.Add(Clone(fwd)); });
        Check(uplinkOk && hostPlayed.Count == 1 && forwarded.Count == 1,
            "host replayed uplink and forwarded once");
        Check(ReferenceEquals(hostPlayed[0].Prefab, hostPrefab)
            && hostPlayed[0].OwnerSlot == 1
            && hostPlayed[0].SourceWireItemId == 900
            && hostPlayed[0].EffectKey == "ext_mod:charge_flash"
            && hostPlayed[0].OffsetX == 0.5f && hostPlayed[0].OffsetY == 1.25f
            && hostPlayed[0].RotationZ == 30f && hostPlayed[0].FlipX && !hostPlayed[0].FlipY,
            "host playback carries only source, registered prefab, and visual params");
        Check(item.CallbackInvocations == 0, "host replay never invokes item callback");

        // Peer 2 (slot 2) receives downlink
        List<CompatAttachedVfxPlaybackRequest> peer2Played = new List<CompatAttachedVfxPlaybackRequest>();
        Check(peer2Relay.HandleDownlink(forwarded[0], Revision, 2,
            delegate(CompatAttachedVfxPlaybackRequest req) { peer2Played.Add(req); }),
            "peer2 downlink accepted");
        Check(peer2Played.Count == 1 && ReferenceEquals(peer2Played[0].Prefab, peer2Prefab),
            "peer2 replayed local prefab");
        Check(item.CallbackInvocations == 0, "peer2 replay never invokes item callback");

        // Client (slot 1) ignores its own echoed downlink
        List<CompatAttachedVfxPlaybackRequest> selfPlayed = new List<CompatAttachedVfxPlaybackRequest>();
        Check(clientRelay.HandleDownlink(forwarded[0], Revision, 1,
            delegate(CompatAttachedVfxPlaybackRequest req) { selfPlayed.Add(req); }),
            "own-slot downlink handled cleanly");
        Check(selfPlayed.Count == 0 && clientRelay.IgnoredOwnSlot == 1,
            "own-slot downlink ignored without replay");

        // Duplicate uplink does not replay or re-forward
        Check(hostRelay.HandleUplink(packetCopy, Revision, 1,
            delegate(CompatAttachedVfxPlaybackRequest req) { hostPlayed.Add(req); },
            delegate(byte[] fwd) { forwarded.Add(Clone(fwd)); }),
            "duplicate uplink handled");
        Check(hostPlayed.Count == 1 && forwarded.Count == 1 && hostRelay.SuppressedDuplicateSeq == 1,
            "duplicate uplink suppressed without re-play or re-forward");
    }

    private static void TestReuseExistingEffectDeduplication()
    {
        CompatAttachedVfxLocalResolver senderResolver = new CompatAttachedVfxLocalResolver();
        CompatAttachedVfxLocalResolver receiverResolver = new CompatAttachedVfxLocalResolver();

        FakePrefab sharedHealVfx = new FakePrefab("native_heal_vfx");
        FakePrefab customVfx = new FakePrefab("custom_vfx");

        // Case 1: Sender knows this effect reuses an existing synced channel -> capture suppressed
        senderResolver.Register("ext_mod:reused_heal", sharedHealVfx, true);
        senderResolver.Register("ext_mod:custom", customVfx, false);
        CompatAttachedVfxRelay sender = new CompatAttachedVfxRelay(senderResolver);

        Check(!sender.TryCapture(0, 825, sharedHealVfx, 0f, 0.5f, 0f, 0f, 0, true),
            "capture suppressed for effect covered by existing channel");
        Check(sender.SuppressedExistingChannel == 1 && sender.QueuedCount == 0,
            "existing-channel suppression counter incremented");

        // Case 2: Existing channel suppression scope active -> capture suppressed
        sender.BeginExistingChannelSuppression();
        Check(!sender.TryCapture(0, 825, customVfx, 0f, 0.5f, 0f, 0f, 0, true),
            "capture suppressed inside existing-channel scope");
        sender.EndExistingChannelSuppression();
        Check(sender.SuppressedExistingChannel == 2 && sender.QueuedCount == 0,
            "scope suppression counted");

        // Case 3: Sender did not mark covered, but receiver marks it covered by existing channel -> replay suppressed
        Check(sender.TryCapture(0, 825, customVfx, 0f, 0.5f, 0f, 0f, 0, true),
            "capture succeeds outside suppression");
        byte[] pkt;
        int cnt;
        Check(sender.TryBuildNextPacket(0, Revision, out pkt, out cnt) && cnt == 1, "build packet");

        receiverResolver.Register("ext_mod:custom", new FakePrefab("rx_custom"), true);
        CompatAttachedVfxRelay receiver = new CompatAttachedVfxRelay(receiverResolver);
        int played = 0;
        Check(receiver.HandleDownlink(pkt, Revision, 1,
            delegate(CompatAttachedVfxPlaybackRequest req) { played++; }),
            "downlink processed");
        Check(played == 0 && receiver.SuppressedExistingChannel == 1,
            "receiver suppresses duplicate playback when reusing existing channel");
    }

    private static void TestReplayReentrancyNoReforward()
    {
        CompatAttachedVfxLocalResolver resolver = new CompatAttachedVfxLocalResolver();
        FakePrefab prefab = new FakePrefab("reentry_vfx");
        resolver.Register("ext_mod:reentry", prefab);

        CompatAttachedVfxRelay sender = new CompatAttachedVfxRelay(resolver);
        CompatAttachedVfxRelay receiver = new CompatAttachedVfxRelay(resolver);

        Check(sender.TryCapture(1, 880, prefab, 0f, 1f, 0f, 0f, 0, true), "sender capture");
        byte[] pkt;
        int cnt;
        Check(sender.TryBuildNextPacket(1, Revision, out pkt, out cnt) && cnt == 1, "sender packet");

        bool observedIsReplaying = false;
        bool reentrantCaptureResult = true;
        int played = 0;
        Check(receiver.HandleDownlink(pkt, Revision, 2,
            delegate(CompatAttachedVfxPlaybackRequest req)
            {
                played++;
                observedIsReplaying = receiver.IsReplaying;
                // Simulate Harmony PlayEffectOnActor postfix firing during replay
                reentrantCaptureResult = receiver.TryCapture(2, 880, prefab, 0f, 1f, 0f, 0f, 0, true);
            }), "receiver downlink");

        Check(played == 1, "replayed once");
        Check(observedIsReplaying, "IsReplaying true inside replay callback");
        Check(!reentrantCaptureResult, "reentrant capture blocked during replay");
        Check(!receiver.IsReplaying, "IsReplaying reset after replay");
        Check(receiver.SuppressedReentry == 1 && receiver.QueuedCount == 0,
            "reentry suppressed and nothing queued for re-forward");

        // Also verify replayDepth resets even if replay callback throws
        CompatAttachedVfxRelay throwingReceiver = new CompatAttachedVfxRelay(resolver);
        bool caught = false;
        try
        {
            throwingReceiver.HandleDownlink(pkt, Revision, 2,
                delegate(CompatAttachedVfxPlaybackRequest req) { throw new InvalidOperationException("boom"); });
        }
        catch (InvalidOperationException)
        {
            caught = true;
        }
        Check(caught && !throwingReceiver.IsReplaying, "replayDepth restored in finally after exception");
    }

    private static void TestNegativeCaptureAndSpoofedSlot()
    {
        CompatAttachedVfxLocalResolver resolver = new CompatAttachedVfxLocalResolver();
        FakePrefab registered = new FakePrefab("reg");
        FakePrefab unregistered = new FakePrefab("unreg");
        resolver.Register("ext_mod:reg", registered);

        CompatAttachedVfxRelay relay = new CompatAttachedVfxRelay(resolver);

        Check(!relay.TryCapture(0, 824, registered, 0, 0, 0, 0, 0, false) && relay.RejectedNotAttached == 1,
            "non-attached rejected");
        Check(!relay.TryCapture(0, 73, registered, 0, 0, 0, 0, 0, true) && relay.RejectedInvalidSource == 1,
            "vanilla source item rejected");
        Check(!relay.TryCapture(4, 824, registered, 0, 0, 0, 0, 0, true) && relay.RejectedInvalidSource == 2,
            "invalid owner slot rejected");
        Check(!relay.TryCapture(0, 824, unregistered, 0, 0, 0, 0, 0, true) && relay.RejectedUnregistered == 1,
            "unregistered prefab rejected");
        Check(!relay.TryCapture(0, 824, registered, float.NaN, 0, 0, 0, 0, true) && relay.RejectedInvalidParams == 1,
            "NaN offset rejected on capture");
        Check(!relay.TryCapture(0, 824, registered, 100f, 0, 0, 0, 0, true) && relay.RejectedInvalidParams == 2,
            "out-of-bounds offset rejected on capture");

        // Spoofed sender slot on uplink
        byte[] pkt = CompatAttachedVfxWire.Build(2,
            new[] { MakeRecord(824, 1, "ext_mod:reg", 0, 0, 0, 0, 0) }, 0, 1, Revision);
        int played = 0;
        int forwarded = 0;
        Check(!relay.HandleUplink(pkt, Revision, 1,
            delegate(CompatAttachedVfxPlaybackRequest req) { played++; },
            delegate(byte[] fwd) { forwarded++; }),
            "spoofed uplink slot rejected");
        Check(played == 0 && forwarded == 0 && relay.RejectedSpoofedSlot == 1,
            "spoofed uplink neither replayed nor forwarded");

        // Unregistered effect key on receiver
        byte[] unknownKeyPkt = CompatAttachedVfxWire.Build(1,
            new[] { MakeRecord(824, 5, "ext_mod:not_registered", 0, 0, 0, 0, 0) }, 0, 1, Revision);
        Check(relay.HandleDownlink(unknownKeyPkt, Revision, 0,
            delegate(CompatAttachedVfxPlaybackRequest req) { played++; }),
            "valid wire with unknown key handled safely");
        Check(played == 0 && relay.RejectedUnregistered == 2,
            "unknown effect key not replayed and counted as unregistered");
    }

    private static void TestQueueOverflowAndReset()
    {
        CompatAttachedVfxLocalResolver resolver = new CompatAttachedVfxLocalResolver();
        FakePrefab prefab = new FakePrefab("burst");
        resolver.Register("ext_mod:burst", prefab);
        CompatAttachedVfxRelay relay = new CompatAttachedVfxRelay(resolver);

        for (int i = 0; i < CompatAttachedVfxRelay.QueueLimit + 3; i++)
            Check(relay.TryCapture(0, 824, prefab, 0, 0, 0, 0, 0, true), "capture #" + i);
        Check(relay.QueuedCount == CompatAttachedVfxRelay.QueueLimit && relay.QueueDropped == 3,
            "queue capped at QueueLimit with oldest dropped");

        relay.ResetSession();
        Check(relay.QueuedCount == 0 && !relay.IsReplaying && !relay.IsExistingChannelSuppressed,
            "ResetSession clears queue and state");
    }

    private static void TestSlotReset()
    {
        CompatAttachedVfxLocalResolver resolver = new CompatAttachedVfxLocalResolver();
        FakePrefab prefab = new FakePrefab("reset-slot");
        resolver.Register("ext_mod:reset_slot", prefab);
        CompatAttachedVfxRelay relay = new CompatAttachedVfxRelay(resolver);

        byte[] p1Seq50 = CompatAttachedVfxWire.Build(1,
            new[] { MakeRecord(824, 50, "ext_mod:reset_slot", 0, 0, 0, 0, 0) }, 0, 1, Revision);
        byte[] p2Seq50 = CompatAttachedVfxWire.Build(2,
            new[] { MakeRecord(824, 50, "ext_mod:reset_slot", 0, 0, 0, 0, 0) }, 0, 1, Revision);
        byte[] p1Seq1 = CompatAttachedVfxWire.Build(1,
            new[] { MakeRecord(824, 1, "ext_mod:reset_slot", 0, 0, 0, 0, 0) }, 0, 1, Revision);
        byte[] p2Seq1 = CompatAttachedVfxWire.Build(2,
            new[] { MakeRecord(824, 1, "ext_mod:reset_slot", 0, 0, 0, 0, 0) }, 0, 1, Revision);

        int played = 0;
        relay.HandleDownlink(p1Seq50, Revision, 0, delegate(CompatAttachedVfxPlaybackRequest req) { played++; });
        relay.HandleDownlink(p2Seq50, Revision, 0, delegate(CompatAttachedVfxPlaybackRequest req) { played++; });
        Check(played == 2, "initial slot 1 and slot 2 seq 50 replay");

        relay.HandleDownlink(p1Seq1, Revision, 0, delegate(CompatAttachedVfxPlaybackRequest req) { played++; });
        Check(played == 2, "stale seq 1 on slot 1 dropped before ResetSlot");

        relay.ResetSlot(1);
        relay.HandleDownlink(p1Seq1, Revision, 0, delegate(CompatAttachedVfxPlaybackRequest req) { played++; });
        relay.HandleDownlink(p2Seq1, Revision, 0, delegate(CompatAttachedVfxPlaybackRequest req) { played++; });
        Check(played == 3, "ResetSlot(1) resets slot 1 dedup while keeping slot 2 dedup intact");
    }
}
