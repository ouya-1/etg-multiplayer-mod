using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private struct SourceGapPacket
    {
        public long ticks;
        public int frame, records, stage;
        public uint source, sequence;
        public uint id0, id1, id2, id3, id4, id5, id6, id7;
    }

    private struct SourceGapSample
    {
        public long ticks;
        public int frame, slot, mode;
        public uint id, source;
        public float arrival, display, gameDelta;
    }

    private struct SourceGapPosition
    {
        public long ticks;
        public int frame, slot, objectId, active, spriteEnabled, inView;
        public uint id;
        public float gameDelta;
        public Vector3 world, screen, camera;
    }

    private SourceGapPacket[] sourceGapPackets;
    private uint[] sourceGapExtraPacketIds;
    private SourceGapSample[] sourceGapSamples;
    private int sourceGapPacketCount, sourceGapSampleCount, sourceGapPacketDropped, sourceGapSampleDropped;
    private int sourceGapFirstFrame, sourceGapLastFrame, sourceGapFrame;
    private uint sourceGapMagic;
    private byte sourceGapRevision;
    private uint[] sourceGapIds;
    private int[] sourceGapSeenFrames;
    private Harmony sourceGapHooks;
    private bool sourceGapPositionEnabled;
    private SourceGapPosition[] sourceGapPositions;
    private int sourceGapPositionCount, sourceGapPositionDropped;
    private IDictionary sourceGapRemoteStates;
    private FieldInfo sourceGapProjectileField;
    private object[] sourceGapPositionKeys;

    private void BeginSourceGap(int firstFrame, int frames)
    {
        if (Environment.GetEnvironmentVariable("ETGM_SOURCE_GAP_TRACE") != "1") return;
        sourceGapFirstFrame = firstFrame;
        sourceGapLastFrame = firstFrame + frames - 1;
        sourceGapPackets = new SourceGapPacket[frames * 4];
        if (Environment.GetEnvironmentVariable("ETGM_SOURCE_GAP_ALL_MEMBERS") == "1")
            sourceGapExtraPacketIds = new uint[frames * 4 * 15];
        sourceGapSamples = new SourceGapSample[frames * 8];
        sourceGapIds = new uint[8];
        sourceGapSeenFrames = new int[8];
        sourceGapPositionEnabled = Environment.GetEnvironmentVariable("ETGM_SOURCE_GAP_POSITION") == "1";
        if (sourceGapPositionEnabled)
        {
            sourceGapPositions = new SourceGapPosition[frames * 8];
            sourceGapPositionKeys = new object[8];
            sourceGapRemoteStates = Field<IDictionary>("remoteProjectiles");
            Type state = typeof(EtgMultiplayerPlugin).GetNestedType("NetworkProjectile", BindingFlags.NonPublic);
            sourceGapProjectileField = state.GetField("projectile");
        }
        sourceGapMagic = (uint)AccessTools.Field(typeof(EtgMultiplayerPlugin), "Magic").GetRawConstantValue();
        sourceGapRevision = (byte)AccessTools.Field(typeof(EtgMultiplayerPlugin), "ProtocolRevision").GetRawConstantValue();
        sourceGapHooks = new Harmony("com.local.etg.realplay.sourcegap");
        sourceGapHooks.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BroadcastWorldPacket"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "SourceGapSent"));
        sourceGapHooks.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleProjectileSnapshot"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "SourceGapReceived"));
        sourceGapHooks.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "SourceClockTraceRecord"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "SourceGapPlayback"));
    }

    public static void SourceGapSent(byte[] packet, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null && probe.role == "A" && __result) probe.RecordSourceGapPacket(packet, 0);
    }

    public static void SourceGapReceived(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe != null && probe.role == "B") probe.RecordSourceGapPacket(packet, 1);
    }

    private void RecordSourceGapPacket(byte[] packet, int stage)
    {
        int frame = Time.frameCount;
        if (sourceGapPackets == null || frame < sourceGapFirstFrame || frame > sourceGapLastFrame) return;
        if (packet == null || packet.Length < 16 || BitConverter.ToUInt32(packet, 0) != sourceGapMagic
            || packet[4] != 0x30 || packet[5] != sourceGapRevision || packet[7] != 0
            || packet[6] == 0 || packet[6] > 23 || packet.Length != 16 + packet[6] * 48) return;
        if (sourceGapPacketCount == sourceGapPackets.Length) { sourceGapPacketDropped++; return; }
        int packetIndex = sourceGapPacketCount;
        sourceGapPackets[sourceGapPacketCount++] = new SourceGapPacket {
            ticks = System.Diagnostics.Stopwatch.GetTimestamp(), frame = frame, stage = stage,
            records = packet[6], source = BitConverter.ToUInt32(packet, 12), sequence = BitConverter.ToUInt32(packet, 8),
            id0 = BitConverter.ToUInt32(packet, 16),
            id1 = packet[6] > 1 ? BitConverter.ToUInt32(packet, 64) : 0,
            id2 = packet[6] > 2 ? BitConverter.ToUInt32(packet, 112) : 0,
            id3 = packet[6] > 3 ? BitConverter.ToUInt32(packet, 160) : 0,
            id4 = packet[6] > 4 ? BitConverter.ToUInt32(packet, 208) : 0,
            id5 = packet[6] > 5 ? BitConverter.ToUInt32(packet, 256) : 0,
            id6 = packet[6] > 6 ? BitConverter.ToUInt32(packet, 304) : 0,
            id7 = packet[6] > 7 ? BitConverter.ToUInt32(packet, 352) : 0
        };
        if (sourceGapExtraPacketIds != null)
            for (int member = 8; member < packet[6]; member++)
                sourceGapExtraPacketIds[packetIndex * 15 + member - 8] = BitConverter.ToUInt32(packet, 16 + member * 48);
    }

    public static void SourceGapPlayback(byte channel, uint id, uint sourceMillis, float receivedAt,
        float displayTime, byte mode)
    {
        RealPlayProbe probe = instance;
        if (probe == null || probe.role != "B" || channel != 0 || probe.sourceGapSamples == null) return;
        int frame = Time.frameCount;
        if (frame < probe.sourceGapFirstFrame || frame > probe.sourceGapLastFrame) return;
        if (probe.sourceGapFrame != frame)
        {
            for (int slot = 0; slot < probe.sourceGapIds.Length; slot++)
                if (probe.sourceGapSeenFrames[slot] < frame - 1) probe.sourceGapIds[slot] = 0;
            probe.sourceGapFrame = frame;
        }
        int selected = Array.IndexOf(probe.sourceGapIds, id);
        if (selected < 0)
        {
            selected = Array.IndexOf(probe.sourceGapIds, 0u);
            if (selected < 0) return;
            probe.sourceGapIds[selected] = id;
            if (probe.sourceGapPositionEnabled) probe.sourceGapPositionKeys[selected] = id;
        }
        if (probe.sourceGapSeenFrames[selected] == frame) return;
        probe.sourceGapSeenFrames[selected] = frame;
        if (probe.sourceGapSampleCount == probe.sourceGapSamples.Length) { probe.sourceGapSampleDropped++; return; }
        probe.sourceGapSamples[probe.sourceGapSampleCount++] = new SourceGapSample {
            ticks = System.Diagnostics.Stopwatch.GetTimestamp(), frame = frame, slot = selected,
            id = id, source = sourceMillis, arrival = receivedAt, display = displayTime, mode = mode,
            gameDelta = BraveTime.DeltaTime
        };
    }

    private void CloseSourceGap()
    {
        if (sourceGapHooks == null) return;
        sourceGapHooks.UnpatchSelf();
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "source-gap-packets.tsv")))
        {
            writer.Write("ticks\tframe\tstage\tsourceMillis\tsequence\trecords\tid0\tid1\tid2\tid3\tid4\tid5\tid6\tid7");
            if (sourceGapExtraPacketIds != null)
                for (int member = 8; member < 23; member++) writer.Write("\tid" + member);
            writer.WriteLine();
            for (int index = 0; index < sourceGapPacketCount; index++)
            {
                SourceGapPacket sample = sourceGapPackets[index];
                writer.Write(sample.ticks + "\t" + sample.frame + "\t" + sample.stage + "\t" + sample.source
                    + "\t" + sample.sequence + "\t" + sample.records + "\t" + sample.id0 + "\t" + sample.id1
                    + "\t" + sample.id2 + "\t" + sample.id3 + "\t" + sample.id4 + "\t" + sample.id5
                    + "\t" + sample.id6 + "\t" + sample.id7);
                if (sourceGapExtraPacketIds != null)
                    for (int member = 8; member < 23; member++) writer.Write("\t" + sourceGapExtraPacketIds[index * 15 + member - 8]);
                writer.WriteLine();
            }
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "source-gap-playback.tsv")))
        {
            writer.WriteLine("ticks\tframe\tslot\tid\tsourceMillis\treceivedAt\tdisplayTime\tmode\tgameDelta");
            for (int index = 0; index < sourceGapSampleCount; index++)
            {
                SourceGapSample sample = sourceGapSamples[index];
                writer.WriteLine(sample.ticks + "\t" + sample.frame + "\t" + sample.slot + "\t" + sample.id
                    + "\t" + sample.source + "\t" + sample.arrival.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + sample.display.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.mode
                    + "\t" + sample.gameDelta.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        if (sourceGapPositionEnabled)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "source-gap-positions.tsv")))
            {
                writer.WriteLine("ticks\tframe\tslot\tid\tobjectId\tactive\tspriteEnabled\tinView\tgameDelta\tworldX\tworldY\tworldZ\tscreenX\tscreenY\tscreenZ\tcameraX\tcameraY\tcameraZ");
                for (int index = 0; index < sourceGapPositionCount; index++)
                {
                    SourceGapPosition sample = sourceGapPositions[index];
                    writer.WriteLine(sample.ticks + "\t" + sample.frame + "\t" + sample.slot + "\t" + sample.id
                        + "\t" + sample.objectId + "\t" + sample.active + "\t" + sample.spriteEnabled + "\t" + sample.inView
                        + "\t" + sample.gameDelta.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.world.x.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.world.y.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.world.z.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.screen.x.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.screen.y.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.screen.z.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.camera.x.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.camera.y.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + sample.camera.z.ToString("R", CultureInfo.InvariantCulture));
                }
            }
        }
        File.WriteAllText(Path.Combine(output, "source-gap-status.json"), "{\"status\":\"RECORDED\",\"clockFrequency\":"
            + System.Diagnostics.Stopwatch.Frequency + ",\"firstFrame\":" + sourceGapFirstFrame + ",\"lastFrame\":" + sourceGapLastFrame
            + ",\"packetRows\":" + sourceGapPacketCount + ",\"sampleRows\":" + sourceGapSampleCount
            + ",\"packetDropped\":" + sourceGapPacketDropped + ",\"sampleDropped\":" + sourceGapSampleDropped
            + ",\"packetMemberCapacity\":" + (sourceGapExtraPacketIds == null ? 8 : 23)
            + ",\"positionRequested\":" + (sourceGapPositionEnabled ? "true" : "false")
            + ",\"positionRows\":" + sourceGapPositionCount + ",\"positionDropped\":" + sourceGapPositionDropped
            + ",\"positionStage\":\"probe-Late-sprite-transform-projection-not-raster-or-final-order\""
            + ",\"scope\":\"0x30-only-dispatch-and-handler-not-SDK-or-validated-acceptance;"
            + (sourceGapExtraPacketIds == null ? "first8" : "all23")
            + "-packet-members;max8-selected-replica-state-mode-not-pixels\"}");
        sourceGapHooks = null;
    }

    private void RecordSourceGapPositions()
    {
        if (!sourceGapPositionEnabled || sourceGapHooks == null || role != "B") return;
        int frame = Time.frameCount;
        if (frame < sourceGapFirstFrame || frame > sourceGapLastFrame) return;
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        for (int slot = 0; slot < sourceGapIds.Length; slot++)
        {
            if (sourceGapSeenFrames[slot] != frame) continue;
            object identity = sourceGapPositionKeys[slot];
            if (!sourceGapRemoteStates.Contains(identity)) continue;
            Projectile projectile = (Projectile)sourceGapProjectileField.GetValue(sourceGapRemoteStates[identity]);
            if (projectile == null || projectile.sprite == null) continue;
            if (sourceGapPositionCount == sourceGapPositions.Length) { sourceGapPositionDropped++; continue; }
            tk2dBaseSprite sprite = projectile.sprite;
            Renderer renderer = sprite.GetComponent<Renderer>();
            Vector3 world = sprite.transform.position;
            Vector3 screen = camera.WorldToScreenPoint(world);
            Rect viewport = camera.pixelRect;
            sourceGapPositions[sourceGapPositionCount++] = new SourceGapPosition {
                ticks = System.Diagnostics.Stopwatch.GetTimestamp(), frame = frame, slot = slot,
                id = sourceGapIds[slot], objectId = projectile.GetInstanceID(),
                active = projectile.gameObject.activeInHierarchy ? 1 : 0,
                spriteEnabled = renderer == null ? -1 : renderer.enabled ? 1 : 0,
                inView = screen.z > 0f && viewport.Contains(new Vector2(screen.x, screen.y)) ? 1 : 0,
                gameDelta = BraveTime.DeltaTime, world = world, screen = screen, camera = camera.transform.position
            };
        }
    }
}
