using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static HashSet<uint> CaptureAuditTerminals(EtgMultiplayerPlugin host, int count)
        {
            HashSet<uint> ids = new HashSet<uint>();
            for (int index = 0; index < count; index++)
            {
                Projectile projectile = host.Capture(index);
                ids.Add(host.localPlayerShots[projectile].frame.id);
                host.ForgetLocalPlayerShot(projectile);
                Time.unscaledTime += 0.06f;
            }
            Time.unscaledTime += PlayerShotReplayWindow;
            return ids;
        }

        private static void RequireAuditModelTraffic(EtgMultiplayerPlugin host, int frames)
        {
            long bytes = 0;
            foreach (Transmission transmission in host.sent)
                if (Inner(transmission.data)[4] == MsgPlayerShots) bytes += transmission.data.Length;
            Require(host.playerShotModelFramesSent == frames && Frames(host.sent) == frames,
                "Model traffic did not count each successful recipient record.");
            Require(host.playerShotModelBytesSent == bytes,
                "Model bytes did not count each successful recipient datagram.");
        }

        private static void RunPlayerShotProductionAuditTests()
        {
            Case("audit988-local-ends-batch-keeps-live", delegate {
                EtgMultiplayerPlugin host = Host();
                HashSet<uint> ended = CaptureAuditTerminals(host, 4);
                Projectile live = host.Capture(20);
                uint liveId = host.localPlayerShots[live].frame.id;
                for (int tick = 0; tick < 4; tick++)
                {
                    host.sent.Clear();
                    host.attempts.Clear();
                    host.Step();
                    Require(host.attempts.Count <= PlayerShotSendBudget, "Terminal batching exceeded the send budget.");
                    for (int slot = 1; slot <= MaxPeers; slot++)
                    {
                        int target = 100 + slot;
                        List<Transmission> packets = host.sent.FindAll(delegate(Transmission item) { return item.target.id == target; });
                        Require(Ids(packets, MsgPlayerShots).Contains(liveId), "Terminal repeats starved a live shot.");
                        Require(Ids(packets, MsgPlayerShotEnds).SetEquals(ended), "A terminal ID was omitted.");
                        Require(packets.Count == 2, "Different final sample times split a terminal batch.");
                    }
                }
            });
            Case("audit988-relay-ends-batch-by-owner", delegate {
                EtgMultiplayerPlugin host = Host();
                Dictionary<int, HashSet<uint>> ended = new Dictionary<int, HashSet<uint>>();
                for (int slot = 1; slot <= 2; slot++)
                {
                    EtgMultiplayerPlugin sender = Client(slot);
                    ended[slot] = new HashSet<uint>();
                    for (int index = 0; index < 4; index++)
                    {
                        Projectile projectile = sender.Capture(index);
                        PlayerShot shot = sender.localPlayerShots[projectile];
                        byte[] frame = sender.BuildPlayerShotPacket(new List<PlayerShot> { shot }, 0, 1, SourceMillisNow());
                        Relay(host, frame, slot);
                        sender.ForgetLocalPlayerShot(projectile);
                        Relay(host, sender.BuildPlayerShotEndsPacket(new List<uint> { shot.frame.id }, shot.ownerLease), slot);
                        ended[slot].Add(shot.frame.id);
                        Time.unscaledTime += 0.06f;
                    }
                }
                Projectile live = host.Capture(20);
                uint liveId = host.localPlayerShots[live].frame.id;
                host.Step();
                Require(host.attempts.Count == 7, "Relay terminal sequences split batches or starved local production.");
                for (int slot = 1; slot <= 2; slot++)
                {
                    int owner = slot;
                    for (int targetSlot = 1; targetSlot <= MaxPeers; targetSlot++)
                    {
                        int target = 100 + targetSlot;
                        List<Transmission> packets = host.sent.FindAll(delegate(Transmission item) {
                            byte[] inner = Inner(item.data);
                            return item.target.id == target && inner[4] == MsgPlayerShotEnds && inner[5] == owner;
                        });
                        if (targetSlot == owner) Require(packets.Count == 0, "Relay echoed terminals to their owner.");
                        else
                        {
                            Require(packets.Count == 1 && Ids(packets, MsgPlayerShotEnds).SetEquals(ended[owner]),
                                "Relay did not merge terminals within one owner and target.");
                            WireEnvelope envelope;
                            string error;
                            Require(EnvelopeCodec.TryRead(packets[0].data, packets[0].data.Length, out envelope, out error)
                                && envelope.OriginBindingId == (uint)(10 + owner)
                                && BitConverter.ToUInt32(Inner(packets[0].data), 16) == (uint)(10 + owner),
                                "Relay terminal batching changed the origin binding.");
                        }
                    }
                }
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    int target = 100 + slot;
                    Require(Ids(host.sent.FindAll(delegate(Transmission item) { return item.target.id == target; }),
                        MsgPlayerShots).Contains(liveId), "Relayed terminals starved the host's live shot.");
                }
            });
            Case("audit988-local-poses-keep-source-samples", delegate {
                EtgMultiplayerPlugin host = Host();
                host.ForgetLocalPlayerShot(host.Capture(2));
                Time.unscaledTime += 0.01f;
                host.ForgetLocalPlayerShot(host.Capture(3));
                host.Capture(4);
                host.Capture(5);
                host.Step();
                Require(host.sent.Count == 9 && Frames(host.sent) == 12,
                    "Local poses did not preserve three source-sample groups for three recipients.");
                foreach (Transmission transmission in host.sent)
                {
                    byte[] packet = Inner(transmission.data);
                    Require(packet[4] == MsgPlayerShots, "A terminal overtook its replay window.");
                    uint sample = BitConverter.ToUInt32(packet, PlayerShotSourceOffset);
                    for (int index = 0; index < packet[6]; index++)
                    {
                        uint id = BitConverter.ToUInt32(packet, PlayerShotHeaderSize + index * PlayerShotRecordSize);
                        Require(host.playerShotProduction[PlayerShotKey(0, id)].sampleMillis == sample,
                            "A local pose inherited another record's sample time.");
                    }
                }
            });
            Case("audit988-relay-poses-keep-source-samples", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host();
                Dictionary<uint, byte[]> frames = new Dictionary<uint, byte[]>();
                for (int index = 0; index < 2; index++)
                {
                    Projectile projectile = sender.Capture(index);
                    PlayerShot shot = sender.localPlayerShots[projectile];
                    byte[] frame = sender.BuildPlayerShotPacket(new List<PlayerShot> { shot }, 0, 1, SourceMillisNow());
                    frames.Add(shot.frame.id, frame);
                    Relay(host, frame);
                    Time.unscaledTime += 0.01f;
                }
                host.Step();
                Require(host.sent.Count == 4, "Relay poses from distinct source packets were merged.");
                foreach (Transmission transmission in host.sent)
                {
                    byte[] packet = Inner(transmission.data);
                    Require(packet[4] == MsgPlayerShots && packet[6] == 1 && transmission.target.id != 101,
                        "Relay pose grouping changed the record count or destination.");
                    byte[] original = frames[BitConverter.ToUInt32(packet, PlayerShotHeaderSize)];
                    Require(BitConverter.ToUInt32(packet, 8) == BitConverter.ToUInt32(original, 8)
                        && BitConverter.ToUInt32(packet, PlayerShotSourceOffset) == BitConverter.ToUInt32(original, PlayerShotSourceOffset),
                        "Relay pose grouping changed the source sequence or time.");
                }
            });
            Case("audit988-terminal-target-retry", delegate {
                EtgMultiplayerPlugin host = Host();
                HashSet<uint> ended = CaptureAuditTerminals(host, 4);
                Projectile live = host.Capture(20);
                uint liveId = host.localPlayerShots[live].frame.id;
                host.sendResultForTarget = delegate(PeerHandle target) { return target.id == 102 ? SendResult.WouldBlock : SendResult.Sent; };
                host.Step();
                Require(host.sent.FindAll(delegate(Transmission item) { return Inner(item.data)[4] == MsgPlayerShotEnds; }).Count == 2,
                    "Successful terminal recipients did not receive one complete batch each.");
                Require(host.playerShotEndsSent == 8 && !host.sent.Exists(delegate(Transmission item) { return item.target.id == 102; }),
                    "A failed terminal send was counted as accepted.");
                float firstSentAt = Time.unscaledTime;
                foreach (uint id in ended)
                    foreach (PlayerShotProductionTarget target in host.playerShotProduction[PlayerShotKey(0, id)].targets)
                        Require(target.endSent == (target.slot != 2), "A terminal advanced another recipient's state.");
                host.sendResultForTarget = null;
                host.sent.Clear();
                host.attempts.Clear();
                host.Step();
                Require(host.attempts.Count <= PlayerShotSendBudget, "Terminal retry exceeded the budget.");
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    int target = 100 + slot;
                    List<Transmission> packets = host.sent.FindAll(delegate(Transmission item) { return item.target.id == target; });
                    Require(Ids(packets, MsgPlayerShotEnds).SetEquals(ended) && Ids(packets, MsgPlayerShots).Contains(liveId),
                        "Terminal retry lost IDs or displaced live production.");
                }
                foreach (uint id in ended)
                    foreach (PlayerShotProductionTarget target in host.playerShotProduction[PlayerShotKey(0, id)].targets)
                        Require(target.endSent && target.firstEndAt == (target.slot == 2 ? Time.unscaledTime : firstSentAt),
                            "Terminal retry restarted a successful recipient's repeat window.");
                host.Step(PlayerShotEndRepeatWindow + ProjectileSnapshotInterval);
                Require(host.playerShotProduction.Count == 1 && host.localPlayerShots.ContainsKey(live),
                    "Completed terminal batches did not retire independently of the live shot.");
            });
            Case("audit988-terminal-record-limit", delegate {
                EtgMultiplayerPlugin host = Host();
                HashSet<uint> ended = CaptureAuditTerminals(host, 241);
                host.Step();
                Require(host.sent.Count == 6, "Terminal batches did not split only at the 240-record limit.");
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    int target = 100 + slot;
                    List<Transmission> packets = host.sent.FindAll(delegate(Transmission item) { return item.target.id == target; });
                    Require(packets.Count == 2 && Ids(packets, MsgPlayerShotEnds).SetEquals(ended),
                        "Terminal capacity batching omitted or duplicated a recipient's IDs.");
                    foreach (Transmission transmission in packets)
                        Require(IsCompletePlayerShotPacket(Inner(transmission.data), true), "Terminal batching exceeded the wire limit.");
                }
            });
            Case("audit988-model-three-target-warmups", delegate {
                EtgMultiplayerPlugin host = Host();
                EtgMultiplayerPlugin[] receivers = { Client(1), Client(2), Client(3) };
                Projectile projectile = host.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(10, 0);
                uint id = host.localPlayerShots[projectile].frame.id;
                for (int sample = 0; sample < 3; sample++)
                {
                    if (sample > 0) projectile.sprite.transform.position += new Vector3(0.51f, 0, 0);
                    host.sent.Clear();
                    host.Step();
                    Require(Frames(host.sent) == 3, "A recipient missed a distinct warmup sample.");
                    PlayerShotProductionEntry entry = host.playerShotProduction[PlayerShotKey(0, id)];
                    Require(entry.modelLinear && entry.modelWarmupsLeft == 2 - sample,
                        "Recipient fanout consumed shared warmups more than once per source version.");
                    foreach (Transmission transmission in host.sent)
                    {
                        EtgMultiplayerPlugin receiver = receivers[transmission.target.id - 101];
                        byte[] packet = Inner(transmission.data);
                        receiver.currentEnvelopeBinding = BitConverter.ToUInt32(packet, 16);
                        Require(receiver.HandlePlayerShots(packet), "Receiver rejected a host model sample.");
                        PlayerShot remote = receiver.teammateShots[PlayerShotKey(0, id)];
                        Require(remote.modelLinear == (sample > 0), "Receiver did not enable the model on its second source sample.");
                    }
                }
                Require(host.playerShotModelCreated == 1 && host.playerShotModelWarmups == 2,
                    "Shared model decision counters counted recipients as new source samples.");
            });
            Case("audit988-model-failed-send-retry", delegate {
                EtgMultiplayerPlugin host = Host();
                Projectile projectile = host.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(10, 0);
                host.sendResult = SendResult.WouldBlock;
                host.Step();
                PlayerShotProductionEntry entry = host.playerShotProduction[PlayerShotKey(0, host.localPlayerShots[projectile].frame.id)];
                Require(!entry.modelHasSentSnapshot && entry.modelWarmupsLeft == 2
                    && host.playerShotModelFramesSent == 0 && host.playerShotModelBytesSent == 0,
                    "A failed model send advanced state or traffic counters.");
                host.sendResult = SendResult.Sent;
                Time.unscaledTime += 0.051f;
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(entry.modelHasSentSnapshot && entry.modelWarmupsLeft == 2,
                    "Successful retry consumed warmups for copies of the creation sample.");
                float anchoredAt = entry.modelLastSentAt;
                RequireAuditModelTraffic(host, 3);
                Time.unscaledTime += 0.051f;
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(entry.modelWarmupsLeft == 2 && entry.modelLastSentAt == anchoredAt,
                    "Resending the same successful version advanced shared model state.");
                RequireAuditModelTraffic(host, 6);
            });
            Case("audit988-model-partial-target-retry", delegate {
                EtgMultiplayerPlugin host = Host();
                Projectile projectile = host.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(10, 0);
                host.sendResultForTarget = delegate(PeerHandle target) { return target.id == 102 ? SendResult.WouldBlock : SendResult.Sent; };
                host.Step();
                PlayerShotProductionEntry entry = host.playerShotProduction[PlayerShotKey(0, host.localPlayerShots[projectile].frame.id)];
                Require(entry.modelWarmupsLeft == 2, "Partial fanout consumed shared warmups.");
                RequireAuditModelTraffic(host, 2);
                foreach (PlayerShotProductionTarget target in entry.targets)
                    Require(target.birthSent == (target.slot != 2), "Failed model recipient inherited another target's success.");
                float anchoredAt = entry.modelLastSentAt;
                host.sendResultForTarget = null;
                Time.unscaledTime += 0.051f;
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(entry.modelWarmupsLeft == 2 && entry.modelLastSentAt == anchoredAt,
                    "Delayed recipient retry advanced an already successful source version.");
                foreach (PlayerShotProductionTarget target in entry.targets)
                    Require(target.birthSent, "The formerly blocked recipient did not recover its birth.");
                RequireAuditModelTraffic(host, 5);
                projectile.sprite.transform.position += new Vector3(1.02f, 0, 0);
                host.Step();
                Require(entry.modelWarmupsLeft == 1, "The next distinct source version did not consume exactly one warmup.");
                RequireAuditModelTraffic(host, 8);
            });
        }
    }
}
