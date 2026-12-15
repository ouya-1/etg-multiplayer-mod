using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("etg.testlab.probe", "ETG Test Lab Probe", "1.0.0")]
[BepInDependency("com.local.etg.multiplayer", BepInDependency.DependencyFlags.HardDependency)]
public sealed class RuntimeDiffProbe : BaseUnityPlugin
{
    const int Capacity = 8192, Batch = 256, RoomLimit = 128;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static RuntimeDiffProbe active;
    readonly object gate = new object();
    readonly Queue<Row> rows = new Queue<Row>(Capacity);
    readonly List<Row> scratch = new List<Row>(Batch);
    readonly List<Component> recentKickables = new List<Component>(64);
    readonly Dictionary<int, Vector3> kickablePos = new Dictionary<int, Vector3>(64);
    readonly HashSet<uint> loops = new HashSet<uint>();
    string role, path, key, roomName;
    object room;
    int frame, floor = -1, dropped;
    float sampleAt;
    Harmony harmony;
    ILogListener listener;
    Type kickable, quarantine;
    MemberInfo manager, managerReady, player, currentRoom, level, enemyName, animator, clip, clipName;
    MethodInfo registered, interactables, rolling, enemies;
    object enemyKind;
    bool running;

    sealed class Row
    {
        internal long stamp;
        internal int frame, floor;
        internal string room, type, payload;
    }

    sealed class ProbeListener : ILogListener
    {
        readonly RuntimeDiffProbe owner;
        internal ProbeListener(RuntimeDiffProbe owner) { this.owner = owner; }
        public void LogEvent(object sender, LogEventArgs log)
        {
            if ((log.Level & (LogLevel.Error | LogLevel.Fatal)) != 0)
                owner.Add("bepinex_error", "{\"message\":" + Quote(Convert.ToString(log.Data, CultureInfo.InvariantCulture)) + "}");
        }
        public void Dispose() { }
    }

    static string Quote(string value)
    {
        if (value == null) return "null";
        var s = new StringBuilder(Math.Min(value.Length, 1536) + 2).Append('"');
        for (int i = 0; i < value.Length && i < 1536; i++)
        {
            char c = value[i];
            if (c == '"' || c == '\\') s.Append('\\').Append(c);
            else if (c < 32 || char.IsSurrogate(c)) s.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else s.Append(c);
        }
        return s.Append('"').ToString();
    }

    static string Num(long n) { return n.ToString(CultureInfo.InvariantCulture); }
    static string Yes(bool n) { return n ? "true" : "false"; }

    void Add(string type, string payload)
    {
        lock (gate)
        {
            if (!running) return;
            if (rows.Count == Capacity) { if (dropped < int.MaxValue) dropped++; return; }
            rows.Enqueue(new Row { stamp = Stopwatch.GetTimestamp(), frame = frame, floor = floor,
                room = roomName, type = type, payload = payload });
        }
    }

    void Flush()
    {
        lock (gate)
        {
            scratch.Clear();
            if (dropped != 0)
            {
                scratch.Add(new Row { stamp = Stopwatch.GetTimestamp(), frame = frame, floor = floor, room = roomName,
                    type = "probe_hook_warn", payload = "{\"hook\":\"event_queue\",\"dropped\":" + Num(dropped) + "}" });
                dropped = 0;
            }
            while (rows.Count != 0 && scratch.Count < Batch) scratch.Add(rows.Dequeue());
        }
        if (scratch.Count == 0) return;
        lock (string.Intern(key))
        {
            object stored = AppDomain.CurrentDomain.GetData(key + ":seq");
            long seq = stored is long ? (long)stored : 0;
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(stream, Utf8))
            {
                foreach (Row row in scratch)
                {
                    seq++;
                    writer.WriteLine("{\"role\":" + Quote(role) + ",\"seq\":" + Num(seq)
                        + ",\"tMonoMs\":" + Num((long)(row.stamp * (1000.0 / Stopwatch.Frequency)))
                        + ",\"frame\":" + Num(row.frame) + ",\"floor\":" + Num(row.floor)
                        + ",\"room\":" + Quote(row.room) + ",\"type\":" + Quote(row.type)
                        + ",\"payload\":" + row.payload + "}");
                    AppDomain.CurrentDomain.SetData(key + ":seq", seq);
                }
            }
        }
        scratch.Clear();
    }

    static string EventPath(string dir, string file)
    {
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file)) return null;
        dir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        file = Path.GetFullPath(Path.IsPathRooted(file) ? file : Path.Combine(dir, file));
        if (dir.StartsWith(@"\\", StringComparison.Ordinal) ||
            !file.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetDirectoryName(file), dir, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(file).IndexOf(':') >= 0 || Directory.Exists(file)) return null;
        for (DirectoryInfo d = new DirectoryInfo(dir); d != null; d = d.Parent)
            if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return null;
        try { if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return null; }
        catch (FileNotFoundException) { }
        return file;
    }

    void Awake()
    {
        role = Environment.GetEnvironmentVariable("ETG_LAB_ROLE");
        try { path = EventPath(Environment.GetEnvironmentVariable("ETG_LAB_OUT_DIR"),
                               Environment.GetEnvironmentVariable("ETG_LAB_EVENTS_FILE")); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(role) || path == null) return;
        key = "etg.testlab.events:" + path.ToUpperInvariant();
        active = this;
        running = true;
        Add("probe_awake", "{}");
        Application.logMessageReceivedThreaded += UnityLog;
        listener = new ProbeListener(this);
        BepInEx.Logging.Logger.Listeners.Add(listener);
        harmony = new Harmony("etg.testlab.probe");
        Install("room_sample", SetupReaders);
        Install("deregister_call", delegate {
            Patch(OneArg("Dungeonator.RoomHandler", "DeregisterInteractable"), "Deregister", null);
        });
        Install("quarantine_event", delegate {
            quarantine = AccessTools.TypeByName("EtgMultiplayer.NativeEnemyQuarantine");
            if (quarantine == null) throw new MissingMemberException("NativeEnemyQuarantine");
            Type actor = AccessTools.TypeByName("AIActor"), playerType = AccessTools.TypeByName("PlayerController");
            Patch(actor == null || playerType == null ? null : AccessTools.Method(actor, "OnPlayerEntered", new[] { playerType }),
                "QuarantineBefore", "QuarantineAfter");
        });
        Install("audio_event", InstallAudio);
    }

    void Install(string name, Action action)
    {
        try { action(); }
        catch (Exception e) { Warn(name, e); }
    }

    void Warn(string hook, Exception e)
    {
        Add("probe_hook_warn", "{\"hook\":" + Quote(hook) + ",\"message\":" + Quote(e.GetType().Name + ": " + e.Message) + "}");
    }

    void UnityLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            Add("unity_error", "{\"level\":" + Quote(type.ToString()) + ",\"message\":" + Quote(message) + ",\"stack\":" + Quote(stack) + "}");
    }

    static MemberInfo Member(Type type, string name)
    {
        if (type == null) return null;
        return (MemberInfo)AccessTools.Property(type, name) ?? AccessTools.Field(type, name);
    }

    static object Read(MemberInfo member, object owner)
    {
        var property = member as PropertyInfo;
        if (property != null) return property.GetValue(owner, null);
        var field = member as FieldInfo;
        return field == null ? null : field.GetValue(owner);
    }

    static MethodInfo OneArg(string owner, string name)
    {
        Type type = AccessTools.TypeByName(owner);
        if (type != null)
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (method.Name == name && method.GetParameters().Length == 1) return method;
        return null;
    }

    void Patch(MethodInfo method, string pre, string post)
    {
        if (method == null) throw new MissingMethodException(pre ?? post);
        harmony.Patch(method,
            prefix: pre == null ? null : new HarmonyMethod(typeof(RuntimeDiffProbe), pre) { priority = Priority.First },
            postfix: post == null ? null : new HarmonyMethod(typeof(RuntimeDiffProbe), post));
    }

    void SetupReaders()
    {
        Type gm = AccessTools.TypeByName("GameManager"), rm = AccessTools.TypeByName("Dungeonator.RoomHandler");
        Type pc = AccessTools.TypeByName("PlayerController");
        Type actor = AccessTools.TypeByName("AIActor"), anim = AccessTools.TypeByName("tk2dSpriteAnimator");
        kickable = AccessTools.TypeByName("KickableObject");
        manager = Member(gm, "Instance"); managerReady = Member(gm, "HasInstance"); player = Member(gm, "PrimaryPlayer");
        level = Member(gm, "CurrentFloor"); currentRoom = Member(pc, "CurrentRoom");
        enemyName = Member(actor, "ActorName"); animator = Member(actor, "spriteAnimator");
        clip = Member(anim, "CurrentClip"); clipName = Member(AccessTools.TypeByName("tk2dSpriteAnimationClip"), "name");
        rolling = kickable == null ? null : AccessTools.Method(kickable, "IsRollAnimation", Type.EmptyTypes);
        registered = OneArg("Dungeonator.RoomHandler", "IsRegistered");
        if (rm != null)
        {
            interactables = AccessTools.Method(rm, "GetRoomInteractables", Type.EmptyTypes);
            enemies = OneArg("Dungeonator.RoomHandler", "GetActiveEnemies");
            if (enemies != null) enemyKind = Enum.Parse(enemies.GetParameters()[0].ParameterType, "All");
        }
        if (manager == null || managerReady == null || player == null || currentRoom == null || kickable == null || rolling == null
            || registered == null || interactables == null) throw new MissingMemberException("room / kickable sampling");
    }

    public static void Deregister(object __instance, object __0)
    {
        var p = active;
        if (p == null || p.kickable == null || p.registered == null || !p.kickable.IsInstanceOfType(__0)) return;
        try
        {
            var c = __0 as Component;
            if (c == null) return;
            bool was = (bool)p.registered.Invoke(__instance, new[] { __0 });
            if (!p.recentKickables.Contains(c) && p.recentKickables.Count < 64)
                p.recentKickables.Add(c);
            int cid = c.GetInstanceID();
            if (!p.kickablePos.ContainsKey(cid)) p.kickablePos[cid] = c.transform.position;
            p.Add("deregister_call", "{\"isKickable\":true,\"wasRegistered\":" + Yes(was) + ",\"objectId\":" + Num(cid) + "}");
        }
        catch (Exception e) { p.Warn("deregister_call", e); }
    }

    public struct QuarantineState
    {
        internal bool tagged;
        internal Vector3 before;
    }

    public static void QuarantineBefore(Component __instance, out QuarantineState __state)
    {
        __state = default(QuarantineState);
        var p = active;
        if (p == null || p.quarantine == null || __instance == null) return;
        try
        {
            if (__instance.GetComponent(p.quarantine) == null) return;
            __state.before = __instance.transform.position;
            __state.tagged = true;
        }
        catch (Exception e) { p.Warn("quarantine_event", e); }
    }

    public static void QuarantineAfter(Component __instance, bool __runOriginal, QuarantineState __state)
    {
        var p = active;
        if (p == null || !__state.tagged || !__runOriginal) return;
        bool moved = __instance != null && (__instance.transform.position - __state.before).sqrMagnitude > 0.01f;
        p.Add("quarantine_event", "{\"quarantined\":true,\"executed\":true,\"teleported\":" + Yes(moved)
            + ",\"action\":\"callback_executed\"}");
    }

    void InstallAudio()
    {
        Type ak = AccessTools.TypeByName("AkSoundEngine");
        if (ak == null) throw new MissingMemberException("AkSoundEngine");
        int post = 0, stop = 0;
        foreach (MethodInfo m in ak.GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            ParameterInfo[] a = m.GetParameters();
            if (a.Length == 0) continue;
            if (m.Name == "PostEvent" && m.ReturnType == typeof(uint) && a[0].ParameterType == typeof(string))
            { Install("PostEvent/" + a.Length, delegate { Patch(m, null, "AudioPost"); }); post++; }
            else if (m.Name == "StopPlayingID" && a[0].ParameterType == typeof(uint))
            { Install("StopPlayingID/" + a.Length, delegate { Patch(m, null, "AudioStop"); }); stop++; }
        }
        if (post == 0 || stop == 0) throw new MissingMethodException("string PostEvent / uint StopPlayingID");
    }

    public static void AudioPost(string __0, uint __result)
    {
        var p = active;
        if (p == null || __result == 0 || string.IsNullOrEmpty(__0)
            || __0.IndexOf("loop", StringComparison.OrdinalIgnoreCase) < 0
            || __0.StartsWith("stop", StringComparison.OrdinalIgnoreCase)) return;
        lock (p.gate)
        {
            if (p.loops.Count >= 2048 || !p.loops.Add(__result)) return;
            p.Add("audio_event", "{\"op\":\"post\",\"eventName\":" + Quote(__0) + ",\"playingId\":" + Num(__result) + "}");
        }
    }

    public static void AudioStop(uint __0)
    {
        var p = active;
        if (p == null) return;
        lock (p.gate)
            if (p.loops.Remove(__0)) p.Add("audio_event", "{\"op\":\"stop_id\",\"playingId\":" + Num(__0) + "}");
    }

    void Sample()
    {
        if (!object.Equals(Read(managerReady, null), true)) return;
        object gm = Read(manager, null);
        object pc = gm == null ? null : Read(player, gm);
        object current = pc == null ? null : Read(currentRoom, pc);
        object value = gm == null ? null : Read(level, gm);
        int nextFloor = value is int ? (int)value : -1;
        if (nextFloor != floor) { recentKickables.Clear(); kickablePos.Clear(); }
        if (!ReferenceEquals(room, current)) room = current;
        floor = nextFloor;
        roomName = room == null ? null : room.ToString();
        if (room == null) return;
        int total = 0, moving = 0, count = 0;
        var all = interactables == null ? null : interactables.Invoke(room, null) as IEnumerable;
        if (all != null)
            foreach (object o in all)
            {
                if (++count > RoomLimit) break;
                var c = o as Component;
                if (c != null && kickable.IsInstanceOfType(c) && recentKickables.Count < 64 && !recentKickables.Contains(c))
                {
                    recentKickables.Add(c);
                    int cid = c.GetInstanceID();
                    if (!kickablePos.ContainsKey(cid)) kickablePos[cid] = c.transform.position;
                }
            }
        for (int i = recentKickables.Count - 1; i >= 0; i--)
        {
            Component c = recentKickables[i];
            if (c == null) { recentKickables.RemoveAt(i); continue; }
            total++;
            if (IsKickableRolling(c)) moving++;
        }
        if (all != null) Add("kickable_snapshot", "{\"count\":" + Num(total) + ",\"rollingCount\":" + Num(moving) + "}");
        var actors = enemies == null ? null : enemies.Invoke(room, new[] { enemyKind }) as IEnumerable;
        if (actors == null) return;
        count = 0;
        foreach (object o in actors)
        {
            if (++count > 48) break;
            var c = o as Component;
            if (c == null) continue;
            string label = Read(enemyName, c) as string ?? c.name;
            if (label.IndexOf("bullat", StringComparison.OrdinalIgnoreCase) < 0) continue;
            object a = Read(animator, c);
            object cur = a == null ? null : Read(clip, a);
            Add("animator_sample", "{\"actor\":" + Quote(label) + ",\"clip\":" + Quote(cur == null ? null : Read(clipName, cur) as string)
                + ",\"objectId\":" + Num(c.GetInstanceID()) + "}");
        }
    }

    bool IsKickableRolling(Component c)
    {
        bool animRolling = false;
        try
        {
            object a = animator == null ? null : Read(animator, c);
            if (a != null && (clip == null || Read(clip, a) != null) && rolling != null)
                animRolling = (bool)rolling.Invoke(c, null);
        }
        catch (Exception) { }
        int cid = c.GetInstanceID();
        Vector3 pos = c.transform.position;
        Vector3 prev;
        bool moved = kickablePos.TryGetValue(cid, out prev) && (pos - prev).sqrMagnitude > 0.0025f;
        kickablePos[cid] = pos;
        return animRolling || moved;
    }

    bool sampleWarned, writeWarned;
    void Update()
    {
        if (!running) return;
        frame = Time.frameCount;
        if (Time.unscaledTime >= sampleAt)
        {
            sampleAt = Time.unscaledTime + 0.25f;
            try { Sample(); }
            catch (Exception e) { if (!sampleWarned) { sampleWarned = true; Warn("room_sample", e); } }
        }
        try { Flush(); }
        catch (Exception e) { if (!writeWarned) { writeWarned = true; Logger.LogWarning("ETG probe write failed: " + e.Message); } }
    }

    void OnDestroy()
    {
        if (!running) return;
        Application.logMessageReceivedThreaded -= UnityLog;
        if (listener != null) { BepInEx.Logging.Logger.Listeners.Remove(listener); listener.Dispose(); }
        if (harmony != null) harmony.UnpatchSelf();
        active = null;
        lock (gate) running = false;
        try { while (rows.Count != 0 || dropped != 0) Flush(); }
        catch (Exception e) { Logger.LogWarning("ETG probe write failed: " + e.Message); }
    }
}
