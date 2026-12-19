using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const int MotionMaximumRows = 100000, MotionMaximumStates = 24;
    private const float MotionMaximumSeconds = 90f;
    // g182: phase and channel travel as interned indices. A buffered row never holds, builds
    // or concatenates a string, and the two names below are the published stage texts.
    private const int MotionWorldChannel = 0, MotionLocalChannel = 1, MotionTeammateChannel = 2;
    private static readonly string[] MotionPhases = {
        "TickProjectileSync-before", "TickProjectileSync-after",
        "HandleProjectileSnapshot-before", "HandleProjectileSnapshot-after",
        "TickTeammateShots-before", "TickTeammateShots-after",
        "HandlePlayerShots-before", "HandlePlayerShots-after",
        "world-packet-build", "player-packet-build", "late",
        "ReadLocalPlayerShot", "EndPlayerShotProduction"
    };
    private static readonly string[] MotionChannels = { "world", "local", "teammate" };
    // Indices into MotionPhases: the packet and frame call sites do not derive their phase
    // from a patched method name, so the entry they publish is named here.
    private const int MotionWorldPacketPhase = 8, MotionPlayerPacketPhase = 9, MotionFramePhase = 10;
    // The published header, in its published order. The export writes exactly this list.
    private static readonly string[] MotionColumns = {
        "phase", "channel", "role", "frame", "tick", "frequency", "unityTime", "unscaledTime",
        "deltaTime", "unscaledDeltaTime", "braveDeltaTime", "floor", "id", "owner", "sequence",
        "lastPacket", "receivedAt", "replayUntil", "px", "py", "pz", "vx", "vy", "objectId",
        "active", "enabled", "rigidbodyEnabled", "ax", "ay", "az", "rvx", "rvy", "sx", "sy",
        "sz", "kind", "template", "module", "variant", "flags", "queueDelay"
    };
    // One row, frozen at its own sampling instant: scalars, ids and vector components only.
    // No game object, no string and no formatted text is kept for export time, and the field
    // types are the product's own declared types so the published digits stay identical.
    private struct MotionRow
    {
        public int phase, channel, frame, floor, owner, objectId, active, enabled, rigidbodyEnabled;
        public uint id, sequence;
        public byte kind, module, variant, flags;
        public ushort template;
        public long tick, frequency;
        public double queueDelay;
        public float unityTime, unscaledTime, deltaTime, unscaledDeltaTime, braveDeltaTime;
        public float lastPacket, receivedAt, replayUntil;
        public float px, py, pz, vx, vy, ax, ay, az, rvx, rvy, sx, sy, sz;
    }
    // Field handles resolved once per observed type. The observed call reads these directly
    // instead of looking the names up again for every field of every row; a name the type does
    // not declare still fails loudly, through the same resolver as before.
    private sealed class MotionStateHandles
    {
        public FieldInfo projectile, position, velocity, id, owner, sequence, lastPacket,
            receivedAt, kind, template, module, variant, flags;
    }
    private sealed class MotionShotHandles
    {
        public FieldInfo frame, visual, replayUntil;
    }
    [Serializable]
    private sealed class ProjectileMotionStatus
    {
        public int schema = 1, rows, omittedStates, maximumRows, maximumStatesPerStage;
        public bool readOnly = true, failed;
        public float maximumSeconds, startUnscaledTime;
        public string stop;
        // g182: the buffered rows are exported once, at the existing end path. These fields
        // tell a finished trace from one whose export never ran or stopped part way.
        public int exportRows;
        public bool exportComplete;
        public string exportError;
    }
    private MotionRow[] projectileMotionRows;
    private int projectileMotionCount, projectileMotionOmitted;
    private float projectileMotionStart = -1f, projectileMotionStatusAt;
    private string projectileMotionStop, projectileMotionError, projectileMotionExportError;
    private int projectileMotionExportRows;
    private bool projectileMotionExportComplete;
    private readonly Dictionary<Type, Dictionary<string, FieldInfo>> motionFields =
        new Dictionary<Type, Dictionary<string, FieldInfo>>();
    private readonly Dictionary<Type, MotionStateHandles> motionStateHandles =
        new Dictionary<Type, MotionStateHandles>();
    private readonly Dictionary<Type, MotionShotHandles> motionShotHandles =
        new Dictionary<Type, MotionShotHandles>();
    private FieldInfo motionQueueDelay;
    private readonly StringBuilder motionLine = new StringBuilder(512);

    private void InstallProjectileMotionTrace(Harmony observation)
    {
        if (Arg("-etgm-projectile-motion") != "true") return;
        // g182: the whole trace lives in one bounded value-type buffer, allocated once here.
        // The observed calls no longer format a line or touch a StreamWriter.
        projectileMotionRows = new MotionRow[MotionMaximumRows];
        foreach (string name in new string[] { "TickProjectileSync", "HandleProjectileSnapshot",
            "TickTeammateShots", "HandlePlayerShots" })
        {
            MethodInfo target = AccessTools.Method(typeof(EtgMultiplayerPlugin), name);
            if (target == null) throw new MissingMethodException("Motion observer: " + name);
            observation.Patch(target,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileMotionBefore"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileMotionAfter"));
        }
        foreach (string name in new string[] { "ReadLocalPlayerShot", "EndPlayerShotProduction" })
            observation.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), name),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileMotionLocal"));
        observation.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BroadcastWorldPacket"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileMotionWorldPacket"));
        observation.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BuildPlayerShotPacket"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileMotionPlayerPacket"));
        Log("PROJECTILE-MOTION enabled read-only rows=" + MotionMaximumRows
            + " states-per-stage=" + MotionMaximumStates + " seconds=" + MotionMaximumSeconds
            + " buffered-export=end");
    }

    private FieldInfo ResolveMotionField(Type type, string name)
    {
        Dictionary<string, FieldInfo> fields;
        if (!motionFields.TryGetValue(type, out fields))
        {
            fields = new Dictionary<string, FieldInfo>();
            motionFields.Add(type, fields);
        }
        FieldInfo field;
        if (!fields.TryGetValue(name, out field))
        {
            field = AccessTools.Field(type, name);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            fields.Add(name, field);
        }
        return field;
    }

    private object MotionField(object value, string name)
    {
        if (value == null) return null;
        return ResolveMotionField(value.GetType(), name).GetValue(value);
    }

    private MotionStateHandles MotionStateFor(object state)
    {
        Type type = state.GetType();
        MotionStateHandles handles;
        if (motionStateHandles.TryGetValue(type, out handles)) return handles;
        handles = new MotionStateHandles {
            projectile = ResolveMotionField(type, "projectile"),
            position = ResolveMotionField(type, "position"),
            velocity = ResolveMotionField(type, "velocity"),
            id = ResolveMotionField(type, "id"),
            owner = ResolveMotionField(type, "owner"),
            sequence = ResolveMotionField(type, "sequence"),
            lastPacket = ResolveMotionField(type, "lastPacket"),
            receivedAt = ResolveMotionField(type, "receivedAt"),
            kind = ResolveMotionField(type, "kind"),
            template = ResolveMotionField(type, "template"),
            module = ResolveMotionField(type, "module"),
            variant = ResolveMotionField(type, "variant"),
            flags = ResolveMotionField(type, "flags")
        };
        motionStateHandles.Add(type, handles);
        return handles;
    }

    private MotionShotHandles MotionShotFor(object shot)
    {
        Type type = shot.GetType();
        MotionShotHandles handles;
        if (motionShotHandles.TryGetValue(type, out handles)) return handles;
        handles = new MotionShotHandles {
            frame = ResolveMotionField(type, "frame"),
            visual = ResolveMotionField(type, "visual"),
            replayUntil = ResolveMotionField(type, "replayUntil")
        };
        motionShotHandles.Add(type, handles);
        return handles;
    }

    // Phase names are interned, so the observed path carries an index instead of the text a
    // row would otherwise have to keep. The published phase texts themselves are unchanged.
    private static int MotionPhaseIndex(string method, string side)
    {
        if (method == "TickProjectileSync") return side == "after" ? 1 : 0;
        if (method == "HandleProjectileSnapshot") return side == "after" ? 3 : 2;
        if (method == "TickTeammateShots") return side == "after" ? 5 : 4;
        if (method == "HandlePlayerShots") return side == "after" ? 7 : 6;
        if (method == "ReadLocalPlayerShot") return 11;
        if (method == "EndPlayerShotProduction") return 12;
        throw new InvalidOperationException("Motion observer phase: " + method + "-" + side);
    }

    private bool MotionReady()
    {
        MotionRow[] buffer = projectileMotionRows;
        if (buffer == null || projectileMotionStop != null) return false;
        if (projectileMotionCount >= buffer.Length) { MotionLimit("row-limit"); return false; }
        if (projectileMotionStart >= 0f && Time.unscaledTime - projectileMotionStart >= MotionMaximumSeconds)
        { MotionLimit("time-limit"); return false; }
        return EtgMultiplayerPlugin.Instance != null;
    }

    // Reaching a limit stops the collection once and publishes the reason. Rows already
    // buffered stay in memory and are exported once, at the existing end path.
    private void MotionLimit(string reason)
    {
        projectileMotionStop = reason;
        WriteProjectileMotionStatus();
    }

    private void MotionNoteError(string text)
    {
        projectileMotionError = projectileMotionError == null ? text : projectileMotionError + "\n" + text;
    }

    private void MotionFailure(Exception error)
    {
        MotionNoteError(error.ToString());
        projectileMotionStop = "observer-error";
        Log("PROJECTILE-MOTION FAILED " + error);
        try { WriteProjectileMotionStatus(); }
        catch (Exception writeError) { Log("PROJECTILE-MOTION status failure " + writeError); }
    }

    public static void ProjectileMotionBefore(MethodBase __originalMethod)
    {
        if (instance != null) instance.ObserveProjectileMotionStage(__originalMethod.Name, "before");
    }

    public static void ProjectileMotionAfter(MethodBase __originalMethod)
    {
        if (instance != null) instance.ObserveProjectileMotionStage(__originalMethod.Name, "after");
    }

    public static void ProjectileMotionLocal(object shot, MethodBase __originalMethod)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MotionReady()) return;
        try
        {
            probe.RecordProjectileMotion(MotionPhaseIndex(__originalMethod.Name, null),
                MotionLocalChannel, null, shot, 0u);
        }
        catch (Exception error) { probe.MotionFailure(error); }
    }

    // Both hooks observe bare inner packets: the writer may use packet-local columns;
    // after ingress the gameplay handler always receives full 52-byte records.
    private static bool ProjectileObservationIds(byte[] packet, out int count, out int next, out int step)
    {
        count = packet[6] & 127; next = 68; step = 52;
        if ((packet[6] & 128) == 0) return count <= 22 && packet.Length == 16 + count * 52;
        if (count < 2 || count > 22 || packet.Length < 70) return false;
        int mask = BitConverter.ToUInt16(packet,68), stride = 0;
        if (mask >= 0x1fff) return false;
        bool varyingId = (mask & 1) != 0;
        for (;mask != 0; mask &= mask-1) stride += 4;
        next = varyingId ? 70 : 16; step = varyingId ? stride : 0;
        return packet.Length == 70 + (count - 1) * stride;
    }

    public static void ProjectileMotionWorldPacket(byte[] packet)
    {
        RealPlayProbe probe = instance;
        // #246（Revision 135）：0x30 头 12→16B；[12..15] 是源时刻，id 记录自 16 起。
        if (probe == null || !probe.MotionReady() || packet == null || packet.Length < 16
            || packet[4] != 0x30) return;
        try
        {
            IDictionary states = (IDictionary)probe.MotionField(EtgMultiplayerPlugin.Instance, "hostProjectiles");
            uint sequence = BitConverter.ToUInt32(packet, 8);
            int count, next, step;
            if (!ProjectileObservationIds(packet,out count,out next,out step)) throw new FormatException("invalid 0x30 record layout");
            for (int i = 0; i < count && i < MotionMaximumStates; i++)
            {
                uint id = BitConverter.ToUInt32(packet,i == 0 ? 16 : next + (i - 1) * step);
                if (states.Contains(id))
                    probe.RecordProjectileMotion(MotionWorldPacketPhase, MotionWorldChannel, states[id], null, sequence);
            }
        }
        catch (Exception error) { probe.MotionFailure(error); }
    }

    public static void ProjectileMotionPlayerPacket(IList shots, int start, int count, byte[] __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MotionReady() || __result == null || __result.Length < 12) return;
        try
        {
            uint sequence = BitConverter.ToUInt32(__result, 8);
            for (int i = 0; i < count && i < MotionMaximumStates; i++)
                probe.RecordProjectileMotion(MotionPlayerPacketPhase, MotionLocalChannel, null, shots[start + i], sequence);
        }
        catch (Exception error) { probe.MotionFailure(error); }
    }

    private void ObserveProjectileMotionStage(string method, string side)
    {
        if (!MotionReady()) return;
        try
        {
            int phase = MotionPhaseIndex(method, side);
            if (method == "TickProjectileSync" || method == "HandleProjectileSnapshot")
                ObserveProjectileMotionMap(phase, MotionWorldChannel,
                    role == "A" ? "hostProjectiles" : "remoteProjectiles", false);
            else
                ObserveProjectileMotionMap(phase, MotionTeammateChannel, "teammateShots", true);
        }
        catch (Exception error) { MotionFailure(error); }
    }

    private void ObserveProjectileMotionFrame()
    {
        if (!MotionReady()) return;
        try
        {
            ObserveProjectileMotionMap(MotionFramePhase, MotionWorldChannel,
                role == "A" ? "hostProjectiles" : "remoteProjectiles", false);
            ObserveProjectileMotionMap(MotionFramePhase, MotionLocalChannel, "localPlayerShots", true);
            ObserveProjectileMotionMap(MotionFramePhase, MotionTeammateChannel, "teammateShots", true);
            if (Time.unscaledTime >= projectileMotionStatusAt)
            {
                WriteProjectileMotionStatus();
                projectileMotionStatusAt = Time.unscaledTime + 1f;
            }
        }
        catch (Exception error) { MotionFailure(error); }
    }

    private void ObserveProjectileMotionMap(int phase, int channel, string field, bool player)
    {
        IDictionary states = (IDictionary)MotionField(EtgMultiplayerPlugin.Instance, field);
        // g182: the omission tally comes from the collection's own Count and the enumeration
        // stops after the retained states. The published tally is the same count as before.
        int count = states.Count;
        if (count > MotionMaximumStates) projectileMotionOmitted += count - MotionMaximumStates;
        int seen = 0;
        foreach (DictionaryEntry pair in states)
        {
            if (seen++ >= MotionMaximumStates) break;
            object shot = player ? pair.Value : null;
            RecordProjectileMotion(phase, channel, player ? null : pair.Value, shot, 0u);
        }
    }

    // The observed call: read the current values and freeze them into the preallocated buffer.
    // No number formatting, no line assembly and no file work runs here.
    // state: the world/replica record; shot: the local or teammate shot record, whose own
    // frame record supplies the world-shaped fields on the player channels.
    private void RecordProjectileMotion(int phase, int channel, object state, object shot, uint sequence)
    {
        MotionShotHandles shotHandles = shot == null ? null : MotionShotFor(shot);
        if (state == null && shotHandles != null) state = shotHandles.frame.GetValue(shot);
        if (state == null || !MotionReady()) return;
        if (projectileMotionStart < 0f) projectileMotionStart = Time.unscaledTime;
        MotionStateHandles handles = MotionStateFor(state);
        Projectile projectile = handles.projectile.GetValue(state) as Projectile;
        tk2dBaseSprite sprite = channel == MotionTeammateChannel
            ? shotHandles.visual.GetValue(shot) as tk2dBaseSprite
            : (projectile == null ? null : projectile.sprite);
        Transform actual = channel == MotionTeammateChannel ? (sprite == null ? null : sprite.transform)
            : (projectile == null ? null : projectile.transform);
        SpeculativeRigidbody body = projectile == null ? null : projectile.specRigidbody;
        Vector3 absent = new Vector3(float.NaN, float.NaN, float.NaN);
        Vector2 velocity = (Vector2)handles.velocity.GetValue(state);
        Vector2 bodyVelocity = body == null ? new Vector2(float.NaN, float.NaN) : body.Velocity;
        Vector3 position = (Vector3)handles.position.GetValue(state);
        Vector3 actualPosition = actual == null ? absent : actual.position;
        Vector3 spritePosition = sprite == null ? absent : sprite.transform.position;
        if (motionQueueDelay == null)
            motionQueueDelay = ResolveMotionField(typeof(EtgMultiplayerPlugin), "currentDatagramQueueDelay");
        MotionRow row = new MotionRow();
        row.phase = phase;
        row.channel = channel;
        row.frame = Time.frameCount;
        row.tick = System.Diagnostics.Stopwatch.GetTimestamp();
        row.frequency = System.Diagnostics.Stopwatch.Frequency;
        row.unityTime = Time.time;
        row.unscaledTime = Time.unscaledTime;
        row.deltaTime = Time.deltaTime;
        row.unscaledDeltaTime = Time.unscaledDeltaTime;
        row.braveDeltaTime = BraveTime.DeltaTime;
        row.floor = GameManager.HasInstance ? GameManager.Instance.CurrentFloor : -1;
        row.id = (uint)handles.id.GetValue(state);
        row.owner = (int)handles.owner.GetValue(state);
        row.sequence = sequence == 0u ? (uint)handles.sequence.GetValue(state) : sequence;
        row.lastPacket = (float)handles.lastPacket.GetValue(state);
        row.receivedAt = (float)handles.receivedAt.GetValue(state);
        row.replayUntil = shot == null ? 0f : (float)shotHandles.replayUntil.GetValue(shot);
        row.px = position.x; row.py = position.y; row.pz = position.z;
        row.vx = velocity.x; row.vy = velocity.y;
        row.objectId = actual == null ? 0 : actual.gameObject.GetInstanceID();
        row.active = actual != null && actual.gameObject.activeInHierarchy ? 1 : 0;
        row.enabled = projectile != null && projectile.enabled ? 1 : 0;
        row.rigidbodyEnabled = body != null && body.enabled ? 1 : 0;
        row.ax = actualPosition.x; row.ay = actualPosition.y; row.az = actualPosition.z;
        row.rvx = bodyVelocity.x; row.rvy = bodyVelocity.y;
        row.sx = spritePosition.x; row.sy = spritePosition.y; row.sz = spritePosition.z;
        row.kind = (byte)handles.kind.GetValue(state);
        row.template = (ushort)handles.template.GetValue(state);
        row.module = (byte)handles.module.GetValue(state);
        row.variant = (byte)handles.variant.GetValue(state);
        row.flags = (byte)handles.flags.GetValue(state);
        row.queueDelay = (double)motionQueueDelay.GetValue(EtgMultiplayerPlugin.Instance);
        projectileMotionRows[projectileMotionCount++] = row;
    }

    private void MotionValue(object value)
    {
        if (motionLine.Length > 0) motionLine.Append('\t');
        IFormattable number = value as IFormattable;
        motionLine.Append(number != null ? number.ToString(null, CultureInfo.InvariantCulture) : value);
    }

    // The published columns in their published order, formatted once per buffered row. This
    // runs only during the export, never inside an observed call.
    private void WriteProjectileMotionRow(StreamWriter writer, MotionRow row)
    {
        motionLine.Length = 0;
        MotionValue(MotionPhases[row.phase]); MotionValue(MotionChannels[row.channel]); MotionValue(role);
        MotionValue(row.frame); MotionValue(row.tick); MotionValue(row.frequency);
        MotionValue(row.unityTime); MotionValue(row.unscaledTime);
        MotionValue(row.deltaTime); MotionValue(row.unscaledDeltaTime); MotionValue(row.braveDeltaTime);
        MotionValue(row.floor);
        MotionValue(row.id); MotionValue(row.owner); MotionValue(row.sequence);
        MotionValue(row.lastPacket); MotionValue(row.receivedAt); MotionValue(row.replayUntil);
        MotionValue(row.px); MotionValue(row.py); MotionValue(row.pz);
        MotionValue(row.vx); MotionValue(row.vy);
        MotionValue(row.objectId); MotionValue(row.active); MotionValue(row.enabled); MotionValue(row.rigidbodyEnabled);
        MotionValue(row.ax); MotionValue(row.ay); MotionValue(row.az);
        MotionValue(row.rvx); MotionValue(row.rvy);
        MotionValue(row.sx); MotionValue(row.sy); MotionValue(row.sz);
        MotionValue(row.kind); MotionValue(row.template); MotionValue(row.module);
        MotionValue(row.variant); MotionValue(row.flags);
        MotionValue(row.queueDelay);
        writer.WriteLine(motionLine.ToString());
    }

    // The single export path, reached from the existing end path. A failure here is published
    // as an incomplete export instead of a status that would read as a finished trace.
    private void ExportProjectileMotionTrace()
    {
        int written = 0;
        try
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "projectile-motion.tsv"),
                false, new UTF8Encoding(false), 65536))
            {
                writer.WriteLine(String.Join("\t", MotionColumns));
                for (int i = 0; i < projectileMotionCount; i++)
                {
                    WriteProjectileMotionRow(writer, projectileMotionRows[i]);
                    written++;
                }
            }
            projectileMotionExportRows = written;
            projectileMotionExportComplete = true;
        }
        catch (Exception error)
        {
            projectileMotionExportRows = written;
            projectileMotionExportComplete = false;
            projectileMotionExportError = "export " + error;
            MotionNoteError("export " + error);
        }
        WriteProjectileMotionStatus();
    }

    private void WriteProjectileMotionStatus()
    {
        File.WriteAllText(Path.Combine(output, "projectile-motion-status.json"),
            JsonUtility.ToJson(new ProjectileMotionStatus {
                rows = projectileMotionCount, omittedStates = projectileMotionOmitted,
                maximumRows = MotionMaximumRows, maximumStatesPerStage = MotionMaximumStates,
                maximumSeconds = MotionMaximumSeconds, startUnscaledTime = projectileMotionStart,
                stop = projectileMotionStop ?? "recording", failed = projectileMotionError != null,
                exportRows = projectileMotionExportRows, exportComplete = projectileMotionExportComplete,
                exportError = projectileMotionExportError
            }, true));
        if (projectileMotionError != null)
            File.WriteAllText(Path.Combine(output, "projectile-motion-error.txt"), projectileMotionError);
    }

    private void CloseProjectileMotionTrace()
    {
        if (projectileMotionRows == null) return;
        if (projectileMotionStop == null) projectileMotionStop = "probe-finished";
        ExportProjectileMotionTrace();
    }
}
