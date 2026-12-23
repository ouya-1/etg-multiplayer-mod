using System;
using System.Collections.Generic;
using EtgMultiplayer;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayerTests
{
    internal static class StateFrameCoalesceTests
    {
        private static int checks;
        private static int failures;

        private sealed class RecordedDatagram
        {
            public PeerHandle Peer;
            public TransportSendPolicy Policy;
            public byte[] Bytes;
        }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + label);
        }

        private static byte[] MakeInner(byte opcode, int length, byte seed)
        {
            byte[] buf = new byte[length];
            buf[0] = (byte)(WireProtocol.Magic & 0xFF);
            buf[1] = (byte)((WireProtocol.Magic >> 8) & 0xFF);
            buf[2] = (byte)((WireProtocol.Magic >> 16) & 0xFF);
            buf[3] = (byte)((WireProtocol.Magic >> 24) & 0xFF);
            buf[4] = opcode;
            buf[5] = WireProtocol.Revision;
            buf[6] = 1;
            buf[7] = 0;
            for (int i = 8; i < length; i++)
                buf[i] = (byte)((seed + i * 31) & 0xFF);
            return buf;
        }

        private static bool BytesEqual(byte[] expected, byte[] actual, int actualOffset, int actualLength)
        {
            if (expected.Length != actualLength) return false;
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[actualOffset + i]) return false;
            return true;
        }

        private static byte[] MakeBatch(params byte[][] packets)
        {
            int length = StateFrameCoalesceWire.HeaderSize;
            foreach (byte[] packet in packets) length += 2 + packet.Length;
            byte[] batch = new byte[length];
            StateFrameCoalesceWire.WriteHeader(batch, 0, packets.Length);
            int position = StateFrameCoalesceWire.HeaderSize;
            foreach (byte[] packet in packets)
            {
                batch[position] = (byte)packet.Length;
                batch[position + 1] = (byte)(packet.Length >> 8);
                Buffer.BlockCopy(packet, 0, batch, position + 2, packet.Length);
                position += 2 + packet.Length;
            }
            return batch;
        }

        private static void TestCoalesceRoundTripAndSavings()
        {
            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = new Guid("11223344-5566-7788-99aa-bbccddeeff00");
            uint epoch = 42u;
            ushort floor = 3;
            uint origin = 7u;

            byte[][] inputs = new byte[][]
            {
                MakeInner(0x10, 48, 11),
                MakeInner(0xC2, 68, 22),
                MakeInner(0x8B, 24, 33),
                MakeInner(0xAC, 36, 44),
                MakeInner(0xAD, 40, 55),
                MakeInner(0xB0, 32, 66),
                MakeInner(0xC2, 36, 77),
            };

            List<RecordedDatagram> sent = new List<RecordedDatagram>();
            StateFrameCoalescer.SliceSendCallback sendCb = delegate(PeerHandle p, TransportSendPolicy pol,
                byte[] buf, int off, int cnt)
            {
                byte[] copy = new byte[cnt];
                Buffer.BlockCopy(buf, off, copy, 0, cnt);
                sent.Add(new RecordedDatagram { Peer = p, Policy = pol, Bytes = copy });
                return SendResult.Sent;
            };

            int rawPayloadSum = 0;
            for (int i = 0; i < inputs.Length; i++)
            {
                rawPayloadSum += inputs[i].Length;
                bool queued = coalescer.TryEnqueue(peer, inputs[i], 0, inputs[i].Length,
                    floor, epoch, sessionId, origin, sendCb);
                Check(queued, "enqueue small State packet #" + i);
            }
            Check(sent.Count == 0, "buffered until FlushFrame");
            Check(coalescer.PendingSubPacketsFor(peer) == inputs.Length, "pending sub-packet count matches");

            coalescer.FlushFrame(sendCb, null, null);
            Check(sent.Count == 1, "7 State packets coalesced into 1 datagram");
            Check(coalescer.PendingSubPacketsFor(peer) == 0, "pending cleared after FlushFrame");
            Check(sent[0].Policy.Channel == ChannelId.State
                && sent[0].Policy.Delivery == DeliveryKind.UnreliableNoDelay,
                "coalesced datagram uses State/UnreliableNoDelay");

            // Validate outer WorldEnvelope
            WireEnvelope env;
            string err;
            Check(EnvelopeCodec.TryRead(sent[0].Bytes, sent[0].Bytes.Length, out env, out err),
                "outer WorldEnvelope valid: " + err);
            Check(env.Scope == WireProtocol.ScopeFloor && env.Floor == floor
                && env.SessionEpoch == epoch && env.OriginBindingId == origin
                && env.WireSessionId.Equals(sessionId), "outer WorldEnvelope metadata preserved");
            Check(env.InnerLength <= WireProtocol.MaxInnerPayload, "inner length <= 1164 B");
            Check(sent[0].Bytes[env.InnerOffset + 4] == StateFrameCoalesceWire.Message,
                "inner opcode is 0x2C");

            // Unpack and verify byte-for-byte lossless restoration
            StateFrameCoalesceWire.CoalescedSubPacket[] slices =
                new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
            int unpackedCount;
            Check(StateFrameCoalesceWire.TryUnpackSlices(sent[0].Bytes, env.InnerOffset, env.InnerLength,
                slices, out unpackedCount), "TryUnpackSlices succeeds");
            Check(unpackedCount == inputs.Length, "unpacked count == 7");
            for (int i = 0; i < inputs.Length; i++)
            {
                Check(slices[i].Opcode == inputs[i][4], "slice #" + i + " opcode matches");
                Check(BytesEqual(inputs[i], sent[0].Bytes, slices[i].Offset, slices[i].Length),
                    "slice #" + i + " payload byte-for-byte lossless");
            }

            // Report exact savings
            int uncoalescedPackets = inputs.Length;
            int coalescedPackets = sent.Count;
            int uncoalescedWireBytes = inputs.Length * WireProtocol.EnvelopeSize + rawPayloadSum;
            int coalescedWireBytes = sent[0].Bytes.Length;
            int uncoalescedFramingBytes = inputs.Length * WireProtocol.EnvelopeSize;
            int coalescedFramingBytes = coalescedWireBytes - rawPayloadSum;
            int savedBytes = uncoalescedWireBytes - coalescedWireBytes;
            Check(savedBytes == coalescer.EnvelopeBytesSaved && savedBytes > 0,
                "EnvelopeBytesSaved matches exact wire byte reduction");
            Console.WriteLine(string.Format(
                "SAVINGS_7MSG packets={0}->{1} (-{2:0.0}%) wireBytes={3}->{4} (-{5}B / -{6:0.0}%) framingBytes={7}->{8} (-{9:0.0}%)",
                uncoalescedPackets, coalescedPackets,
                100.0 * (uncoalescedPackets - coalescedPackets) / uncoalescedPackets,
                uncoalescedWireBytes, coalescedWireBytes, savedBytes,
                100.0 * savedBytes / uncoalescedWireBytes,
                uncoalescedFramingBytes, coalescedFramingBytes,
                100.0 * (uncoalescedFramingBytes - coalescedFramingBytes) / uncoalescedFramingBytes));
        }

        private static void TestSingleMessageDirectRawBypass()
        {
            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = Guid.NewGuid();
            byte[] single = MakeInner(0xC2, 48, 99);

            List<byte[]> sent = new List<byte[]>();
            StateFrameCoalescer.SliceSendCallback sendCb = delegate(PeerHandle p, TransportSendPolicy pol,
                byte[] buf, int off, int cnt)
            {
                byte[] copy = new byte[cnt];
                Buffer.BlockCopy(buf, off, copy, 0, cnt);
                sent.Add(copy);
                return SendResult.Sent;
            };

            Check(coalescer.TryEnqueue(peer, single, 0, single.Length, 2, 10u, sessionId, 3u, sendCb),
                "single State packet enqueued");
            coalescer.FlushFrame(sendCb, null, null);
            Check(sent.Count == 1, "single packet flushed as 1 datagram");
            Check(sent[0].Length == WireProtocol.EnvelopeSize + single.Length,
                "single packet has 0 extra framing bytes");
            Check(sent[0][WireProtocol.EnvelopeSize + 4] == 0xC2,
                "single packet keeps original 0xC2 opcode without 0x2C wrapper");
            Check(BytesEqual(single, sent[0], WireProtocol.EnvelopeSize, single.Length),
                "single packet payload exact match");
            Check(coalescer.DirectRawDatagramsSent == 1 && coalescer.CoalescedDatagramsSent == 0,
                "direct raw counter incremented, coalesced counter stays 0");
        }

        private static void TestEligibilityAndReliableIsolation()
        {
            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = Guid.NewGuid();

            // Control (ReliableNoNagle / UnreliableNoDelay) & Event (ReliableNoNagle) & ScopeRun & PlayerState & Oversized
            byte[] controlHello = MakeInner(0x09, 32, 1);        // Control
            byte[] controlHeartbeat = MakeInner(0x02, 24, 2);    // Control
            byte[] controlFloorSync = MakeInner(0x05, 24, 3);    // Control
            byte[] eventEnemySpawn = MakeInner(0x11, 48, 4);     // Event ReliableNoNagle
            byte[] eventShop = MakeInner(0x7C, 40, 5);           // Event ReliableNoNagle
            byte[] eventToadie = MakeInner(0xCE, 32, 6);         // Event ReliableNoNagle
            byte[] runScopedState = MakeInner(0xCF, 32, 7);      // State but ScopeRun (BossMusic)
            byte[] runScopedStats = MakeInner(0x22, 44, 8);      // State but ScopeRun (RunStats)
            byte[] playerPose = MakeInner(0x01, 56, 9);          // MsgPlayerState (lobby/pose fast path)
            byte[] nestedCoalesce = MakeInner(0x2C, 40, 10);     // MsgStateCoalescedBatch itself
            byte[] nestedEnvelope = MakeInner(0x0F, 64, 11);     // MsgWorldEnvelope
            byte[] oversizedState = MakeInner(0x10, 600, 12);    // >= CoalesceThresholdBytes (576)
            byte[] packedShot = MakeInner(0x30, 80, 13);
            packedShot[6] = 0x82;                                // Packed ShotRecordLayout bit set

            byte[][] disallowed = new byte[][]
            {
                controlHello, controlHeartbeat, controlFloorSync,
                eventEnemySpawn, eventShop, eventToadie,
                runScopedState, runScopedStats, playerPose,
                nestedCoalesce, nestedEnvelope, oversizedState, packedShot
            };

            for (int i = 0; i < disallowed.Length; i++)
            {
                bool queued = coalescer.TryEnqueue(peer, disallowed[i], 0, disallowed[i].Length,
                    1, 1u, sessionId, 1u, null);
                Check(!queued, "disallowed packet #" + i + " (0x" + disallowed[i][4].ToString("X2") + ") rejected from coalescing");
            }
            Check(coalescer.PendingSubPacketsFor(peer) == 0, "no disallowed packet entered buffer");
        }

        private static void TestProjectileDirectSplitAndLegacyReceive()
        {
            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = Guid.NewGuid();
            byte[] ordinary = MakeInner(0xC2, 32, 1);
            byte[] projectile = MakeInner(0x30, 68, 2);
            byte[] seal = MakeInner(0x30, 16, 3);
            seal[6] = 0;
            byte[] shot = MakeInner(0x77, 76, 4);
            byte[] packedProjectile = MakeInner(0x30, 80, 5);
            packedProjectile[6] = 0x82;
            byte[] packedShot = MakeInner(0x77, 88, 6);
            packedShot[6] = 0x82;
            List<byte> submitted = new List<byte>();
            StateFrameCoalescer.SliceSendCallback send = delegate(PeerHandle target, TransportSendPolicy policy,
                byte[] packet, int offset, int length)
            {
                submitted.Add(packet[offset + WireProtocol.EnvelopeSize + 4]);
                return SendResult.Sent;
            };
            Check(coalescer.TryEnqueue(peer, ordinary, 0, ordinary.Length, 1, 1, sessionId, 1, send),
                "ordinary packet remains buffered during projectile direct split");
            foreach (byte[] packet in new[] { projectile, seal, shot, packedProjectile, packedShot })
            {
                Check(!StateFrameCoalesceWire.IsEligible(packet, 0, packet.Length),
                    "projectile send eligibility excludes 0x" + packet[4].ToString("X2") + " count=" + packet[6]);
                byte[] padded = new byte[packet.Length + 5];
                Buffer.BlockCopy(packet, 0, padded, 3, packet.Length);
                Check(!StateFrameCoalesceWire.IsEligible(padded, 3, packet.Length),
                    "projectile direct split also respects nonzero slice offset");
                Check(!coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, sessionId, 1, send),
                    "projectile never enters per-peer frame buffer");
                Check(coalescer.PendingSubPacketsFor(peer) == 1 && submitted.Count == 0,
                    "projectile rejection neither flushes nor replaces pending ordinary state");
            }
            foreach (byte[] packet in new[] { projectile, seal, shot, MakeInner(0x78, 28, 7) })
            {
                if (coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, sessionId, 1, send)) continue;
                byte[] datagram = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 1, 1, sessionId, 1);
                send(peer, default(TransportSendPolicy), datagram, 0, datagram.Length);
            }
            Check(submitted.Count == 4 && submitted[0] == 0x30 && submitted[1] == 0x30
                && submitted[2] == 0x77 && submitted[3] == 0x78,
                "direct dispatcher submits birth seal shot end without a frame flush");
            coalescer.FlushFrame(send, null, null);
            Check(submitted.Count == 5 && submitted[4] == 0xC2,
                "only ordinary state waits until frame flush");
            byte[] legacy = MakeBatch(projectile, seal, shot);
            var slices = new StateFrameCoalesceWire.CoalescedSubPacket[3];
            int count;
            Check(StateFrameCoalesceWire.TryUnpackSlices(legacy, 0, legacy.Length, slices, out count) && count == 3,
                "legacy 0x2C projectile seal and player shot batch remains decodable");
            Check(slices[0].Opcode == 0x30 && slices[1].Opcode == 0x30 && slices[2].Opcode == 0x77
                && slices[1].Length == seal.Length, "legacy batch preserves seal and shot slices");
            Check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(legacy, 0, legacy.Length),
                "legacy projectile batch retains realtime receive priority");
            foreach (byte[] packed in new[] { packedProjectile, packedShot })
            {
                byte[] malformed = MakeBatch(ordinary, packed);
                Check(!StateFrameCoalesceWire.IsValidPacket(malformed, 0, malformed.Length),
                    "legacy decoder still rejects packed projectile sub-packets");
            }
        }

        private static void TestOverflowAutoFlushAndMtuBound()
        {
            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = Guid.NewGuid();

            List<byte[]> sent = new List<byte[]>();
            StateFrameCoalescer.SliceSendCallback sendCb = delegate(PeerHandle p, TransportSendPolicy pol,
                byte[] buf, int off, int cnt)
            {
                byte[] copy = new byte[cnt];
                Buffer.BlockCopy(buf, off, copy, 0, cnt);
                sent.Add(copy);
                return SendResult.Sent;
            };

            // 5 packets of 400 B each: 8 + 2*(2+400)=812 <= 1164; 3rd would be 1214 > 1164 -> auto-flush!
            // Expected: batch 1 (2 msgs), batch 2 (2 msgs), flush frame (1 raw msg) = 3 datagrams, all <= 1200 B.
            for (int i = 0; i < 5; i++)
            {
                byte[] pkt = MakeInner(0xC2, 400, (byte)(i + 1));
                Check(coalescer.TryEnqueue(peer, pkt, 0, pkt.Length, 4, 9u, sessionId, 2u, sendCb),
                    "enqueue 400B packet #" + i);
            }
            Check(sent.Count == 2, "two mid-frame auto-flushes triggered");
            coalescer.FlushFrame(sendCb, null, null);
            Check(sent.Count == 3, "final single packet flushed at frame end");

            int totalRecovered = 0;
            StateFrameCoalesceWire.CoalescedSubPacket[] slices =
                new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
            for (int d = 0; d < sent.Count; d++)
            {
                Check(sent[d].Length <= WireProtocol.DatagramBudget, "datagram #" + d + " <= 1200 B MTU");
                WireEnvelope env;
                string err;
                Check(EnvelopeCodec.TryRead(sent[d], sent[d].Length, out env, out err), "datagram #" + d + " envelope valid");
                if (sent[d][env.InnerOffset + 4] == StateFrameCoalesceWire.Message)
                {
                    int c;
                    Check(StateFrameCoalesceWire.TryUnpackSlices(sent[d], env.InnerOffset, env.InnerLength, slices, out c),
                        "datagram #" + d + " unpacks");
                    totalRecovered += c;
                }
                else
                {
                    Check(sent[d][env.InnerOffset + 4] == 0xC2, "last datagram is direct raw 0xC2");
                    totalRecovered += 1;
                }
            }
            Check(totalRecovered == 5, "all 5 packets recovered across split batches");
        }

        private static void TestMalformedAndMaliciousRejection()
        {
            StateFrameCoalesceWire.CoalescedSubPacket[] slices =
                new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
            int count;

            byte[] validA = MakeInner(0xC2, 24, 1);
            byte[] validB = MakeInner(0xC2, 24, 2);
            byte[] validBatch = MakeBatch(validA, validB);
            Check(StateFrameCoalesceWire.IsValidPacket(validBatch, 0, validBatch.Length), "baseline valid batch accepted");

            // 1. Recursive nested 0x2C inside 0x2C
            byte[] nested = MakeBatch(validA, validBatch);
            Check(!StateFrameCoalesceWire.IsValidPacket(nested, 0, nested.Length), "nested 0x2C rejected");
            Check(!StateFrameCoalesceWire.TryUnpackSlices(nested, 0, nested.Length, slices, out count),
                "TryUnpackSlices rejects nested 0x2C");

            // 2. Nested WorldEnvelope (0x0F) inside 0x2C
            byte[] nestedEnv = MakeBatch(validA, MakeInner(0x0F, 48, 3));
            Check(!StateFrameCoalesceWire.IsValidPacket(nestedEnv, 0, nestedEnv.Length), "nested 0x0F rejected");

            // 3. Smuggled Control (0x09) or Event (0x7C) inside 0x2C
            byte[] smuggledCtrl = MakeBatch(validA, MakeInner(0x09, 24, 4));
            Check(!StateFrameCoalesceWire.IsValidPacket(smuggledCtrl, 0, smuggledCtrl.Length), "smuggled Control rejected");
            byte[] smuggledEvent = MakeBatch(validA, MakeInner(0x7C, 24, 5));
            Check(!StateFrameCoalesceWire.IsValidPacket(smuggledEvent, 0, smuggledEvent.Length), "smuggled Event rejected");

            // 4. Truncated payload
            Check(!StateFrameCoalesceWire.IsValidPacket(validBatch, 0, validBatch.Length - 1), "truncated by 1 byte rejected");
            Check(!StateFrameCoalesceWire.IsValidPacket(validBatch, 0, 7), "header shorter than 8B rejected");

            // 5. Trailing garbage byte
            byte[] trailing = new byte[validBatch.Length + 1];
            Buffer.BlockCopy(validBatch, 0, trailing, 0, validBatch.Length);
            Check(!StateFrameCoalesceWire.IsValidPacket(trailing, 0, trailing.Length), "trailing garbage rejected");

            // 6. Zero-length sub-packet
            byte[] zeroSub = new byte[StateFrameCoalesceWire.HeaderSize + 2 + 2 + validA.Length];
            StateFrameCoalesceWire.WriteHeader(zeroSub, 0, 2);
            zeroSub[8] = 0; zeroSub[9] = 0;
            zeroSub[10] = (byte)validA.Length; zeroSub[11] = 0;
            Buffer.BlockCopy(validA, 0, zeroSub, 12, validA.Length);
            Check(!StateFrameCoalesceWire.IsValidPacket(zeroSub, 0, zeroSub.Length), "zero-length sub-packet rejected");

            // 7. Count == 0 or Count == 1 or Count > MaxSubPackets
            byte[] count1 = (byte[])validBatch.Clone(); count1[6] = 1;
            Check(!StateFrameCoalesceWire.IsValidPacket(count1, 0, count1.Length), "count=1 rejected");
            byte[] count0 = (byte[])validBatch.Clone(); count0[6] = 0;
            Check(!StateFrameCoalesceWire.IsValidPacket(count0, 0, count0.Length), "count=0 rejected");
            byte[] countTooHigh = (byte[])validBatch.Clone(); countTooHigh[6] = 65;
            Check(!StateFrameCoalesceWire.IsValidPacket(countTooHigh, 0, countTooHigh.Length), "count=65 rejected");

            // 8. Over-MTU (> 1164 B) payload
            byte[] overMtu = new byte[WireProtocol.MaxInnerPayload + 1];
            StateFrameCoalesceWire.WriteHeader(overMtu, 0, 2);
            Check(!StateFrameCoalesceWire.IsValidPacket(overMtu, 0, overMtu.Length), "over-MTU (>1164B) rejected");

            // 9. Bad version / non-zero reserved flags / bad magic
            byte[] badVer = (byte[])validBatch.Clone(); badVer[5] = 2;
            Check(!StateFrameCoalesceWire.IsValidPacket(badVer, 0, badVer.Length), "bad format version rejected");
            byte[] badFlags = (byte[])validBatch.Clone(); badFlags[7] = 1;
            Check(!StateFrameCoalesceWire.IsValidPacket(badFlags, 0, badFlags.Length), "non-zero reserved flags rejected");
            byte[] badMagic = (byte[])validBatch.Clone(); badMagic[0] ^= 0xFF;
            Check(!StateFrameCoalesceWire.IsValidPacket(badMagic, 0, badMagic.Length), "bad magic rejected");
        }

        private static void TestCoalescerRealtimeIndependence()
        {
            foreach (bool mixed in new[] { false, true })
            {
                StateFrameCoalescer coalescer = new StateFrameCoalescer(2);
                PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
                Guid sessionId = Guid.NewGuid();
                byte[] ordinary = MakeInner(0xC2, 32, 1);
                byte[] realtime = MakeInner(0x10, 48, 2);
                int calls = 0;
                SendResult outcome = SendResult.Sent;
                StateFrameCoalescer.SliceSendCallback send = delegate(PeerHandle target, TransportSendPolicy policy,
                    byte[] packet, int offset, int length) { calls++; return outcome; };
                Action<bool> flush = delegate(bool critical)
                {
                    byte[] packet = critical ? realtime : ordinary;
                    Check(coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, sessionId, 1, send),
                        "coalescer independence enqueue critical=" + critical + " mixed=" + mixed);
                    if (mixed)
                        Check(coalescer.TryEnqueue(peer, ordinary, 0, ordinary.Length, 1, 1, sessionId, 1, send),
                            "coalescer independence second member enqueued");
                    coalescer.FlushPeer(peer, send);
                };
                for (int index = 0; index < 33; index++) flush(true);
                Check(calls == 33 && coalescer.RateCapDrops == 0,
                    "realtime coalescer traffic bypasses quota mixed=" + mixed);
                Check(mixed ? coalescer.CoalescedDatagramsSent == 33 && coalescer.SubPacketsCoalescedTotal == 66
                    : coalescer.DirectRawDatagramsSent == 33,
                    "realtime coalescer success telemetry still counts actual sends mixed=" + mixed);
                flush(false); flush(false);
                Check(calls == 35 && coalescer.RateCapDrops == 0,
                    "realtime coalescer successes preserve two ordinary quota slots mixed=" + mixed);
                long cappedBefore = coalescer.RateCapDrops;
                int callsBefore = calls;
                flush(false);
                Check(calls == callsBefore && coalescer.RateCapDrops == cappedBefore + 1,
                    "ordinary coalescer third send still capped mixed=" + mixed);
                callsBefore = calls;
                flush(true);
                Check(calls == callsBefore + 1, "realtime coalescer send passes exhausted ordinary quota");
                coalescer.FlushFrame(send, null, null);

                callsBefore = calls;
                outcome = SendResult.BufferConsumed;
                flush(true); flush(true);
                outcome = SendResult.Sent;
                flush(false); flush(false);
                Check(calls == callsBefore + 4, "consumed realtime buffers preserve ordinary quota mixed=" + mixed);
                coalescer.FlushFrame(send, null, null);

                foreach (SendResult failure in new[] { SendResult.Dropped, SendResult.WouldBlock })
                {
                    callsBefore = calls;
                    long sdkBefore = coalescer.SdkDrops;
                    cappedBefore = coalescer.RateCapDrops;
                    outcome = failure;
                    flush(true);
                    Check(calls == callsBefore + 1 && coalescer.SdkDrops == sdkBefore + 1,
                        "realtime coalescer SDK refusal remains counted " + failure + " mixed=" + mixed);
                    outcome = SendResult.Sent;
                    flush(false); flush(false);
                    Check(calls == callsBefore + 3 && coalescer.RateCapDrops == cappedBefore,
                        "realtime coalescer refusal leaves ordinary quota and latch untouched " + failure + " mixed=" + mixed);
                    coalescer.FlushFrame(send, null, null);
                    callsBefore = calls;
                    outcome = failure;
                    flush(false);
                    outcome = SendResult.Sent;
                    flush(false);
                    Check(calls == callsBefore + 1, "ordinary coalescer refusal still latches " + failure);
                    flush(true);
                    Check(calls == callsBefore + 2, "realtime coalescer send bypasses ordinary refusal latch " + failure);
                    coalescer.FlushFrame(send, null, null);
                }
            }
        }

        private static void TestRealtimeTransportIndependence(SteamSocketsTransport transport, FakeBridge bridge,
            PeerHandle peer, Guid sessionId)
        {
            TransportSendPolicy policy = new TransportSendPolicy {
                Channel = ChannelId.State, Delivery = DeliveryKind.UnreliableNoDelay };
            byte[] ordinary = EnvelopeCodec.Write(MakeInner(0xC2, 32, 1), WireProtocol.ScopeFloor, 1, 5, sessionId, 1);
            byte[] seal = MakeInner(0x30, 16, 2);
            seal[6] = 0;
            byte[][] inputs = new[] {
                MakeInner(0x01, 56, 3),
                EnvelopeCodec.Write(MakeInner(0x01, 56, 3), WireProtocol.ScopeRun, 0, 5, sessionId, 1),
                EnvelopeCodec.Write(MakeInner(0x10, 48, 4), WireProtocol.ScopeFloor, 1, 5, sessionId, 1),
                EnvelopeCodec.Write(MakeInner(0x30, 68, 5), WireProtocol.ScopeFloor, 1, 5, sessionId, 1),
                EnvelopeCodec.Write(seal, WireProtocol.ScopeFloor, 1, 5, sessionId, 1),
                EnvelopeCodec.Write(MakeInner(0x77, 76, 6), WireProtocol.ScopeFloor, 1, 5, sessionId, 1),
                EnvelopeCodec.Write(MakeBatch(MakeInner(0xC2, 32, 7), MakeInner(0x10, 48, 8)),
                    WireProtocol.ScopeFloor, 1, 5, sessionId, 1),
                EnvelopeCodec.Write(MakeBatch(MakeInner(0x30, 68, 9), seal, MakeInner(0x77, 76, 10)),
                    WireProtocol.ScopeFloor, 1, 5, sessionId, 1)
            };
            transport.MaxUnreliableStatePacketsPerFrame = 2;
            for (int index = 0; index < inputs.Length; index++)
            {
                byte[] realtime = inputs[index];
                string label = " transport realtime shape=" + index;
                Check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(realtime, 0, realtime.Length),
                    "classification" + label);
                transport.FlushFrame();
                int callsBefore = bridge.SendCalls;
                long sentBefore = transport.SendsSent;
                long bytesBefore = transport.BytesSent;
                bool allSent = true;
                for (int attempt = 0; attempt < 33; attempt++)
                    allSent &= transport.TrySend(peer, policy, realtime, 0, realtime.Length) == SendResult.Sent;
                Check(allSent && bridge.SendCalls == callsBefore + 33, "bypasses cap" + label);
                Check(transport.SendsSent == sentBefore + 33 && transport.BytesSent == bytesBefore + 33L * realtime.Length,
                    "realtime success telemetry still counts SDK accepted traffic" + label);
                long capsBefore = transport.StateRateCapDrops;
                Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Sent,
                    "ordinary slot 1 survives realtime success" + label);
                Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Sent,
                    "ordinary slot 2 survives realtime success" + label);
                Check(transport.StateRateCapDrops == capsBefore, "realtime traffic does not spend ordinary quota" + label);
                Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Dropped,
                    "ordinary slot 3 remains capped" + label);
                Check(transport.TrySend(peer, policy, realtime, 0, realtime.Length) == SendResult.Sent,
                    "bypasses exhausted ordinary cap" + label);

                foreach (FakeBridge.SendOutcome refusal in new[] { FakeBridge.SendOutcome.Ignored, FakeBridge.SendOutcome.LimitExceeded })
                {
                    transport.FlushFrame();
                    bridge.SendOutcomes.Enqueue(refusal);
                    SendResult expected = refusal == FakeBridge.SendOutcome.Ignored ? SendResult.Dropped : SendResult.WouldBlock;
                    long refusedBefore = expected == SendResult.Dropped ? transport.SendsDropped : transport.SendsWouldBlock;
                    callsBefore = bridge.SendCalls;
                    Check(transport.TrySend(peer, policy, realtime, 0, realtime.Length) == expected
                        && bridge.SendCalls == callsBefore + 1, "SDK refusal remains visible " + refusal + label);
                    Check((expected == SendResult.Dropped ? transport.SendsDropped : transport.SendsWouldBlock) == refusedBefore + 1,
                        "SDK refusal counted once " + refusal + label);
                    Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Sent,
                        "ordinary slot 1 survives realtime refusal " + refusal + label);
                    Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Sent,
                        "ordinary slot 2 survives realtime refusal " + refusal + label);
                    Check(transport.TrySend(peer, policy, realtime, 0, realtime.Length) == SendResult.Sent,
                        "next realtime send remains eligible " + refusal + label);
                }
                transport.FlushFrame();
                bridge.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Ignored);
                Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Dropped,
                    "ordinary SDK drop received" + label);
                callsBefore = bridge.SendCalls;
                Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Dropped
                    && bridge.SendCalls == callsBefore, "ordinary drop latch still avoids SDK" + label);
                Check(transport.TrySend(peer, policy, realtime, 0, realtime.Length) == SendResult.Sent
                    && bridge.SendCalls == callsBefore + 1, "bypasses ordinary SDK drop latch" + label);
            }
            transport.FlushFrame();
        }

        private static void TestSteamSocketsBatchAndRateCap()
        {
            double now = 100.0;
            FakeBridge bridge = new FakeBridge();
            bridge.Exports.EgmNet_FlushMessagesOnConnection = delegate(ulong token, uint connection, ulong connToken, ref int sdkResult)
            {
                sdkResult = 1;
                return (int)EgmNetResult.EGMT_OK;
            };
            SteamSocketsTransport transport = new SteamSocketsTransport(bridge.Exports, FakeBridge.Token, delegate { return now; });
            try
            {
                string err;
                Check(transport.BeginListen(17, 1L, out err), "transport BeginListen succeeded");

                // Connect 3 peers
                PeerHandle[] peers = new PeerHandle[3];
                for (int i = 0; i < 3; i++)
                {
                    FakeBridge.Conn conn = bridge.OfferIncoming(bridge.LastListener(), (ulong)(76561198000000001UL + (ulong)i));
                    transport.PumpEvents();
                    SteamPeerEvent ev;
                    Check(transport.TryDequeueEvent(out ev) && ev.Kind == SteamPeerEventKind.IncomingConnection,
                        "incoming peer #" + i);
                    peers[i] = ev.Peer;
                    Check(transport.TryAcceptIncoming(peers[i], out err), "accept peer #" + i);
                    bridge.MakeConnected(conn);
                    transport.PumpEvents();
                    Check(transport.TryDequeueEvent(out ev) && ev.Kind == SteamPeerEventKind.Connected,
                        "connected peer #" + i);
                }

                // Coalesce 6 small State packets broadcast to all 3 peers -> 1 single EgmNet_SendMessages P/Invoke!
                StateFrameCoalescer coalescer = new StateFrameCoalescer();
                Guid sessionId = Guid.NewGuid();
                StateFrameCoalescer.SliceSendCallback singleSend = delegate(PeerHandle p, TransportSendPolicy pol,
                    byte[] buf, int off, int cnt)
                {
                    return transport.TrySend(p, pol, buf, off, cnt);
                };

                int sendCallsBefore = bridge.SendCalls;
                for (int m = 0; m < 6; m++)
                {
                    byte[] pkt = MakeInner(0xC2, 36, (byte)(m + 1));
                    for (int p = 0; p < 3; p++)
                    {
                        Check(coalescer.TryEnqueue(peers[p], pkt, 0, pkt.Length, 1, 5u, sessionId, 1u, singleSend),
                            "enqueue broadcast msg " + m + " peer " + p);
                    }
                }
                coalescer.FlushFrame(singleSend, transport, null);
                int sendCallsAfter = bridge.SendCalls;
                Check(sendCallsAfter - sendCallsBefore == 1,
                    "18 logical State sends (6 msgs x 3 peers) collapsed into 1 EgmNet_SendMessages P/Invoke");
                Check(coalescer.CoalescedDatagramsSent == 3 && coalescer.SubPacketsCoalescedTotal == 18,
                    "3 coalesced datagrams carrying 18 sub-packets");
                transport.FlushFrame();

                // Now test per-frame unreliable State rate cap on SteamSocketsTransport (set cap = 4)
                transport.MaxUnreliableStatePacketsPerFrame = 4;
                TransportSendPolicy statePolicy = new TransportSendPolicy
                {
                    Channel = ChannelId.State,
                    Delivery = DeliveryKind.UnreliableNoDelay,
                };
                TransportSendPolicy controlPolicy = new TransportSendPolicy
                {
                    Channel = ChannelId.Control,
                    Delivery = DeliveryKind.ReliableNoNagle,
                };
                TransportSendPolicy eventPolicy = new TransportSendPolicy
                {
                    Channel = ChannelId.Event,
                    Delivery = DeliveryKind.ReliableNoNagle,
                };

                byte[] stateDatagram = EnvelopeCodec.Write(MakeInner(0xC2, 32, 1), WireProtocol.ScopeFloor, 1, 5u, sessionId, 1u);
                byte[] ctrlDatagram = MakeInner(0x02, 24, 2);
                byte[] eventDatagram = EnvelopeCodec.Write(MakeInner(0x7C, 32, 3), WireProtocol.ScopeFloor, 1, 5u, sessionId, 1u);

                for (int i = 0; i < 4; i++)
                    Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Sent,
                        "State send #" + i + " under cap succeeds");
                Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Dropped,
                    "State send #5 over cap returns Dropped");
                Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Dropped,
                    "State send #6 over cap returns Dropped");
                Check(transport.StateRateCapDrops == 2, "StateRateCapDrops == 2");

                // Reliable Control & Event MUST NOT be blocked by State rate cap!
                Check(transport.TrySend(peers[0], controlPolicy, ctrlDatagram, 0, ctrlDatagram.Length) == SendResult.Sent,
                    "Control reliable send unaffected by State rate cap");
                Check(transport.TrySend(peers[0], eventPolicy, eventDatagram, 0, eventDatagram.Length) == SendResult.Sent,
                    "Event reliable send unaffected by State rate cap");

                // Other peers unaffected by peer[0]'s cap
                Check(transport.TrySend(peers[1], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Sent,
                    "peer[1] State send unaffected by peer[0] cap");

                transport.FlushFrame();
                int lastFrameDrops;
                long totalDrops;
                Check(transport.TryGetPeerStateDropStats(peers[0], out lastFrameDrops, out totalDrops)
                    && lastFrameDrops == 2 && totalDrops == 2,
                    "peer[0] drop stats visible to upper layer (lastFrame=2, total=2)");

                // Next frame: cap resets cleanly!
                Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Sent,
                    "peer[0] State send succeeds again after FlushFrame");

                // Test SDK SendResult.Dropped (-41 = -k_EResultIgnored) triggers immediate per-frame anti-backlog latch
                bridge.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Ignored);
                Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Dropped,
                    "SDK -41 maps to SendResult.Dropped");
                // Subsequent State packet in same frame is immediately dropped locally without hitting bridge
                int callsBeforeLatch = bridge.SendCalls;
                Check(transport.TrySend(peers[0], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Dropped,
                    "subsequent State packet in same frame dropped by anti-backlog latch");
                Check(bridge.SendCalls == callsBeforeLatch, "latched drop did not issue extra P/Invoke");
                // Reliable Control still passes!
                Check(transport.TrySend(peers[0], controlPolicy, ctrlDatagram, 0, ctrlDatagram.Length) == SendResult.Sent,
                    "Control reliable send passes while State anti-backlog latch is active");
                TestRealtimeTransportIndependence(transport, bridge, peers[0], sessionId);
                coalescer.Clear();
                byte[] enemy = MakeInner(0x10, 48, 11);
                byte[] ordinary = MakeInner(0xC2, 32, 12);
                for (int peerIndex = 0; peerIndex < peers.Length; peerIndex++)
                {
                    Check(coalescer.TryEnqueue(peers[peerIndex], ordinary, 0, ordinary.Length, 1, 5, sessionId, 1, singleSend),
                        "mixed ready batch ordinary member enqueued");
                    Check(coalescer.TryEnqueue(peers[peerIndex], enemy, 0, enemy.Length, 1, 5, sessionId, 1, singleSend),
                        "mixed ready batch realtime member enqueued");
                }
                int completions = 0;
                bool allBatchesSent = true;
                sendCallsBefore = bridge.SendCalls;
                long datagramsBefore = coalescer.CoalescedDatagramsSent;
                long membersBefore = coalescer.SubPacketsCoalescedTotal;
                coalescer.FlushFrame(singleSend, transport, delegate(PeerHandle target, TransportSendPolicy policy,
                    byte[] packet, int length, SendResult result)
                {
                    completions++;
                    allBatchesSent &= result == SendResult.Sent
                        && EtgMultiplayerTransportPolicy.ContainsRealtimeState(packet, 0, length);
                });
                Check(completions == 3 && allBatchesSent && bridge.SendCalls == sendCallsBefore + 1,
                    "mixed realtime ready batches complete once per peer in one SDK call");
                Check(coalescer.CoalescedDatagramsSent == datagramsBefore + 3
                    && coalescer.SubPacketsCoalescedTotal == membersBefore + 6,
                    "mixed realtime ready batch telemetry counts each datagram and member once");
                for (int peerIndex = 0; peerIndex < peers.Length; peerIndex++)
                {
                    Check(transport.TrySend(peers[peerIndex], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Sent,
                        "ordinary slot 1 preserved after realtime ready batch peer=" + peerIndex);
                    Check(transport.TrySend(peers[peerIndex], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Sent,
                        "ordinary slot 2 preserved after realtime ready batch peer=" + peerIndex);
                    Check(transport.TrySend(peers[peerIndex], statePolicy, stateDatagram, 0, stateDatagram.Length) == SendResult.Dropped,
                        "ordinary third slot capped after realtime ready batch peer=" + peerIndex);
                }
            }
            finally
            {
                transport.Dispose();
            }
        }

        private static void TestZeroGcHotPath10000()
        {
            AppDomain.MonitoringIsEnabled = true;

            StateFrameCoalescer coalescer = new StateFrameCoalescer();
            PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
            Guid sessionId = new Guid("aabbccdd-eeff-0011-2233-445566778899");
            byte[] p1 = MakeInner(0x10, 48, 1);
            byte[] p2 = MakeInner(0xC2, 68, 2);
            byte[] p3 = MakeInner(0x8B, 24, 3);
            byte[] p4 = MakeInner(0xC2, 36, 4);

            StateFrameCoalesceWire.CoalescedSubPacket[] unpackScratch =
                new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
            int sinkCount = 0;

            StateFrameCoalescer.SliceSendCallback zeroGcSend = delegate(PeerHandle p, TransportSendPolicy pol,
                byte[] buf, int off, int cnt)
            {
                int innerLen = buf[off + WireProtocol.OffsetInnerLength]
                    | (buf[off + WireProtocol.OffsetInnerLength + 1] << 8);
                int unpacked;
                if (StateFrameCoalesceWire.TryUnpackSlices(buf, off + WireProtocol.EnvelopeSize, innerLen,
                    unpackScratch, out unpacked))
                {
                    sinkCount += unpacked;
                }
                return SendResult.Sent;
            };

            // Warmup (populates cached sessionId bytes & JIT)
            for (int w = 0; w < 64; w++)
            {
                coalescer.TryEnqueue(peer, p1, 0, p1.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p2, 0, p2.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p3, 0, p3.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p4, 0, p4.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.FlushFrame(zeroGcSend, null, null);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            sinkCount = 0;
            const int Iterations = 10000;
            long beforeAlloc = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for (int i = 0; i < Iterations; i++)
            {
                coalescer.TryEnqueue(peer, p1, 0, p1.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p2, 0, p2.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p3, 0, p3.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.TryEnqueue(peer, p4, 0, p4.Length, 1, 1u, sessionId, 1u, zeroGcSend);
                coalescer.FlushFrame(zeroGcSend, null, null);
            }
            long afterAlloc = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            long delta = afterAlloc - beforeAlloc;
            Check(sinkCount == Iterations * 4, "all 40,000 sub-packets unpacked in hot-path loop");
            Check(delta == 0, "10,000 coalesce+envelope+unpack iterations allocated 0 bytes (actual=" + delta + ")");
            Console.WriteLine("ZERO_GC_HOTPATH iterations=" + Iterations + " subPackets=" + sinkCount + " allocatedBytes=" + delta);
        }

        public static int Main(string[] args)
        {
            TestCoalesceRoundTripAndSavings();
            TestSingleMessageDirectRawBypass();
            TestEligibilityAndReliableIsolation();
            TestProjectileDirectSplitAndLegacyReceive();
            TestOverflowAutoFlushAndMtuBound();
            TestMalformedAndMaliciousRejection();
            TestCoalescerRealtimeIndependence();
            TestSteamSocketsBatchAndRateCap();
            TestZeroGcHotPath10000();

            Console.WriteLine("STATE_FRAME_COALESCE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
