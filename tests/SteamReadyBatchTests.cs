using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    public struct Vector3 { public float x,y,z; }
    public struct Vector2 { public float x,y; }
    public struct Color32 { public byte r,g,b,a; }
    internal static class Mathf { internal static int RoundToInt(float n) { return (int)Math.Round(n); } }
    internal class Projectile { } internal class tk2dBaseSprite { } internal class tk2dSpriteCollectionData { }
    public partial class EtgMultiplayerPlugin
    {
        internal sealed partial class Peer
        {
            internal float lastRx, nextPingAt;
            internal uint lastSentStamp;
            internal byte[] heartbeatPacket;
        }
        private class NetworkProjectile { public uint id, sequence; public ushort template, spriteId; public byte module, variant, kind; public Vector3 position; }
        private static int CountAssigned() { return 1; }
        private byte mySlot = 1;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool IsClient, HasManualPeer, listenFailed, broadcastSkipLogged, pingTableBroadcastDue;
        private PeerHandle manualPeer;
        private TransportKind activeTransportKind = TransportKind.Steam;
        private long broadcastPeerSends, broadcastPeerSkips, worldPacketsDroppedNoSession;
        private bool sessionStarted = true;
        private int myFloor, hostFloorCounter = 17;
        private uint sessionEpoch = 42;
        private Guid wireSessionId = Guid.NewGuid();
        private static uint LocalOriginBinding() { return 71; }
        private void EnsureWireSession() { }
        private static uint NowStampMs() { return 987u; }
        private void NoteUntoleratedDrop(Peer peer, byte type, string where) { throw new Exception("unexpected reliable drop: " + where); }
        private class Reset { public bool worldStarted; public GunSoulResetWire.Frame frame; public List<byte[]> worldPackets; }
        private Reset gunSoulReset;

        private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
        private static void CheckDto(FakeBridge.Sent entry, uint connection, int lane, int flags, byte[] bytes)
        {
            Check(entry.Connection == connection && entry.Lane == lane && entry.Flags == flags && entry.Data.SequenceEqual(bytes),
                "bridge DTO changed target, lane, flags or payload slice");
        }
        private const bool BeforeBatch =
#if BEFORE_BATCH
            true;
#else
            false;
#endif
        private void MeshCase(FakeBridge fake, SteamSocketsTransport sockets, PeerHandle id, uint connection, int vertices, bool skipped)
        {
            IsClient = HasManualPeer = true; manualPeer = id;
            var frame = new PlayerMeshFrame { vertices=new Vector3[vertices], uv=new Vector2[vertices], colors=new Color32[vertices] };
            frame.shot.id = 911; var mesh = new LocalPlayerMesh { frame=frame }; int budget=48*1024;
            int chunks=(vertices+71)/72, payloadBytes=chunks*64+14*vertices;
            int calls=fake.SendCalls, first=fake.SentCount;
            long offered=meshChunksSent, bytes=playerMeshBytesSent, gameAttempts=sendAttempts, accepted=packetsOut;
#if !BEFORE_BATCH
            long sdkAttempts=sockets.SendsAttempted, skips=sockets.SendsNotAttempted, gameSkips=sendNotAttempted, drops=sendDropped;
            if (skipped) foreach (var outcome in new[] { FakeBridge.SendOutcome.Queued, FakeBridge.SendOutcome.Ignored,
                FakeBridge.SendOutcome.NotAttempted, FakeBridge.SendOutcome.Queued }) fake.SendOutcomes.Enqueue(outcome);
#endif
            ServiceLocalPlayerMesh(mesh, 43, ref budget);
            var widths=fake.SendWidths.Skip(calls).ToArray();
            Console.WriteLine("FAKE mesh vertices="+vertices+" mixed="+skipped+" entries=["+string.Join(",",widths)+"]");
            int[] expected = BeforeBatch ? Enumerable.Repeat(1,chunks).ToArray() : (skipped ? new[]{chunks,1} : new[]{chunks});
            Check(expected.SequenceEqual(widths),"mesh must finish this call, retrying only definite skips");
            Check(meshChunksSent==offered+chunks && playerMeshBytesSent==bytes+payloadBytes && sendAttempts==gameAttempts+chunks
                && packetsOut==accepted+chunks-(skipped ? 1:0) && budget==48*1024-payloadBytes && mesh.sendQueue.Count==0,"mesh attempted/accepted accounting");
#if !BEFORE_BATCH
            Check(sockets.SendsAttempted==sdkAttempts+chunks+(skipped?1:0) && sockets.SendsNotAttempted==skips+(skipped?1:0)
                && sendNotAttempted==gameSkips+(skipped?1:0) && sendDropped==drops+(skipped?1:0),"mesh SDK zero/retry vs NoDelay drop accounting");
#endif
            for (int i=0; i<fake.SentCount-first; i++) {
                int start=(i==chunks ? chunks-1 : i)*72; // Only the suffix after the NoDelay rejection was skipped.
                byte[] part=BuildPlayerMeshPacket(frame,start,Math.Min(72, vertices-start));
                CheckDto(fake.SentAt(first+i),connection,0,5,WrapWorldPacket(part));
            }
            IsClient = HasManualPeer = false;
        }
        public static string ReadyBatchChecks()
        {
            var fake = new FakeBridge();
            using (var sockets = new SteamSocketsTransport(fake.Exports, FakeBridge.Token, () => 0.0))
            {
                var p = new EtgMultiplayerPlugin { activeTransport = sockets };
                string error;
#if !BEFORE_BATCH
                var listen = fake.Exports.EgmNet_CreateListenSocketP2P;
                fake.Exports.EgmNet_CreateListenSocketP2P = delegate(ref EgmNetListenRequest req, ref EgmNetListenResult res) {
                    Check(req.minBytesPerSecond == 120000 && req.maxBytesPerSecond == 300000, "listener rate DTO");
                    return listen(ref req, ref res);
                };
                sockets.SetConnectionPolicy(120000,300000,false);
#endif
                Check(sockets.BeginListen(17, 1, out error), error);
                var ids = new List<PeerHandle>(); var conns = new List<FakeBridge.Conn>();
                for (int n=1; n<=3; ++n)
                {
                    var conn = fake.OfferIncoming(fake.LastListener(), 76561198000000100UL + (ulong)n);
                    sockets.PumpEvents(); SteamPeerEvent e;
                    Check(sockets.TryDequeueEvent(out e) && e.Kind == SteamPeerEventKind.IncomingConnection, "incoming");
#if !BEFORE_BATCH
                    if (n == 1) {
                        Check(!sockets.HasIcePermittedPeer, "pending request cannot enable ICE");
                        var accept = fake.Exports.EgmNet_AcceptConnection;
                        fake.Exports.EgmNet_AcceptConnection = delegate(ref EgmNetAcceptRequest req, ref EgmNetAcceptResult res) {
                            Check(req.allowIce == 1 && req.expectedToken == (ulong)conn.UserData && req.connection == conn.Handle,
                                "ICE admission must address only the claimed friend");
                            return accept(ref req, ref res);
                        };
                        Check(sockets.TryAcceptIncoming(e.Peer, true, out error), error);
                        fake.Exports.EgmNet_AcceptConnection = accept;
                        Check(sockets.HasIcePermittedPeer, "accepted friend must block public conversion before Connected");
                    } else
#endif
                    Check(sockets.TryAcceptIncoming(e.Peer, out error), error);
                    fake.MakeConnected(conn); sockets.PumpEvents();
                    Check(sockets.TryDequeueEvent(out e) && e.Kind == SteamPeerEventKind.Connected, "connected");
                    ids.Add(e.Peer); conns.Add(conn); p.peers.Add(e.Peer, new Peer { assignedSlot = n });
                    if (n == 1) {
                        p.MeshCase(fake,sockets,ids[0],conn.Handle,4,false);
                        p.MeshCase(fake,sockets,ids[0],conn.Handle,148,false);
                    }
                    foreach (byte type in new byte[] { 0x10, 0x30 })
                    {
                        var inner = BoundaryPacket(type == 0x10 ? 40 : 68, type);
                        inner[6] = 1;
                        if (type == 0x10) inner[7] = WireProtocol.Revision;
                        else { inner[5] = WireProtocol.Revision; inner[7] = 0; }
                        byte[] expected = p.WrapWorldPacket(inner);
                        var before = ids.Select(id => p.peers[id].datagramsSentTo).ToArray();
                        int calls = fake.SendCalls, start = fake.SentCount;
                        Check(p.BroadcastWorldPacket(inner), "world envelope gate");
                        var widths = fake.SendWidths.Skip(calls).ToArray();
                        Console.WriteLine("FAKE world=0x"+type.ToString("X2")+" peers="+n+" entries=["+string.Join(",",widths)+"]");
                        Check(widths.SequenceEqual(BeforeBatch ? Enumerable.Repeat(1,n) : new[]{n}) && fake.SentCount == start+n,
                            "one bridge call for " + n + " ready recipients");
                        for (int i=0; i<n; i++)
                        {
                            CheckDto(fake.SentAt(start+i), conns[i].Handle, 0, 5, expected);
                            Check(p.peers[ids[i]].datagramsSentTo == before[i]+1, "per-peer success accounting for " + n + " ready recipients");
                        }
                    }
                }
                int at = fake.SentCount, callsBefore = fake.SendCalls;
                var control = BoundaryPacket(24, 0x03); p.BroadcastPacket(control);
                Check(fake.SendCalls == callsBefore+3 && fake.LastEntryCount == 1, "control must send immediately, per peer");
                for (int i=0; i<3; i++) CheckDto(fake.SentAt(at+i), conns[i].Handle, 1, 9, control);
                callsBefore = fake.SendCalls;
                p.SendHeartbeatTo(ids[1], 0, new Vector3 { x=2 }, 7, 8, 9, 10, 17, 123u);
                var heartbeat = fake.SentAt(fake.SentCount-1);
                Check(fake.SendCalls == callsBefore+1 && fake.LastEntryCount == 1 && heartbeat.Connection == conns[1].Handle
                    && heartbeat.Lane == 1 && heartbeat.Flags == 5 && heartbeat.Data[4] == 0x02 && heartbeat.Data[20] == 9
                    && BitConverter.ToUInt32(heartbeat.Data,32) == 123u, "heartbeat must send immediately, unchanged");

#if !BEFORE_BATCH
                var flushes = new List<uint>();
                int flushResult = 1;
                fake.Exports.EgmNet_FlushMessagesOnConnection = delegate(ulong ctx, uint handle, ulong token, ref int sdk) {
                    Check(ctx == FakeBridge.Token && (ulong)fake.Find(handle).UserData == token, "flush must use the live owner");
                    flushes.Add(handle); sdk = flushResult; return 0;
                };
                sockets.FlushFrame(); sockets.FlushFrame();
                Check(flushes.OrderBy(h => h).SequenceEqual(conns.Select(c => c.Handle).OrderBy(h => h)),
                    "frame flush each previously queued peer once; no empty-frame flush");
                flushes.Clear();
                var counts = ids.Select(id => p.peers[id].datagramsSentTo).ToArray();
                long attempted = p.sendAttempts, emitted = p.packetsOut;
                fake.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Queued);
                fake.SendOutcomes.Enqueue(FakeBridge.SendOutcome.LimitExceeded);
                fake.SendOutcomes.Enqueue(FakeBridge.SendOutcome.FailedReleased);
                callsBefore = fake.SendCalls;
                p.BroadcastPacket(BoundaryPacket(19,0x77));
                Check(fake.SendCalls == callsBefore+1 && fake.LastEntryCount == 3 && p.sendAttempts == attempted+3 && p.packetsOut == emitted+1
                    && p.sendWouldBlock == 1 && p.sendNotAttempted == 0 && p.sendErrors == 1
                    && sockets.SendsWouldBlock == 1 && sockets.SendsNotAttempted == 0 && sockets.SendsFailed == 1, "mixed batch accounting");
                Check(p.peers[ids[0]].datagramsSentTo == counts[0]+1 && p.peers[ids[1]].datagramsSentTo == counts[1]
                    && p.peers[ids[2]].datagramsSentTo == counts[2], "mixed batch success credited to wrong peer");
                sockets.FlushFrame();
                Check(flushes.SequenceEqual(new[] { conns[0].Handle }), "refused send must not cause a flush");
                flushes.Clear();
                // The middle peer is now congested. Bulk admission rejects only that peer.
                callsBefore = fake.SendCalls; at = fake.SentCount;
                var bulk = BoundaryPacket(52,0x0E); p.BroadcastPacket(bulk);
                Check(fake.SendCalls == callsBefore+1 && fake.LastEntryCount == 2 && p.sendBulkPaused == 1, "local bulk rejection lost other peers");
                CheckDto(fake.SentAt(at), conns[0].Handle, 3, 8, bulk); CheckDto(fake.SentAt(at+1), conns[2].Handle, 3, 8, bulk);

                // Distinct per-entry slices (including a local rejection in the middle) expose a
                // swapped native->managed result index that identical broadcast buffers cannot.
                var data = new byte[] {9, 11, 12, 13, 14, 15, 99};
                var entries = new SteamSocketSend[3];
                for (int i=0; i<3; ++i) entries[i] = new SteamSocketSend { Peer=ids[i], Buffer=data, Offset=i+1, Count=i+1,
                    Policy=new TransportSendPolicy { Channel=i==2 ? ChannelId.Event : ChannelId.State,
                        Delivery=i==2 ? DeliveryKind.ReliableNoNagle : DeliveryKind.UnreliableNoDelay } };
                entries[1].Offset = data.Length;
                fake.SendOutcomes.Enqueue(FakeBridge.SendOutcome.FailedReleased); fake.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Queued);
                at = fake.SentCount; callsBefore = fake.SendCalls; attempted = sockets.SendsAttempted;
                ((IReadySendBatch)sockets).TrySendBatch(entries,3);
                Check(fake.SendCalls == callsBefore+1 && fake.LastEntryCount == 2 && sockets.SendsAttempted == attempted+3, "partial batch submission count");
                Check(entries[0].Result == SendResult.Failed && entries[1].Result == SendResult.InvalidPacket && entries[2].Result == SendResult.Sent,
                    "compacted DTO results returned to wrong callers");
                CheckDto(fake.SentAt(at), conns[0].Handle, 0,5, new byte[]{11}); CheckDto(fake.SentAt(at+1), conns[2].Handle, 2,9, new byte[]{13,14,15});
                entries[2].Offset = data.Length; fake.Script_Send = FakeBridge.SendOutcome.ZeroResult;
                ((IReadySendBatch)sockets).TrySendBatch(entries,3);
                Check(fake.LastEntryCount == 1 && entries[0].Result == SendResult.Failed && sockets.SendsNotAttempted == 0,
                    "zero from a single surviving native entry is Failed");
                fake.Script_Send = FakeBridge.SendOutcome.Queued;

                // An ambiguous native error must not be retried as a fresh set of singles.
                fake.FailExport = "EgmNet_SendMessages"; fake.FailExportCode = (int)EgmNetResult.EGMT_ERR_INTERNAL;
                at = fake.SentCount; callsBefore = fake.SendCalls; emitted = p.packetsOut; long errors = p.sendErrors;
                p.BroadcastPacket(BoundaryPacket(14,0x77));
                Check(fake.SendCalls == callsBefore+1 && fake.SentCount == at && p.packetsOut == emitted && p.sendErrors == errors+3,
                    "ambiguous batch failure was replayed or counted as accepted");

                // The native bridge reports CONNECTION_MISMATCH before queueing any entry. Model
                // a recycled handle at that call boundary, not at managed preselection time.
                var submit = fake.Exports.EgmNet_SendMessages;
                fake.Exports.EgmNet_SendMessages = delegate(ref EgmNetSendRequest request, ref EgmNetSendResult result) {
                    if (request.entryCount > 1) { conns[1].UserData++; fake.FailExport = "EgmNet_SendMessages"; fake.FailExportCode = (int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH; }
                    return submit(ref request, ref result);
                };
                at = fake.SentCount; emitted = p.packetsOut; p.BroadcastPacket(control = BoundaryPacket(14,0x77));
                Check(fake.SentCount == at+2 && p.packetsOut == emitted+2, "one ownership mismatch lost or duplicated healthy sends");
                CheckDto(fake.SentAt(at),conns[0].Handle,2,9,control); CheckDto(fake.SentAt(at+1),conns[2].Handle,2,9,control);
                fake.Exports.EgmNet_SendMessages = submit;
                p.MeshCase(fake,sockets,ids[0],conns[0].Handle,148,true);
                long accepted = sockets.SendsSent;
                sockets.Close(ids[0], DisconnectReason.LocalClose);
                Check(!sockets.HasIcePermittedPeer, "closing last ICE peer must unblock public conversion");
                var connect = fake.Exports.EgmNet_ConnectP2P;
                fake.Exports.EgmNet_ConnectP2P = delegate(ref EgmNetConnectRequest req, ref EgmNetConnectResult res) {
                    Check(req.allowIce == 1 && req.minBytesPerSecond == 0 && req.maxBytesPerSecond == 0,
                        "next dial must use its new policy, not stale listener rates");
                    return connect(ref req, ref res);
                };
                sockets.SetConnectionPolicy(0,0,true);
                PeerHandle pending;
                Check(sockets.BeginConnect(76561198000000120UL,17,2,3,out pending,out error), error);
                Check(sockets.HasIcePermittedPeer, "an outbound friend has ICE permission from creation");
                sockets.Close(pending, DisconnectReason.LocalClose);
                flushResult = 3; // SDK NoConnection is not a send failure or an acknowledgement.
                sockets.FlushFrame(); sockets.FlushFrame();
                Check(flushes.SequenceEqual(new[] { conns[2].Handle }) && sockets.LastError.Contains("sdk=3")
                    && sockets.SendsSent == accepted, "closed peer or failed flush was retried or altered accepted sends");
#endif
            }
            return BeforeBatch ? "PASS measured pre-batch world and mesh calls; control and heartbeat immediate" : "PASS managed DTO: 1/2/3 ready recipients, immediate control/heartbeat, creation and admission ICE policy, partial batch outcomes and one frame flush per live accepted peer.";
        }
    }
}
