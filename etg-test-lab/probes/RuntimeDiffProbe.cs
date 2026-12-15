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
    readonly List<Row> scratch = new List<Row>(Batch + 2);
    // Consumer state is protected by the scratch lock, including FlushNow.
    bool writeFailed;
    string writeFailure;
    readonly List<Component> recentKickables = new List<Component>(64);
    readonly Dictionary<int, Vector3> kickablePos = new Dictionary<int, Vector3>(64);
    readonly Dictionary<uint, string> loops = new Dictionary<uint, string>();
    const string BullatGuid = "2feb50a6a40f4f50982e89fd276f6f15";
    readonly HashSet<int> sampledActors = new HashSet<int>();
    string bullatTargetKey;
    AIActor cachedBullat;
    float nextBullatSearch;
    string role, path, key, roomName;
    object room;
    int frame, floor = -1, dropped;
    float sampleAt;
    Harmony harmony;
    ILogListener listener;
    Type kickable, quarantine;
    MemberInfo manager, managerReady, player, currentRoom, level, animator, clip;
    MethodInfo registered, interactables, rolling, getRoomName;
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
        Add(type, payload, roomName);
    }

    void Add(string type, string payload, string eventRoom)
    {
        lock (gate)
        {
            if (!running) return;
            if (rows.Count == Capacity) { if (dropped < int.MaxValue) dropped++; return; }
            rows.Enqueue(new Row { stamp = Stopwatch.GetTimestamp(), frame = frame, floor = floor,
                room = eventRoom, type = type, payload = payload });
        }
    }

    public static void FlushNow()
    {
        var p = active;
        if (p != null) p.Flush(true);
    }

    void Flush(bool drain = false)
    {
        // Serialize consumers, but don't hold the producers' gate during file I/O.
        lock (scratch)
        {
            int pending;
            lock (gate) pending = rows.Count;
            while (pending > 0 || writeFailed)
            {
                try { FlushBatch(); }
                catch (Exception e)
                {
                    if (!writeFailed) writeFailure = e.GetType().Name;
                    writeFailed = true;
                    throw; // FlushNow must propagate I/O failure to the driver.
                }
                // The recovery warning must survive a failed write or Dispose.
                writeFailed = false;
                writeFailure = null;
                if (!drain) break;
                pending -= Batch;
            }
        }
    }

    void FlushBatch()
    {
        int count = 0, lost;
        lock (gate)
        {
            scratch.Clear();
            if (writeFailed)
                scratch.Add(new Row { stamp = Stopwatch.GetTimestamp(), frame = frame, floor = floor, room = roomName,
                    type = "probe_hook_warn", payload = "{\"hook\":\"flush_error\",\"message\":" + Quote(writeFailure) + "}" });
            lost = dropped;
            if (lost != 0)
                scratch.Add(new Row { stamp = Stopwatch.GetTimestamp(), frame = frame, floor = floor, room = roomName,
                    type = "probe_hook_warn", payload = "{\"hook\":\"event_queue\",\"dropped\":" + Num(lost) + "}" });
            // Only the flush consumer removes rows. Keep the batch pending until the writer closes.
            foreach (Row row in rows)
            {
                scratch.Add(row);
                if (++count == Batch) break;
            }
        }
        if (scratch.Count == 0) return;
        lock (string.Intern(key))
        {
            object stored = AppDomain.CurrentDomain.GetData(key + ":seq");
            long seq = stored is long ? (long)stored : 0;
            // .NET 3.5 has no Flush(true). Use write-through for the recovery record.
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite,
                                               4096, writeFailed ? FileOptions.WriteThrough : FileOptions.None))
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
        lock (gate)
        {
            for (int i = 0; i < count; i++) rows.Dequeue();
            dropped -= lost; // Preserve drops incurred while the file was open.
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
        if (Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "bullat")
            bullatTargetKey = key + ":bullatTargetId";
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
        if (role == "client" && Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "gun_sweep")
            Install("client_sync", InstallClientSync);
    }

    readonly HashSet<int> syncIds = new HashSet<int>();
    readonly HashSet<string> syncSeen = new HashSet<string>();
    readonly Dictionary<int, int> syncCounts = new Dictionary<int, int>();
    MethodInfo syncMap, syncShadow, syncLive, syncCurrent;
    MemberInfo syncLast;
    FieldInfo sf, sv, sp, sa, ss, sn, so, st, si;
    bool syncReady;

    static MethodInfo SyncMethod(Type t, string n, Type ret, bool stat, params Type[] args)
    {
        if (t == null) throw new TypeLoadException(n);
        var m = t.GetMethod(n, BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly,
            null, args, null);
        if (m == null || m.ReturnType != ret || m.IsStatic != stat)
            throw new MissingMethodException(t.FullName, n);
        return m;
    }

    static FieldInfo SyncField(Type t, string n, Type kind)
    {
        var f = t.GetField(n, BindingFlags.Public | BindingFlags.Instance);
        if (f == null || f.FieldType != kind) throw new MissingMethodException(t.FullName, n);
        return f;
    }

    void InstallClientSync()
    {
        string raw = Environment.GetEnvironmentVariable("ETG_LAB_SWEEP_IDS");
        if (String.IsNullOrEmpty(raw)) throw new InvalidOperationException("Missing sweep IDs");
        foreach (string s in raw.Split(','))
        {
            int id;
            if (!Int32.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id)
                || id < 0 || !syncIds.Add(id) || syncIds.Count > 500)
                throw new InvalidOperationException("Invalid sweep IDs");
        }
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        Type rig = t.GetNestedType("ShadowPeerRig", BindingFlags.NonPublic);
        Type shot = t.GetNestedType("PlayerShot", BindingFlags.NonPublic);
        Type frameType = t.GetNestedType("NetworkProjectile", BindingFlags.NonPublic);
        Type c = AccessTools.TypeByName("UnityEngine.Collider");
        if (rig == null || shot == null || frameType == null || c == null)
            throw new TypeLoadException("Client presentation arguments");
        syncMap = SyncMethod(t, "FromWireGunId", typeof(ushort), false, typeof(int));
        syncShadow = SyncMethod(t, "IsShadowPlayer", typeof(bool), true, typeof(GameActor));
        syncLive = SyncMethod(t, "HasLiveActiveBeam", typeof(bool), true, typeof(Gun));
        syncCurrent = SyncMethod(t, "PlayerShotRenderCurrent", typeof(bool), false, typeof(ulong), shot);
        sf = SyncField(shot, "frame", frameType); sv = SyncField(shot, "visual", typeof(tk2dSprite));
        sp = SyncField(shot, "visualPrimed", typeof(bool)); sa = SyncField(shot, "appliedVisible", typeof(bool));
        ss = SyncField(shot, "shell", typeof(bool)); sn = SyncField(shot, "neutralVisual", typeof(bool));
        so = SyncField(frameType, "owner", typeof(int)); st = SyncField(frameType, "template", typeof(ushort));
        si = SyncField(frameType, "id", typeof(uint));
        syncLast = Member(typeof(Gun), "LastProjectile");
        if (syncLast == null) throw new MissingMemberException("Gun.LastProjectile");
        var drive = SyncMethod(t, "DriveShadowGun", typeof(void), false, typeof(int), rig,
            typeof(Gun), typeof(bool).MakeByRefType(), typeof(ushort).MakeByRefType(),
            typeof(Vector3), typeof(ushort), typeof(Vector2), typeof(byte), typeof(byte), typeof(ushort));
        var tick = SyncMethod(t, "TickTeammateShot", typeof(void), false, typeof(ulong),
            shot, typeof(float), typeof(List<>).MakeGenericType(c));
        var mesh = SyncMethod(t, "UpdatePrimaryBeamMesh", typeof(void), false,
            typeof(ulong).MakeByRefType(), typeof(int), typeof(uint), typeof(ushort),
            typeof(byte), typeof(byte), typeof(Renderer));
        Patch(drive, "SyncBefore", "SyncAfter");
        Patch(tick, null, "SyncShot");
        Patch(mesh, null, "SyncMesh");
        syncReady = true;
        Add("client_sync_capability", "{\"version\":1,\"shadow\":true,\"shot77\":true,\"mesh79\":true}");
    }

    void SyncFault(Exception e) { syncReady = false; Warn("client_sync", e); }

    int SyncGun(object mod, ushort wire)
    {
        if (wire == UInt16.MaxValue) return -1;
        ushort id = (ushort)syncMap.Invoke(mod, new object[] { (int)wire });
        return id == UInt16.MaxValue ? -1 : id;
    }

    void SyncEmit(int gun, string route, long entity, int visual)
    {
        if (!syncReady || !syncIds.Contains(gun) || entity == 0 || visual == 0) return;
        int n;
        syncCounts.TryGetValue(gun, out n);
        if (n >= 16 || !syncSeen.Add(Num(gun) + ":" + route + ":" + Num(entity))) return;
        syncCounts[gun] = n + 1;
        Add("client_sync_witness", "{\"version\":1,\"remoteSlot\":0,\"caseId\":" + Quote("gun_" + Num(gun))
            + ",\"pickupObjectId\":" + Num(gun) + ",\"route\":" + Quote(route)
            + ",\"entityId\":" + Num(entity) + ",\"visualId\":" + Num(visual) + "}");
    }

    public struct SyncState { internal bool valid, beam; internal Projectile previous; internal int id; }
    public static void SyncBefore(int __0, Gun __2, out SyncState __state)
    {
        __state = default(SyncState);
        var p = active;
        if (p == null || !p.syncReady || __0 != 0 || __2 == null) return;
        try
        {
            if (!p.syncIds.Contains(__2.PickupObjectId) || __2.CurrentOwner == null
                || !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            __state.id = __2.PickupObjectId;
            __state.previous = Read(p.syncLast, __2) as Projectile;
            __state.beam = (bool)p.syncLive.Invoke(null, new object[] { __2 });
            __state.valid = true;
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncAfter(int __0, Gun __2, bool __runOriginal, SyncState __state)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || !__state.valid || __0 != 0 || __2 == null) return;
        try
        {
            if (__2.PickupObjectId != __state.id || __2.CurrentOwner == null ||
                !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            var v = Read(p.syncLast, __2) as Projectile;
            if (v != null && !ReferenceEquals(v, __state.previous) && ReferenceEquals(v.Owner, __2.CurrentOwner))
                p.SyncEmit(__state.id, "shadow_projectile", v.GetInstanceID(), v.GetInstanceID());
            if (!__state.beam && (bool)p.syncLive.Invoke(null, new object[] { __2 }))
                p.SyncEmit(__state.id, "shadow_beam", __2.GetInstanceID(), __2.GetInstanceID());
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncShot(object __instance, ulong __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || __1 == null) return;
        try
        {
            if ((bool)p.ss.GetValue(__1) || (bool)p.sn.GetValue(__1) ||
                !(bool)p.sp.GetValue(__1) || !(bool)p.sa.GetValue(__1)) return;
            var f = p.sf.GetValue(__1);
            if (f == null || (int)p.so.GetValue(f) != 0) return;
            uint id = (uint)p.si.GetValue(f);
            if (id == 0 || __0 != (ulong)id ||
                !(bool)p.syncCurrent.Invoke(__instance, new object[] { __0, __1 })) return;
            var v = p.sv.GetValue(__1) as tk2dSprite;
            if (v == null || v.renderer == null || !v.renderer.enabled || !v.gameObject.activeInHierarchy) return;
            p.SyncEmit(p.SyncGun(__instance, (ushort)p.st.GetValue(f)), "shot77", id, v.GetInstanceID());
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncMesh(object __instance, int __1, uint __2, ushort __3,
                                byte __5, Renderer __6, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || __1 != 0 || __2 == 0 || __6 == null) return;
        try
        {
            bool generic = __6.gameObject.name.StartsWith("EtgmGenericBeamMesh_", StringComparison.Ordinal);
            if ((__5 & 1) == 0 || (!generic && (__5 & 16) == 0) ||
                !__6.enabled || !__6.gameObject.activeInHierarchy || __6.sharedMaterial == null) return;
            var f = __6.GetComponent<MeshFilter>();
            if (f != null && f.sharedMesh != null && f.sharedMesh.vertexCount > 0)
                p.SyncEmit(p.SyncGun(__instance, __3), generic ? "mesh79_generic" : "mesh79_primary",
                    __2, __6.GetInstanceID());
        }
        catch (Exception e) { p.SyncFault(e); }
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
        animator = Member(actor, "spriteAnimator");
        clip = Member(anim, "CurrentClip");
        rolling = kickable == null ? null : AccessTools.Method(kickable, "IsRollAnimation", Type.EmptyTypes);
        registered = OneArg("Dungeonator.RoomHandler", "IsRegistered");
        if (rm != null)
        {
            getRoomName = AccessTools.Method(rm, "GetRoomName", Type.EmptyTypes);
            interactables = AccessTools.Method(rm, "GetRoomInteractables", Type.EmptyTypes);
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
            // A deregistration can precede the first periodic sample in a new room.
            p.RefreshRoom();
            bool here = ReferenceEquals(p.room, __instance);
            if (here) p.RememberKickable(c);
            p.Add("deregister_call", "{\"isKickable\":true,\"wasRegistered\":" + Yes(was)
                + ",\"objectId\":" + Num(c.GetInstanceID()) + "}", here ? p.roomName : p.RoomLabel(__instance));
        }
        catch (Exception e) { p.Warn("deregister_call", e); }
    }

    public struct QuarantineState
    {
        internal bool tagged;
        internal int objectId;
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
            __state.objectId = __instance.GetInstanceID();
            __state.before = __instance.transform.position;
            __state.tagged = true;
        }
        catch (Exception e) { p.Warn("quarantine_event", e); }
    }

    public static void QuarantineAfter(Component __instance, bool __runOriginal, QuarantineState __state)
    {
        var p = active;
        if (p == null || !__state.tagged) return;
        bool moved = __instance != null
            && (__instance.transform.position - __state.before).sqrMagnitude > 0.01f;
        p.Add("quarantine_event", "{\"quarantined\":true,\"blocked\":" + Yes(!__runOriginal)
            + ",\"executed\":" + Yes(__runOriginal) + ",\"teleported\":" + Yes(moved)
            + ",\"action\":" + Quote(__runOriginal ? "callback_executed" : "callback_blocked")
            + ",\"objectId\":" + Num(__state.objectId) + "}");
    }

    void InstallAudio()
    {
        Type ak = AccessTools.TypeByName("AkSoundEngine");
        if (ak == null) throw new MissingMemberException("AkSoundEngine");
        int posts = 0, stops = 0, scoped = 0, global = 0;
        foreach (MethodInfo m in ak.GetMethods(BindingFlags.Public |
                                               BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            ParameterInfo[] a = m.GetParameters();
            if (m.Name == "PostEvent" && m.ReturnType == typeof(uint) &&
                a.Length >= 2 && a[0].ParameterType == typeof(string) &&
                a[1].ParameterType == typeof(GameObject))
            { Patch(m, null, "AudioPost"); posts++; }
            else if (m.Name == "StopPlayingID" && m.ReturnType == typeof(void) &&
                     a.Length >= 1 && a[0].ParameterType == typeof(uint))
            { Patch(m, null, "AudioStop"); stops++; }
            else if (m.Name == "StopAll" && m.ReturnType == typeof(void))
            {
                if (a.Length == 1 && a[0].ParameterType == typeof(GameObject))
                { Patch(m, null, "AudioStopAllGo"); scoped++; }
                else if (a.Length == 0)
                { Patch(m, null, "AudioStopAllGlobal"); global++; }
            }
        }
        if (posts != 6 || stops != 3 || scoped != 1 || global != 1)
            throw new MissingMethodException("Unexpected AkSoundEngine audio overload set");
    }

    static int AudioEmitter(GameObject go) { return go == null ? 0 : go.GetInstanceID(); }

    public static void AudioPost(string __0, GameObject __1, uint __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || string.IsNullOrEmpty(__0)) return;
        bool loop = __0.IndexOf("loop", StringComparison.OrdinalIgnoreCase) >= 0;
        bool stop = __0.StartsWith("stop", StringComparison.OrdinalIgnoreCase);
        if (stop ? !loop && __0.IndexOf("drill", StringComparison.OrdinalIgnoreCase) < 0
                 : !loop || __result == 0) return;
        lock (p.gate)
        {
            if (!stop) p.loops[__result] = __0;
            p.Add("audio_event", "{\"op\":" + Quote(stop ? "stop_name" : "post")
                + ",\"eventName\":" + Quote(__0) + ",\"playingId\":" + Num(__result)
                + ",\"emitterId\":" + Num(AudioEmitter(__1)) + "}");
        }
    }

    public static void AudioStop(uint __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal) return;
        lock (p.gate)
        {
            string name;
            if (!p.loops.TryGetValue(__0, out name)) return;
            p.loops.Remove(__0);
            p.Add("audio_event", "{\"op\":\"stop_id\",\"eventName\":" + Quote(name)
                + ",\"playingId\":" + Num(__0) + "}");
        }
    }

    public static void AudioStopAllGo(GameObject __0, bool __runOriginal)
    {
        var p = active;
        if (p != null && __runOriginal)
            p.Add("audio_event", "{\"op\":\"stop_all_go\",\"emitterId\":" + Num(AudioEmitter(__0)) + "}");
    }

    public static void AudioStopAllGlobal(bool __runOriginal)
    {
        var p = active;
        if (p != null && __runOriginal)
            p.Add("audio_event", "{\"op\":\"stop_all\"}");
    }

    string RoomLabel(object target)
    {
        if (target == null) return null;
        if (getRoomName != null)
        {
            try
            {
                string name = getRoomName.Invoke(target, null) as string;
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch (TargetInvocationException) { }
        }
        return target.ToString();
    }

    void RememberKickable(Component c)
    {
        if (recentKickables.Count >= RoomLimit || recentKickables.Contains(c)) return;
        recentKickables.Add(c);
        kickablePos[c.GetInstanceID()] = c.transform.position;
    }

    void RefreshRoom()
    {
        object gm = object.Equals(Read(managerReady, null), true) ? Read(manager, null) : null;
        object pc = gm == null ? null : Read(player, gm);
        object current = pc == null ? null : Read(currentRoom, pc);
        object value = gm == null ? null : Read(level, gm);
        int nextFloor = value is int ? (int)value : -1;
        if (nextFloor == floor && ReferenceEquals(room, current)) return;
        recentKickables.Clear();
        kickablePos.Clear();
        room = current;
        floor = nextFloor;
        roomName = RoomLabel(current);
    }

    void Sample()
    {
        RefreshRoom();
        if (room == null) return;
        int total = 0, moving = 0, count = 0;
        var rollingIds = new StringBuilder();
        var all = interactables == null ? null : interactables.Invoke(room, null) as IEnumerable;
        if (all != null)
            foreach (object o in all)
            {
                if (++count > RoomLimit) break;
                var c = o as Component;
                if (c != null && kickable.IsInstanceOfType(c)) RememberKickable(c);
            }
        for (int i = recentKickables.Count - 1; i >= 0; i--)
        {
            Component c = recentKickables[i];
            if (c == null) { recentKickables.RemoveAt(i); continue; }
            total++;
            if (!IsKickableRolling(c)) continue;
            if (moving != 0) rollingIds.Append(',');
            rollingIds.Append(Num(c.GetInstanceID()));
            moving++;
        }
        if (all != null) Add("kickable_snapshot", "{\"count\":" + Num(total) + ",\"rollingCount\":" + Num(moving)
            + ",\"rollingObjectIds\":[" + rollingIds + "]}");
        SampleBullats((Dungeonator.RoomHandler)room);
    }

    void SampleBullats(Dungeonator.RoomHandler current)
    {
        // The driver selects the network pair. Only the local instance ID crosses
        // this boundary; animation evidence always comes from live components.
        int? target = null;
        if (bullatTargetKey != null)
        {
            object id = AppDomain.CurrentDomain.GetData(bullatTargetKey);
            if (!(id is int)) return;
            target = (int)id;
        }
        sampledActors.Clear();
        var actors = current.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.All);
        if (actors != null)
            foreach (AIActor actor in actors)
                if (SampleBullat(actor, target) && target.HasValue) return;

        if (!target.HasValue) return;
        // Replicas may be absent from the native room's active-enemy list.
        var globalActors = StaticReferenceManager.AllEnemies;
        if (globalActors != null)
            foreach (AIActor actor in globalActors)
                if (SampleBullat(actor, target)) return;

        if (SampleBullat(cachedBullat, target) || Time.unscaledTime < nextBullatSearch) return;
        nextBullatSearch = Time.unscaledTime + 1f;
        foreach (UnityEngine.Object obj in UnityEngine.Object.FindObjectsOfType(typeof(AIActor)))
        {
            var actor = obj as AIActor;
            if (!SampleBullat(actor, target)) continue;
            cachedBullat = actor;
            break;
        }
    }

    bool SampleBullat(AIActor actor, int? target)
    {
        if (actor == null) return false;
        int id = actor.GetInstanceID();
        if ((target.HasValue && id != target.Value) || !sampledActors.Add(id)) return false;
        if (!actor.gameObject.activeInHierarchy || actor.healthHaver == null || actor.healthHaver.IsDead) return false;
        string label = actor.ActorName ?? actor.name;
        if (string.IsNullOrEmpty(label) || label.IndexOf("bullat", StringComparison.OrdinalIgnoreCase) < 0)
        {
            if (actor.EnemyGuid != BullatGuid) return false;
            label = "Bullat";
        }

        var gm = GameManager.Instance;
        Vector2 pos = actor.transform.position;
        // A known position wins over stale placement metadata. Distance is not
        // evidence of room membership when either source identifies a room.
        var actual = gm.Dungeon == null ? null : gm.Dungeon.GetRoomFromPosition(pos.ToIntVector2());
        if (actual == null) actual = actor.ParentRoom;
        if (actual != null)
        {
            if (!ReferenceEquals(actual, room)) return false;
        }
        else if (gm.PrimaryPlayer == null || (pos - gm.PrimaryPlayer.CenterPosition).sqrMagnitude > 30f * 30f)
            return false;

        var a = actor.spriteAnimator;
        var cur = a == null ? null : a.CurrentClip;
        if (cur == null || cur.frames == null || cur.frames.Length == 0) return false;
        int expected = a.CurrentFrame;
        int displayed = DisplayedFrame(actor.sprite, cur.frames, expected);
        Add("animator_sample", "{\"actor\":" + Quote(label)
            + ",\"clip\":" + Quote(displayed < 0 ? "sprite_mismatch" : cur.name)
            + ",\"expectedClip\":" + Quote(cur.name) + ",\"objectId\":" + Num(id)
            + ",\"displayFrame\":" + Num(displayed) + ",\"expectedDisplayFrame\":" + Num(expected) + "}");
        return true;
    }

    static int DisplayedFrame(tk2dBaseSprite sprite, tk2dSpriteAnimationFrame[] frames, int expected)
    {
        if (sprite == null) return -1;
        int id = sprite.spriteId;
        var collection = sprite.Collection;
        if (collection == null) return -1;
        int first = -1;
        for (int i = 0; i < frames.Length; i++)
        {
            var f = frames[i];
            if (f == null || f.spriteId != id || f.spriteCollection != collection) continue;
            // Repeated artwork is ambiguous: prefer the expected index only if it matched.
            if (i == expected) return i;
            if (first < 0) first = i;
        }
        return first;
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
        try { Flush(true); }
        catch (Exception)
        {
            // One final recovery attempt, including failures first seen during teardown.
            try { Flush(true); }
            catch (Exception e)
            {
                Logger.LogError("driver_error: probe flush_error: " + e.GetType().Name);
                throw;
            }
        }
    }
}
