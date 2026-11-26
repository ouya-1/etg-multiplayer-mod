using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The fixture calls Capture/Step directly; native hooks and remote rendering are not exercised.
namespace HarmonyLib
{
    class HarmonyMethod { public HarmonyMethod(System.Reflection.MethodInfo method) { } }
    class Harmony { public void Patch(object method, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { throw new NotSupportedException(); } }
    static class AccessTools
    {
        public static object Method(Type type, string name, Type[] args = null) { throw new NotSupportedException(); }
        public static object PropertySetter(Type type, string name) { throw new NotSupportedException(); }
    }
}

namespace EtgMultiplayer
{
    sealed class ReplaySpriteMesh { public void Apply(tk2dBaseSprite sprite, bool flip) { throw new NotSupportedException(); } }
    public partial class EtgMultiplayerPlugin
    {
        private float replicaPresentationTime = -1f;
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals = new Dictionary<int, RemoteGunVisual>();

        private static uint[] CorrectionIds(Transmission attempt, uint sample, int sprite)
        {
            byte[] p = Inner(attempt.data); // complete + expand packed batches before reading rows
            Require(p[4] == MsgPlayerShots && BitConverter.ToUInt32(p, 20) == sample, "Wrong shot opcode or source sample.");
            uint[] ids = new uint[p[6]];
            for (int i = 0; i < ids.Length; i++)
            {
                int offset = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                Require(BitConverter.ToUInt16(p, offset + 10) == sprite, "Wrong corrected sprite on wire.");
                ids[i] = BitConverter.ToUInt32(p, offset);
            }
            return ids;
        }

        private static void CorrectionFlush(bool fanout)
        {
            var sender = fanout ? Host() : Client(1);
            int[] peers = fanout ? new[] { 101, 102, 103 } : new[] { 100 };
            int blocked = peers[0];
            var shots = new[] { ModelShot(sender, 2), ModelShot(sender, 5) };
            var entries = sender.playerShotProductionOrder.ToArray();
            var ids = entries.Select(e => e.id).ToArray();
            for (int i = 0; i < 3; i++)
            {
                foreach (var shot in shots) shot.sprite.transform.position += new Vector3(.51f, 0, 0);
                sender.Step();
            }
            Require(entries.Length == shots.Length && entries.All(e => e.modelLinear && e.modelWarmupsLeft == 0)
                && sender.playerShotModelWarmups == 2 * shots.Length && Frames(sender.sent) == 3 * peers.Length * shots.Length,
                "Creation and both real warmup samples must reach each recipient.");

            var payloads = new HashSet<byte[]>(); // original TrySendTo arguments, not the harness's cloned snapshots
            sender.sendPacket = (packet, target) => {
                payloads.Add(packet);
                return target.id == blocked ? SendResult.WouldBlock : SendResult.Sent;
            };
            sender.attempts.Clear(); sender.sent.Clear();
            long frames = sender.playerShotFramesSent, modelFrames = sender.playerShotModelFramesSent, bytes = sender.playerShotModelBytesSent;
            uint previous = entries[0].version;
            foreach (var shot in shots) { shot.sprite.transform.position += new Vector3(.51f, 0, 0); shot.sprite.spriteId = 2; }
            sender.Step(); // one production sample and its entire flush, including any repeated attempts
            uint version = entries[0].version;
            Require(version == previous + 1 && entries.All(e => e.version == version && e.modelCorrectionVisual), "No fresh visual correction.");
            foreach (var attempt in sender.attempts)
                Require(CorrectionIds(attempt, entries[0].sampleMillis, 2).OrderBy(id => id).SequenceEqual(ids.OrderBy(id => id)), "Wrong correction IDs.");
            int attempts = sender.attempts.Count, objects = payloads.Count;
            int blockedCount = sender.attempts.Count(a => a.target.id == blocked && a.result == SendResult.WouldBlock);
            int accepted = peers.Length - 1;
            Console.WriteLine("CORRECTION version={0} sampleMs={1} attempts={2} payloadObjects={3} healthySent={4} order={5}",
                version, entries[0].sampleMillis, attempts, objects, sender.sent.Count,
                string.Join(",", sender.attempts.Select(a => a.target.id + "/" + a.result)));
            Require(peers.Skip(1).All(id => sender.sent.Count(a => a.target.id == id) == 1) && sender.sent.Count == accepted,
                "Healthy recipients did not each get their correction in the same flush.");
            Require(entries.All(e => e.targets.All(t => t.birthSent && t.sentVersion == (t.handle.id == blocked ? previous : version)))
                && sender.playerShotFramesSent - frames == accepted * shots.Length && sender.playerShotModelFramesSent - modelFrames == accepted * shots.Length
                && sender.playerShotModelBytesSent - bytes == sender.sent.Sum(a => a.data.Length) && sender.playerShotProductionWouldBlock == blockedCount
                && sender.playerShotModelCorrectionsVisual == (fanout ? shots.Length : 0), "Blocked send advanced success accounting.");

            sender.sendPacket = null; sender.attempts.Clear(); sender.sent.Clear();
            // The shared anchor advances only if at least one recipient accepted the correction.
            uint retryVersion = version + 1;
            if (fanout)
            {
                foreach (var shot in shots) shot.sprite.transform.position += new Vector3(.51f, 0, 0);
                sender.Step();
                Require(sender.attempts.Count == 0 && entries.All(e => e.version == retryVersion && e.sendDecision == PlayerShotSendDecision.None),
                    "Mixed fanout replayed the already anchored visual change on the unchanged sample.");
                retryVersion++;
            }
            foreach (var shot in shots) { shot.sprite.transform.position += new Vector3(.51f, 0, 0); if (fanout) shot.sprite.spriteId = 3; }
            sender.Step();
            Require(sender.attempts.Count == peers.Length && sender.sent.Count == peers.Length && entries.All(e => e.version == retryVersion && e.modelCorrectionVisual
                && e.targets.All(t => t.sentVersion == e.version)) && sender.sent.Any(a => a.target.id == blocked),
                "Next eligible production sample did not reach the recovered target before its 250 ms timer.");
            Require(CorrectionIds(sender.sent.Single(a => a.target.id == blocked), entries[0].sampleMillis, fanout ? 3 : 2)
                .OrderBy(id => id).SequenceEqual(ids.OrderBy(id => id)), "Recovered peer did not get the latest correction IDs.");
            Console.WriteLine("RECOVERY source={0} unchangedQuiet={1} version={2} accepted={3}",
                fanout ? "new-correction" : "still-pending-correction", fanout ? 1 : 0, retryVersion, sender.sent.Count);
            if (fanout)
            {
                sender.sendPacket = (packet, target) => target.id == blocked ? SendResult.WouldBlock : SendResult.Sent;
                foreach (var shot in shots) { shot.sprite.transform.position += new Vector3(.51f, 0, 0); shot.sprite.spriteId = 4; }
                sender.sent.Clear(); sender.Step();
                Require(sender.sent.Count == peers.Length - 1 && sender.sent.All(a => a.target.id != blocked), "Keepalive setup did not miss the blocked recipient.");
                sender.sendPacket = null; sender.attempts.Clear(); sender.sent.Clear();
                for (int i = 0; i < 5; i++)
                {
                    foreach (var shot in shots) shot.sprite.transform.position += new Vector3(.51f, 0, 0);
                    sender.Step();
                    if (i < 4) Require(sender.attempts.Count == 0, "Unchanged correction retried before keepalive.");
                }
                Require(entries.All(e => e.sendDecision == PlayerShotSendDecision.Keepalive && e.targets.All(t => t.sentVersion == e.version))
                    && sender.sent.Count == peers.Length && sender.sent.Any(a => a.target.id == blocked), "Recovered target missed unchanged-state keepalive.");
                Require(CorrectionIds(sender.sent.Single(a => a.target.id == blocked), entries[0].sampleMillis, 4)
                    .OrderBy(id => id).SequenceEqual(ids.OrderBy(id => id)), "Recovered peer did not get the latest keepalive IDs.");
                Console.WriteLine("KEEPALIVE unchangedQuiet=4 elapsedMs=255 accepted={0}", sender.sent.Count);
            }
            sender.sent.Clear();
            foreach (var shot in shots) sender.ForgetLocalPlayerShot(shot);
            sender.Step();
            Require(sender.sent.Count == peers.Length && sender.sent.All(a => (Inner(a.data)[PlayerShotHeaderSize + 9] & PlayerShotTerminalReplay) != 0), "Terminal replay lost.");
            sender.sent.Clear(); sender.Step(PlayerShotReplayWindow);
            Require(sender.sent.Count == peers.Length && sender.sent.All(a => Ids(new List<Transmission> { a }, MsgPlayerShotEnds).SetEquals(ids)), "End lost.");
            Require(blockedCount == 1 && attempts == peers.Length && objects == peers.Length, "Repeated correction attempt for the same target and sample.");
        }

        private static void SplitCorrectionFlush()
        {
            var sender = Client(1);
            var shots = new List<Projectile> { ModelShot(sender, 1) };
            sender.Step(); // the first shot is one production version ahead of the next twenty
            shots.AddRange(Enumerable.Range(2, 20).Select(x => ModelShot(sender, x)));
            var entries = sender.playerShotProductionOrder.ToArray();
            for (int i = 0; i < 3; i++)
            {
                foreach (var shot in shots) shot.sprite.transform.position += new Vector3(.51f, 0, 0);
                sender.Step();
            }
            Require(entries.Length == 21 && entries.All(e => e.modelLinear && e.modelWarmupsLeft == 0)
                && sender.playerShotModelWarmups == 42 && Frames(sender.sent) == 63, "Both warmup samples must reach all 21 shots.");
            sender.attempts.Clear(); sender.sent.Clear();
            var previous = entries.ToDictionary(e => e.id, e => e.targets.Single().sentVersion);
            var payloads = new HashSet<byte[]>();
            sender.sendPacket = (packet, target) => { payloads.Add(packet); return SendResult.WouldBlock; };
            foreach (var shot in shots) { shot.sprite.transform.position += new Vector3(.51f, 0, 0); shot.sprite.spriteId = 2; }
            sender.Step();
            uint sample = entries[0].sampleMillis;
            Require(entries.All(e => e.sampleMillis == sample && e.modelCorrectionVisual && e.targets.Single().sentVersion == previous[e.id])
                && sender.sent.Count == 0, "Split sample or false success.");
            var versions = entries.ToDictionary(e => e.id, e => e.version);
            var sizes = new List<int>(); var ids = new List<uint>(); int packed = 0;
            foreach (var attempt in sender.attempts)
            {
                if ((attempt.data[WorldEnvelopeSize + 6] & 0x80) != 0) packed++;
                Require(attempt.target.Equals(sender.manualPeer) && attempt.result == SendResult.WouldBlock, "Wrong send result or peer.");
                var rows = CorrectionIds(attempt, sample, 2);
                if (sizes.Count == 0) Require(rows.Select(id => versions[id]).Distinct().Count() == 2, "First batch did not exercise different shot versions.");
                sizes.Add(rows.Length); ids.AddRange(rows);
            }
            Console.WriteLine("SPLIT peer={0} versions={1} attempts={2} payloadObjects={3} packed={4} sizes={5} distinctIds={6} duplicateRows={7} tailAttempts={8}",
                sender.manualPeer.id, string.Join(",",versions.Values.Distinct()), sizes.Count, payloads.Count, packed, string.Join(",", sizes), ids.Distinct().Count(),
                ids.Count - ids.Distinct().Count(), ids.Count(id => id == entries.Last().id));
            Require(new HashSet<uint>(ids).SetEquals(entries.Select(e => e.id)), "Same-peer packet limit skipped a correction ID.");
            Require(sizes.SequenceEqual(new[] {20, 1}) && payloads.Count == 2 && ids.Count == 21, "Expected two disjoint blocked batches of 20 and 1.");
        }

        public static int RunCorrectionFlush()
        {
            Case("blocked-only", () => CorrectionFlush(false));
            Case("blocked-plus-healthy", () => CorrectionFlush(true));
            Case("blocked-split-batch-keeps-tail", SplitCorrectionFlush);
            Console.WriteLine("PLAYER-SHOT-CORRECTION checks={0} failures={1} native=false", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
