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
    private StreamWriter projectileMotion;
    private int projectileMotionRows, projectileMotionOmitted;
    private float projectileMotionStart = -1f, projectileMotionFlushAt;
    private string projectileMotionStop, projectileMotionError;
    private readonly Dictionary<Type, Dictionary<string, FieldInfo>> motionFields =
        new Dictionary<Type, Dictionary<string, FieldInfo>>();
    private readonly StringBuilder motionLine = new StringBuilder(512);
    [Serializable]
    private sealed class ProjectileMotionStatus
    {
        public int schema = 1, rows, omittedStates, maximumRows, maximumStatesPerStage;
        public bool readOnly = true, failed;
        public float maximumSeconds, startUnscaledTime;
        public string stop;
    }

    private void InstallProjectileMotionTrace(Harmony observation)
    {
        if (Arg("-etgm-projectile-motion") != "true") return;
        projectileMotion = new StreamWriter(Path.Combine(output, "projectile-motion.tsv"),
            false, new UTF8Encoding(false), 65536);
        projectileMotion.WriteLine("phase\tchannel\trole\tframe\ttick\tfrequency\tunityTime\tunscaledTime"
            + "\tdeltaTime\tunscaledDeltaTime\tbraveDeltaTime\tfloor\tid\towner\tsequence"
            + "\tlastPacket\treceivedAt\treplayUntil\tpx\tpy\tpz\tvx\tvy"
            + "\tobjectId\tactive\tenabled\trigidbodyEnabled\tax\tay\taz\trvx\trvy"
            + "\tsx\tsy\tsz\tkind\ttemplate\tmodule\tvariant\tflags\tqueueDelay");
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
            + " states-per-stage=" + MotionMaximumStates + " seconds=" + MotionMaximumSeconds);
    }

    private object MotionField(object value, string name)
    {
        if (value == null) return null;
        Type type = value.GetType();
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
        return field.GetValue(value);
    }

    private bool MotionReady()
    {
        if (projectileMotion == null || projectileMotionStop != null) return false;
        if (projectileMotionRows >= MotionMaximumRows)
            projectileMotionStop = "row-limit";
        else if (projectileMotionStart >= 0f
            && Time.unscaledTime - projectileMotionStart >= MotionMaximumSeconds)
            projectileMotionStop = "time-limit";
        if (projectileMotionStop != null)
        {
            try
            {
                projectileMotion.Flush();
                WriteProjectileMotionStatus();
            }
            catch (Exception error) { MotionFailure(error); }
            return false;
        }
        return EtgMultiplayerPlugin.Instance != null;
    }

    private void MotionFailure(Exception error)
    {
        projectileMotionError = error.ToString();
        projectileMotionStop = "observer-error";
        Log("PROJECTILE-MOTION FAILED " + error);
        try
        {
            if (projectileMotion != null) projectileMotion.Flush();
            WriteProjectileMotionStatus();
        }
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
            probe.WriteProjectileMotion(__originalMethod.Name, "local", probe.MotionField(shot, "frame"), shot, 0u);
        }
        catch (Exception error) { probe.MotionFailure(error); }
    }

    public static void ProjectileMotionWorldPacket(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MotionReady() || packet == null || packet.Length < 12
            || packet[4] != 0x30) return;
        try
        {
            IDictionary states = (IDictionary)probe.MotionField(EtgMultiplayerPlugin.Instance, "hostProjectiles");
            uint sequence = BitConverter.ToUInt32(packet, 8);
            int size = (int)AccessTools.Field(typeof(EtgMultiplayerPlugin), "ProjectileRecordSize").GetRawConstantValue();
            for (int i = 0; i < packet[6] && i < MotionMaximumStates; i++)
            {
                uint id = BitConverter.ToUInt32(packet, 12 + i * size);
                if (states.Contains(id))
                    probe.WriteProjectileMotion("world-packet-build", "world", states[id], null, sequence);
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
            {
                object shot = shots[start + i];
                probe.WriteProjectileMotion("player-packet-build", "local",
                    probe.MotionField(shot, "frame"), shot, sequence);
            }
        }
        catch (Exception error) { probe.MotionFailure(error); }
    }

    private void ObserveProjectileMotionStage(string method, string side)
    {
        if (!MotionReady()) return;
        try
        {
            if (method == "TickProjectileSync" || method == "HandleProjectileSnapshot")
                ObserveProjectileMotionMap(method + "-" + side, "world",
                    role == "A" ? "hostProjectiles" : "remoteProjectiles", false);
            else
                ObserveProjectileMotionMap(method + "-" + side, "teammate", "teammateShots", true);
        }
        catch (Exception error) { MotionFailure(error); }
    }

    private void ObserveProjectileMotionFrame()
    {
        if (!MotionReady()) return;
        try
        {
            ObserveProjectileMotionMap("late", "world", role == "A" ? "hostProjectiles" : "remoteProjectiles", false);
            ObserveProjectileMotionMap("late", "local", "localPlayerShots", true);
            ObserveProjectileMotionMap("late", "teammate", "teammateShots", true);
            if (Time.unscaledTime >= projectileMotionFlushAt)
            {
                projectileMotion.Flush();
                WriteProjectileMotionStatus();
                projectileMotionFlushAt = Time.unscaledTime + 1f;
            }
        }
        catch (Exception error) { MotionFailure(error); }
    }

    private void ObserveProjectileMotionMap(string phase, string channel, string field, bool player)
    {
        IDictionary states = (IDictionary)MotionField(EtgMultiplayerPlugin.Instance, field);
        int count = 0;
        foreach (DictionaryEntry pair in states)
        {
            if (count++ >= MotionMaximumStates) { projectileMotionOmitted++; continue; }
            object shot = player ? pair.Value : null;
            WriteProjectileMotion(phase, channel, player ? MotionField(shot, "frame") : pair.Value, shot, 0u);
        }
    }

    private void MotionValue(object value)
    {
        if (motionLine.Length > 0) motionLine.Append('\t');
        IFormattable number = value as IFormattable;
        motionLine.Append(number != null ? number.ToString(null, CultureInfo.InvariantCulture) : value);
    }

    private void MotionVector(Vector3 vector)
    {
        MotionValue(vector.x); MotionValue(vector.y); MotionValue(vector.z);
    }

    private void WriteProjectileMotion(string phase, string channel, object state, object shot, uint sequence)
    {
        if (state == null || !MotionReady()) return;
        if (projectileMotionStart < 0f) projectileMotionStart = Time.unscaledTime;
        Projectile projectile = MotionField(state, "projectile") as Projectile;
        tk2dBaseSprite sprite = channel == "teammate"
            ? MotionField(shot, "visual") as tk2dBaseSprite : (projectile == null ? null : projectile.sprite);
        Transform actual = channel == "teammate" ? (sprite == null ? null : sprite.transform)
            : (projectile == null ? null : projectile.transform);
        SpeculativeRigidbody body = projectile == null ? null : projectile.specRigidbody;
        Vector3 absent = new Vector3(float.NaN, float.NaN, float.NaN);
        Vector2 velocity = (Vector2)MotionField(state, "velocity");
        Vector2 bodyVelocity = body == null ? new Vector2(float.NaN, float.NaN) : body.Velocity;
        motionLine.Length = 0;
        MotionValue(phase); MotionValue(channel); MotionValue(role);
        MotionValue(Time.frameCount); MotionValue(System.Diagnostics.Stopwatch.GetTimestamp());
        MotionValue(System.Diagnostics.Stopwatch.Frequency);
        MotionValue(Time.time); MotionValue(Time.unscaledTime);
        MotionValue(Time.deltaTime); MotionValue(Time.unscaledDeltaTime); MotionValue(BraveTime.DeltaTime);
        MotionValue(GameManager.HasInstance ? GameManager.Instance.CurrentFloor : -1);
        MotionValue(MotionField(state, "id")); MotionValue(MotionField(state, "owner"));
        MotionValue(sequence == 0u ? MotionField(state, "sequence") : sequence);
        MotionValue(MotionField(state, "lastPacket")); MotionValue(MotionField(state, "receivedAt"));
        MotionValue(shot == null ? 0f : MotionField(shot, "replayUntil"));
        MotionVector((Vector3)MotionField(state, "position"));
        MotionValue(velocity.x); MotionValue(velocity.y);
        MotionValue(actual == null ? 0 : actual.gameObject.GetInstanceID());
        MotionValue(actual != null && actual.gameObject.activeInHierarchy ? 1 : 0);
        MotionValue(projectile != null && projectile.enabled ? 1 : 0);
        MotionValue(body != null && body.enabled ? 1 : 0);
        MotionVector(actual == null ? absent : actual.position);
        MotionValue(bodyVelocity.x); MotionValue(bodyVelocity.y);
        MotionVector(sprite == null ? absent : sprite.transform.position);
        MotionValue(MotionField(state, "kind")); MotionValue(MotionField(state, "template"));
        MotionValue(MotionField(state, "module")); MotionValue(MotionField(state, "variant"));
        MotionValue(MotionField(state, "flags"));
        MotionValue(MotionField(EtgMultiplayerPlugin.Instance, "currentDatagramQueueDelay"));
        projectileMotion.WriteLine(motionLine.ToString());
        projectileMotionRows++;
    }

    private void WriteProjectileMotionStatus()
    {
        File.WriteAllText(Path.Combine(output, "projectile-motion-status.json"),
            JsonUtility.ToJson(new ProjectileMotionStatus {
                rows = projectileMotionRows, omittedStates = projectileMotionOmitted,
                maximumRows = MotionMaximumRows, maximumStatesPerStage = MotionMaximumStates,
                maximumSeconds = MotionMaximumSeconds, startUnscaledTime = projectileMotionStart,
                stop = projectileMotionStop ?? "recording", failed = projectileMotionError != null
            }, true));
        if (projectileMotionError != null)
            File.WriteAllText(Path.Combine(output, "projectile-motion-error.txt"), projectileMotionError);
    }

    private void CloseProjectileMotionTrace()
    {
        if (projectileMotion == null) return;
        if (projectileMotionStop == null) projectileMotionStop = "probe-finished";
        StreamWriter writer = projectileMotion;
        projectileMotion = null;
        try { writer.Dispose(); }
        finally { WriteProjectileMotionStatus(); }
    }
}
