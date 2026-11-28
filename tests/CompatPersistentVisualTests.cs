using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

internal static class CompatPersistentVisualTests
{
    private const byte WireRev = 255;
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string name)
    {
        ++checks;
        if (!condition)
        {
            ++failures;
            Console.WriteLine("FAIL " + name);
        }
    }

    private sealed class DummyAsset
    {
        public readonly string Tag;
        public DummyAsset(string tag) { Tag = tag; }
    }

    private sealed class CustomPr12Resolver : ICompatVisualAssetResolver
    {
        private readonly string key;
        private readonly object asset;
        public int ResolveCalls;

        public CustomPr12Resolver(string key, object asset)
        {
            this.key = key;
            this.asset = asset;
        }

        public bool TryResolve(string k, out object a)
        {
            ResolveCalls++;
            if (string.Equals(k, key, StringComparison.Ordinal))
            {
                a = asset;
                return true;
            }
            a = null;
            return false;
        }

        public bool TryGetKey(object a, out string k)
        {
            if (ReferenceEquals(a, asset)) { k = key; return true; }
            k = null;
            return false;
        }
    }

    private sealed class SpyVisualHost : ICompatPersistentVisualHost
    {
        public readonly Dictionary<ulong, CompatPersistentVisualRecord> Visuals = new Dictionary<ulong, CompatPersistentVisualRecord>();
        public readonly Dictionary<ulong, object> Assets = new Dictionary<ulong, object>();
        public int AttachCalls;
        public int UpdateCalls;
        public int DetachCalls;
        public int ClearSlotCalls;
        public int ClearAllCalls;

        // Pure-visual invariants: must remain strictly 0 across all operations.
        public int BuffAppliedCount = 0;
        public int StatModifiedCount = 0;
        public int ItemCallbackCount = 0;
        public int OneShotVfxReplayedCount = 0;

        // Optional reentrancy attack hook: attempts to re-emit local attach/detach during replay.
        public CompatPersistentVisualController ReentrancyTarget;
        public bool ReentrancyAttachReturnedTrue;
        public bool ReentrancyDetachReturnedTrue;
        public bool ObservedIsReplayingDuringAttach;
        public bool ObservedIsReplayingDuringDetach;

        private static ulong Key(byte slot, uint id) { return ((ulong)slot << 32) | id; }

        public bool AttachOrUpdateVisual(byte slot, uint instanceId, object localAsset, ref CompatPersistentVisualRecord record)
        {
            ulong k = Key(slot, instanceId);
            if (Visuals.ContainsKey(k)) UpdateCalls++;
            else AttachCalls++;
            Visuals[k] = record;
            Assets[k] = localAsset;

            if (ReentrancyTarget != null)
            {
                ObservedIsReplayingDuringAttach = ReentrancyTarget.IsReplaying;
                CompatPersistentVisualRecord echo = record;
                echo.Slot = 1;
                echo.InstanceId = 9999u;
                byte[] pkt;
                if (ReentrancyTarget.TryLocalAttach(ref echo, WireRev, out pkt))
                    ReentrancyAttachReturnedTrue = true;
            }
            return true;
        }

        public void DetachVisual(byte slot, uint instanceId)
        {
            DetachCalls++;
            ulong k = Key(slot, instanceId);
            Visuals.Remove(k);
            Assets.Remove(k);

            if (ReentrancyTarget != null)
            {
                ObservedIsReplayingDuringDetach = ReentrancyTarget.IsReplaying;
                byte[] pkt;
                if (ReentrancyTarget.TryLocalDetach(1, 9999u, WireRev, out pkt))
                    ReentrancyDetachReturnedTrue = true;
            }
        }

        public void ClearSlotVisuals(byte slot)
        {
            ClearSlotCalls++;
            List<ulong> remove = new List<ulong>();
            foreach (ulong k in Visuals.Keys)
                if ((byte)(k >> 32) == slot) remove.Add(k);
            for (int i = 0; i < remove.Count; ++i)
            {
                Visuals.Remove(remove[i]);
                Assets.Remove(remove[i]);
            }
        }

        public void ClearAllVisuals()
        {
            ClearAllCalls++;
            Visuals.Clear();
            Assets.Clear();
        }
    }

    private static CompatPersistentVisualRecord MakeRecord(byte slot, uint instanceId, string key)
    {
        CompatPersistentVisualRecord rec = new CompatPersistentVisualRecord();
        rec.Slot = slot;
        rec.Flags = (byte)(CompatPersistentVisualWire.FlagVisible | CompatPersistentVisualWire.FlagAttachToBody);
        rec.InstanceId = instanceId;
        rec.OffsetX = 0.25f;
        rec.OffsetY = 0.5f;
        rec.OffsetZ = -0.1f;
        rec.ScaleX = 1.25f;
        rec.ScaleY = 1.25f;
        rec.ScaleZ = 1.0f;
        rec.ColorR = 255;
        rec.ColorG = 210;
        rec.ColorB = 80;
        rec.ColorA = 200;
        rec.SortingOrder = 12;
        rec.AssetKey = key;
        return rec;
    }

    private static void WriteSingle(byte[] buf, int offset, float val)
    {
        byte[] b = BitConverter.GetBytes(val);
        buf[offset] = b[0];
        buf[offset + 1] = b[1];
        buf[offset + 2] = b[2];
        buf[offset + 3] = b[3];
    }

    private static void WriteUInt32(byte[] buf, int offset, uint val)
    {
        buf[offset] = (byte)(val & 0xFFu);
        buf[offset + 1] = (byte)((val >> 8) & 0xFFu);
        buf[offset + 2] = (byte)((val >> 16) & 0xFFu);
        buf[offset + 3] = (byte)((val >> 24) & 0xFFu);
    }

    private static int Main()
    {
        // 1. Registry & PR12 pluggable resolver seam
        CompatApi.SetVisualAssetResolver(null);
        CompatApi.DefaultVisualAssets.Clear();

        DummyAsset auraHoly = new DummyAsset("holy_ring");
        DummyAsset auraFire = new DummyAsset("fire_orbit");
        DummyAsset auraIce = new DummyAsset("ice_halo");
        DummyAsset auraOther = new DummyAsset("other");

        Check(CompatApi.RegisterPersistentVisualAsset("mod.aura:holy_ring", auraHoly), "reg-holy");
        Check(CompatApi.RegisterPersistentVisualAsset("mod.aura:holy_ring", auraHoly), "reg-idempotent");
        Check(!CompatApi.RegisterPersistentVisualAsset("mod.aura:holy_ring", auraOther), "reject-rebind-key");
        Check(!CompatApi.RegisterPersistentVisualAsset("mod.aura:alias_holy", auraHoly), "reject-rebind-asset");
        Check(CompatApi.RegisterPersistentVisualAsset("mod.aura:fire_orbit", auraFire), "reg-fire");
        Check(CompatApi.RegisterPersistentVisualAsset("mod.aura:ice_halo", auraIce), "reg-ice");

        object resolved;
        string resolvedKey;
        Check(CompatApi.TryResolvePersistentVisualAsset("mod.aura:holy_ring", out resolved) && ReferenceEquals(resolved, auraHoly), "resolve-local-key");
        Check(CompatApi.TryGetPersistentVisualAssetKey(auraHoly, out resolvedKey) && resolvedKey == "mod.aura:holy_ring", "reverse-lookup-key");
        Check(!CompatApi.TryResolvePersistentVisualAsset("mod.aura:unregistered", out resolved) && resolved == null, "reject-unregistered-resolve");

        // Pluggable PR12 resolver seam
        DummyAsset pr12Asset = new DummyAsset("pr12_managed");
        CustomPr12Resolver pr12 = new CustomPr12Resolver("pr12.vfx:halo_v1", pr12Asset);
        CompatApi.SetVisualAssetResolver(pr12);
        Check(CompatApi.TryResolvePersistentVisualAsset("pr12.vfx:halo_v1", out resolved) && ReferenceEquals(resolved, pr12Asset) && pr12.ResolveCalls == 1, "pr12-resolver-plug");
        Check(!CompatApi.TryResolvePersistentVisualAsset("mod.aura:holy_ring", out resolved), "pr12-resolver-isolated");
        CompatApi.SetVisualAssetResolver(null);
        Check(CompatApi.TryResolvePersistentVisualAsset("mod.aura:holy_ring", out resolved) && ReferenceEquals(resolved, auraHoly), "pr12-resolver-restore");

        // Path & type-name injection rejection at registry
        string[] badKeys = new string[] {
            null, "", "a", "a:", ":b", "a:b:c",
            "../evil:aura", "mod:../aura", "Assets/Prefabs/Aura.prefab",
            "C:\\Windows\\System32\\evil.dll", "mod:a/b", "mod:a\\b",
            "System.Diagnostics.Process, System", "mod:a b", "mod:a+b",
            "mod:a;b", "mod:a[0]", "mod:a`1", "mod:non_ascii_\u00e9",
            "a:" + new string('z', 127)
        };
        for (int i = 0; i < badKeys.Length; ++i)
        {
            Check(!CompatApi.RegisterPersistentVisualAsset(badKeys[i], auraOther), "reject-bad-key-" + i);
        }

        // 2. Positive flow: Host attach -> idempotent update -> Client uplink relay -> Detach
        SpyVisualHost hostSpy = new SpyVisualHost();
        SpyVisualHost client1Spy = new SpyVisualHost();
        SpyVisualHost client2Spy = new SpyVisualHost();

        CompatPersistentVisualController hostCtrl = new CompatPersistentVisualController(CompatApi.DefaultVisualAssets, hostSpy);
        CompatPersistentVisualController client1Ctrl = new CompatPersistentVisualController(CompatApi.DefaultVisualAssets, client1Spy);
        CompatPersistentVisualController client2Ctrl = new CompatPersistentVisualController(CompatApi.DefaultVisualAssets, client2Spy);

        // Host attaches aura #101 (holy_ring)
        CompatPersistentVisualRecord hostAura1 = MakeRecord(0, 101u, "mod.aura:holy_ring");
        byte[] pktAttach1;
        Check(hostCtrl.TryLocalAttach(ref hostAura1, WireRev, out pktAttach1) && pktAttach1 != null, "host-local-attach-1");
        Check(pktAttach1 != null && pktAttach1.Length > 4 && pktAttach1[4] == CompatPersistentVisualWire.Message && pktAttach1[4] == 0x3E, "temp-opcode-0x3E");
        Check(CompatPersistentVisualWire.Valid(pktAttach1, WireRev), "attach-1-valid");
        Check(hostCtrl.ActiveCount == 1, "host-active-1");

        // Client 1 receives host attach
        Check(client1Ctrl.ApplyFromHost(pktAttach1, 1, WireRev), "client1-apply-attach-1");
        Check(client1Spy.Visuals.Count == 1 && client1Spy.AttachCalls == 1 && client1Spy.UpdateCalls == 0, "client1-visual-attached");
        CompatPersistentVisualRecord c1View;
        Check(client1Ctrl.TryGetActive(0, 101u, out c1View) && c1View.AssetKey == "mod.aura:holy_ring" && c1View.SortingOrder == 12, "client1-view-fields");
        object c1Asset;
        Check(client1Spy.Assets.TryGetValue(101u, out c1Asset) && ReferenceEquals(c1Asset, auraHoly), "client1-resolved-local-asset");

        // Idempotent update on same (slot=0, instance=101)
        hostAura1.OffsetY = 0.9f;
        hostAura1.SortingOrder = 20;
        byte[] pktUpdate1;
        Check(hostCtrl.TryLocalAttach(ref hostAura1, WireRev, out pktUpdate1) && pktUpdate1 != null, "host-idempotent-update");
        Check(hostCtrl.ActiveCount == 1, "host-active-still-1");
        Check(client1Ctrl.ApplyFromHost(pktUpdate1, 1, WireRev), "client1-apply-update");
        Check(client1Spy.Visuals.Count == 1 && client1Spy.AttachCalls == 1 && client1Spy.UpdateCalls == 1, "client1-updated-in-place");
        Check(client1Ctrl.TryGetActive(0, 101u, out c1View) && Math.Abs(c1View.OffsetY - 0.9f) < 0.001f && c1View.SortingOrder == 20, "client1-updated-fields");

        // Host attaches aura #102 (fire_orbit), then detaches it before client2 joins
        CompatPersistentVisualRecord hostAura2 = MakeRecord(0, 102u, "mod.aura:fire_orbit");
        byte[] pktAttach2;
        Check(hostCtrl.TryLocalAttach(ref hostAura2, WireRev, out pktAttach2), "host-attach-2");
        Check(client1Ctrl.ApplyFromHost(pktAttach2, 1, WireRev), "client1-apply-attach-2");
        Check(client1Spy.Visuals.Count == 2, "client1-two-visuals");

        byte[] pktDetach2;
        Check(hostCtrl.TryLocalDetach(0, 102u, WireRev, out pktDetach2) && pktDetach2 != null, "host-detach-2");
        Check(CompatPersistentVisualWire.Valid(pktDetach2, WireRev), "detach-2-valid");
        Check(client1Ctrl.ApplyFromHost(pktDetach2, 1, WireRev), "client1-apply-detach-2");
        Check(client1Spy.Visuals.Count == 1 && client1Spy.DetachCalls == 1 && !client1Spy.Visuals.ContainsKey(102u), "client1-detached-2");

        // Client 1 attaches its own aura #201 (ice_halo) -> uplink to host -> host relays
        CompatPersistentVisualRecord c1Aura = MakeRecord(1, 201u, "mod.aura:ice_halo");
        byte[] pktC1Attach;
        Check(client1Ctrl.TryLocalAttach(ref c1Aura, WireRev, out pktC1Attach), "client1-local-attach");
        bool shouldRelay;
        Check(hostCtrl.HandleHostUplink(pktC1Attach, 1, WireRev, out shouldRelay) && shouldRelay, "host-accept-client1-uplink");
        object hAsset;
        Check(hostSpy.Visuals.Count == 1 && hostSpy.Assets.TryGetValue(((ulong)1 << 32) | 201u, out hAsset) && ReferenceEquals(hAsset, auraIce), "host-sees-client1-aura");
        Check(hostCtrl.ActiveCount == 2, "host-tracks-slot0-and-slot1");

        // 3. Reconnect / late-join full snapshot: ONLY active visuals restored, detached #102 NOT restored!
        byte[] snapshot = hostCtrl.BuildSnapshotPacket(WireRev);
        Check(snapshot != null && CompatPersistentVisualWire.Valid(snapshot, WireRev), "snapshot-valid");
        Check(client2Ctrl.ApplyFromHost(snapshot, 2, WireRev), "client2-apply-snapshot");
        Check(client2Spy.Visuals.Count == 2, "client2-restored-exactly-2-active");
        Check(client2Spy.Visuals.ContainsKey(101u), "client2-has-active-host-101");
        Check(!client2Spy.Visuals.ContainsKey(102u), "client2-does-not-restore-detached-102");
        Check(client2Spy.Visuals.ContainsKey(((ulong)1 << 32) | 201u), "client2-has-active-client1-201");

        // Reconnect reconciliation: host detaches #101, new snapshot removes stale #101 from client2
        byte[] pktDetach1;
        Check(hostCtrl.TryLocalDetach(0, 101u, WireRev, out pktDetach1), "host-detach-1");
        byte[] snapshot2 = hostCtrl.BuildSnapshotPacket(WireRev);
        Check(client2Ctrl.ApplyFromHost(snapshot2, 2, WireRev), "client2-apply-snapshot-2");
        Check(client2Spy.Visuals.Count == 1 && !client2Spy.Visuals.ContainsKey(101u) && client2Spy.Visuals.ContainsKey(((ulong)1 << 32) | 201u), "client2-reconciled-stale-101");

        // Pure-visual zero-buff / zero-callback / zero-oneshot invariant
        Check(hostSpy.BuffAppliedCount == 0 && hostSpy.StatModifiedCount == 0 && hostSpy.ItemCallbackCount == 0 && hostSpy.OneShotVfxReplayedCount == 0, "host-pure-visual-invariant");
        Check(client1Spy.BuffAppliedCount == 0 && client1Spy.StatModifiedCount == 0 && client1Spy.ItemCallbackCount == 0 && client1Spy.OneShotVfxReplayedCount == 0, "client1-pure-visual-invariant");
        Check(client2Spy.BuffAppliedCount == 0 && client2Spy.StatModifiedCount == 0 && client2Spy.ItemCallbackCount == 0 && client2Spy.OneShotVfxReplayedCount == 0, "client2-pure-visual-invariant");

        // 4. Seat leave cleanup & floor transition cleanup
        // Re-attach host #103 so host has slot 0 (#103) and slot 1 (#201)
        CompatPersistentVisualRecord hostAura3 = MakeRecord(0, 103u, "mod.aura:holy_ring");
        byte[] pktAttach3;
        Check(hostCtrl.TryLocalAttach(ref hostAura3, WireRev, out pktAttach3), "host-attach-3");
        Check(hostCtrl.ActiveCount == 2, "host-active-before-slot-clear");
        hostCtrl.ClearSlot(1);
        Check(hostCtrl.ActiveCount == 1 && hostSpy.Visuals.Count == 0, "slot-1-cleared-slot-0-preserved");
        CompatPersistentVisualRecord stillHost;
        Check(hostCtrl.TryGetActive(0, 103u, out stillHost), "slot-0-intact-after-slot-1-clear");

        // Floor transition clears everything
        hostCtrl.ClearAll();
        Check(hostCtrl.ActiveCount == 0 && hostSpy.Visuals.Count == 0, "floor-clear-all-host");
        byte[] emptySnap = hostCtrl.BuildSnapshotPacket(WireRev);
        Check(emptySnap != null && emptySnap.Length > 12 && CompatPersistentVisualWire.Valid(emptySnap, WireRev) && emptySnap[12] == 0, "empty-snapshot-valid");
        Check(client2Ctrl.ApplyFromHost(emptySnap, 2, WireRev) && client2Spy.Visuals.Count == 0, "empty-snapshot-clears-client2");

        // 5. Negative controls: unregistered key, spoofed uplink, client-forged snapshot, stale seq, self-slot
        CompatPersistentVisualRecord unregRec = MakeRecord(1, 301u, "mod.aura:not_installed");
        byte[] dummyOut;
        Check(!client1Ctrl.TryLocalAttach(ref unregRec, WireRev, out dummyOut), "reject-local-unregistered");
        byte[] forgedUnregPkt = CompatPersistentVisualWire.EncodeAttach(ref unregRec, 900u, WireRev);
        Check(forgedUnregPkt != null && CompatPersistentVisualWire.Valid(forgedUnregPkt, WireRev), "forged-unreg-wire-wellformed");
        Check(!hostCtrl.HandleHostUplink(forgedUnregPkt, 1, WireRev, out shouldRelay) && !shouldRelay && hostCtrl.ActiveCount == 0, "host-reject-unregistered-key");
        Check(!client2Ctrl.ApplyFromHost(forgedUnregPkt, 2, WireRev) && client2Spy.Visuals.Count == 0, "client-reject-unregistered-key");

        // Spoofed slot uplink: slot 1 tries to claim slot 0 (host) or slot 2
        CompatPersistentVisualRecord spoofHost = MakeRecord(0, 401u, "mod.aura:holy_ring");
        byte[] spoofHostPkt = CompatPersistentVisualWire.EncodeAttach(ref spoofHost, 901u, WireRev);
        Check(!hostCtrl.HandleHostUplink(spoofHostPkt, 1, WireRev, out shouldRelay) && !shouldRelay, "reject-spoofed-host-slot");
        Check(!hostCtrl.HandleHostUplink(spoofHostPkt, 0, WireRev, out shouldRelay) && !shouldRelay, "reject-uplink-expected-slot-0");
        Check(!hostCtrl.HandleHostUplink(spoofHostPkt, 4, WireRev, out shouldRelay) && !shouldRelay, "reject-uplink-expected-slot-4");

        // Client forged snapshot uplink
        Check(!hostCtrl.HandleHostUplink(snapshot, 1, WireRev, out shouldRelay) && !shouldRelay, "reject-client-forged-snapshot");

        // Self-slot echo ignored on client
        CompatPersistentVisualRecord selfRec = MakeRecord(2, 501u, "mod.aura:holy_ring");
        byte[] selfPkt = CompatPersistentVisualWire.EncodeAttach(ref selfRec, 902u, WireRev);
        Check(!client2Ctrl.ApplyFromHost(selfPkt, 2, WireRev) && client2Spy.Visuals.Count == 0, "ignore-self-slot-echo");

        // Stale sequence rejected
        CompatPersistentVisualRecord seqRec = MakeRecord(0, 601u, "mod.aura:holy_ring");
        byte[] seq10 = CompatPersistentVisualWire.EncodeAttach(ref seqRec, 10u, WireRev);
        byte[] seq9 = CompatPersistentVisualWire.EncodeAttach(ref seqRec, 9u, WireRev);
        byte[] seq10Dup = CompatPersistentVisualWire.EncodeAttach(ref seqRec, 10u, WireRev);
        Check(client2Ctrl.ApplyFromHost(seq10, 2, WireRev), "accept-seq-10");
        Check(!client2Ctrl.ApplyFromHost(seq9, 2, WireRev), "reject-stale-seq-9");
        Check(!client2Ctrl.ApplyFromHost(seq10Dup, 2, WireRev), "reject-dup-seq-10");

        // 6. Wire corruption, truncation, NaN/Infinity, out-of-bounds, unknown flags, path injection in raw bytes
        Check(!CompatPersistentVisualWire.Valid(null, WireRev), "reject-null-pkt");
        Check(!CompatPersistentVisualWire.Valid(new byte[4], WireRev), "reject-short-header");

        byte[] samplePkt = pktAttach1 != null ? pktAttach1 : new byte[CompatPersistentVisualWire.HeaderSize + CompatPersistentVisualWire.EntryFixedSize + 16];

        byte[] badMagic = (byte[])samplePkt.Clone();
        badMagic[0] ^= 0xFF;
        Check(!CompatPersistentVisualWire.Valid(badMagic, WireRev), "reject-bad-magic");

        byte[] badRev = (byte[])samplePkt.Clone();
        badRev[6] = 254;
        Check(!CompatPersistentVisualWire.Valid(badRev, WireRev), "reject-bad-revision");

        byte[] badKind = (byte[])samplePkt.Clone();
        badKind[7] = 9;
        Check(!CompatPersistentVisualWire.Valid(badKind, WireRev), "reject-bad-kind");

        byte[] badFlags = (byte[])samplePkt.Clone();
        badFlags[CompatPersistentVisualWire.HeaderSize + 1] |= 0x10; // unknown / non-persistent flag bit
        Check(!CompatPersistentVisualWire.Valid(badFlags, WireRev), "reject-unknown-flag-bit");

        byte[] badReserved = (byte[])samplePkt.Clone();
        badReserved[CompatPersistentVisualWire.HeaderSize + 3] = 1;
        Check(!CompatPersistentVisualWire.Valid(badReserved, WireRev), "reject-nonzero-reserved");

        byte[] zeroId = (byte[])samplePkt.Clone();
        WriteUInt32(zeroId, CompatPersistentVisualWire.HeaderSize + 4, 0u);
        Check(!CompatPersistentVisualWire.Valid(zeroId, WireRev), "reject-zero-instance-id");

        byte[] headerSlotMismatch = (byte[])samplePkt.Clone();
        headerSlotMismatch[5] = 2; // header slot 2 != entry slot 0
        Check(!CompatPersistentVisualWire.Valid(headerSlotMismatch, WireRev), "reject-header-entry-slot-mismatch");

        byte[] truncated = new byte[samplePkt.Length - 1];
        Array.Copy(samplePkt, truncated, truncated.Length);
        Check(!CompatPersistentVisualWire.Valid(truncated, WireRev), "reject-truncated-attach");

        byte[] trailing = new byte[samplePkt.Length + 1];
        Array.Copy(samplePkt, trailing, samplePkt.Length);
        Check(!CompatPersistentVisualWire.Valid(trailing, WireRev), "reject-trailing-garbage");

        // NaN / +Inf / -Inf / out-of-range offset & scale
        byte[] nanOffset = (byte[])samplePkt.Clone();
        WriteSingle(nanOffset, CompatPersistentVisualWire.HeaderSize + 8, float.NaN);
        Check(!CompatPersistentVisualWire.Valid(nanOffset, WireRev), "reject-nan-offset");

        byte[] infOffset = (byte[])samplePkt.Clone();
        WriteSingle(infOffset, CompatPersistentVisualWire.HeaderSize + 12, float.PositiveInfinity);
        Check(!CompatPersistentVisualWire.Valid(infOffset, WireRev), "reject-pos-inf-offset");

        byte[] negInfScale = (byte[])samplePkt.Clone();
        WriteSingle(negInfScale, CompatPersistentVisualWire.HeaderSize + 20, float.NegativeInfinity);
        Check(!CompatPersistentVisualWire.Valid(negInfScale, WireRev), "reject-neg-inf-scale");

        byte[] hugeOffset = (byte[])samplePkt.Clone();
        WriteSingle(hugeOffset, CompatPersistentVisualWire.HeaderSize + 8, 999f);
        Check(!CompatPersistentVisualWire.Valid(hugeOffset, WireRev), "reject-oob-offset");

        byte[] zeroScale = (byte[])samplePkt.Clone();
        WriteSingle(zeroScale, CompatPersistentVisualWire.HeaderSize + 24, 0f);
        Check(!CompatPersistentVisualWire.Valid(zeroScale, WireRev), "reject-zero-scale");

        // Raw wire path/type-name injection (overwrite key bytes in valid packet)
        byte[] pathInject = (byte[])samplePkt.Clone();
        pathInject[CompatPersistentVisualWire.HeaderSize + CompatPersistentVisualWire.EntryFixedSize + 2] = (byte)'/';
        Check(!CompatPersistentVisualWire.Valid(pathInject, WireRev), "reject-wire-slash-injection");

        byte[] dotDotInject = (byte[])samplePkt.Clone();
        int keyStart = CompatPersistentVisualWire.HeaderSize + CompatPersistentVisualWire.EntryFixedSize;
        dotDotInject[keyStart] = (byte)'.';
        dotDotInject[keyStart + 1] = (byte)'.';
        Check(!CompatPersistentVisualWire.Valid(dotDotInject, WireRev), "reject-wire-dotdot-injection");

        // 7. Replay reentrancy guard blocks secondary forwarding during Attach & Detach replay
        SpyVisualHost guardSpy = new SpyVisualHost();
        CompatPersistentVisualController guardCtrl = new CompatPersistentVisualController(CompatApi.DefaultVisualAssets, guardSpy);
        guardSpy.ReentrancyTarget = guardCtrl;

        CompatPersistentVisualRecord gRec = MakeRecord(0, 701u, "mod.aura:holy_ring");
        byte[] gAttach = CompatPersistentVisualWire.EncodeAttach(ref gRec, 1u, WireRev);
        byte[] gDetach = CompatPersistentVisualWire.EncodeDetach(0, 701u, 2u, WireRev);
        Check(guardCtrl.ApplyFromHost(gAttach, 1, WireRev), "guard-apply-attach");
        Check(guardCtrl.ApplyFromHost(gDetach, 1, WireRev), "guard-apply-detach");
        Check(guardSpy.ObservedIsReplayingDuringAttach && guardSpy.ObservedIsReplayingDuringDetach, "guard-observed-replaying-true");
        Check(!guardSpy.ReentrancyAttachReturnedTrue && !guardSpy.ReentrancyDetachReturnedTrue, "guard-blocked-secondary-forwarding");
        Check(guardCtrl.ReplayGuardBlockedCount == 2 && !guardCtrl.IsReplaying, "guard-count-2-and-balanced");

        // 8. Per-slot capacity bound (MaxEntriesPerSlot = 16)
        CompatPersistentVisualController capCtrl = new CompatPersistentVisualController(CompatApi.DefaultVisualAssets, null);
        for (uint idx = 1u; idx <= (uint)CompatPersistentVisualWire.MaxEntriesPerSlot; ++idx)
        {
            CompatPersistentVisualRecord capRec = MakeRecord(0, idx, "mod.aura:holy_ring");
            byte[] capPkt;
            Check(capCtrl.TryLocalAttach(ref capRec, WireRev, out capPkt), "cap-attach-" + idx);
        }
        CompatPersistentVisualRecord overflowRec = MakeRecord(0, 99u, "mod.aura:holy_ring");
        byte[] overflowPkt;
        Check(!capCtrl.TryLocalAttach(ref overflowRec, WireRev, out overflowPkt), "reject-over-slot-capacity");

        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
