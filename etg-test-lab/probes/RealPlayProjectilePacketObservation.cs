using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// g165 was rejected by the main review for a real compile-boundary defect: this
// file referenced the internal ProjectileReflectionTransportWire type and relied
// on the caller for UnityEngine.  Both are fixed here so the file compiles as a
// verbatim part of the real native probe, against the real g137 candidate DLL as
// a separate reference, with no injected using and no product source copied in.
// The C1 wrapper constants below are the observer's own copies of the product's
// wire numbers, re-checked against the real candidate by the compile gate.

// g165: tie the C1 payload to the actual slow-packet call.
//
// g161 B reported exactly one PumpReceive interval over 20 ms (frame 3756,
// 95.01140 ms, gcDelta 1) and the same run's player.log reported
// "SLOW PACKET outer=0x0F inner=0xC1 len=269 ms=94.76".  Neither line carries a
// frame number for the packet nor the header contents of that packet, so the two
// records cannot be joined into one call and the C1 message kind inside the
// 269-byte datagram cannot be named.  This observer adds exactly that missing
// join and nothing else: it changes no product code, restores no #17 business
// and optimises no allocation.
//
// Three real Harmony observations, gated on the probe's ProjectileCaseMode and on
// the existing -etgm-projectile-allocation switch:
//
//   1. EtgMultiplayerPlugin.HandlePacket(byte[], PeerHandle): one prefix and one
//      finalizer per invocation.  The finalizer is the single settlement point of
//      that invocation, so the outer interval stays correct when the body returns
//      early or throws, and the C1 row is published by the closing call rather
//      than by whichever call happens to look at the shared state later.
//   2. EtgMultiplayerPlugin.HandleProjectileReflectionTransport(byte[],
//      PeerHandle): one prefix and one finalizer, linked to the exact parent
//      packet serial that was still on the stack.  A C1 datagram whose body never
//      enters this method is published as not-observed instead of as a zero
//      interval that would read like a measurement.
//   3. ProjectileReflectionMessageCodec.TryRead(byte[], out
//      ProjectileReflectionMessage): one prefix and one postfix.  Only real calls
//      are observed, and only the real return value and the real out object are
//      read.  A successful decode is not a successful Receive, not a business
//      acceptance and not a grant: the receipt states that boundary.
//
// The hot path keeps preallocated, bounded struct buffers and struct call state.
// It does no string concatenation, no file I/O, no GetTotalMemory, no per-call
// object, and it never calls the cloning Invocation/StateBytes properties and
// never keeps a reference to a mutable receive buffer.  The published outer
// interval still contains the Harmony and observer overhead, and gcDelta is a
// collection count, never a GC pause duration.
public sealed partial class RealPlayProbe
{
    private const string PacketObservationCapacityArgument = "-etgm-packet-observation-capacity";
    // The fixed g166 interface: absent or unparsable falls back to 8192, an
    // explicit value is clamped into 16..65536.  g165 published 16 as its default
    // and the receipt disagreed with the caller's request, so the default lives in
    // one named constant here and is asserted by the compile gate and the fixture.
    private const int PacketObservationDefaultCapacity = 8192;
    private const int PacketObservationMinCapacity = 16;
    private const int PacketObservationMaxCapacity = 65536;
    // One nested-call slot per observed method; the reflection handler and the
    // message codec can each be entered again inside their own body, and each
    // depth keeps its own record so an inner call is never attributed to the
    // outer one.
    private const int PacketStackDepth = 8;
    // The real C1 wrapper size (TransportWire.Header) and its kind bytes.  The
    // product's ProjectileReflectionTransportWire is internal to the product
    // assembly and the probe must not reference it, so these are the observer's
    // own copies of the wire numbers; the compile gate checks them against the
    // real g137 candidate by reflection, and the offline fixture checks them
    // against the product's own reader and its real encoded frames.  A raw row
    // whose bytes were not re-checked here is published as raw/observed, never as
    // a product-validated message.
    private const int PacketC1HeaderSize = 8;
    private const byte PacketC1Message = ProjectileReflectionDeliveryWire.PacketKind;
    private const byte PacketC1Hello = 1, PacketC1Offer = 2;
    private const byte PacketC1Accept = 3, PacketC1Delivery = 4;
    private const byte PacketCallData = 1, PacketCallAck = 2;
    private const int PacketC1HelloSize = 40, PacketC1OfferSize = 148;
    // ProjectileReflectionDeliveryWire: WorldHeaderSize 8 + HeaderSize 126, and
    // the body offsets inside that 126-byte header.  Derived from the product's
    // own encoder/decoder field order (magic, revision, format, kind, session,
    // branch, authority, floor, stream, local participant, remote participant,
    // sequence, hash, payload length) and asserted against a real encoded frame
    // by the offline fixture.
    private const int PacketDeliveryHeaderSize = 8 + 126;
    private const int PacketDeliveryLocalSlotOffset = 70;
    private const int PacketDeliverySequenceOffset = 112;
    private const int PacketDeliveryHashOffset = 120;
    private const int PacketDeliveryLengthOffset = 124;

    private static readonly string[] PacketOuterColumns = {
        "id", "depth", "frame", "endFrame", "phase", "endPhase", "gc0", "endGc0", "ms",
        "rawOuter", "rawInner", "length", "envelope", "scope", "floor", "sessionEpoch", "originBinding",
        "rawC1Slot", "rawC1Kind", "rawC1DeliveryKind", "rawC1Sequence", "rawC1Hash",
        "rawC1PayloadLength", "rawC1ShapeValid", "rawC1KindUnreadable", "rawC1SlotUnreadable",
        "rawC1SequenceUnreadable", "rawC1HashUnreadable", "c1Observed", "reflectionObserved",
        "reflectionId", "decodeAttempts", "decodeSuccesses", "exception", "startTick", "endTick"
    };
    private static readonly string[] PacketReflectionColumns = {
        "id", "parentId", "parentDepth", "frame", "endFrame", "ms", "length",
        "rawC1Kind", "rawC1Slot", "rawC1DeliveryKind", "rawSequence", "rawHash", "rawRouteValid",
        "envelopeSeen", "exception", "startTick", "endTick"
    };
    private static readonly string[] PacketDecodeColumns = {
        "id", "frame", "gc0", "depth", "outerDepth", "ms", "payloadLength", "success", "kind",
        "projectileId", "lookupNonce", "status", "snapshotProjectileId", "requestProjectileId",
        "nested", "outerC1", "outerId", "reflectionId", "callerPending", "exception", "startTick", "endTick"
    };

    // One preallocated struct call state per active call at one depth.
    public struct PacketCallState
    {
        public long tick;
        public int id, frame, gc, phase, depth, parentId, parentDepth, isC1;
        public byte c1Kind;
        public int reflectionCount, decodeCount, decodeSuccessCount;
        public int reflectionId;
        public bool active;
    }

    // The decode state crosses from the prefix to the postfix through Harmony's
    // own __state, so an inner decode keeps its own record.  `settled` is the
    // single handover flag between the postfix and the finalizer: exactly one of
    // them publishes the row and restores the depth, so a decode whose body
    // throws cannot leave the depth raised for the next call.
    public struct PacketDecodeState
    {
        public long tick;
        public int frame, gc, depth, outerDepth, outerId, reflectionId, reflectionDepth;
        public bool outerC1, active, settled;
    }

    public struct PacketOuterSample
    {
        public long startTick, endTick;
        public int id, depth, frame, endFrame, phase, endPhase, gc, endGc0, length;
        public byte outer, inner, scope, c1Kind, c1Slot, c1DeliveryKind;
        public ushort floor;
        public uint sessionEpoch, originBinding, c1Hash;
        public ulong c1Sequence;
        public int c1PayloadLength;
        public bool envelope, c1KindKnown, c1ShapeValid, c1KindUnreadable, c1SlotUnreadable;
        public bool c1SequenceUnreadable, c1HashUnreadable, c1PayloadUnreadable, exception;
        public int reflectionObserved, reflectionId, decodeAttempts, decodeSuccesses;
        public double ms;
    }

    public struct PacketReflectionSample
    {
        public long startTick, endTick;
        public int id, parentId, parentDepth, frame, endFrame, length;
        public byte c1Kind, c1Slot, c1DeliveryKind;
        public ulong sequence;
        public uint hash;
        public bool routeValid, envelopeSeen, exception;
        public double ms;
    }

    // Only scalar fields of the real decoded message are copied; reading
    // Invocation/StateBytes would clone a mutable buffer on the hot path.
    public struct PacketDecodeSample
    {
        public long startTick, endTick;
        public int id, frame, gc, depth, outerDepth, outerId, reflectionId, payloadLength, kind;
        public int projectileId, status, snapshotProjectileId, requestProjectileId;
        public ulong lookupNonce;
        public bool success, nested, outerC1, callerPending, exception;
        public double ms;
    }

    private List<PacketOuterSample> packetOuterSamples;
    private List<PacketReflectionSample> packetReflectionSamples;
    private List<PacketDecodeSample> packetDecodeSamples;
    private PacketCallState[] packetOuterStack;
    private PacketCallState[] packetReflectionStack;
    private PacketDecodeState[] packetDecodeStack;
    private int packetOuterDepth, packetReflectionDepth, packetDecodeDepth;
    private int packetOuterCapacity, packetReflectionCapacity, packetDecodeCapacity;
    private int packetCapacityRequested;
    private bool packetCapacityArgumentPresent, packetCapacityUnparsable;
    private int packetSerial, packetDecodeSerial;
    private int packetOuterCalls, packetReflectionCalls, packetDecodeCalls;
    private int packetOuterKept, packetReflectionKept, packetDecodeKept;
    private int packetOuterDrops, packetReflectionDrops, packetDecodeDrops;
    private int packetReenterDrops, packetUnbalanced, packetSerialExhausted, packetStackDrops;
    private int packetObservationExceptions, packetMissingSerial, packetNonC1OuterCalls;
    private int packetNonC1PayloadKindSample;
    private long packetDecodeKindReply, packetDecodeKindQuery;
    private bool packetObservationEnabled, packetObservationFailed;
    private string packetObservationFailure;
    private long packetClockFrequency;
    private static RealPlayProbe packetObservationOwner;

    private void InstallProjectilePacketObservation(Harmony observation)
    {
        packetObservationOwner = this;
        if (!ProjectileCaseMode) return;
        if (Arg("-etgm-projectile-allocation") != "true")
        {
            // The observer shares the one existing allocation switch and is off
            // with it: no patch is installed and no output file is ever created.
            Log("PACKET-OBSERVATION off allocation-observer=absent");
            return;
        }
        Type product = typeof(EtgMultiplayerPlugin);
        // Exact declared signatures: a missing or ambiguous overload fails loudly
        // instead of patching whichever member a name search finds first.
        MethodInfo handlePacket = DeclaredPacketMethod(product, "HandlePacket",
            new Type[] { typeof(byte[]), typeof(PeerHandle) });
        MethodInfo handleTransport = DeclaredPacketMethod(product, "HandleProjectileReflectionTransport",
            new Type[] { typeof(byte[]), typeof(PeerHandle) });
        MethodInfo codecRead = DeclaredPacketMethod(typeof(ProjectileReflectionMessageCodec), "TryRead",
            new Type[] { typeof(byte[]), typeof(ProjectileReflectionMessage).MakeByRefType() });
        PrepareProjectilePacketObservation();
        observation.Patch(handlePacket, prefix: new HarmonyMethod(typeof(RealPlayProbe), "PacketOuterBefore"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "PacketOuterFinally"));
        observation.Patch(handleTransport, prefix: new HarmonyMethod(typeof(RealPlayProbe), "PacketReflectionBefore"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "PacketReflectionFinally"));
        observation.Patch(codecRead, prefix: new HarmonyMethod(typeof(RealPlayProbe), "PacketDecodeBefore"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PacketDecodeAfter"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "PacketDecodeFinally"));
        Log("PACKET-OBSERVATION on outer=HandlePacket reflection=HandleProjectileReflectionTransport"
            + " decode=ProjectileReflectionMessageCodec.TryRead outerCapacity=" + packetOuterCapacity
            + " reflectionCapacity=" + packetReflectionCapacity + " decodeCapacity=" + packetDecodeCapacity);
    }

    // The observation runs in Awake phase 0: every buffer below is allocated here
    // and never lazily on the first bullet or inside the measured hot path.
    private void PrepareProjectilePacketObservation()
    {
        if (packetObservationEnabled) return;
        packetOuterCapacity = PacketObservationCapacity();
        packetReflectionCapacity = packetOuterCapacity;
        packetDecodeCapacity = packetOuterCapacity;
        packetOuterSamples = new List<PacketOuterSample>(packetOuterCapacity);
        packetReflectionSamples = new List<PacketReflectionSample>(packetReflectionCapacity);
        packetDecodeSamples = new List<PacketDecodeSample>(packetDecodeCapacity);
        packetOuterStack = new PacketCallState[PacketStackDepth];
        packetReflectionStack = new PacketCallState[PacketStackDepth];
        packetDecodeStack = new PacketDecodeState[PacketStackDepth];
        packetClockFrequency = Stopwatch.Frequency;
        packetObservationEnabled = true;
    }

    // Settles the requested capacity into the fixed g166 band and records both the
    // request and the outcome, so a clamped or unparsable request is visible in the
    // receipt instead of silently turning into a different number.
    private int PacketObservationCapacity()
    {
        string argument = Arg(PacketObservationCapacityArgument);
        int capacity = 0;
        packetCapacityArgumentPresent = !String.IsNullOrEmpty(argument);
        if (packetCapacityArgumentPresent)
        {
            packetCapacityRequested = capacity;
            if (!int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out capacity))
            {
                packetCapacityRequested = 0;
                packetCapacityUnparsable = true;
            }
            else packetCapacityRequested = capacity;
        }
        // g165 clamped a zero-initialised value and so reported 16 as the default,
        // which contradicted the fixed g166 interface.  An absent or unparsable
        // argument now means the documented default; an explicit value is clamped
        // into the legal band.
        if (capacity == 0) return PacketObservationDefaultCapacity;
        if (capacity < PacketObservationMinCapacity) return PacketObservationMinCapacity;
        if (capacity > PacketObservationMaxCapacity) return PacketObservationMaxCapacity;
        return capacity;
    }

    private static MethodInfo DeclaredPacketMethod(Type type, string name, Type[] signature)
    {
        MethodInfo match = null;
        foreach (MethodInfo candidate in AccessTools.GetDeclaredMethods(type))
        {
            if (candidate.Name != name) continue;
            ParameterInfo[] parameters = candidate.GetParameters();
            if (parameters.Length != signature.Length) continue;
            bool exact = true;
            for (int i = 0; i < signature.Length; i++)
                if (parameters[i].ParameterType != signature[i]) { exact = false; break; }
            if (!exact) continue;
            if (match != null)
                throw new AmbiguousMatchException("Packet observation: " + type.FullName + "." + name);
            match = candidate;
        }
        if (match == null)
            throw new MissingMethodException("Packet observation: " + type.FullName + "." + name);
        return match;
    }

    private void RecordPacketObservationFailure(string site, Exception error)
    {
        packetObservationExceptions++;
        packetObservationFailed = true;
        if (packetObservationFailure == null)
            packetObservationFailure = site + ": " + error.GetType().Name + ": " + error.Message;
    }

    // ------------------------------------------------------------------
    // 1. the outer packet call
    // ------------------------------------------------------------------

    private static void PacketOuterBefore(byte[] data, PeerHandle from)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null || !probe.packetObservationEnabled) return;
        try
        {
            probe.packetOuterCalls++;
            int depth = probe.packetOuterDepth;
            probe.packetOuterDepth = depth + 1;
            if (depth >= PacketStackDepth) { probe.packetStackDrops++; return; }
            if (probe.packetOuterStack[depth].active) { probe.packetReenterDrops++; return; }
            probe.packetOuterStack[depth].active = true;
            probe.packetOuterStack[depth].tick = Stopwatch.GetTimestamp();
            probe.packetOuterStack[depth].frame = Time.frameCount;
            probe.packetOuterStack[depth].gc = GC.CollectionCount(0);
            probe.packetOuterStack[depth].phase = probe.projectileCasePhase;
            probe.packetOuterStack[depth].depth = depth + 1;
            probe.packetOuterStack[depth].parentId = 0;
            probe.packetOuterStack[depth].isC1 = IsPacketC1(data) ? 1 : 0;
            probe.packetOuterStack[depth].c1Kind = 0;
            probe.packetOuterStack[depth].reflectionCount = 0;
            probe.packetOuterStack[depth].decodeCount = 0;
            probe.packetOuterStack[depth].decodeSuccessCount = 0;
            probe.packetOuterStack[depth].reflectionId = 0;
            probe.packetOuterStack[depth].id = probe.NextPacketSerial();
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("outer-prefix", error); }
    }

    // The exception parameter is declared without an identifier on purpose: the
    // observer records only that the body threw, never modifies the exception, so
    // a product exception propagates exactly as it would without this patch.
    private static Exception PacketOuterFinally(Exception __exception, byte[] data, PeerHandle from)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null) return __exception;
        try
        {
            // A call whose prefix never armed (the observer was off) must not be
            // counted as an unbalanced settlement: the depth counter below only
            // counts armed calls, so nothing is decremented for it.
            if (probe.packetOuterDepth <= 0)
            {
                if (probe.packetObservationEnabled) probe.packetUnbalanced++;
                return __exception;
            }
            probe.packetOuterDepth--;
            int depth = probe.packetOuterDepth;
            if (depth >= PacketStackDepth) return __exception;
            if (!probe.packetOuterStack[depth].active)
            {
                if (probe.packetObservationEnabled) probe.packetUnbalanced++;
                return __exception;
            }
            probe.packetOuterStack[depth].active = false;
            probe.RecordPacketOuterSample(depth, data, __exception != null);
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("outer-finalizer", error); }
        return __exception;
    }

    private int NextPacketSerial()
    {
        int serial = ++packetSerial;
        if (packetSerial == int.MaxValue) packetSerial = 0;
        if (serial == 0) packetSerialExhausted++;
        return serial;
    }

    private void RecordPacketOuterSample(int depth, byte[] data, bool exception)
    {
        int length = data == null ? -1 : data.Length;
        if (packetOuterStack[depth].isC1 == 0)
        {
            // A non-C1 datagram is isolated here: it keeps no row, and because the
            // attribution of every decode and reflection interval is settled by the
            // C1 state that is still on the stack, nothing inside this call can be
            // attached to an older C1 parent.
            packetNonC1OuterCalls++;
            if (length > 4 && data[4] == WireProtocol.MsgWorldEnvelope
                && length > WireProtocol.EnvelopeSize + 4)
                packetNonC1PayloadKindSample = data[WireProtocol.EnvelopeSize + 4];
            else if (length > 4) packetNonC1PayloadKindSample = data[4];
            return;
        }
        long endTick = Stopwatch.GetTimestamp();
        int endFrame = Time.frameCount, endGc = GC.CollectionCount(0);
        if (packetOuterSamples.Count >= packetOuterSamples.Capacity)
        { packetOuterDrops++; return; }
        PacketOuterSample sample = new PacketOuterSample {
            startTick = packetOuterStack[depth].tick, endTick = endTick, id = packetOuterStack[depth].id,
            depth = packetOuterStack[depth].depth,
            frame = packetOuterStack[depth].frame, endFrame = endFrame, phase = packetOuterStack[depth].phase,
            endPhase = projectileCasePhase, gc = packetOuterStack[depth].gc, endGc0 = endGc, length = length,
            reflectionObserved = packetOuterStack[depth].reflectionCount > 0 ? 1 : 0,
            reflectionId = packetOuterStack[depth].reflectionId,
            decodeAttempts = packetOuterStack[depth].decodeCount,
            decodeSuccesses = packetOuterStack[depth].decodeSuccessCount, exception = exception,
            ms = (endTick - packetOuterStack[depth].tick) * 1000.0 / packetClockFrequency
        };
        int c1 = 0;
        bool enveloped = false;
        if (length >= WireProtocol.EnvelopeSize + 8
            && BitConverter.ToUInt32(data, 0) == WireProtocol.Magic
            && data[4] == WireProtocol.MsgWorldEnvelope)
        {
            // The product's own allocation-free envelope gate.  It is only called
            // when the datagram is long enough for its declared layout, so a short
            // packet can never make the observer read past the array.
            WireEnvelope envelope;
            string error;
            if (EnvelopeCodec.TryRead(data, length, out envelope, out error))
            {
                enveloped = true;
                c1 = envelope.InnerOffset;
                sample.envelope = true;
                sample.inner = data[c1 + 4];
                sample.scope = envelope.Scope;
                sample.floor = envelope.Floor;
                sample.sessionEpoch = envelope.SessionEpoch;
                sample.originBinding = envelope.OriginBindingId;
            }
        }
        if (length > 4)
        {
            sample.outer = data[4];
            if (!enveloped) sample.inner = data[4];
        }
        sample = ReadPacketRawC1Header(data, length, c1, sample);
        packetOuterSamples.Add(sample);
        packetOuterKept++;
    }

    // The raw C1 header, read straight from the datagram's own bytes with every
    // offset range-checked against the real array length.  A field that could not
    // be read is published as unreadable instead of as an invented zero, and the
    // shape flag is only the observer's own bound check: it is never a product
    // validation, and no allocating decoder is re-run to produce it.
    private static PacketOuterSample ReadPacketRawC1Header(byte[] data, int length, int c1,
        PacketOuterSample sample)
    {
        if (length < c1 + PacketC1HeaderSize
            || BitConverter.ToUInt32(data, c1) != WireProtocol.Magic
            || data[c1 + 4] != PacketC1Message)
            return sample;
        sample.c1KindKnown = true;
        sample.c1Slot = data[c1 + 5];
        sample.c1Kind = data[c1 + 6];
        bool headerValid = BitConverter.ToUInt32(data, c1) == WireProtocol.Magic
            && data[c1 + 4] == PacketC1Message
            && data[c1 + 7] == WireProtocol.Revision;
        if (sample.c1Kind == PacketC1Delivery)
        {
            // The product's own transport reader accepts any wrapper slot below 4 and
            // then requires the delivery frame's local participant to carry that same
            // slot; the authority's own slot 0 is legal on this path.  The rule is
            // mirrored here instead of being guessed from a handshake shape.
            sample.c1ShapeValid = headerValid && sample.c1Slot < 4;
            if (length < c1 + PacketDeliveryHeaderSize)
            {
                // A truncated delivery header is not a shape the observer can read:
                // the flag says so instead of leaving the earlier length check's
                // provisional value in place.
                sample.c1SequenceUnreadable = true;
                sample.c1PayloadUnreadable = true;
                sample.c1ShapeValid = false;
                return sample;
            }
            sample.c1DeliveryKind = data[c1 + PacketC1HeaderSize + 3];
            sample.c1Sequence = BitConverter.ToUInt64(data, c1 + PacketC1HeaderSize + PacketDeliverySequenceOffset);
            sample.c1Hash = BitConverter.ToUInt32(data, c1 + PacketC1HeaderSize + PacketDeliveryHashOffset);
            sample.c1PayloadLength = BitConverter.ToUInt16(data, c1 + PacketC1HeaderSize + PacketDeliveryLengthOffset);
            if (data[c1 + PacketC1HeaderSize] != ProjectileReflectionDeliveryWire.PacketKind
                || data[c1 + PacketC1HeaderSize + 1] != WireProtocol.Revision
                || data[c1 + PacketC1HeaderSize + 2] != ProjectileReflectionDeliveryWire.Format
                || (sample.c1DeliveryKind != PacketCallData && sample.c1DeliveryKind != PacketCallAck)
                || data[c1 + PacketC1HeaderSize + PacketDeliveryLocalSlotOffset] != sample.c1Slot)
                sample.c1ShapeValid = false;
            if (sample.c1Sequence == 0 || sample.c1Sequence == ulong.MaxValue)
            { sample.c1SequenceUnreadable = true; sample.c1ShapeValid = false; }
            if (sample.c1Hash == 0) { sample.c1HashUnreadable = true; sample.c1ShapeValid = false; }
            int body = length - c1 - PacketDeliveryHeaderSize;
            if (sample.c1PayloadLength != body
                || (sample.c1DeliveryKind == PacketCallData && body <= 0)
                || (sample.c1DeliveryKind == PacketCallAck && body != 0))
            { sample.c1PayloadUnreadable = true; sample.c1ShapeValid = false; }
            return sample;
        }
        if (sample.c1Kind == PacketC1Hello)
        {
            if (sample.c1Slot == 0 || sample.c1Slot >= 4 || length != c1 + PacketC1HelloSize)
                sample.c1ShapeValid = false;
            else sample.c1ShapeValid = headerValid;
            return sample;
        }
        if (sample.c1Kind == PacketC1Offer || sample.c1Kind == PacketC1Accept)
        {
            if (length != c1 + PacketC1OfferSize) sample.c1ShapeValid = false;
            else sample.c1ShapeValid = headerValid;
            return sample;
        }
        sample.c1KindUnreadable = true;
        return sample;
    }

    private static bool IsPacketC1(byte[] data)
    {
        if (data == null) return false;
        int length = data.Length;
        if (length > 4 && data[4] == PacketC1Message) return true;
        if (length < WireProtocol.EnvelopeSize + 8) return false;
        if (BitConverter.ToUInt32(data, 0) != WireProtocol.Magic) return false;
        if (data[4] != WireProtocol.MsgWorldEnvelope) return false;
        return data[WireProtocol.EnvelopeSize + 4] == PacketC1Message;
    }

    // ------------------------------------------------------------------
    // 2. the reflection transport handler
    // ------------------------------------------------------------------

    private static void PacketReflectionBefore(byte[] packet, PeerHandle source)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null || !probe.packetObservationEnabled) return;
        try
        {
            probe.packetReflectionCalls++;
            int depth = probe.packetReflectionDepth;
            probe.packetReflectionDepth = depth + 1;
            if (depth >= PacketStackDepth) { probe.packetStackDrops++; return; }
            if (probe.packetReflectionStack[depth].active) { probe.packetReenterDrops++; return; }
            probe.packetReflectionStack[depth].active = true;
            probe.packetReflectionStack[depth].tick = Stopwatch.GetTimestamp();
            probe.packetReflectionStack[depth].frame = Time.frameCount;
            probe.packetReflectionStack[depth].gc = GC.CollectionCount(0);
            probe.packetReflectionStack[depth].phase = probe.projectileCasePhase;
            probe.packetReflectionStack[depth].depth = depth + 1;
            probe.packetReflectionStack[depth].id = probe.NextPacketSerial();
            // The parent is the outer call that is really still on the stack at
            // this moment.  A reflection handler reached without one keeps parent 0
            // and is published as an unlinked interval, never as a guessed parent.
            probe.packetReflectionStack[depth].parentDepth = probe.packetOuterDepth;
            probe.packetReflectionStack[depth].parentId = 0;
            if (probe.packetOuterDepth > 0)
            {
                int at = probe.packetOuterDepth - 1;
                if (at < PacketStackDepth && probe.packetOuterStack[at].active)
                {
                    probe.packetReflectionStack[depth].parentId = probe.packetOuterStack[at].id;
                    probe.packetOuterStack[at].reflectionCount++;
                    probe.packetOuterStack[at].reflectionId = probe.packetReflectionStack[depth].id;
                }
                else probe.packetMissingSerial++;
            }
            else probe.packetMissingSerial++;
            probe.packetReflectionStack[depth].c1Kind = 0;
            probe.packetReflectionStack[depth].decodeCount = 0;
            probe.packetReflectionStack[depth].decodeSuccessCount = 0;
            probe.packetReflectionStack[depth].reflectionCount = 0;
            probe.packetReflectionStack[depth].reflectionId = 0;
            byte rawKind;
            probe.packetReflectionStack[depth].isC1 = PacketRawC1Kind(packet, out rawKind) ? 1 : 0;
            probe.packetReflectionStack[depth].c1Kind = rawKind;
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("reflection-prefix", error); }
    }

    private static Exception PacketReflectionFinally(Exception __exception, byte[] packet, PeerHandle source)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null) return __exception;
        try
        {
            if (probe.packetReflectionDepth <= 0)
            {
                if (probe.packetObservationEnabled) probe.packetUnbalanced++;
                return __exception;
            }
            probe.packetReflectionDepth--;
            int depth = probe.packetReflectionDepth;
            if (depth >= PacketStackDepth) return __exception;
            if (!probe.packetReflectionStack[depth].active)
            {
                if (probe.packetObservationEnabled) probe.packetUnbalanced++;
                return __exception;
            }
            probe.packetReflectionStack[depth].active = false;
            long endTick = Stopwatch.GetTimestamp();
            int endFrame = Time.frameCount;
            if (probe.packetReflectionSamples.Count >= probe.packetReflectionSamples.Capacity)
            { probe.packetReflectionDrops++; return __exception; }
            PacketReflectionSample sample = new PacketReflectionSample {
                startTick = probe.packetReflectionStack[depth].tick, endTick = endTick,
                id = probe.packetReflectionStack[depth].id,
                parentId = probe.packetReflectionStack[depth].parentId,
                parentDepth = probe.packetReflectionStack[depth].parentDepth,
                frame = probe.packetReflectionStack[depth].frame, endFrame = endFrame,
                length = packet == null ? -1 : packet.Length,
                c1Kind = probe.packetReflectionStack[depth].c1Kind,
                exception = __exception != null,
                ms = (endTick - probe.packetReflectionStack[depth].tick) * 1000.0 / probe.packetClockFrequency
            };
            int c1 = 0;
            if (packet != null && packet.Length >= WireProtocol.EnvelopeSize + 8
                && BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
                && packet[4] == WireProtocol.MsgWorldEnvelope)
            { c1 = WireProtocol.EnvelopeSize; sample.envelopeSeen = true; }
            int length = packet == null ? -1 : packet.Length;
            if (length >= c1 + PacketDeliveryHeaderSize
                && BitConverter.ToUInt32(packet, c1) == WireProtocol.Magic
                && packet[c1 + 4] == PacketC1Message
                && packet[c1 + 6] == PacketC1Delivery)
            {
                sample.c1Slot = packet[c1 + 5];
                sample.c1DeliveryKind = packet[c1 + PacketC1HeaderSize + 3];
                sample.sequence = BitConverter.ToUInt64(packet,
                    c1 + PacketC1HeaderSize + PacketDeliverySequenceOffset);
                sample.hash = BitConverter.ToUInt32(packet,
                    c1 + PacketC1HeaderSize + PacketDeliveryHashOffset);
                sample.routeValid = packet[c1 + PacketC1HeaderSize] == ProjectileReflectionDeliveryWire.PacketKind
                    && packet[c1 + PacketC1HeaderSize + 1] == WireProtocol.Revision
                    && packet[c1 + PacketC1HeaderSize + 2] == ProjectileReflectionDeliveryWire.Format
                    && (sample.c1DeliveryKind == PacketCallData || sample.c1DeliveryKind == PacketCallAck);
            }
            probe.packetReflectionSamples.Add(sample);
            probe.packetReflectionKept++;
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("reflection-finalizer", error); }
        return __exception;
    }

    // The C1 kind of the packet this handler is really processing, read from that
    // packet's own bytes and range-checked: the observer never assumes the kind
    // from the caller it was reached through.
    private static bool PacketRawC1Kind(byte[] packet, out byte kind)
    {
        kind = 0;
        if (packet == null) return false;
        int c1 = 0;
        if (packet.Length >= WireProtocol.EnvelopeSize + 8
            && BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
            && packet[4] == WireProtocol.MsgWorldEnvelope) c1 = WireProtocol.EnvelopeSize;
        if (packet.Length < c1 + PacketC1HeaderSize) return false;
        if (BitConverter.ToUInt32(packet, c1) != WireProtocol.Magic) return false;
        if (packet[c1 + 4] != PacketC1Message) return false;
        if (packet[c1 + 7] != WireProtocol.Revision) return false;
        kind = packet[c1 + 6];
        return true;
    }

    // ------------------------------------------------------------------
    // 3. the message codec
    // ------------------------------------------------------------------

    private static void PacketDecodeBefore(byte[] packet, out PacketDecodeState __state)
    {
        __state = default(PacketDecodeState);
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null || !probe.packetObservationEnabled) return;
        try
        {
            probe.packetDecodeCalls++;
            int depth = probe.packetDecodeDepth;
            __state.active = true;
            __state.tick = Stopwatch.GetTimestamp();
            __state.frame = Time.frameCount;
            __state.gc = GC.CollectionCount(0);
            __state.depth = depth;
            // The enclosing C1 link is read from the calls that are really on the
            // stack right now, so a decode that runs outside a C1 packet, or
            // inside a nested non-C1 packet, can never be attached to an older C1
            // parent call that is no longer the innermost one.
            if (probe.packetReflectionDepth > 0)
            {
                int at = probe.packetReflectionDepth - 1;
                if (at < PacketStackDepth && probe.packetReflectionStack[at].active)
                {
                    // The reflection frame may only parent this decode when it is the
                    // one the innermost outer call really opened.  A still-active older
                    // C1 call's reflection frame must not adopt a decode that runs
                    // inside a newer non-C1 call, so the parent's id is checked against
                    // the live outer frame instead of trusting the stack position.
                    int outerAt = probe.packetOuterDepth - 1;
                    bool owned = outerAt >= 0 && outerAt < PacketStackDepth
                        && probe.packetOuterStack[outerAt].active
                        && probe.packetOuterStack[outerAt].reflectionId != 0
                        && probe.packetOuterStack[outerAt].reflectionId == probe.packetReflectionStack[at].id;
                    if (owned)
                    {
                        __state.reflectionId = probe.packetReflectionStack[at].id;
                        __state.reflectionDepth = probe.packetReflectionStack[at].depth;
                    }
                }
            }
            if (probe.packetOuterDepth > 0)
            {
                int at = probe.packetOuterDepth - 1;
                if (at < PacketStackDepth && probe.packetOuterStack[at].active)
                {
                    PacketCallState outer = probe.packetOuterStack[at];
                    __state.outerC1 = outer.isC1 != 0;
                    __state.outerId = outer.id;
                    __state.outerDepth = outer.depth;
                    probe.packetOuterStack[at].decodeCount++;
                    if (__state.reflectionId != 0 && probe.packetReflectionDepth > 0)
                    {
                        int rdepth = probe.packetReflectionDepth - 1;
                        if (rdepth < PacketStackDepth && probe.packetReflectionStack[rdepth].active)
                            probe.packetReflectionStack[rdepth].decodeCount++;
                    }
                }
            }
            if (depth < PacketStackDepth) probe.packetDecodeStack[depth] = __state;
            else probe.packetStackDrops++;
            probe.packetDecodeDepth = depth + 1;
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("decode-prefix", error); }
    }

    // __state is taken by reference so the postfix can hand the settlement over to
    // the finalizer through the same storage the prefix armed.  Without the ref the
    // postfix would settle its own private copy and the finalizer would publish a
    // second row for the same call.
    private static void PacketDecodeAfter(byte[] packet, ref ProjectileReflectionMessage message,
        bool __result, ref PacketDecodeState __state)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null || !probe.packetObservationEnabled) return;
        try
        {
            if (!__state.active) return;
            // A prefix that armed cannot be settled twice, and the postfix is the
            // only settlement on this path; the finalizer sees settled already set.
            __state.settled = true;
            if (probe.packetDecodeDepth > 0) probe.packetDecodeDepth--;
            long endTick = Stopwatch.GetTimestamp();
            if (__result)
            {
                // The success count is settled on the same state the C1 row is
                // published from, so a decode that succeeded inside this packet is
                // visible on that packet's own row and on no other one.  The
                // reflection frame is credited only when the prefix really owned it
                // (__state.reflectionId was set), so an older C1 call's counter can
                // never move because of a decode that ran inside a newer non-C1 call.
                if (probe.packetOuterDepth > 0)
                {
                    int at = probe.packetOuterDepth - 1;
                    if (at < PacketStackDepth && probe.packetOuterStack[at].active)
                        probe.packetOuterStack[at].decodeSuccessCount++;
                }
                if (__state.reflectionId != 0 && probe.packetReflectionDepth > 0)
                {
                    int at = probe.packetReflectionDepth - 1;
                    if (at < PacketStackDepth && probe.packetReflectionStack[at].active
                        && probe.packetReflectionStack[at].id == __state.reflectionId)
                        probe.packetReflectionStack[at].decodeSuccessCount++;
                }
            }
            if (probe.packetDecodeSamples.Count >= probe.packetDecodeSamples.Capacity)
            { probe.packetDecodeDrops++; return; }
            PacketDecodeSample sample = new PacketDecodeSample {
                startTick = __state.tick, endTick = endTick, id = ++probe.packetDecodeSerial,
                frame = __state.frame, gc = __state.gc, depth = __state.depth,
                outerDepth = __state.outerDepth,
                outerId = __state.outerC1 ? __state.outerId : 0, reflectionId = __state.reflectionId,
                payloadLength = packet == null ? -1 : packet.Length, success = __result,
                nested = __state.depth > 0, outerC1 = __state.outerC1,
                callerPending = probe.packetReflectionDepth > 0,
                ms = (endTick - __state.tick) * 1000.0 / probe.packetClockFrequency
            };
            // Only the real returned object and its scalar fields are read.  A
            // successful decode is not a successful Receive, not a business
            // acceptance and not a grant: this row states what the codec returned
            // and nothing about storage, authority or execution.
            if (__result && message != null)
            {
                sample.kind = (int)message.Kind;
                if (message.Lookup != null)
                {
                    sample.projectileId = unchecked((int)message.Lookup.ProjectileId);
                    sample.lookupNonce = message.Lookup.Nonce;
                    sample.status = (int)message.Lookup.Status;
                    if (message.Kind == ProjectileReflectionMessageKind.LeaseReply)
                        probe.packetDecodeKindReply++;
                    else if (message.Kind == ProjectileReflectionMessageKind.LeaseQuery)
                        probe.packetDecodeKindQuery++;
                }
                if (message.Snapshot != null)
                {
                    sample.snapshotProjectileId = unchecked((int)message.Snapshot.Lease.ProjectileId);
                    if (sample.projectileId == 0) sample.projectileId = sample.snapshotProjectileId;
                }
                if (message.Request != null)
                {
                    sample.requestProjectileId = unchecked((int)message.Request.ExpectedLease.ProjectileId);
                    if (sample.projectileId == 0) sample.projectileId = sample.requestProjectileId;
                }
            }
            else sample.kind = -1;
            probe.packetDecodeSamples.Add(sample);
            probe.packetDecodeKept++;
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("decode-postfix", error); }
    }

    // g165 had only a prefix and a postfix on the message codec, so a native
    // exception raised inside the product's decode skipped the postfix and left
    // packetDecodeDepth raised: the next decode was then published at the wrong
    // nesting depth and the stack slot stayed armed.  The finalizer is the one
    // settlement point that always runs, so it restores the depth and publishes
    // the exceptional row when the postfix never did.  The exception is returned
    // unchanged: this patch never swallows it and never changes the result.
    private static Exception PacketDecodeFinally(Exception __exception, byte[] packet,
        ref ProjectileReflectionMessage message, PacketDecodeState __state)
    {
        RealPlayProbe probe = packetObservationOwner;
        if (probe == null || !probe.packetObservationEnabled) return __exception;
        try
        {
            if (!__state.active || __state.settled) return __exception;
            __state.settled = true;
            if (probe.packetDecodeDepth > 0) probe.packetDecodeDepth--;
            long endTick = Stopwatch.GetTimestamp();
            if (probe.packetDecodeSamples.Count >= probe.packetDecodeSamples.Capacity)
            { probe.packetDecodeDrops++; return __exception; }
            PacketDecodeSample sample = new PacketDecodeSample {
                startTick = __state.tick, endTick = endTick, id = ++probe.packetDecodeSerial,
                frame = __state.frame, gc = __state.gc, depth = __state.depth,
                outerDepth = __state.outerDepth, outerId = __state.outerC1 ? __state.outerId : 0,
                reflectionId = __state.reflectionId,
                payloadLength = packet == null ? -1 : packet.Length,
                success = false, kind = -1, nested = __state.depth > 0, outerC1 = __state.outerC1,
                callerPending = probe.packetReflectionDepth > 0, exception = true,
                ms = (endTick - __state.tick) * 1000.0 / probe.packetClockFrequency
            };
            probe.packetDecodeSamples.Add(sample);
            probe.packetDecodeKept++;
        }
        catch (Exception error) { probe.RecordPacketObservationFailure("decode-finalizer", error); }
        return __exception;
    }

    // ------------------------------------------------------------------
    // the receipt
    // ------------------------------------------------------------------

    private static readonly string[] PacketReceiptFiles = {
        "projectile-packet-outer.tsv", "projectile-packet-reflection.tsv", "projectile-packet-decode.tsv"
    };

    // Called from Finish only when the observer was installed.  A disabled
    // observer creates no file at all.
    private void WriteProjectilePacketObservation()
    {
        if (!packetObservationEnabled) return;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, PacketReceiptFiles[0])))
        {
            writer.WriteLine(String.Join("\t", PacketOuterColumns));
            foreach (PacketOuterSample sample in packetOuterSamples)
                writer.WriteLine(String.Join("\t", new string[] {
                    sample.id.ToString(CultureInfo.InvariantCulture), sample.depth.ToString(CultureInfo.InvariantCulture),
                    sample.frame.ToString(CultureInfo.InvariantCulture), sample.endFrame.ToString(CultureInfo.InvariantCulture),
                    sample.phase.ToString(CultureInfo.InvariantCulture), sample.endPhase.ToString(CultureInfo.InvariantCulture),
                    sample.gc.ToString(CultureInfo.InvariantCulture), sample.endGc0.ToString(CultureInfo.InvariantCulture),
                    sample.ms.ToString("F4", CultureInfo.InvariantCulture),
                    sample.outer.ToString(CultureInfo.InvariantCulture), sample.inner.ToString(CultureInfo.InvariantCulture),
                    sample.length.ToString(CultureInfo.InvariantCulture), sample.envelope ? "1" : "0",
                    sample.scope.ToString(CultureInfo.InvariantCulture), sample.floor.ToString(CultureInfo.InvariantCulture),
                    sample.sessionEpoch.ToString(CultureInfo.InvariantCulture),
                    sample.originBinding.ToString(CultureInfo.InvariantCulture),
                    sample.c1Slot.ToString(CultureInfo.InvariantCulture), sample.c1Kind.ToString(CultureInfo.InvariantCulture),
                    sample.c1DeliveryKind.ToString(CultureInfo.InvariantCulture),
                    sample.c1Sequence.ToString(CultureInfo.InvariantCulture), sample.c1Hash.ToString(CultureInfo.InvariantCulture),
                    sample.c1PayloadLength.ToString(CultureInfo.InvariantCulture), sample.c1ShapeValid ? "1" : "0",
                    sample.c1KindUnreadable ? "1" : "0", sample.c1SlotUnreadable ? "1" : "0",
                    sample.c1SequenceUnreadable ? "1" : "0", sample.c1HashUnreadable ? "1" : "0",
                    sample.c1KindKnown ? "1" : "0", sample.reflectionObserved.ToString(CultureInfo.InvariantCulture),
                    sample.reflectionId.ToString(CultureInfo.InvariantCulture),
                    sample.decodeAttempts.ToString(CultureInfo.InvariantCulture),
                    sample.decodeSuccesses.ToString(CultureInfo.InvariantCulture),
                    sample.exception ? "1" : "0",
                    sample.startTick.ToString(CultureInfo.InvariantCulture), sample.endTick.ToString(CultureInfo.InvariantCulture)
                }));
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, PacketReceiptFiles[1])))
        {
            writer.WriteLine(String.Join("\t", PacketReflectionColumns));
            foreach (PacketReflectionSample sample in packetReflectionSamples)
                writer.WriteLine(String.Join("\t", new string[] {
                    sample.id.ToString(CultureInfo.InvariantCulture), sample.parentId.ToString(CultureInfo.InvariantCulture),
                    sample.parentDepth.ToString(CultureInfo.InvariantCulture), sample.frame.ToString(CultureInfo.InvariantCulture),
                    sample.endFrame.ToString(CultureInfo.InvariantCulture), sample.ms.ToString("F4", CultureInfo.InvariantCulture),
                    sample.length.ToString(CultureInfo.InvariantCulture), sample.c1Kind.ToString(CultureInfo.InvariantCulture),
                    sample.c1Slot.ToString(CultureInfo.InvariantCulture),
                    sample.c1DeliveryKind.ToString(CultureInfo.InvariantCulture),
                    sample.sequence.ToString(CultureInfo.InvariantCulture), sample.hash.ToString(CultureInfo.InvariantCulture),
                    sample.routeValid ? "1" : "0", sample.envelopeSeen ? "1" : "0",
                    sample.exception ? "1" : "0",
                    sample.startTick.ToString(CultureInfo.InvariantCulture), sample.endTick.ToString(CultureInfo.InvariantCulture)
                }));
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, PacketReceiptFiles[2])))
        {
            writer.WriteLine(String.Join("\t", PacketDecodeColumns));
            foreach (PacketDecodeSample sample in packetDecodeSamples)
                writer.WriteLine(String.Join("\t", new string[] {
                    sample.id.ToString(CultureInfo.InvariantCulture), sample.frame.ToString(CultureInfo.InvariantCulture),
                    sample.gc.ToString(CultureInfo.InvariantCulture), sample.depth.ToString(CultureInfo.InvariantCulture),
                    sample.outerDepth.ToString(CultureInfo.InvariantCulture),
                    sample.ms.ToString("F4", CultureInfo.InvariantCulture),
                    sample.payloadLength.ToString(CultureInfo.InvariantCulture), sample.success ? "1" : "0",
                    sample.kind.ToString(CultureInfo.InvariantCulture), sample.projectileId.ToString(CultureInfo.InvariantCulture),
                    sample.lookupNonce.ToString(CultureInfo.InvariantCulture), sample.status.ToString(CultureInfo.InvariantCulture),
                    sample.snapshotProjectileId.ToString(CultureInfo.InvariantCulture),
                    sample.requestProjectileId.ToString(CultureInfo.InvariantCulture),
                    sample.nested ? "1" : "0", sample.outerC1 ? "1" : "0",
                    sample.outerId.ToString(CultureInfo.InvariantCulture), sample.reflectionId.ToString(CultureInfo.InvariantCulture),
                    sample.callerPending ? "1" : "0", sample.exception ? "1" : "0",
                    sample.startTick.ToString(CultureInfo.InvariantCulture), sample.endTick.ToString(CultureInfo.InvariantCulture)
                }));
        }
        PacketObservationReceipt receipt = new PacketObservationReceipt {
            schema = 1, enabled = true, clockFrequency = packetClockFrequency,
            outerCapacity = packetOuterCapacity, reflectionCapacity = packetReflectionCapacity,
            decodeCapacity = packetDecodeCapacity, stackDepth = PacketStackDepth,
            capacityRequested = packetCapacityRequested,
            capacityArgumentPresent = packetCapacityArgumentPresent,
            capacityUnparsable = packetCapacityUnparsable,
            capacityDefault = PacketObservationDefaultCapacity,
            capacityMin = PacketObservationMinCapacity, capacityMax = PacketObservationMaxCapacity,
            capacityClamped = packetCapacityArgumentPresent && packetCapacityRequested != packetOuterCapacity,
            outerCount = packetOuterSamples.Count, reflectionCount = packetReflectionSamples.Count,
            decodeCount = packetDecodeSamples.Count,
            outerCalls = packetOuterCalls, reflectionCalls = packetReflectionCalls, decodeCalls = packetDecodeCalls,
            outerKept = packetOuterKept, reflectionKept = packetReflectionKept, decodeKept = packetDecodeKept,
            nonC1OuterCalls = packetNonC1OuterCalls, nonC1PayloadKindSample = packetNonC1PayloadKindSample,
            outerDrops = packetOuterDrops, reflectionDrops = packetReflectionDrops, decodeDrops = packetDecodeDrops,
            reenterDrops = packetReenterDrops, unbalanced = packetUnbalanced,
            serialExhausted = packetSerialExhausted, stackDrops = packetStackDrops,
            unlinkedReflections = packetMissingSerial,
            observationExceptions = packetObservationExceptions, observationFailed = packetObservationFailed,
            firstFailure = packetObservationFailure,
            leaseReplyDecodes = packetDecodeKindReply, leaseQueryDecodes = packetDecodeKindQuery,
            rowFiles = PacketReceiptFiles,
            outerColumns = PacketOuterColumns, reflectionColumns = PacketReflectionColumns,
            decodeColumns = PacketDecodeColumns,
            boundaries = PacketObservationBoundaries()
        };
        File.WriteAllText(Path.Combine(output, "projectile-packet-observation.json"),
            JsonUtility.ToJson(receipt, true));
    }

    [Serializable]
    private sealed class PacketObservationReceipt
    {
        public int schema;
        public bool enabled;
        public long clockFrequency;
        public int outerCapacity, reflectionCapacity, decodeCapacity, stackDepth;
        public int capacityRequested, capacityDefault, capacityMin, capacityMax;
        public bool capacityArgumentPresent, capacityUnparsable, capacityClamped;
        public int outerCount, reflectionCount, decodeCount;
        public int outerCalls, reflectionCalls, decodeCalls;
        public int outerKept, reflectionKept, decodeKept;
        public int nonC1OuterCalls, nonC1PayloadKindSample;
        public int outerDrops, reflectionDrops, decodeDrops;
        public int reenterDrops, unbalanced, serialExhausted, stackDrops, unlinkedReflections;
        public int observationExceptions;
        public bool observationFailed;
        public string firstFailure;
        public long leaseReplyDecodes, leaseQueryDecodes;
        public string[] rowFiles, outerColumns, reflectionColumns, decodeColumns, boundaries;
    }

    private static string[] PacketObservationBoundaries()
    {
        return new string[] {
            "outer ms is the whole HandlePacket interval and still contains the Harmony and observer overhead; it is not a GC pause",
            "gc0/endGc0 are GC.CollectionCount(0) readings, so the delta is a collection count and never a pause duration",
            "raw* columns are read from the datagram's own bytes with range checks; rawC1ShapeValid is the observer's own bound check and is not a product validation",
            "a successful decode row says only what ProjectileReflectionMessageCodec.TryRead returned: it is not a Receive success, not a business acceptance and not a grant",
            "reflectionObserved=0 says the C1 body never entered HandleProjectileReflectionTransport; it is not a zero-duration measurement",
            "rows are published only for datagrams whose inner type is the C1 reflection transport message",
            "no mutable receive buffer, decoded message, Invocation or StateBytes clone is retained by the observer"
        };
    }
}
