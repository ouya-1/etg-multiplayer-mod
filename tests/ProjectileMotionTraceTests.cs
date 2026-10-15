using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using ProjectileMotionTraceFixture;
using UnityEngine;

// Offline fixture for tests/RealPlayProjectileMotion.cs (g182).  The runner extracts the real
// buffered-collection, limit, failure and export members out of that file and compiles them
// here unmodified; everything else in this file is an explicit stand-in.
//
// What this suite is not: it is not Unity, not Harmony execution, not the native probe, not a
// frame-time measurement and not a network run.  It proves what the reworked source does with
// its own inputs: rows frozen into a preallocated value-type buffer, a trace file written only
// at the end path, an unchanged published column contract, and the buffer-bounded limits.
namespace ProjectileMotionTraceFixture
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public sealed class GameObject
    {
        public int instanceId;
        public bool activeInHierarchy = true;
        public int GetInstanceID() { return instanceId; }
    }

    public sealed class Transform
    {
        public Vector3 position;
        public GameObject gameObject;
        public Transform() { gameObject = new GameObject(); }
    }

    public sealed class SpeculativeRigidbody
    {
        public Vector2 Velocity;
        public bool enabled = true;
    }

    public class tk2dBaseSprite
    {
        public Transform transform;
        public tk2dBaseSprite() { transform = new Transform(); }
    }

    public sealed class tk2dSprite : tk2dBaseSprite { }

    public sealed class Projectile
    {
        public Transform transform;
        public tk2dSprite sprite;
        public SpeculativeRigidbody specRigidbody;
        public bool enabled = true;
        public Projectile()
        {
            transform = new Transform();
            sprite = new tk2dSprite();
            specRigidbody = new SpeculativeRigidbody();
        }
    }

    // Stand-ins for the product's private record classes.  Field names and types mirror the real
    // declarations exactly, and the runner proves that match, so the published digits cannot
    // drift through a widened or narrowed stand-in type.
    public sealed class NetworkProjectile
    {
        public uint id;
        public Projectile projectile;
        public int owner;
        public byte kind;
        public ushort template;
        public byte module;
        public byte variant;
        public byte flags;
        public Vector3 position;
        public Vector2 velocity;
        public uint sequence;
        public float lastPacket;
        public float receivedAt;
    }

    public sealed class PlayerShot
    {
        public NetworkProjectile frame;
        public tk2dSprite visual;
        public float replayUntil;
    }

    public static class Time
    {
        public static int frameCount;
        public static float time, unscaledTime, deltaTime, unscaledDeltaTime;
    }

    public static class BraveTime { public static float DeltaTime; }

    public sealed class GameManager
    {
        public static bool HasInstance;
        public static GameManager Instance = new GameManager();
        public int CurrentFloor = -1;
    }

    // The real writer is UnityEngine.JsonUtility.  This stand-in emits the same flat
    // public-field JSON for the status object, so the runner parses the real status file with
    // the same reader the native analysis uses.  The JSON text format itself is not under test.
    public static class JsonUtility
    {
        public static string ToJson(object value, bool pretty)
        {
            FieldInfo[] fields = value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
            StringBuilder text = new StringBuilder();
            text.Append('{');
            for (int i = 0; i < fields.Length; i++)
            {
                if (i != 0) text.Append(',');
                if (pretty) text.Append('\n').Append("  ");
                object field = fields[i].GetValue(value);
                text.Append('"').Append(fields[i].Name).Append("\": ");
                if (field == null) text.Append("null");
                else if (field is string) text.Append('"').Append(field).Append('"');
                else if (field is bool) text.Append(((bool)field) ? "true" : "false");
                else if (field is float) text.Append(((float)field).ToString("R", CultureInfo.InvariantCulture));
                else text.Append(Convert.ToString(field, CultureInfo.InvariantCulture));
            }
            if (pretty) text.Append('\n');
            return text.Append('}').ToString();
        }
    }

    public sealed class ObserverResult
    {
        public int checks;
        public readonly List<string> failures = new List<string>();
        public readonly List<string> passed = new List<string>();
        public readonly List<string> evidence = new List<string>();
        public void Check(bool ok, string name)
        {
            checks++;
            if (ok) passed.Add(name); else failures.Add(name);
        }
        public void Note(string text) { evidence.Add(text); }
    }

    public sealed partial class RealPlayProbe
    {
        /* SOURCE_MEMBERS */

        // Fixture-only support the real file gets from RealPlayProbe.cs: the probe's own log
        // sink and the two fields Awake assigns before any observation runs.
        private string output, role;
        private readonly List<string> log = new List<string>();
        private void Log(string text) { log.Add(text); }

        // Fixture-only probe wiring.  The real Awake/Install path is not extracted: it patches
        // Harmony and reads the command line, neither of which runs here.
        private static RealPlayProbe CreateProbe(string output, int capacity)
        {
            EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager();
            GameManager.Instance.CurrentFloor = 3;
            Time.frameCount = 4321;
            Time.time = 0.5f;
            Time.unscaledTime = 1.25f;
            Time.deltaTime = 2.5f;
            Time.unscaledDeltaTime = 3.5f;
            BraveTime.DeltaTime = 4.5f;
            EtgMultiplayerPlugin.Instance.SetQueueDelay(0.125);
            RealPlayProbe probe = new RealPlayProbe();
            probe.output = output;
            probe.role = "A";
            probe.projectileMotionRows = capacity > 0 ? new MotionRow[capacity] : null;
            return probe;
        }

        // World-shaped record with every column-relevant value set to a distinct, exactly
        // representable number, so a wrong column or a stale read is visible in the text.
        private static NetworkProjectile WorldState(uint id, float x, float y)
        {
            NetworkProjectile state = new NetworkProjectile();
            state.id = id;
            state.owner = 2;
            state.kind = 1;
            state.template = 65535;
            state.module = 3;
            state.variant = 4;
            state.flags = 5;
            state.sequence = 11u;
            state.lastPacket = 12.5f;
            state.receivedAt = 13.5f;
            state.position = new Vector3(x, y, 0.5f);
            state.velocity = new Vector2(3.5f, -0.5f);
            state.projectile = new Projectile();
            state.projectile.transform.position = new Vector3(x + 1f, y + 1f, 1.5f);
            state.projectile.sprite.transform.position = new Vector3(x + 2f, y + 2f, 2.5f);
            state.projectile.specRigidbody.Velocity = new Vector2(4.5f, -1.5f);
            state.projectile.transform.gameObject.instanceId = (int)(id * 1000u);
            state.projectile.sprite.transform.gameObject.instanceId = (int)(id * 1000u) + 1;
            return state;
        }

        private static List<string[]> ReadTrace(string path)
        {
            List<string[]> lines = new List<string[]>();
            using (StreamReader reader = new StreamReader(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line.Split('\t'));
            }
            return lines;
        }

        private static int ColumnIndex(string[] header, string name)
        {
            return Array.IndexOf(header, name);
        }

        // One published row, checked column by column in published order.  A null expected
        // value marks the two live clock columns, which are checked as real values instead.
        private static void CheckRow(ObserverResult r, string label, string[] header, string[] row,
            string[] expected, int[] liveColumns)
        {
            r.Check(row.Length == header.Length, label + "-column-count-" + header.Length);
            r.Check(expected.Length == header.Length, label + "-expected-map-covers-columns");
            for (int i = 0; i < header.Length && i < expected.Length; i++)
            {
                string actual = i < row.Length ? row[i] : "<missing>";
                if (expected[i] == null)
                {
                    long live;
                    r.Check(Array.IndexOf(liveColumns, i) >= 0 && long.TryParse(actual, out live)
                        && (i != ColumnIndex(header, "frequency") || live == System.Diagnostics.Stopwatch.Frequency)
                        && (i != ColumnIndex(header, "tick") || live > 0),
                        label + "-" + header[i] + "-live-clock");
                }
                else
                {
                    r.Check(actual == expected[i], label + "-" + header[i] + "=" + expected[i] + "-got-" + actual);
                }
            }
            r.Note(label + "=" + string.Join("|", row));
        }

        private static void RunWorld(ObserverResult r, string root)
        {
            string output = Path.Combine(root, "world");
            Directory.CreateDirectory(output);
            RealPlayProbe probe = CreateProbe(output, 64);
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            NetworkProjectile first = WorldState(1u, 1.5f, -2.25f);
            plugin.hostProjectiles[first.id] = first;
            plugin.hostProjectiles[2u] = WorldState(2u, 3.5f, -4.25f);
            plugin.hostProjectiles[3u] = WorldState(3u, 5.5f, -6.25f);
            // before/after of one stage, then 27 further states so the 24-state cap and its
            // Count-based omission tally both run, then the per-frame late pass.
            probe.ObserveProjectileMotionStage("TickProjectileSync", "before");
            r.Check(probe.projectileMotionCount == 3 && probe.projectileMotionOmitted == 0,
                "world-collects-three-states");
            for (uint id = 4u; id <= 30u; id++) plugin.hostProjectiles[id] = WorldState(id, 0.5f, 0.25f);
            probe.ObserveProjectileMotionStage("TickProjectileSync", "after");
            r.Check(probe.projectileMotionCount == 27, "world-collects-only-24-states-per-stage");
            r.Check(probe.projectileMotionOmitted == 6, "world-omitted-states-from-collection-count");
            probe.ObserveProjectileMotionFrame();
            r.Check(probe.projectileMotionCount == 51, "world-frame-map-collects");
            r.Check(!File.Exists(Path.Combine(output, "projectile-motion.tsv")),
                "no-trace-file-during-collection");
            string status = Path.Combine(output, "projectile-motion-status.json");
            r.Check(File.Exists(status), "status-published-during-collection");
            File.Copy(status, Path.Combine(output, "status-before-export.json"), true);
            // Everything the rows were read from now changes: the exported text must still be
            // the values frozen at each row's own sampling instant.
            first.id = 99u; first.owner = 9; first.kind = 9; first.template = 9; first.module = 9;
            first.variant = 9; first.flags = 9; first.sequence = 99u; first.lastPacket = 99f;
            first.receivedAt = 99f; first.position = new Vector3(99f, 99f, 99f);
            first.velocity = new Vector2(99f, 99f);
            first.projectile.transform.position = new Vector3(99f, 99f, 99f);
            first.projectile.sprite.transform.position = new Vector3(99f, 99f, 99f);
            first.projectile.specRigidbody.Velocity = new Vector2(99f, 99f);
            first.projectile.transform.gameObject.instanceId = 999999;
            first.projectile.transform.gameObject.activeInHierarchy = false;
            first.projectile.enabled = false;
            first.projectile.specRigidbody.enabled = false;
            first.projectile = null;
            Time.frameCount = 1; Time.time = 99f; Time.unscaledTime = 99f; Time.deltaTime = 99f;
            Time.unscaledDeltaTime = 99f; BraveTime.DeltaTime = 99f;
            plugin.SetQueueDelay(99.0);
            probe.CloseProjectileMotionTrace();
            List<string[]> trace = ReadTrace(Path.Combine(output, "projectile-motion.tsv"));
            r.Check(trace.Count == 52, "world-export-writes-header-and-51-rows");
            string[] header = trace[0];
            r.Check(string.Join("\t", header) == PublishedHeader, "world-header-is-published-header");
            r.Check(header.Length == 41, "world-header-has-41-columns");
            string[] row = null;
            for (int i = 1; i < trace.Count && row == null; i++)
                if (trace[i][ColumnIndex(header, "phase")] == "TickProjectileSync-before"
                    && trace[i][ColumnIndex(header, "id")] == "1") row = trace[i];
            r.Check(row != null, "world-frozen-row-present");
            if (row != null)
                CheckRow(r, "world-row", header, row, new string[] {
                    /* phase */ "TickProjectileSync-before", /* channel */ "world", /* role */ "A",
                    /* frame */ "4321", /* tick */ null, /* frequency */ null,
                    /* unityTime */ "0.5", /* unscaledTime */ "1.25", /* deltaTime */ "2.5",
                    /* unscaledDeltaTime */ "3.5", /* braveDeltaTime */ "4.5", /* floor */ "3",
                    /* id */ "1", /* owner */ "2", /* sequence */ "11",
                    /* lastPacket */ "12.5", /* receivedAt */ "13.5", /* replayUntil */ "0",
                    /* px */ "1.5", /* py */ "-2.25", /* pz */ "0.5",
                    /* vx */ "3.5", /* vy */ "-0.5",
                    /* objectId */ "1000", /* active */ "1", /* enabled */ "1", /* rigidbodyEnabled */ "1",
                    /* ax */ "2.5", /* ay */ "-1.25", /* az */ "1.5",
                    /* rvx */ "4.5", /* rvy */ "-1.5",
                    /* sx */ "3.5", /* sy */ "-0.25", /* sz */ "2.5",
                    /* kind */ "1", /* template */ "65535", /* module */ "3", /* variant */ "4",
                    /* flags */ "5", /* queueDelay */ "0.125"
                }, new int[] { ColumnIndex(header, "tick"), ColumnIndex(header, "frequency") });
            r.Note("worldHeader=" + string.Join("|", header));
        }

        private static void RunTeammate(ObserverResult r, string root)
        {
            string output = Path.Combine(root, "teammate");
            Directory.CreateDirectory(output);
            RealPlayProbe probe = CreateProbe(output, 64);
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            PlayerShot shot = new PlayerShot();
            shot.frame = WorldState(21u, 7.5f, -8.25f);
            shot.visual = new tk2dSprite();
            shot.visual.transform.position = new Vector3(9.5f, -10.25f, 3.5f);
            shot.visual.transform.gameObject.instanceId = 4242;
            shot.replayUntil = 15.5f;
            plugin.teammateShots[((ulong)1u << 32) | 21u] = shot;
            plugin.localPlayerShots[shot.frame.projectile] = shot;
            probe.ObserveProjectileMotionStage("TickTeammateShots", "before");
            probe.ObserveProjectileMotionStage("HandlePlayerShots", "after");
            probe.ObserveProjectileMotionFrame();
            r.Check(probe.projectileMotionCount == 4, "teammate-collects-stage-and-frame-rows");
            // The source values move after collection; the snapshot must not.
            shot.replayUntil = 99f;
            shot.visual.transform.position = new Vector3(99f, 99f, 99f);
            shot.visual.transform.gameObject.instanceId = 999999;
            shot.frame.id = 99u; shot.frame.position = new Vector3(99f, 99f, 99f);
            shot.frame.velocity = new Vector2(99f, 99f);
            shot.frame.projectile.specRigidbody.Velocity = new Vector2(99f, 99f);
            probe.CloseProjectileMotionTrace();
            List<string[]> trace = ReadTrace(Path.Combine(output, "projectile-motion.tsv"));
            r.Check(trace.Count == 5, "teammate-export-writes-header-and-4-rows");
            string[] header = trace[0];
            string[] stage = null, local = null;
            for (int i = 1; i < trace.Count; i++)
            {
                if (trace[i][ColumnIndex(header, "phase")] == "TickTeammateShots-before") stage = trace[i];
                if (trace[i][ColumnIndex(header, "phase")] == "late"
                    && trace[i][ColumnIndex(header, "channel")] == "local") local = trace[i];
            }
            r.Check(stage != null && local != null, "teammate-phase-texts-unchanged");
            if (stage != null)
                CheckRow(r, "teammate-row", header, stage, new string[] {
                    /* phase */ "TickTeammateShots-before", /* channel */ "teammate", /* role */ "A",
                    /* frame */ "4321", /* tick */ null, /* frequency */ null,
                    /* unityTime */ "0.5", /* unscaledTime */ "1.25", /* deltaTime */ "2.5",
                    /* unscaledDeltaTime */ "3.5", /* braveDeltaTime */ "4.5", /* floor */ "3",
                    /* id */ "21", /* owner */ "2", /* sequence */ "11",
                    /* lastPacket */ "12.5", /* receivedAt */ "13.5", /* replayUntil */ "15.5",
                    /* px */ "7.5", /* py */ "-8.25", /* pz */ "0.5",
                    /* vx */ "3.5", /* vy */ "-0.5",
                    /* objectId */ "4242", /* active */ "1", /* enabled */ "1", /* rigidbodyEnabled */ "1",
                    /* ax */ "9.5", /* ay */ "-10.25", /* az */ "3.5",
                    /* rvx */ "4.5", /* rvy */ "-1.5",
                    /* sx */ "9.5", /* sy */ "-10.25", /* sz */ "3.5",
                    /* kind */ "1", /* template */ "65535", /* module */ "3", /* variant */ "4",
                    /* flags */ "5", /* queueDelay */ "0.125"
                }, new int[] { ColumnIndex(header, "tick"), ColumnIndex(header, "frequency") });
            if (local != null)
                CheckRow(r, "local-row", header, local, new string[] {
                    /* phase */ "late", /* channel */ "local", /* role */ "A",
                    /* frame */ "4321", /* tick */ null, /* frequency */ null,
                    /* unityTime */ "0.5", /* unscaledTime */ "1.25", /* deltaTime */ "2.5",
                    /* unscaledDeltaTime */ "3.5", /* braveDeltaTime */ "4.5", /* floor */ "3",
                    /* id */ "21", /* owner */ "2", /* sequence */ "11",
                    /* lastPacket */ "12.5", /* receivedAt */ "13.5", /* replayUntil */ "15.5",
                    /* px */ "7.5", /* py */ "-8.25", /* pz */ "0.5",
                    /* vx */ "3.5", /* vy */ "-0.5",
                    /* objectId */ "21000", /* active */ "1", /* enabled */ "1", /* rigidbodyEnabled */ "1",
                    /* ax */ "8.5", /* ay */ "-7.25", /* az */ "1.5",
                    /* rvx */ "4.5", /* rvy */ "-1.5",
                    /* sx */ "9.5", /* sy */ "-6.25", /* sz */ "2.5",
                    /* kind */ "1", /* template */ "65535", /* module */ "3", /* variant */ "4",
                    /* flags */ "5", /* queueDelay */ "0.125"
                }, new int[] { ColumnIndex(header, "tick"), ColumnIndex(header, "frequency") });
        }

        private static void RunLimits(ObserverResult r, string root)
        {
            string rows = Path.Combine(root, "limit-rows");
            Directory.CreateDirectory(rows);
            RealPlayProbe bounded = CreateProbe(rows, 4);
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            plugin.hostProjectiles[1u] = WorldState(1u, 1.5f, -2.25f);
            plugin.hostProjectiles[2u] = WorldState(2u, 3.5f, -4.25f);
            bounded.projectileMotionStart = 0.5f;
            bounded.ObserveProjectileMotionStage("TickProjectileSync", "before");
            bounded.ObserveProjectileMotionStage("TickProjectileSync", "after");
            r.Check(bounded.projectileMotionCount == 4 && bounded.projectileMotionStop == null,
                "buffer-bound-fills-to-capacity");
            bounded.ObserveProjectileMotionStage("TickProjectileSync", "before");
            r.Check(bounded.projectileMotionCount == 4 && bounded.projectileMotionStop == "row-limit",
                "buffer-bound-stops-at-capacity");
            bounded.CloseProjectileMotionTrace();
            List<string[]> trace = ReadTrace(Path.Combine(rows, "projectile-motion.tsv"));
            r.Check(trace.Count == 5, "row-limit-export-keeps-collected-rows");

            // The 90 second ceiling stops collection the same way, and an empty trace is still
            // published as its own row count instead of reading as a full one.
            string time = Path.Combine(root, "limit-time");
            Directory.CreateDirectory(time);
            RealPlayProbe limited = CreateProbe(time, 64);
            limited.projectileMotionStart = 5f;
            Time.unscaledTime = 95f;
            limited.ObserveProjectileMotionStage("TickProjectileSync", "before");
            r.Check(limited.projectileMotionCount == 0 && limited.projectileMotionStop == "time-limit",
                "time-limit-stops-collection");
            limited.CloseProjectileMotionTrace();
            trace = ReadTrace(Path.Combine(time, "projectile-motion.tsv"));
            r.Check(trace.Count == 1, "time-limit-export-writes-header-only");
        }

        private static void RunDisabled(ObserverResult r, string root)
        {
            // No buffer: the trace was never enabled, which is the state Install leaves behind
            // when the switch is absent.
            string output = Path.Combine(root, "disabled");
            Directory.CreateDirectory(output);
            RealPlayProbe probe = CreateProbe(output, 0);
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            plugin.hostProjectiles[1u] = WorldState(1u, 1.5f, -2.25f);
            probe.ObserveProjectileMotionStage("TickProjectileSync", "before");
            probe.ObserveProjectileMotionFrame();
            probe.CloseProjectileMotionTrace();
            r.Check(probe.projectileMotionCount == 0, "disabled-collects-nothing");
            r.Check(!File.Exists(Path.Combine(output, "projectile-motion.tsv"))
                && !File.Exists(Path.Combine(output, "projectile-motion-status.json")),
                "disabled-writes-nothing");
        }

        // The published column names, in their published order, frozen here as an independent
        // copy of the pre-g182 header.
        private const string PublishedHeader =
            "phase\tchannel\trole\tframe\ttick\tfrequency\tunityTime\tunscaledTime\tdeltaTime"
            + "\tunscaledDeltaTime\tbraveDeltaTime\tfloor\tid\towner\tsequence\tlastPacket"
            + "\treceivedAt\treplayUntil\tpx\tpy\tpz\tvx\tvy\tobjectId\tactive\tenabled"
            + "\trigidbodyEnabled\tax\tay\taz\trvx\trvy\tsx\tsy\tsz\tkind\ttemplate\tmodule\tvariant"
            + "\tflags\tqueueDelay";

        public static ObserverResult Run(string root)
        {
            ObserverResult r = new ObserverResult();
            RunWorld(r, root);
            RunTeammate(r, root);
            RunLimits(r, root);
            RunDisabled(r, root);
            return r;
        }
    }
}

namespace EtgMultiplayer
{
    // Stand-in for the product class the observed members read.  Only the members the Motion
    // source actually touches exist here; the runner separately proves their declared types
    // match the real product's declarations.
    public sealed class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public readonly Dictionary<uint, NetworkProjectile> hostProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        public readonly Dictionary<uint, NetworkProjectile> remoteProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        public readonly Dictionary<ulong, PlayerShot> teammateShots =
            new Dictionary<ulong, PlayerShot>();
        public readonly Dictionary<Projectile, PlayerShot> localPlayerShots =
            new Dictionary<Projectile, PlayerShot>();
        private double currentDatagramQueueDelay;
        public void SetQueueDelay(double value) { currentDatagramQueueDelay = value; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

// The extracted source carries the real file's using list, so the namespace has to exist even
// though this suite uses no Unity type.
namespace UnityEngine { }
