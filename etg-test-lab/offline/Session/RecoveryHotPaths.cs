using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;
using Flow = EtgMultiplayer.CheckpointTransferFlow;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static int rounds;
        static bool baseline;
        static long sink;
        static object escaped;
        static readonly List<Action> cases = new List<Action>();
        static readonly List<string> rows = new List<string>();
        static void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }

        static void Measure(string name, int count, Func<int> operation, bool stable = false)
        {
            cases.Add(delegate {
                for (int warm = 0; warm < Math.Min(512, count); warm++) sink += operation();
                long[] timings = new long[count];
                for (int round = 1; round <= rounds; round++)
                {
                    long total = 0;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int step = 0; step < count; step++)
                    {
                        long start = Stopwatch.GetTimestamp();
                        total += operation();
                        timings[step] = Stopwatch.GetTimestamp() - start;
                    }
                    long delta = GC.GetAllocatedBytesForCurrentThread() - before;
                    sink += total;
                    Array.Sort(timings);
                    double scale = 1e9 / Stopwatch.Frequency;
                    rows.Add(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3}\t{4:F3}\t{5:F1}\t{6:F1}\t{7:F1}",
                        name, round, count, delta, (double)delta / count, timings[count / 2] * scale,
                        timings[(99 * count - 1) / 100] * scale, timings[count - 1] * scale));
                    if (stable && (!baseline || name == "empty")) Check(delta == 0, rows.Last());
                }
            });
        }

        RoomHandler Room(int index, bool positive)
        {
            var room = new RoomHandler();
            room.area.basePosition.x = index;
            networkRooms.Add(NetworkRoomKey(room.area.basePosition), new NetworkRoom());
            Minimap.Instance.RoomToTeleportMap.Add(room, new GameObject());
            if (positive)
            {
                var pad = room.hierarchyParent.child = new TeleporterController();
                pad.Bind(room, false);
                pad.transform.parent = room.hierarchyParent;
                room.hierarchyParent.childCount = 1;
            }
            return room;
        }
        void Rooms()
        {
            var room = Room(1, true);
            var unregistered = Room(3, false);
            Minimap.Instance.RoomToTeleportMap.Remove(unregistered);
            networkRooms.Remove(NetworkRoomKey(unregistered.area.basePosition));
            ReconcileRoomMapTeleport(unregistered, 0);
            Check(unregistered.hierarchyParent.searches == 0 && unregistered.scans == 0 && MapTeleportRoomOpen(unregistered)
                && !IsNetworkRoomAuthoritativelyCleared(unregistered), "unknown room not cleared; no icon lookup scan");
            Measure("room.noIcon", 32000, delegate { ReconcileRoomMapTeleport(unregistered, 0); return unregistered.scans; }, true);
            var pad = room.hierarchyParent.child;
            var icon = Minimap.Instance.RoomToTeleportMap[room];
            var state = networkRooms[NetworkRoomKey(room.area.basePosition)];
            room.RevealedOnMap = false;
            state.flags = 1;
            ReconcileRoomMapTeleport(room, 16);
            Check(room.RevealedOnMap && pad.activations == 0, "reveal does not override network seal");
            state.flags = 0; state.enemies = 1;
            ReconcileRoomMapTeleport(room, 0);
            state.enemies = 0; room.IsSealed = true;
            ReconcileRoomMapTeleport(room, 0);
            room.IsSealed = false; GameManager.Instance.PrimaryPlayer.IsInCombat = true;
            ReconcileRoomMapTeleport(room, 0);
            Check(pad.activations == 0, "enemy, seal or local combat");
            GameManager.Instance.PrimaryPlayer.IsInCombat = false;
            pad.dormant = true;
            ReconcileRoomMapTeleport(room, 0);
            Check(pad.activations == 1 && !icon.activeSelf, "dormant");
            pad.dormant = false; Minimap.Instance.TemporarilyPreventMinimap = true;
            ReconcileRoomMapTeleport(room, 0);
            Check(pad.activations == 2 && !icon.activeSelf, "defer icon");
            Minimap.Instance.TemporarilyPreventMinimap = false;
            ReconcileRoomMapTeleport(room, 0);
            ReconcileRoomMapTeleport(room, 0);
            Check(icon.activeSelf && Minimap.Instance.updates == 1 && room.hierarchyParent.searches == 1, "positive hit");
            pad.Bind(room, false);
            ReconcileRoomMapTeleport(room, 0);
            Check(pad.activations == 3, "lost activation");
            var miss = Room(2, false);
            ReconcileRoomMapTeleport(miss, 0);
            Time.unscaledTime = 0.499f;
            ReconcileRoomMapTeleport(miss, 0);
            Check(miss.scans == 1, "negative hit");
            Time.unscaledTime = 0.5f;
            var missingIcon = Minimap.Instance.RoomToTeleportMap[miss];
            Minimap.Instance.RoomToTeleportMap.Remove(miss);
            ReconcileRoomMapTeleport(miss, 0);
            Check(miss.scans == 1 && miss.hierarchyParent.searches == 1, "expired negative without icon skips both scans");
            Minimap.Instance.RoomToTeleportMap[miss] = missingIcon;
            ReconcileRoomMapTeleport(miss, 0);
            Check(miss.scans == 2, "negative expiry");
            miss.hierarchyParent.childCount++;
            ReconcileRoomMapTeleport(miss, 0);
            Check(miss.scans == 3, "hierarchy stamp");
            pad.Bind(miss, true);
            Check(CachedMapPad(room) == null, "wrong room");
            miss.hierarchyParent.child = pad; miss.forceTeleportersActive = true;
            Check(HasActiveMapTeleporter(miss, false), "request rechecks count-neutral attachment");
            miss.hierarchyParent.child = null;
            Check(!HasActiveMapTeleporter(miss, false), "request rechecks removal");
            pad.Bind(room, true); pad.transform.parent = new Transform();
            Check(CachedMapPad(room) == null, "reparent");
            mapPadBindings.Clear();
            ReconcileRoomMapTeleport(room, 0);
            ReconcileRoomMapTeleport(miss, 0);
            Measure("room.positive", 32000, delegate { ReconcileRoomMapTeleport(room, 0); return pad.activations; }, true);
            Measure("room.negative", 32000, delegate { ReconcileRoomMapTeleport(miss, 0); return miss.scans; }, true);
            Measure("room.retry", 12000, delegate { Time.unscaledTime += 0.5f; ReconcileRoomMapTeleport(miss, 0); return miss.scans; }, true);
            foreach (int count in new int[] { 8, 96 })
            {
                var rooms = new List<RoomHandler>();
                for (int index = 0; index < count; index++) rooms.Add(Room(count * 2 + index, index % 2 == 0));
                Measure("room.mixed." + count, 4096, delegate {
                    foreach (var current in rooms) ReconcileRoomMapTeleport(current, 0);
                    return rooms.Count;
                }, true);
            }
        }

        void Shops()
        {
            var first = new NpcShopState { kind = 2 };
            var fallback = new NpcShopState { kind = 3 };
            var restored = npcShopRecoveryState.npcShopRestored = new NpcShopRecovery();
            restored.initial.AddRange(new NpcShopState[] { null, fallback, new NpcShopState { kind = 2, position = new Vector2(0, 1) }, first, new NpcShopState { kind = 2 } });
            var pending = new NpcShopRuntime { pending = new NpcShopState { kind = 2 }, initial = fallback };
            npcShopRuntimes.Add(0, pending);
            npcShopRuntimes.Add(1, new NpcShopRuntime { initial = first, started = true });
            npcShopRuntimes.Add(2, new NpcShopRuntime { shop = null, pending = first });
            var saved = CaptureNpcShopRecovery(null);
            Check(saved.shops.Count == 2 && saved.shops[0] == pending.pending && saved.shops[1] == first && saved.initial[0] == first, "first matching shop");
            pending.pending.kind = 4;
            Check(CaptureNpcShopRecovery(null).initial[0] == fallback, "initial fallback");
            npcShopRecoveryState.npcShopRestored = null;
            Check(CaptureNpcShopRecovery(null).initial[0] == fallback, "no restored shop");
            npcShopRecoveryState.npcShopRestored = (NpcShopRecovery)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NpcShopRecovery));
            Check(CaptureNpcShopRecovery(null).initial[0] == fallback, "no restored initial list");
            npcShopRecoveryState.npcShopRestored = restored;
            pending.initial = null;
            Check(CaptureNpcShopRecovery(null).initial.Count == 1, "no invented initial state");
            pending.initial = fallback;
            Measure("shop.pending", 8192, delegate { var current = CaptureNpcShopRecovery(null); escaped = current; return current.initial.Count; });
        }

        static byte[] Packet(CheckpointSender sender, int offset, byte kind, byte slot = 1, byte clone = 0)
        {
            return Flow.BuildCheckpointPacket(kind, slot, 4, 3, Identity, HostId, ProcessId, sender, offset, clone);
        }
        static void CheckPacket(byte[] packet, byte kind, byte slot, Guid process, byte clone, CheckpointSender sender = null, int offset = 0)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(WireProtocol.Magic); writer.Write((byte)14); writer.Write(kind); writer.Write(slot); writer.Write((byte)255);
                writer.Write(4u); writer.Write(3);
                writer.Write(Identity.ToByteArray()); writer.Write(HostId.ToByteArray()); writer.Write(process.ToByteArray());
                if (sender == null)
                {
                    writer.Write(0L); writer.Write(clone); writer.Write(new byte[31]);
                }
                else
                {
                    writer.Write(sender.bytes.Length | (sender.rawLength == 0 ? 0 : int.MinValue)); writer.Write(offset);
                    writer.Write(sender.digest);
                    if (sender.rawLength != 0) writer.Write(sender.rawLength);
                    writer.Write(sender.bytes, offset, Math.Min(896, sender.bytes.Length - offset));
                }
                Check(packet.SequenceEqual(stream.ToArray()), "checkpoint bytes including GUIDs, reserved bytes and tail");
            }
        }
        static void Send(CheckpointTransferAccess port, CheckpointSender sender, byte slot)
        {
            port.Now += 0.25f;
            Flow.SendCheckpointChunks(port, sender, 7, slot, 4, 3, Identity, HostId, ProcessId, port.Endpoint);
        }
        static void Transfer(byte[] raw, byte[] compressed)
        {
            var digest = CheckpointSender.PlaintextDigest(raw);
            var barrier = new Barrier { floor = new FloorDescriptor { cloneSlot = 4 }, id = Identity };
            var controls = new CheckpointTransferAccess { Hosting = true, Host = barrier, Now = 0.249f };
            Guid[] processes = { Guid.Empty, ProcessId, Identity, HostId };
            for (int slot = 1; slot <= 3; slot++)
                barrier.roster.Add(processes[slot], new Peer { assignedSlot = slot, processIdentity = processes[slot], handle = new PeerHandle { id = slot } });
            Flow.TickCheckpointBarrier(controls);
            Check(controls.sent == 0, "control pacing");
            byte expectedKind = 1;
            controls.inspect = delegate(byte[] packet) {
                byte slot = (byte)(controls.sent % 3 + 1);
                CheckPacket(packet, expectedKind, slot, processes[slot], expectedKind == 8 ? (byte)0 : barrier.floor.cloneSlot);
            };
            foreach (byte clone in new byte[] { 4, 0, 2, 3 })
            {
                barrier.floor.cloneSlot = clone;
                barrier.capturing = clone == 0 || clone == 3;
                expectedKind = barrier.capturing ? (byte)3 : (byte)1;
                controls.Now = barrier.lastSend + 0.25f;
                Flow.TickCheckpointBarrier(controls);
            }
            Check(controls.sent == 12, "three seats alternate prepare/capture");
            expectedKind = 8;
            Flow.CancelCheckpointTransactions(controls);
            Check(controls.sent == 15 && controls.Host == null, "cancel clears clone");
            controls.inspect = null;
            Measure("control.three104", 8192, delegate {
                controls.Host = barrier; Flow.CancelCheckpointTransactions(controls); return controls.observed;
            }, true);
            var port = new CheckpointTransferAccess { IsClient = true };
            Flow.HandleCheckpointPacket(port, Packet(null, 0, 1, 2, 3), port.Endpoint);
            Check(port.Client == null && port.clones == 0, "wrong seat");
            Flow.HandleCheckpointPacket(port, Packet(null, 0, 1, 1, 3), port.Endpoint);
            Check(port.Client != null && port.clones == 3, "clone slot");
            port.inspect = delegate(byte[] packet) { CheckPacket(packet, 2, 1, ProcessId, 0); };
            port.Now = 0.25f; Flow.TickCheckpointBarrier(port);
            Check(port.sent == 1, "quiet resets clone");
            port.inspect = null;
            Check(!Flow.IsCompleteCheckpointPacket(Packet(null, 0, 3, 1, 5)), "invalid clone");
            var zipped = new CheckpointSender(raw, compressed, digest);
            Flow.HandleCheckpointPacket(port, Packet(zipped, 0, 7), port.Endpoint);
            Check(port.restored == 0, "not negotiated");
            port.HostPeer.checkpointDeflate = true;
            Flow.HandleCheckpointPacket(port, Packet(zipped, 0, 7), port.Endpoint);
            Check(port.restored == 1, "negotiated");
            foreach (var stored in new byte[][] { raw, compressed })
            {
                var sender = new CheckpointSender(raw, stored, digest);
                var receiver = (CheckpointReceiver)null;
                int header = stored == raw ? 104 : 108;
                int last = (stored.Length - 1) / 896 * 896;
                var first = Packet(sender, 0, 4);
                var tail = Packet(sender, last, 4);
                CheckPacket(first, 4, 1, ProcessId, 0, sender);
                CheckPacket(tail, 4, 1, ProcessId, 0, sender, last);
                Check(first.Length == header + 896 && tail.Length == header + stored.Length - last && first[4] == 14 && first[7] == 255
                    && EnvelopeCodec.ReadGuid(first, 16) == Identity && EnvelopeCodec.ReadGuid(first, 32) == HostId && EnvelopeCodec.ReadGuid(first, 48) == ProcessId, "header and tail");
                Check(!Flow.IsCompleteCheckpointPacket(first.Take(first.Length - 1).ToArray()), "short chunk");
                var damaged = (byte[])first.Clone(); damaged[header + 1] ^= 1;
                Check(!Flow.ReceiveCheckpointChunk(ref receiver, damaged), "partial");
                for (int offset = 896; offset <= last; offset += 896)
                    Check(!Flow.ReceiveCheckpointChunk(ref receiver, Packet(sender, offset, 4)), "corrupt body");
                Check(receiver.received == 0 && receiver.bytes == null, "restart after corruption");
                for (int offset = last; offset >= 0; offset -= 896)
                    Check(Flow.ReceiveCheckpointChunk(ref receiver, Packet(sender, offset, 4)) == (offset == 0), "out-of-order retry");
                Check(receiver.bytes.SequenceEqual(raw) && Flow.ReceiveCheckpointChunk(ref receiver, tail), "duplicate and exact plaintext");
                int position = 0;
                port.inspect = delegate(byte[] packet) {
                    CheckPacket(packet, 7, 1, ProcessId, 0, sender, position);
                    position += 896;
                };
                while (sender.passes == 0) Send(port, sender, 1);
                Check(position == last + 896, "complete pass");
                port.inspect = null;
                Measure("chunks.pass." + header, 1024, delegate {
                    int before = sender.passes;
                    do { Send(port, sender, 1); } while (sender.passes == before);
                    return port.observed;
                }, true);
            }
            var other = new CheckpointSender(raw, raw, digest);
            var blocked = new CheckpointTransferAccess { rejectAt = 1 };
            Send(blocked, other, 2);
            Check(other.cursor == 896 && other.passes == 0, "disconnect holds cursor");
            foreach (var rejection in new[] { SendResult.WouldBlock, SendResult.Dropped, SendResult.Failed })
            {
                blocked.result = rejection; Send(blocked, other, 2);
                Check(other.cursor == 896 && other.passes == 0, "rejection holds cursor");
            }
            var nested = new CheckpointTransferAccess();
            var rawPeer = new CheckpointSender(raw, raw, digest);
            bool checkedNested = false;
            blocked.inspect = delegate(byte[] packet) {
                if (checkedNested) return;
                var held = (byte[])packet.Clone();
                Send(nested, rawPeer, 1);
                Send(nested, zipped, 3);
                Check(packet.SequenceEqual(held) && packet[6] == 2 && BitConverter.ToInt32(packet, 68) == 896, "reentrant isolation");
                checkedNested = true;
            };
            blocked.result = SendResult.BufferConsumed; Send(blocked, other, 2);
            Check(checkedNested && other.cursor == 25 * 896 && rawPeer.cursor == 24 * 896 && zipped.passes == 1 && zipped.cursor == 0, "budget and independent seats");
            nested.Steam = true; Send(nested, zipped, 3);
            Check(nested.suppressed == 1, "steam throttle");
            nested.Now += 3; Send(nested, zipped, 3);
            Check(zipped.passes == 2, "receipt retry");
            var single = new CheckpointSender(raw.Take(896).ToArray());
            var host = new CheckpointTransferAccess { Hosting = true, Host = new Barrier { floor = new FloorDescriptor(), id = Identity, capturing = true } };
            host.Host.roster.Add(Identity, host.HostPeer);
            var upload = Packet(single, 0, 4);
            host.inspect = delegate(byte[] packet) { CheckPacket(packet, 5, 1, ProcessId, 0); };
            Flow.HandleCheckpointPacket(host, Packet(single, 0, 4, 2), host.Endpoint);
            Check(host.sent == 0, "no wrong-seat receipt");
            Flow.HandleCheckpointPacket(host, upload, host.Endpoint);
            Check(host.sent == 1, "receipt");
            host.inspect = null;
            Measure("chunks.raw896", 16000, delegate { Send(port, single, 1); return port.observed; }, true);
            Measure("control.receipt104", 16000, delegate { Flow.HandleCheckpointPacket(host, upload, host.Endpoint); return host.sent; }, true);
        }

        static void Compression()
        {
            byte[] noise = new byte[65536], raw = new byte[65536];
            new Random(42).NextBytes(noise);
            for (int start = 0; start < raw.Length; start += 4096) Buffer.BlockCopy(noise, 0, raw, start, 4096);
            var compressed = CheckpointDeflate.TryCompress(raw, MaxRecoveryBytes);
            byte[] plain;
            Check(compressed != null && CheckpointDeflate.TryCompress(noise, MaxRecoveryBytes) == null, "raw fallback");
            Check(CheckpointDeflate.TryExpand(compressed, raw.Length, MaxRecoveryBytes, out plain) && raw.SequenceEqual(plain), "independent compressed result");
            Check(!CheckpointDeflate.TryExpand(compressed.Take(compressed.Length - 1).ToArray(), raw.Length, MaxRecoveryBytes, out plain)
                && !CheckpointDeflate.TryExpand(compressed.Concat(new byte[] { 0 }).ToArray(), raw.Length, MaxRecoveryBytes, out plain), "truncation and trailing data");
            Check(!CheckpointDeflate.ValidLengths(10, 255, 256) && CheckpointDeflate.ValidLengths(4, 256, 256)
                && !CheckpointDeflate.ValidLengths(4, 257, 1024) && !CheckpointDeflate.ValidLengths(128, 1024, 1023)
                && CheckpointDeflate.ValidLengths(772, 896, 896) && !CheckpointDeflate.ValidLengths(773, 896, 896), "limits and 12 percent with header");
            Transfer(raw, compressed);
            Measure("compress.65536.to." + compressed.Length, 128, delegate { var output = CheckpointDeflate.TryCompress(raw, MaxRecoveryBytes); escaped = output; return output.Length; });
            Measure("compress.65536.noise", 100, delegate { Check(CheckpointDeflate.TryCompress(noise, MaxRecoveryBytes) == null, "noise"); return 1; });
            Measure("expand.65536", 256, delegate { byte[] output; Check(CheckpointDeflate.TryExpand(compressed, raw.Length, MaxRecoveryBytes, out output), "expand"); escaped = output; return output.Length; });
            Measure("file.pack.65536", 256, delegate { var output = PackRecoveryFile(1, raw); escaped = output; return output.Length; });
            Measure("writer.wait.65536", 256, delegate { WriteRecoveryFile("host", 1, raw); return raw.Length; });
        }

        static readonly ManualResetEvent entered = new ManualResetEvent(false), release = new ManualResetEvent(false);
        static bool failWrite;
        static byte[] written;
        static void Write(string path, byte kind, byte[] payload)
        {
            entered.Set();
            if (!release.WaitOne(5000)) throw new TimeoutException();
            if (failWrite) throw new IOException("injected");
            written = PackRecoveryFile(kind, payload);
        }
        void Publication()
        {
            IsClient = false; hosting = true;
            var old = new HostCheckpoint(); var next = new HostCheckpoint();
            checkpointHandoff.OfferCheckpoint(old); checkpointHandoff.StageCheckpoint(next);
            failWrite = true;
            var thread = new Thread(delegate() { TickHostCheckpoints(0); });
            thread.Start();
            Check(entered.WaitOne(5000) && availableHostCheckpoint == old && pendingHostCheckpoint == next && hostCheckpointWrites == 0, "wait before publication");
            release.Set(); thread.Join();
            Check(availableHostCheckpoint == old && pendingHostCheckpoint == next && hostCheckpointWrites == 0 && hostCheckpointRetry == Time.unscaledTime + 5, "write failure retains previous checkpoint");
            failWrite = false; TickHostCheckpoints(0);
            Check(availableHostCheckpoint == old, "no early publish retry");
            Time.unscaledTime += 5; TickHostCheckpoints(0);
            Check(availableHostCheckpoint == next && pendingHostCheckpoint == null && hostCheckpointWrites == 1
                && BitConverter.ToInt32(UnpackRecoveryFile(1, written), 0) == next.layout, "publish after successful retry");
            written[written.Length - 1] ^= 1;
            Check(UnpackRecoveryFile(1, written) == null, "damaged file");
        }
        static void CheckJournalBytes(ClientRecoveryJournal journal, byte[] payload)
        {
            using (var reader = new BinaryReader(new MemoryStream(payload)))
            {
                Check(reader.ReadBytes(16).SequenceEqual(journal.identity.ToByteArray())
                    && reader.ReadBytes(16).SequenceEqual(journal.host.ToByteArray()), "journal identity GUIDs");
                reader.BaseStream.Position = 59;
                Check(reader.ReadBytes(16).SequenceEqual(journal.incomeBranch.ToByteArray()), "income GUID");
                reader.BaseStream.Position = 91;
                Check(reader.ReadBytes(reader.ReadByte()).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(journal.address)), "sized ASCII address");
                Check(reader.ReadBytes(reader.ReadInt32()).SequenceEqual(EncodeRecoveryInventory(journal.inventory)), "inline inventory matches owned encoding");
                byte[] record = new byte[104];
                WriteVitalsRecord(record, 0, journal.slot, journal.vitals);
                Check(reader.ReadBytes(104).SequenceEqual(record), "vitals matches fresh zero-filled buffer");
                Check(reader.ReadInt32() == journal.grants.Count, "grant count");
                foreach (int id in journal.grants.OrderBy(value => value)) Check(reader.ReadInt32() == id, "ascending grants");
                Check(reader.ReadUInt16() == 0 && reader.ReadInt32() == journal.npcTransactions.Length, "no stale grant tail");
                reader.BaseStream.Position = payload.Length - 25;
                Check(reader.ReadBytes(16).SequenceEqual(journal.damageWire.ToByteArray()), "damage GUID");
            }
        }
        void Journal()
        {
            snapshot.grants.UnionWith(new[] { 900, 2, 4 });
            snapshot.inventory.modifiers.Add(new StatModifier { amount = 1, isMeatBunBuff = true });
            ValidateAddress(snapshot);
            byte[] initial = EncodeClientJournal(snapshot);
            CheckJournalBytes(snapshot, initial);
            var decoded = DecodeClientJournal(initial);
            Check(decoded.inventory.currency == 99 && decoded.inventory.modifiers[0].isMeatBunBuff && decoded.grants.SetEquals(snapshot.grants)
                && decoded.vitals.equipText == snapshot.vitals.equipText && decoded.identity == Identity && decoded.incomeBranch == HostId
                && decoded.damageWire == ProcessId && DecodeClientJournal(initial.Take(initial.Length - 1).ToArray()) == null, "journal roundtrip/truncation");
            decoded.address = "steam:76561198012345678".PadRight(64);
            ValidateAddress(decoded);
            decoded.vitals.equipText = new string('9', 47);
            byte[] longest = EncodeClientJournal(decoded);
            Check(DecodeClientJournal(longest).address == decoded.address, "64-byte address retained");
            CheckJournalBytes(decoded, longest);
            decoded.address += " ";
            bool overLimit = false;
            try { ValidateAddress(decoded); } catch (InvalidDataException) { overLimit = true; }
            Check(overLimit && SteamJoinTargets.IsSteamPeerAddress(decoded.address), "65-character address rejected by journal limit");
            decoded.address = snapshot.address;
            decoded.vitals.equipText = "7";
            decoded.grants.Clear();
            CheckJournalBytes(decoded, EncodeClientJournal(decoded));
            decoded.inventory.challenge = int.MaxValue;
            bool rejected = false;
            try { EncodeClientJournal(decoded); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "invalid inventory enum");
            decoded.inventory.challenge = 0;
            decoded.npcTransactions = new byte[65536];
            Check(DecodeClientJournal(EncodeClientJournal(decoded)).npcTransactions.Length == 65536 && EncodeClientJournal(snapshot).SequenceEqual(initial), "growth then shrink");
            decoded.grants.Clear(); decoded.grants.Add(8); decoded.vitals.equipText = "";
            nestedEncode = delegate {
                nestedEncode = null;
                byte[] bytes = EncodeClientJournal(decoded);
                CheckJournalBytes(decoded, bytes);
                var inner = DecodeClientJournal(bytes);
                Check(inner.grants.SetEquals(new[] { 8 }) && inner.vitals.equipText == "", "shorter grants and equipment");
            };
            Check(EncodeClientJournal(snapshot).SequenceEqual(initial) && nestedEncode == null, "nested encoding preserves outer bytes");
            pendingRecoveryPickupAcks.Add(2); pickupOutcomes.Add(2);
            entered.Reset(); release.Reset();
            TickClientRecoveryPersistence(0);
            Check(entered.WaitOne(5000) && acks.Count == 0 && captures == 1, "in flight");
            snapshot = DecodeClientJournal(initial); snapshot.npcTransactions[4095] = 1;
            TickClientRecoveryPersistence(2.99f);
            TickClientRecoveryPersistence(0.02f);
            Check(captures == 1 && acks.Count == 0 && !EncodeClientJournal(snapshot).SequenceEqual(initial), "unavailable while pending");
            release.Set();
            Check(CompleteClientRecoveryWrite(true) && UnpackRecoveryFile(2, written).SequenceEqual(initial) && acks.SequenceEqual(new[] { 2 }), "held bytes immutable");
            TickClientRecoveryPersistence(2.9f);
            Check(captures == 1, "three-second gate");
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == 2 && lastClientJournalBytes.Length == initial.Length
                && DecodeClientJournal(UnpackRecoveryFile(2, written)).npcTransactions[4095] == 1 && acks.Count == 1, "same length changed, no duplicate ack");
            pendingRecoveryPickupAcks.Add(4); pickupOutcomes.Add(4);
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == 2 && acks.SequenceEqual(new[] { 2, 4 }), "unchanged durable ack");
            pendingRecoveryPickupAcks.Add(900); pickupOutcomes.Add(900);
            failWrite = true; snapshot = DecodeClientJournal(initial);
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Failed && acks.Count == 2 && failedClientRecoveryWrites.Count == 1, "no ack on failure");
            snapshot = DecodeClientJournal(lastClientJournalBytes);
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Failed && acks.Count == 2 && pickupOutcomes.Contains(900)
                && pendingRecoveryPickupAcks.Contains(900), "failed same bytes not durable");
            failWrite = false;
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == 3 && acks.SequenceEqual(new[] { 2, 4, 900 }), "retry succeeds");
            snapshot = DecodeClientJournal(initial); snapshot.slot = mySlot = 2; snapshot.floor = myFloor = lastFollowedFloor = 3;
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && DecodeClientJournal(lastClientJournalBytes).slot == 2 && availableClientJournal.floor == 3, "seat and floor");
            ClientRecoveryBlocked = true; sinceLastRx = 3;
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Unavailable && SaveClientRecovery(true, true) == ClientRecoverySaveResult.Durable, "disconnect flush");
            ClientRecoveryBlocked = false;
            foreach (string transition in new[] { "floor", "seat", "path", "epoch" })
            {
                entered.Reset(); release.Reset();
                int grant = 1000 + clientRecoveryWrites;
                snapshot = DecodeClientJournal(lastClientJournalBytes);
                snapshot.grants.Add(grant); pendingRecoveryPickupAcks.Add(grant); pickupOutcomes.Add(grant);
                byte[] prior = lastClientJournalBytes;
                var priorJournal = availableClientJournal;
                int sent = acks.Count;
                Check(SaveClientRecovery(false) == ClientRecoverySaveResult.Pending && entered.WaitOne(5000), "late write started");
                if (transition == "seat") mySlot = 1;
                if (transition == "floor") lastFollowedFloor = myFloor = 4;
                if (transition == "path") clientRecoveryPath = "new-client";
                if (transition == "epoch") sessionEpoch++;
                Check(SaveClientRecovery(false) == ClientRecoverySaveResult.Pending && acks.Count == sent, "no overwrite or early ack");
                release.Set();
                Check(CompleteClientRecoveryWrite(true), "late write complete");
                if (transition == "seat" || transition == "floor")
                    Check(acks.Count == sent + 1 && acks[sent] == grant && availableClientJournal == snapshot
                        && lastClientJournalBytes.SequenceEqual(UnpackRecoveryFile(2, written)), "run-level grant survives " + transition);
                else
                    Check(acks.Count == sent && pendingRecoveryPickupAcks.Contains(grant) && pickupOutcomes.Contains(grant)
                        && lastClientJournalBytes == prior && availableClientJournal == priorJournal, "retired " + transition);
                rows.Add("late " + transition + " completion run ACKs=" + (acks.Count - sent));
                snapshot = DecodeClientJournal(initial); snapshot.slot = mySlot; snapshot.floor = myFloor; snapshot.epoch = sessionEpoch;
                snapshot.hitSequence = (uint)grant;
                int writes = clientRecoveryWrites;
                Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == writes + 1
                    && UnpackRecoveryFile(2, written).SequenceEqual(EncodeClientJournal(snapshot)), "new cut after " + transition);
            }
            snapshot = DecodeClientJournal(initial); snapshot.slot = mySlot; snapshot.floor = myFloor; snapshot.epoch = sessionEpoch;
            Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable, "stable journal primed");
            Measure("journal.same.4096", 4096, delegate {
                int writes = clientRecoveryWrites;
                Check(SaveClientRecovery(false) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == writes, "same cut");
                return captures;
            }, true);
            Measure("journal.changed.wait", 512, delegate {
                int writes = clientRecoveryWrites;
                snapshot.hitSequence++;
                written = null;
                Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == writes + 1 && written != null, "changed cut");
                return lastClientJournalBytes.Length;
            });
            byte[] small = new byte[32], large = new byte[8192];
            Measure("journal.variable.wait", 512, delegate {
                int writes = clientRecoveryWrites;
                snapshot.npcTransactions = snapshot.npcTransactions == small ? large : small;
                written = null;
                Check(SaveClientRecovery(true) == ClientRecoverySaveResult.Durable && clientRecoveryWrites == writes + 1 && written != null, "variable cut");
                return lastClientJournalBytes.Length;
            });
        }
        public static string[] Run(int trials, bool before)
        {
            rounds = trials; baseline = before;
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 415, "wire version");
            recoveryFileWriter = new RecoveryFileWriter(Write);
            try
            {
                Measure("empty", 64000, delegate { return 1; }, true);
                new EtgMultiplayerPlugin().Rooms();
                new EtgMultiplayerPlugin().Shops();
                Compression();
                new EtgMultiplayerPlugin().Publication();
                new EtgMultiplayerPlugin().Journal();
                rows.Add("PASS behavior; managed room/native seams, prebuilt journal + world/watermark checks + synthetic NPC body, synchronous transport, real queue + memory file framing");
                rows.Add("case\tround\toperations\traw_thread_B\tB/op\tp50_ns\tp99_ns\tmax_ns");
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                foreach (var measure in cases) measure();
                GC.KeepAlive(escaped); GC.KeepAlive(sink);
                return rows.ToArray();
            }
            finally { release.Set(); recoveryFileWriter.Stop(); entered.Dispose(); release.Dispose(); }
        }
    }
}
