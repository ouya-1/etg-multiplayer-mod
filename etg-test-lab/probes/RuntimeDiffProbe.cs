using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("etg.testlab.probe", "ETG Test Lab Probe", "1.0.0")]
[BepInDependency("com.local.etg.multiplayer", BepInDependency.DependencyFlags.HardDependency)]
public sealed partial class RuntimeDiffProbe : BaseUnityPlugin
{
    partial void InstallPerfOutlineProbe(string labScenario);
    partial void InstallCheeseGoopProbe(string labScenario);
    partial void InstallChestVolleyProbe(string labScenario);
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
            if ((log.Level & (LogLevel.Error | LogLevel.Fatal)) == 0) return;
            // Keep the existing Unity mirror shape for paired analyzers. Never lose
            // the origin of a plugin error or conflate a Fatal with that mirror.
            string source = log.Source == null ? null : log.Source.SourceName;
            string origin = log.Level == LogLevel.Error && source == "Unity Log" ? ""
                : ",\"source\":" + Quote(source) + ",\"level\":" + Quote(log.Level.ToString());
            owner.Add("bepinex_error", "{\"message\":" + Quote(Convert.ToString(log.Data, CultureInfo.InvariantCulture))
                + origin + "}");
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

    void Add(string type, string payload, string eventRoom, int? originalFrame = null, int? originalFloor = null)
    {
        lock (gate)
        {
            if (!running) return;
            if (rows.Count - lifeQueued == Capacity) { if (dropped < int.MaxValue) dropped++; return; }
            rows.Enqueue(new Row { stamp = Stopwatch.GetTimestamp(), frame = originalFrame ?? (type == "shot_native" ? Time.frameCount : ((type == "shot_capture" || type == "shot_view" || type == "beam_derived" || type == "beam_mesh_bind")
                && System.Threading.Thread.CurrentThread.ManagedThreadId == audioGameThread ? Time.frameCount : frame)), floor = originalFloor ?? floor,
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
            for (int i = 0; i < count; i++) if (rows.Dequeue().type == "derived_life") lifeQueued--;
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
        audioGameThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        running = true;
        Add("probe_awake", "{}");
        Application.logMessageReceivedThreaded += UnityLog;
        listener = new ProbeListener(this);
        BepInEx.Logging.Logger.Listeners.Add(listener);
        harmony = new Harmony("etg.testlab.probe");
        Install("room_sample", SetupReaders);
        if (Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "boss_arena_sweep")
        {
            arenaEnabled = true;
            Install("boss_arena", InstallBossArena);
            return;
        }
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
        if (synMode && role == "client") Install("shadow_wwise_suppressed", InstallShadowAudio);
        Install("audio_event", InstallAudio);
        string labScenario = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO");
        InstallPerfOutlineProbe(labScenario);
        InstallCheeseGoopProbe(labScenario);
        InstallChestVolleyProbe(labScenario);
        if (labScenario == "enemy_sweep")
            Install("enemy_bind_sample", InstallEnemyBindProbe);
        if (labScenario == "shrine_pair_sweep")
        {
            Install("shrine_pair_sync", InstallShrinePair);
            return;
        }
        if (labScenario == "shop_sweep")
        {
            Install("shop_sync", InstallShop);
            return;
        }
        if (labScenario == "chest_key_sweep")
        {
            Install("chest_key_sync", InstallChestKey);
            return;
        }
        if (labScenario == "shrine_sell_sweep")
        {
            Install("shrine_sell_sync", InstallShrineSale);
            return;
        }
        if (labScenario == "pickup_sweep" && Environment.GetEnvironmentVariable("ETG_LAB_REGRESSION_5BUGS") == "1")
            Install("client_sync", InstallClientSync);
        if (labScenario == "pickup_sweep")
        {
            Install("pickup_sync", InstallPickupSync);
            Install("pickup_snapshot", delegate {
                Patch(AccessTools.Method(AccessTools.TypeByName("EtgLabDriver"), "EmitEvent",
                    new[] { typeof(string), typeof(string) }), "PickupSnapshot", null);
            });
            return;
        }
        if (labScenario == "synergy_sweep") Install("synergy_proof", InstallSynergyProof);
        if (labScenario == "site7_trio" || labScenario == "gun_sweep" || labScenario == "gun_p4" || (role == "client" && (labScenario == "synergy_sweep"
            || labScenario == "item_sweep")))
            Install("client_sync", InstallClientSync);
        if (role == "host" && labScenario == "item_sweep")
            Install("host_item_sync", InstallHostItemSync);
        if (labScenario == "item_sweep") Install("clone820_sync", InstallClone820);
        if (role == "host" && labScenario == "gun_sweep"
            && Environment.GetEnvironmentVariable("ETG_LAB_SYNC_DIAG") == "1")
            Install("host_sync_diag", InstallHostSyncDiag);
    }



    // The Driver samples after a file/frame barrier. Short-lived replicas can
    // receive birth and terminal in one game frame, before that scan runs.
    const string FleshCubeBindGuid = "3f2026dc3712490289c4658a2ba4a24b";
    const string GrenadeBindGuid = "4d37ce3d666b4ddda8039929225b7ede";
    const string MuleBindGuid = "98e52539e1964749a8bbce0fe6a85d6b";
    readonly List<Renderer> muleRenderers = new List<Renderer>(20);
    bool muleWatch;

    sealed class EnemyBindWitness
    {
        internal object mod, state;
        internal AIActor actor;
        internal string guid;
        internal int wire, generation, muleOrdinal;
        internal long muleNext;
        internal uint epoch;
    }

    readonly HashSet<string> enemyBindTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int, EnemyBindWitness> enemyBindWires = new Dictionary<int, EnemyBindWitness>();
    readonly Dictionary<object, EnemyBindWitness> enemyBindPending = new Dictionary<object, EnemyBindWitness>();
    readonly List<tk2dBaseSprite> enemyBindSprites = new List<tk2dBaseSprite>(12);
    FieldInfo enemyBindGuid;
    bool enemyBindReady;

    void InstallEnemyBindProbe()
    {
        foreach (string item in (Environment.GetEnvironmentVariable("ETG_LAB_ENEMY_GUIDS") ?? "").Split(','))
        {
            string guid = item.Trim();
            if (String.Equals(guid, MuleBindGuid, StringComparison.OrdinalIgnoreCase)
                || (role == "client" && (String.Equals(guid, FleshCubeBindGuid, StringComparison.OrdinalIgnoreCase)
                    || String.Equals(guid, GrenadeBindGuid, StringComparison.OrdinalIgnoreCase))))
                enemyBindTargets.Add(guid);
        }
        if (enemyBindTargets.Count == 0) return;
        var mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        var state = mod == null ? null : mod.GetNestedType("EnemyState", BindingFlags.NonPublic);
        if (state == null || quarantine == null || (enemyBindGuid = AccessTools.Field(state, "guid")) == null)
            throw new MissingMemberException("Short-lived enemy bind readers");
        Patch(AccessTools.Method(mod, "BindEnemyState", new[] { typeof(int), state }), null, "EnemySweepBound");
        if (role == "client")
            Patch(AccessTools.Method(mod, "ApplyEnemyVisibility", new[] { state }), null, "EnemySweepVisibility");
        muleWatch = enemyBindTargets.Contains(MuleBindGuid);
        Patch(AccessTools.Method(mod, "RemoveEnemyState", new[] { typeof(int) }), null, "EnemySweepRemoved");
        Patch(AccessTools.Method(mod, "ClearEnemyStates", Type.EmptyTypes), "EnemySweepClear", null);
        enemyBindReady = true;
        Add("enemy_probe_bind_ready", "{\"hook\":\"BindEnemyState\",\"targets\":" + Num(enemyBindTargets.Count) + "}");
    }

    public static void EnemySweepBound(object __instance, int __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.enemyBindReady || !__runOriginal || __1 == null) return;
        try
        {
            p.ForgetEnemyBind(__0); // A recycled wire must never retain the prior witness.
            string guid = p.enemyBindGuid.GetValue(__1) as string;
            if (guid == null || !p.enemyBindTargets.Contains(guid)) return;
            var a = PickupField(__1, "actor") as AIActor;
            var replica = PickupField(__1, "replica") as Component;
            int generation = (int)PickupField(__1, "floor");
            uint epoch = (uint)PickupField(__instance, "sessionEpoch");
            bool client = p.role == "client";
            if (a == null || a.GetComponent(p.quarantine) != null || (replica != null) != client
                || (client && !(replica.transform == a.transform || a.transform.IsChildOf(replica.transform)))
                || !String.Equals(guid, a.EnemyGuid, StringComparison.OrdinalIgnoreCase)
                || (bool)PickupField(__instance, "IsClient") != client || !(bool)PickupField(__instance, "sessionStarted")
                || epoch == 0 || generation < 1 || generation != (int)PickupField(__instance, client ? "myFloor" : "hostFloorCounter")
                || (ushort)PickupField(__1, "wireId") != __0
                || !ReferenceEquals(((IDictionary)PickupField(__instance, "enemyStates"))[__0], __1))
                return;
            var witness = new EnemyBindWitness { mod = __instance, state = __1, actor = a,
                guid = guid, wire = __0, generation = generation, epoch = epoch };
            if (String.Equals(guid, MuleBindGuid, StringComparison.OrdinalIgnoreCase))
            {
                p.enemyBindWires[__0] = witness;
                p.MuleRendererSample(witness, true);
                return;
            }
            if (!p.EmitEnemyBindSample(witness, false))
            {
                p.enemyBindWires[__0] = witness;
                p.enemyBindPending[__1] = witness;
            }
        }
        catch (Exception e) { p.Warn("enemy_bind_sample", e); }
    }

    public static void EnemySweepVisibility(object __0, bool __runOriginal)
    {
        var p = active;
        EnemyBindWitness w;
        if (p == null || !p.enemyBindReady || !__runOriginal || __0 == null
            || !p.enemyBindPending.TryGetValue(__0, out w)) return;
        try
        {
            if (w.actor == null || (bool)PickupField(w.state, "clientTerminal")
                || (int)PickupField(w.mod, "myFloor") != w.generation
                || (uint)PickupField(w.mod, "sessionEpoch") != w.epoch
                || !ReferenceEquals(PickupField(w.state, "actor"), w.actor)
                || !ReferenceEquals(((IDictionary)PickupField(w.mod, "enemyStates"))[w.wire], w.state))
            { p.ForgetEnemyBind(w.wire); return; }
            if ((bool)PickupField(w.state, "visible") && p.EmitEnemyBindSample(w, true))
                p.ForgetEnemyBind(w.wire);
        }
        catch (Exception e)
        {
            p.ForgetEnemyBind(w.wire);
            p.Warn("enemy_bind_visibility", e);
        }
    }

    void ForgetEnemyBind(int wire)
    {
        EnemyBindWitness old;
        if (!enemyBindWires.TryGetValue(wire, out old)) return;
        enemyBindWires.Remove(wire);
        enemyBindPending.Remove(old.state);
    }

    public static void EnemySweepRemoved(int __0, bool __result)
    {
        var p = active;
        if (p != null && p.enemyBindReady && __result) p.ForgetEnemyBind(__0);
    }

    public static void EnemySweepClear()
    {
        var p = active;
        if (p == null || !p.enemyBindReady) return;
        p.enemyBindWires.Clear();
        p.enemyBindPending.Clear();
    }

    bool EmitEnemyBindSample(EnemyBindWitness w, bool positiveOnly)
    {
        var a = w.actor;
        Vector3 pos = a.transform.position;
        bool finite = !Single.IsNaN(pos.x) && !Single.IsNaN(pos.y) && !Single.IsNaN(pos.z)
            && !Single.IsInfinity(pos.x) && !Single.IsInfinity(pos.y) && !Single.IsInfinity(pos.z);
        bool objectActive = a.gameObject.activeInHierarchy;
        bool alive = a.healthHaver != null && !a.healthHaver.IsDead && !(bool)PickupField(w.state, "clientTerminal");
        bool authorityVisible = (bool)PickupField(w.state, "visible");
        tk2dBaseSprite observed = null;
        if (objectActive && finite && alive)
        {
            try
            {
                a.GetComponentsInChildren(true, enemyBindSprites);
                foreach (var sprite in enemyBindSprites)
                    if (sprite != null && sprite.isActiveAndEnabled && sprite.spriteId >= 0
                        && sprite.renderer != null && sprite.renderer.enabled
                        && sprite.GetComponentInParent<AIActor>() == a)
                    { observed = sprite; break; }
            }
            finally { enemyBindSprites.Clear(); }
        }
        bool visible = authorityVisible && observed != null;
        if (positiveOnly && !visible) return false;
        RefreshRoom();
        Add("enemy_probe_bind_sample", "{\"phase\":" + Quote(positiveOnly ? "first_visible" : "on_bind")
            + ",\"ordinal\":" + Num(positiveOnly ? 1 : 0) + ",\"guid\":" + Quote(w.guid)
            + ",\"wireId\":" + Num(w.wire) + ",\"objectId\":" + Num(a.GetInstanceID())
            + ",\"generation\":" + Num(w.generation) + ",\"epoch\":" + Num(w.epoch)
            + ",\"nativeFrame\":" + Num(Time.frameCount) + ",\"active\":" + Yes(objectActive)
            + ",\"alive\":" + Yes(alive) + ",\"finitePos\":" + Yes(finite)
            + ",\"authorityVisible\":" + Yes(authorityVisible)
            + ",\"rendererVisible\":" + Yes(observed != null) + ",\"spriteVisible\":" + Yes(visible)
            + ",\"spriteId\":" + (observed != null ? Num(observed.spriteId) : "null")
            + ",\"spriteObjectId\":" + (observed != null ? Num(observed.GetInstanceID()) : "null") + "}");
        return visible;
    }

    void MuleRendererSample(EnemyBindWitness w, bool bind)
    {
        var a = w.actor;
        if (a == null) return;
        int sprites = 0, spriteEnabled = 0, spriteActive = 0, spriteDrawn = 0;
        int renders = 0, rendererEnabled = 0, rendererActive = 0, rendererDrawn = 0;
        try
        {
            a.GetComponentsInChildren(true, enemyBindSprites);
            a.GetComponentsInChildren(true, muleRenderers);
            foreach (var s in enemyBindSprites)
            {
                if (s == null) continue;
                sprites++;
                if (s.enabled) spriteEnabled++;
                if (s.gameObject.activeInHierarchy) spriteActive++;
                if (s.isActiveAndEnabled && s.spriteId >= 0 && s.renderer != null
                    && s.renderer.enabled && s.renderer.gameObject.activeInHierarchy) spriteDrawn++;
            }
            foreach (var r in muleRenderers)
            {
                if (r == null) continue;
                renders++;
                if (r.enabled) rendererEnabled++;
                if (r.gameObject.activeInHierarchy) rendererActive++;
                if (r.enabled && r.gameObject.activeInHierarchy) rendererDrawn++;
            }
        }
        finally { enemyBindSprites.Clear(); muleRenderers.Clear(); }
        RefreshRoom();
        Add("enemy_probe_renderer_sample", "{\"phase\":" + Quote(bind ? "on_bind" : "sample")
            + ",\"ordinal\":" + Num(w.muleOrdinal++) + ",\"guid\":" + Quote(w.guid)
            + ",\"wireId\":" + Num(w.wire) + ",\"objectId\":" + Num(a.GetInstanceID())
            + ",\"generation\":" + Num(w.generation) + ",\"epoch\":" + Num(w.epoch)
            + ",\"nativeFrame\":" + Num(Time.frameCount) + ",\"active\":" + Yes(a.gameObject.activeInHierarchy)
            + ",\"authorityVisible\":" + Yes((bool)PickupField(w.state, "visible"))
            + ",\"tk2dTotal\":" + Num(sprites) + ",\"tk2dEnabled\":" + Num(spriteEnabled)
            + ",\"tk2dActive\":" + Num(spriteActive) + ",\"tk2dDrawable\":" + Num(spriteDrawn)
            + ",\"rendererTotal\":" + Num(renders) + ",\"rendererEnabled\":" + Num(rendererEnabled)
            + ",\"rendererActive\":" + Num(rendererActive) + ",\"rendererActiveEnabled\":" + Num(rendererDrawn) + "}");
        w.muleNext = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 10;
    }

    void PollMuleRenderers()
    {
        try
        {
            foreach (var w in enemyBindWires.Values)
            {
                if (w.muleOrdinal <= 0 || w.muleOrdinal > 5 || w.actor == null
                    || Stopwatch.GetTimestamp() < w.muleNext) continue;
                if ((uint)PickupField(w.mod, "sessionEpoch") != w.epoch
                    || (int)PickupField(w.mod, role == "host" ? "hostFloorCounter" : "myFloor") != w.generation
                    || !ReferenceEquals(((IDictionary)PickupField(w.mod, "enemyStates"))[w.wire], w.state)
                    || !ReferenceEquals(PickupField(w.state, "actor"), w.actor))
                { w.muleOrdinal = 6; continue; }
                MuleRendererSample(w, false);
            }
        }
        catch (Exception e) { muleWatch = false; Warn("enemy_renderer_sample", e); }
    }

    // The arena driver owns the fixture. Observe the product's real wire table;
    // never enumerate arbitrary scene actors (in particular, quarantined natives).
    sealed class ArenaBody
    {
        internal HealthHaver health;
        internal BehaviorSpeculator behavior;
        internal int wire, generation, objectId, ordinal, samples;
        internal uint epoch;
        internal string resource, fields;
        internal object state;
        internal AIActor actor;
        internal GameObject root;
        internal Dungeonator.RoomHandler room;
        internal Dungeonator.Dungeon dungeon;
        internal bool removed, silent, retired, visible, invalid;
        internal long next;
        internal readonly List<tk2dBaseSprite> nodes = new List<tk2dBaseSprite>();
    }

    Dictionary<int, ArenaBody> arenaBodies;
    string arenaMode, arenaTarget, arenaLastFloor, arenaPhase;
    long arenaNext;
    MethodInfo arenaPeer;
    bool arenaEnabled;

    void InstallBossArena()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Type driver = AccessTools.TypeByName("EtgLabDriver");
        quarantine = AccessTools.TypeByName("EtgMultiplayer.NativeEnemyQuarantine");
        if (mod == null || driver == null || quarantine == null ||
            (npcInstance = PluginInstance(mod)) == null ||
            (arenaPeer = AccessTools.Method(mod, "FindPeerBySlot", new[] { typeof(int) })) == null)
            throw new MissingMemberException("Boss arena runtime");
        arenaMode = Environment.GetEnvironmentVariable("ETG_LAB_BOSS_ARENA_MODE");
        arenaTarget = Environment.GetEnvironmentVariable("ETG_LAB_BOSS_ARENA_GUID");
        Patch(AccessTools.Method(mod, "BindEnemyState"), null, "ArenaBound");
        Patch(AccessTools.Method(mod, "RemoveEnemyState"), null, "ArenaRemoved");
        Patch(AccessTools.Method(mod, "ClearEnemyStates"), "ArenaClear", null);
        if (role == "client")
            Patch(AccessTools.Method(mod, "SilentRetireCompanionReplica"), null, "ArenaSilent");
        Patch(AccessTools.Method(driver, "EmitEvent", new[] { typeof(string), typeof(string) }), "ArenaBoundary", null);
        arenaBodies = new Dictionary<int, ArenaBody>();
        Add("boss_arena_probe_ready", "{\"mode\":" + Quote(arenaMode) + ",\"guidFilter\":" + Quote(arenaTarget) + "}");
    }

    bool ArenaTarget(string resource)
    {
        if (string.IsNullOrEmpty(resource)) return false;
        if (resource == arenaTarget) return true;
        switch (arenaMode)
        {
            case "large_arena": return resource == "41ee1c8538e8474a82a74c4aff99c712" || resource == "4d164ba3f62648809a4a82c90fc22cae";
            case "catacombs": return resource == "f3b04a067a65492f8b279130323b41f0" || resource == "3f11bbbc439c4086a180eb0fb9990cb4"
                || resource.StartsWith("etgm-statue:", StringComparison.Ordinal);
            case "forge": return resource == "465da2bb086a4a88a803f79fe3a27677" || resource == "etgm-dragun-advanced"
                || resource == "05b8afe0b6cc4fffa9dc6036fa24c8ec";
            case "bullethell": return resource == "cd88c3ce60c442e9aa5b3904d31652bc" || resource == "68a238ed6a82467ea85474c595c49c6e"
                || resource == "7c5d5f09911e49b78ae644d2b50ff3bf";
            case "past_pilot": return resource == "b98b10fca77d469e80fb45f3c5badec5";
            default: return false;
        }
    }

    public static void ArenaBound(object __instance, int __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || p.arenaBodies == null || !__runOriginal) return;
        try
        {
            string resource = (string)PickupField(__1, "guid");
            if (!p.ArenaTarget(resource)) return;
            AIActor a = (AIActor)PickupField(__1, "actor");
            if (a == null) throw new MissingMemberException("Boss actor");
            var marker = PickupField(__1, "replica") as Component;
            bool replica = marker != null && (marker.transform == a.transform || a.transform.IsChildOf(marker.transform));
            bool isolated = a.GetComponent(p.quarantine) != null;
            var dragon = a.GetComponent<DraGunController>();
            bool advanced = dragon != null && dragon.isAdvanced;
            bool matched = resource == "etgm-dragun-advanced" ? advanced :
                resource.StartsWith("etgm-statue:", StringComparison.Ordinal) ?
                    a.GetComponent<BossStatueController>() != null && (replica || resource == "etgm-statue:" + a.name) :
                    !advanced && string.Equals(resource, a.EnemyGuid, StringComparison.OrdinalIgnoreCase);
            int gen = p.NpcFloor(__instance);
            bool bound = ReferenceEquals(((IDictionary)PickupField(__instance, "enemyStates"))[__0], __1)
                && (ushort)PickupField(__1, "wireId") == __0 && (int)PickupField(__1, "floor") == gen
                && (bool)PickupField(__instance, "IsClient") == (p.role == "client");
            var b = new ArenaBody { wire = __0, state = __1, actor = a, resource = resource,
                health = a.healthHaver, behavior = a.behaviorSpeculator,
                root = replica ? marker.gameObject : a.gameObject,
                generation = gen, epoch = (uint)PickupField(__instance, "sessionEpoch"), objectId = a.GetInstanceID() };
            b.fields = "{\"resource\":" + Quote(resource) + ",\"wireId\":" + Num(__0) + ",\"objectId\":" + Num(b.objectId)
                + ",\"generation\":" + Num(gen) + ",\"epoch\":" + Num(b.epoch);
            p.RefreshRoom();
            p.Add("boss_arena_probe_bind", b.fields + ",\"bound\":" + Yes(bound) + ",\"replica\":" + Yes(replica)
                + ",\"quarantined\":" + Yes(isolated) + ",\"actorGuid\":" + Quote(a.EnemyGuid)
                + ",\"guidMatched\":" + Yes(matched) + ",\"isAdvanced\":" + Yes(advanced) + "}");
            if (!bound || isolated || !matched || replica != (p.role == "client")) return;
            ArenaBody prior;
            if (p.arenaBodies.TryGetValue(__0, out prior))
                p.Add("boss_arena_probe_invalidated", prior.fields + ",\"reason\":\"rebound\",\"nextObjectId\":"
                    + Num(b.objectId) + ",\"previousRemoved\":" + Yes(prior.removed)
                    + ",\"previousRootDestroyed\":" + Yes(prior.root == null) + "}");
            p.arenaBodies[__0] = b;
            p.arenaNext = b.next = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 10;
        }
        catch (Exception e) { p.Warn("boss_arena_bind", e); }
    }

    public static void ArenaRemoved(object __instance, int __0, bool __result)
    {
        var p = active;
        ArenaBody b;
        if (p == null || p.arenaBodies == null || !__result || !p.arenaBodies.TryGetValue(__0, out b)) return;
        b.removed = true;
        try
        {
            if (p.role != "host")
            {
                // Preloaded phase bodies can disappear before their first room sample.
                float last = (float)PickupField(b.state, "lastPacket");
                float seen = last < -50f ? (float)PickupField(b.state, "createdAt") : last;
                p.Add("boss_arena_probe_unbind", b.fields + ",\"actorDestroyed\":" + Yes(b.actor == null)
                    + ",\"rootDestroyed\":" + Yes(b.root == null) + ",\"hadPose\":" + Yes((bool)PickupField(b.state, "hasSampleSeq"))
                    + ",\"silenceMs\":" + Num((long)((Time.unscaledTime - seen) * 1000))
                    + ",\"clientTerminal\":" + Yes((bool)PickupField(b.state, "clientTerminal")) + "}");
                return;
            }
            object ledger = PickupField(__instance, "silentRetiredEnemyIds");
            b.silent = (bool)AccessTools.Method(ledger.GetType(), "Contains").Invoke(ledger, new object[] { __0 });
        }
        catch (Exception e) { p.Warn("boss_arena_silent", e); }
    }

    public static void ArenaSilent(int __0, object __1, bool __2, bool __runOriginal)
    {
        var p = active;
        ArenaBody b;
        if (p != null && p.arenaBodies != null && __runOriginal && __2 && p.arenaBodies.TryGetValue(__0, out b)
            && ReferenceEquals(__1, b.state)) b.silent = true;
    }

    public static void ArenaClear()
    {
        var p = active;
        if (p == null || p.arenaBodies == null) return;
        foreach (var b in p.arenaBodies.Values)
            if (!b.retired) p.Add("boss_arena_probe_invalidated", b.fields + ",\"reason\":\"table_clear\"}");
        p.arenaBodies.Clear(); // A generation change or quit is never a retirement.
        p.arenaPhase = null;
    }

    // Driver and probe share a writer. Snapshot the terminal state before its flush,
    // even if the last Destroy completed between two regular polls.
    public static void ArenaBoundary(string __0)
    {
        var p = active;
        if (p == null || p.arenaBodies == null) return;
        if (__0 == "boss_arena_floor_sync" || __0 == "boss_arena_end")
            p.ArenaPoll(__0 == "boss_arena_end");
    }

    // TickBossChildren disables the original renderers and draws detached sprites.
    // Only the bound dragon's own body/head may witness visibility, never a name match.
    static tk2dBaseSprite ArenaDragonView(object mod, ArenaBody b)
    {
        var map = ((IDictionary)PickupField(mod, "bossChildren"))[b.wire];
        if (map == null || !ReferenceEquals(PickupField(map, "actor"), b.actor)
            || !(bool)PickupField(map, "valid")) return null;
        object head = PickupField(map, "dragunHead");
        foreach (object part in ((IDictionary)PickupField(map, "parts")).Values)
        {
            var source = PickupField(part, "source") as tk2dBaseSprite;
            if (source == null || (!ReferenceEquals(part, head) && source != b.actor.sprite)) continue;
            var view = PickupField(part, "sprite") as tk2dBaseSprite;
            if (view != null && view.spriteId >= 0 && view.isActiveAndEnabled
                && view.renderer != null && view.renderer.enabled) return view;
        }
        return null;
    }

    void ArenaPoll(bool finish)
    {
        try
        {
            object mod = Read(npcInstance, null);
            var gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (mod == null || gm == null || !(bool)PickupField(mod, "sessionStarted")) return;
            object desc = PickupField(mod, "currentFloorDescriptor");
            if (desc == null) return;
            RefreshRoom();
            int gen = NpcFloor(mod);
            uint epoch = (uint)PickupField(mod, "sessionEpoch");
            bool host = role == "host";
            object peer = host ? arenaPeer.Invoke(mod, new object[] { 1 }) : null;
            int followed = (int)PickupField(mod, host ? "hostGenAuthorityFloor" : "lastFollowedFloor");
            int loaded = peer == null ? 0 : (int)PickupField(peer, "loadedFloor");
            uint binding = host ? (peer == null ? 0u : (uint)PickupField(peer, "originBinding")) : (uint)PickupField(mod, "localOriginBinding");
            uint layout = (int)PickupField(mod, "localLayoutFloor") == gen && (uint)PickupField(mod, "localLayoutEpoch") == epoch
                ? (uint)PickupField(mod, "localLayoutHash") : 0u;
            bool native = !gm.IsLoadingLevel && !gm.IsFoyer && !Dungeonator.Dungeon.IsGenerating && gm.Dungeon != null
                && gm.Dungeon.data != null && room != null && gm.Dungeon.data.rooms.Contains((Dungeonator.RoomHandler)room);
            var definition = native ? gm.GetLastLoadedLevelDefinition() : null;
            string scene = (string)PickupField(desc, "scene");
            bool ready = definition != null && gen == followed && layout != 0 && binding != 0
                && (host ? loaded == gen : (byte)PickupField(mod, "mySlot") == 1)
                && (bool)PickupField(mod, "lobbyGameplayBegun");
            string fields = "{\"scene\":" + Quote(scene) + ",\"nativeScene\":" + Quote(definition == null ? null : definition.dungeonSceneName)
                + ",\"floor\":" + Num(floor) + ",\"generation\":" + Num(gen) + ",\"epoch\":" + Num(epoch)
                + ",\"descriptorGeneration\":" + Num((int)PickupField(desc, "generation")) + ",\"descriptorEpoch\":" + Num((uint)PickupField(desc, "epoch"))
                + ",\"seed\":" + Num((int)PickupField(desc, "seed")) + ",\"layoutHash\":" + Num(layout)
                + ",\"binding\":" + Num(binding) + ",\"room\":" + Quote(roomName) + ",\"ready\":" + Yes(ready)
                + (host ? ",\"loadedFloor\":" + Num(loaded) + ",\"lobbyLoadMembers\":" + Num((byte)PickupField(mod, "lobbyLoadMembers"))
                    + ",\"lobbyLoadAcks\":" + Num((byte)PickupField(mod, "lobbyLoadAcks")) : ",\"lastFollowedFloor\":" + Num(followed)) + "}";
            if (fields != arenaLastFloor) { Add("boss_arena_probe_floor", fields); arenaLastFloor = fields; }
            if (!ready || definition.dungeonSceneName != scene) return;
            var states = (IDictionary)PickupField(mod, "enemyStates");
            foreach (var b in arenaBodies.Values)
            {
                if (b.retired || b.invalid || b.generation != gen || b.epoch != epoch) continue;
                if (ReferenceEquals(b.dungeon, null)) b.dungeon = gm.Dungeon;
                if (!ReferenceEquals(b.dungeon, gm.Dungeon)) continue;
                if (b.removed || finish)
                {
                    var entries = b.room == null ? null : b.room.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.All);
                    bool unregistered = b.room != null && (entries == null || !entries.Exists(x => ReferenceEquals(x, b.actor)));
                    bool gone = !states.Contains(b.wire);
                    // Disabling a replica while Destroy is pending is not a terminal.
                    bool destroyed = b.root == null && b.actor == null;
                    bool inactive = b.root != null && !b.root.activeInHierarchy;
                    b.retired = b.removed && gone && unregistered && destroyed;
                    if (finish && host && b.resource == "f3b04a067a65492f8b279130323b41f0")
                        Add("wall_terminal", b.fields + ",\"actorGone\":" + Yes(b.actor == null)
                            + ",\"healthGone\":" + Yes(b.health == null) + ",\"behaviorGone\":" + Yes(b.behavior == null)
                            + ",\"rootGone\":" + Yes(b.root == null) + ",\"rootActive\":" + Yes(b.root != null && b.root.activeInHierarchy)
                            + ",\"hasCombatComponent\":" + Yes(b.root != null && (b.root.GetComponent<AIActor>() != null
                                || b.root.GetComponent<HealthHaver>() != null || b.root.GetComponent<BehaviorSpeculator>() != null)) + "}");
                    if (b.retired || finish)
                        Add("boss_arena_probe_retire", b.fields + ",\"wireRetired\":" + Yes(b.removed && gone)
                            + ",\"objectDestroyed\":" + Yes(destroyed) + ",\"objectInactive\":" + Yes(inactive)
                            + ",\"unregistered\":" + Yes(unregistered)
                            + ",\"residual\":" + Yes((arenaMode == "large_arena" || b.removed) &&
                                (!gone || !destroyed || (b.room != null && !unregistered)))
                            + ",\"silent\":" + Yes(b.silent) + ",\"retired\":" + Yes(b.retired) + "}");
                    continue;
                }
                if (Stopwatch.GetTimestamp() < b.next) continue;
                AIActor a = b.actor;
                if (a == null) continue; // Unity destroy can precede the product removal.
                if (!ReferenceEquals(states[b.wire], b.state) || !ReferenceEquals(PickupField(b.state, "actor"), a)
                    || (ushort)PickupField(b.state, "wireId") != b.wire || (string)PickupField(b.state, "guid") != b.resource
                    || (int)PickupField(b.state, "floor") != gen)
                {
                    b.invalid = true;
                    Add("boss_arena_probe_invalidated", b.fields + ",\"reason\":\"rebound\"}");
                    continue;
                }
                if (b.samples >= 5) continue;
                // Later Lich actors can already exist in their own rooms. A
                // preloaded renderer is not an observed native phase change.
                if (a.ParentRoom != null && !ReferenceEquals(a.ParentRoom, room)) continue;
                if ((b.resource == "68a238ed6a82467ea85474c595c49c6e" && roomName != "LichRoom02")
                    || (b.resource == "7c5d5f09911e49b78ae644d2b50ff3bf" && roomName != "LichRoom03")) continue;
                var pos = a.transform.position;
                bool alive = a.gameObject.activeInHierarchy && a.healthHaver != null && !a.healthHaver.IsDead;
                bool finite = !float.IsNaN(pos.x) && !float.IsNaN(pos.y) && !float.IsNaN(pos.z)
                    && !float.IsInfinity(pos.x) && !float.IsInfinity(pos.y) && !float.IsInfinity(pos.z);
                bool visible = false;
                tk2dBaseSprite mirror = null;
                if (alive && finite && !host && arenaMode == "forge")
                {
                    mirror = ArenaDragonView(mod, b);
                    visible = mirror != null;
                }
                else if (alive && finite)
                {
                    a.GetComponentsInChildren(true, b.nodes);
                    foreach (var s in b.nodes)
                        if (s != null && s.spriteId >= 0 && s.gameObject.activeInHierarchy && s.renderer != null
                            && s.renderer.enabled && s.GetComponentInParent<AIActor>() == a) { visible = true; break; }
                    b.nodes.Clear();
                }
                if (visible && b.samples++ == 0)
                {
                    b.room = a.ParentRoom ?? (Dungeonator.RoomHandler)room;
                    if (arenaMode == "forge" || arenaMode == "bullethell")
                    {
                        Add("boss_arena_probe_phase", b.fields + ",\"fromResource\":" + Quote(arenaPhase) + "}");
                        arenaPhase = b.resource;
                    }
                }
                if (visible || !finite || b.ordinal == 0 || b.visible != visible)
                    Add("boss_arena_probe_sample", b.fields + ",\"ordinal\":" + Num(++b.ordinal) + ",\"active\":" + Yes(alive)
                        + ",\"finitePos\":" + Yes(finite) + ",\"spriteVisible\":" + Yes(visible)
                        + (mirror == null ? "" : ",\"mirrorSpriteObjectId\":" + Num(mirror.GetInstanceID())) + "}");
                b.visible = visible;
                b.next = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 10;
            }
        }
        catch (Exception e) { Warn("boss_arena_poll", e); arenaBodies = null; }
        finally { if (finish) arenaBodies = null; }
    }

    // Passive shop witness. An Interact prefix can be skipped by the product
    // (Flynt queues an order and later re-enters); it is NOT a receipt.
    sealed class ShopVisit
    {
        internal ShopItemController view;
        internal BaseShopController parent;
        internal PlayerController buyer;
        internal string fields;
        internal int shells, keys, grants, keyGrants, paid, refused;
        internal bool acquired;
    }

    bool shopReady, shopCleanup;
    string shopCase;
    ShopVisit shopVisit;
    int shopAttempt;
    long shopVersion;
    int shopBalance;
    MethodInfo shopIdentity, shopStock;
    public static bool ShopSweepReady() { return active != null && active.shopReady; }

    void InstallShop()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Type driver = AccessTools.TypeByName("EtgLabDriver");
        if (mod == null || driver == null || (npcInstance = PluginInstance(mod)) == null)
            throw new MissingMemberException("Lab driver / multiplayer plugin");
        shopIdentity = AccessTools.Method(mod, "EnvironmentId", new[] { typeof(byte), typeof(Component) });
        shopStock = AccessTools.Method(mod, "SharedKeyStockGen");
        if (shopIdentity == null || shopStock == null) throw new MissingMethodException("Shop identity");
        Patch(AccessTools.Method(driver, "EmitEvent", new[] { typeof(string), typeof(string) }), "ShopBoundary", null);
        Patch(AccessTools.Method(typeof(ShopItemController), "Interact", new[] { typeof(PlayerController) }),
            "ShopBefore", "ShopAfter");
        Patch(AccessTools.Method(typeof(BaseShopController), "PurchaseItem",
            new[] { typeof(ShopItemController), typeof(bool), typeof(bool) }), null, "ShopPurchased");
        Patch(AccessTools.Method(typeof(BaseShopController), "NotifyFailedPurchase",
            new[] { typeof(ShopItemController) }), null, "ShopRefused");
        Patch(AccessTools.Method(typeof(LootEngine), "GivePrefabToPlayer",
            new[] { typeof(GameObject), typeof(PlayerController) }), null, "ShopGranted");
        Patch(AccessTools.Method(typeof(KeyBulletPickup), "Pickup", new[] { typeof(PlayerController) }),
            null, "ShopKeyGranted");
        foreach (string name in new[] { "Currency", "KeyBullets" })
            Patch(AccessTools.PropertySetter(typeof(PlayerConsumables), name), "ShopWalletBefore", "ShopWalletAfter");
        Patch(AccessTools.Method(mod, "ApplySharedKeyMirror"), null, "ShopMirror");
        if (role == "host")
        {
            Type ledger = AccessTools.TypeByName("EtgMultiplayer.SharedKeyLedger");
            if (ledger == null) throw new MissingMemberException("SharedKeyLedger");
            Patch(AccessTools.Method(ledger, "TryCreditShopPurchase"), "ShopLedgerBefore", "ShopCredit");
            Patch(AccessTools.Method(ledger, "TryReserveSpend"), "ShopLedgerBefore", "ShopReserve");
            Patch(AccessTools.Method(ledger, "CommitReservation"), "ShopLedgerBefore", "ShopSettle");
        }
        else Patch(AccessTools.Method(mod, "QueueSharedKeyOrder"), null, "ShopOrder");
        shopReady = true;
        Add("shop_sweep_probe_ready", "{\"ok\":true,\"labRun\":" +
            Quote(Environment.GetEnvironmentVariable("ETG_LAB_RUN_ID")) + "}");
    }

    string ShopFields(object mod)
    {
        return "{\"caseId\":" + Quote(shopCase) + ",\"floor\":" + Num(NpcFloor(mod))
            + ",\"runId\":" + Quote(((Guid)PickupField(mod, "sharedKeyRun")).ToString("D"));
    }

    // EmitEvent flushes us before appending the driver's own boundary.
    public static void ShopBoundary(string __0, string __1)
    {
        var p = active;
        if (p == null || !p.shopReady) return;
        try
        {
            if (__0 == "shop_case_start")
            {
                p.shopCase = ParseJsonString(__1, "\"caseId\":");
                p.shopAttempt = 0;
                p.shopCleanup = false;
                p.shopVersion = -1;
            }
            if (p.shopCase == null) return;
            if (__0 == "shop_snapshot")
            {
                string stage = ParseJsonString(__1, "\"stage\":");
                p.ShopPool(Read(p.npcInstance, null), stage);
                // Driver restores its saved shells/armor after the paired after snapshot.
                p.shopCleanup = stage == "after";
            }
            if (__0 == "shop_case_end") { p.shopCase = null; p.shopVisit = null; }
        }
        catch (Exception e) { p.Warn("shop_boundary", e); }
    }

    void ShopPool(object mod, string stage)
    {
        PlayerConsumables w = GameManager.Instance.PrimaryPlayer.carriedConsumables;
        bool host = role == "host";
        object ledger = PickupField(mod, "sharedKeyLedger");
        shopBalance = (int)PickupField(mod, "sharedKeyBalance");
        shopVersion = (long)PickupField(mod, "sharedKeyVersion");
        Add("shop_key_pool", ShopFields(mod) + ",\"stage\":" + Quote(stage)
            + ",\"participantId\":" + Quote(((Guid)PickupField(mod, "participantId")).ToString("D"))
            + ",\"armor\":" + GameManager.Instance.PrimaryPlayer.healthHaver.Armor.ToString("R", CultureInfo.InvariantCulture)
            + ",\"keyFloor\":" + Num((int)PickupField(mod, "sharedKeyFloor"))
            + ",\"shared\":" + Yes((bool)PickupField(mod, "SharedKeysActive"))
            + ",\"currency\":" + Num(w.Currency) + ",\"keyBullets\":" + Num(w.KeyBullets)
            + ",\"balance\":" + Num(shopBalance) + ",\"keyVersion\":" + Num(shopVersion)
            + ",\"pending\":" + Num(((IDictionary)PickupField(mod, host ? "sharedKeyLeases" : "sharedKeyOrders")).Count)
            + (host ? ",\"reserved\":" + Num((int)PickupField(ledger, "TotalReserved"))
                + ",\"ledgerBalance\":" + Num((int)PickupField(ledger, "SharedKeyCount"))
                + ",\"ledgerVersion\":" + Num((long)PickupField(ledger, "Version"))
                + ",\"ledgerRun\":" + Quote(((Guid)PickupField(ledger, "RunId")).ToString("D"))
                + ",\"ledgerFloor\":" + Num((int)PickupField(ledger, "FloorGeneration")) : "") + "}");
    }

    public static void ShopMirror(object __instance, int __0, long __1, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.shopCase == null || p.shopVersion < 0
            || (__1 == p.shopVersion && __0 == p.shopBalance)) return;
        try
        {
            if ((long)PickupField(__instance, "sharedKeyVersion") != p.shopVersion
                || (int)PickupField(__instance, "sharedKeyBalance") != p.shopBalance)
                p.ShopPool(__instance, "changed");
        }
        catch (Exception e) { p.Warn("shop_mirror", e); }
    }

    public static void ShopWalletBefore(PlayerConsumables __instance, MethodBase __originalMethod, out int __state)
    {
        __state = __originalMethod.Name == "set_Currency" ? __instance.Currency : __instance.KeyBullets;
    }

    public static void ShopWalletAfter(PlayerConsumables __instance, MethodBase __originalMethod, int __state)
    {
        var p = active;
        if (p == null || p.shopCase == null) return;
        try
        {
            bool shells = __originalMethod.Name == "set_Currency";
            int after = shells ? __instance.Currency : __instance.KeyBullets;
            if (after == __state || (shells && p.shopCleanup) || !ReferenceEquals(__instance, GameManager.Instance.PrimaryPlayer.carriedConsumables)) return;
            p.Add("shop_wallet", p.ShopFields(Read(p.npcInstance, null))
                + ",\"field\":" + Quote(shells ? "currency" : "keyBullets")
                + ",\"before\":" + Num(__state) + ",\"after\":" + Num(after) + "}");
        }
        catch (Exception e) { p.Warn("shop_wallet", e); }
    }

    public static void ShopBefore(ShopItemController __instance, PlayerController __0)
    {
        var p = active;
        if (p == null || p.shopCase == null) return;
        try
        {
            if (p.shopVisit != null) throw new InvalidOperationException("Overlapping shop interaction");
            object mod = Read(p.npcInstance, null);
            var parent = (BaseShopController)PickupField(__instance, "m_baseParentShop");
            object runtime = ((IDictionary)PickupField(mod, "npcShopRuntimes"))[parent];
            IList slots = (IList)PickupField(runtime, "slots");
            int i = 0;
            while (i < slots.Count && !ReferenceEquals(PickupField(slots[i], "item"), __instance)) i++;
            if (i == slots.Count || __0 != GameManager.Instance.PrimaryPlayer)
                throw new InvalidOperationException("Unbound shop shelf or buyer");
            var w = __0.carriedConsumables;
            var currency = __instance.CurrencyType;
            p.shopVisit = new ShopVisit { view = __instance, parent = parent, buyer = __0,
                shells = w.Currency, keys = w.KeyBullets, acquired = __instance.Acquired,
                fields = p.ShopFields(mod) + ",\"attempt\":" + Num(++p.shopAttempt)
                    + ",\"buyerId\":" + Quote(((Guid)PickupField(mod, "participantId")).ToString("D"))
                    + ",\"shopId\":" + Num((int)p.shopIdentity.Invoke(null, new object[] { (byte)0, parent }))
                    + ",\"slotIndex\":" + Num(i) + ",\"stockGeneration\":" + Num((int)p.shopStock.Invoke(mod, new[] { slots[i] }))
                    + ",\"shopType\":" + Quote(parent.baseShopType.ToString())
                    + ",\"nativeFrame\":" + Num(Time.frameCount)
                    + ",\"viewId\":" + Num(__instance.GetInstanceID())
                    + ",\"itemId\":" + Num(__instance.item.PickupObjectId) + ",\"price\":" + Num(__instance.ModifiedPrice)
                    + ",\"currencyType\":" + Quote(currency.ToString())
                    + ",\"isKeyCurrency\":" + Yes(currency == ShopItemController.ShopCurrencyType.KEYS)
                    + ",\"replay\":" + Yes(PickupField(mod, "sharedKeyReplaying") != null)
                    + ",\"locked\":" + Yes(__instance.Locked) + ",\"acquiredBefore\":" + Yes(__instance.Acquired) };
        }
        catch (Exception e) { p.Warn("shop_interact", e); }
    }

    static string ShopResult(ShopVisit v, bool native, bool paid)
    {
        var w = v.buyer.carriedConsumables;
        return v.fields + ",\"native\":" + Yes(native) + ",\"purchased\":" + Yes(paid)
            + ",\"accepted\":" + Yes(native && paid && !v.acquired && v.view.Acquired)
            + ",\"acquiredAfter\":" + Yes(v.view.Acquired) + ",\"grants\":" + Num(v.grants)
            + ",\"keyGrants\":" + Num(v.keyGrants) + ",\"refusals\":" + Num(v.refused)
            + ",\"currencyBefore\":" + Num(v.shells) + ",\"currencyAfter\":" + Num(w.Currency)
            + ",\"keyBulletsBefore\":" + Num(v.keys) + ",\"keyBulletsAfter\":" + Num(w.KeyBullets) + "}";
    }

    public static void ShopAfter(ShopItemController __instance, bool __runOriginal)
    {
        var p = active;
        if (p == null || p.shopVisit == null) return;
        var v = p.shopVisit;
        p.shopVisit = null;
        try
        {
            if (!ReferenceEquals(v.view, __instance)) throw new InvalidOperationException("Mismatched Interact");
            p.Add("shop_interact", ShopResult(v, __runOriginal, v.paid > 0));
        }
        catch (Exception e) { p.Warn("shop_interact", e); }
    }

    public static void ShopPurchased(BaseShopController __instance, ShopItemController __0, bool __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || p.shopCase == null) return;
        try
        {
            var v = p.shopVisit;
            if (v == null || !ReferenceEquals(v.view, __0) || !ReferenceEquals(v.parent, __instance))
                throw new InvalidOperationException("Unpaired PurchaseItem");
            if (__runOriginal && __1) v.paid++;
            p.Add("shop_purchase_observed", ShopResult(v, __runOriginal, __runOriginal && __1));
        }
        catch (Exception e) { p.Warn("shop_purchase", e); }
    }

    public static void ShopRefused(BaseShopController __instance, ShopItemController __0, bool __runOriginal)
    {
        var v = active == null ? null : active.shopVisit;
        if (__runOriginal && v != null && ReferenceEquals(v.parent, __instance) && ReferenceEquals(v.view, __0))
            v.refused++;
    }

    public static void ShopGranted(GameObject __0, PlayerController __1, bool __runOriginal)
    {
        var v = active == null ? null : active.shopVisit;
        if (__runOriginal && v != null && v.buyer == __1 && v.view.item != null && v.view.item.gameObject == __0)
            v.grants++;
    }

    public static void ShopKeyGranted(KeyBulletPickup __instance, PlayerController __0, bool __runOriginal)
    {
        var v = active == null ? null : active.shopVisit;
        if (__runOriginal && v != null && v.buyer == __0 && __instance.PickupObjectId == 67 && !__instance.IsRatKey)
            v.keyGrants += __instance.numberKeyBullets;
    }

    public static void ShopOrder(object __instance, object __0, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.shopCase == null) return;
        try
        {
            object packet = PickupField(__0, "packet");
            p.Add("shop_order", p.ShopFields(__instance) + ",\"buyerId\":" + Quote(((Guid)PickupField(packet, "PlayerId")).ToString("D"))
                + ",\"txn\":" + Num((long)PickupField(packet, "TxId")) + ",\"shopId\":" + Num((long)PickupField(packet, "TargetId"))
                + ",\"slotIndex\":" + Num((uint)PickupField(packet, "Draw")) + ",\"stockGeneration\":" + Num((int)PickupField(packet, "StockGeneration"))
                + ",\"phase\":" + Quote(PickupField(packet, "Phase").ToString())
                + ",\"cost\":" + Num((int)PickupField(packet, "Cost")) + ",\"amount\":" + Num((int)PickupField(packet, "Amount")) + "}");
        }
        catch (Exception e) { p.Warn("shop_order", e); }
    }

    public static void ShopLedgerBefore(object __instance, out long[] __state)
    {
        __state = null;
        var p = active;
        if (p == null || p.shopCase == null) return;
        try
        {
            if (ReferenceEquals(__instance, PickupField(Read(p.npcInstance, null), "sharedKeyLedger")))
                __state = new[] { (long)PickupField(__instance, "Version"), (int)PickupField(__instance, "SharedKeyCount"),
                    (int)PickupField(__instance, "TotalReserved") };
        }
        catch (Exception e) { p.Warn("shop_ledger", e); }
    }

    static void ShopLedger(object ledger, long[] before, Guid buyer, string op, string data)
    {
        var p = active;
        if (p == null || before == null) return;
        try
        {
            p.Add("shop_ledger", p.ShopFields(Read(p.npcInstance, null)) + ",\"buyerId\":" + Quote(buyer.ToString("D"))
                + ",\"op\":" + Quote(op) + data + ",\"versionBefore\":" + Num(before[0])
                + ",\"versionAfter\":" + Num((long)PickupField(ledger, "Version"))
                + ",\"balanceBefore\":" + Num(before[1]) + ",\"balanceAfter\":" + Num((int)PickupField(ledger, "SharedKeyCount"))
                + ",\"reservedBefore\":" + Num(before[2]) + ",\"reservedAfter\":" + Num((int)PickupField(ledger, "TotalReserved")) + "}");
        }
        catch (Exception e) { p.Warn("shop_ledger", e); }
    }

    public static void ShopCredit(object __instance, Guid __0, int __1, int __2, int __3, int __4, bool __result, long[] __state)
    {
        if (__state != null && __result) ShopLedger(__instance, __state, __0, "credit", ",\"shopId\":" + Num(__1)
            + ",\"slotIndex\":" + Num(__2) + ",\"stockGeneration\":" + Num(__3) + ",\"amount\":" + Num(__4));
    }

    public static void ShopReserve(object __instance, Guid __0, long __1, long __2, int __3, bool __result, long[] __state)
    {
        if (__state != null) ShopLedger(__instance, __state, __0, __result ? "reserve" : "no_reserve", ",\"txn\":" + Num(__1)
            + ",\"targetId\":" + Num(__2) + ",\"cost\":" + Num(__3));
    }

    public static void ShopSettle(object __instance, Guid __0, long __1, long __2, bool __3, long[] __state)
    {
        if (__state != null) ShopLedger(__instance, __state, __0, __3 ? "commit" : "release",
            ",\"txn\":" + Num(__1) + ",\"token\":" + Num(__2));
    }

    // These two sweeps only observe the driver and game. In particular, they never arm
    // the Cleanse fault probe or hold a reply. Keep transport rows separate from effects.
    sealed class NpcCase
    {
        internal string name, step;
        internal int id, requests, lootRolls, endsAdmission;
        internal Guid run;
        internal uint applyingChestTxn;
        internal Chest observedChest;
        internal ShrineApplication application;
        internal readonly List<GlassProxy> glass = new List<GlassProxy>();
    }

    NpcCase npc;
    MemberInfo npcInstance;
    bool shrinePairReady, chestKeyReady;
    public static bool ShrinePairReady() { return active != null && active.shrinePairReady; }
    public static bool ChestKeyReady() { return active != null && active.chestKeyReady; }
    public static int ShrinePairRequests() { return ShrinePairReady() && active.npc != null ? active.npc.requests : -1; }
    public static int ChestKeyLootRolls() { return ChestKeyReady() && active.npc != null ? active.npc.lootRolls : -1; }

    Type InstallNpcWire()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Type driver = AccessTools.TypeByName("EtgLabDriver");
        if (mod == null || driver == null || (npcInstance = PluginInstance(mod)) == null)
            throw new MissingMemberException("Lab driver / multiplayer plugin");
        Patch(AccessTools.Method(driver, "EmitEvent", new[] { typeof(string), typeof(string) }), "NpcDriverEvent", null);
        Patch(AccessTools.Method(mod, "TrySendWorldPacketToPeer"), null, "NpcTrySend");
        return mod;
    }

    void InstallShrinePair()
    {
        Type mod = InstallNpcWire();
        if (role == "host")
        {
            Type ledger = AccessTools.TypeByName("EtgMultiplayer.ShrineUseLedger");
            Type request = AccessTools.TypeByName("EtgMultiplayer.ShrineUseRequest");
            if (ledger == null || request == null) throw new MissingMemberException("ShrineUseLedger");
            Patch(AccessTools.Method(ledger, "Decide", new[] { request, typeof(float) }), null, "PairLedger");
            Patch(AccessTools.Method(mod, "HandleShrineUsePacket"), "NpcReceive", null);
            Patch(AccessTools.Method(mod, "ApplyCompanionRecord"), null, "PairOrbital");
            Patch(AccessTools.Method(mod, "TryAcceptCompanionPacket"), null, "PairEndsAdmitted");
            Patch(AccessTools.Method(mod, "HandleCompanionEnds"), "PairEndsBefore", "PairEnds");
            Patch(AccessTools.Method(mod, "DestroyCompanionProxy"), null, "PairRetire");
        }
        else
        {
            Patch(AccessTools.Method(mod, "HandleShrineStatePacket"), "NpcReceive", null);
            Patch(AccessTools.Method(mod, "HandleShrineUseRelayPacket"), "NpcReceive", null);
        }
        Patch(AccessTools.Method(typeof(ShrineCost), "ApplyCost", new[] { typeof(PlayerController) }),
            "PairNativeBefore", "PairNativeAfter");
        Patch(AccessTools.Method(typeof(ShrineBenefit), "ApplyBenefit", new[] { typeof(PlayerController) }),
            "PairNativeBefore", "PairNativeAfter");
        Type transactions = mod.Assembly.GetType("EtgMultiplayer.ShrineTransactionCoordinator", true);
        Patch(AccessTools.Method(transactions, "EndShrineNative"), null, "PairNativeEnd");
        shrinePairReady = true;
        Add("shrine_pair_sweep_probe_ready", "{\"ok\":true}");
    }

    void InstallChestKey()
    {
        Type mod = InstallNpcWire();
        Patch(AccessTools.Method(mod, "SendWorldPacket"), null, "ChestSend");
        Patch(AccessTools.Method(mod, "EnvironmentId"), null, "ChestIdentity");
        if (role == "host")
        {
            Type ledger = AccessTools.TypeByName("EtgMultiplayer.SharedKeyLedger");
            if (ledger == null) throw new MissingMemberException("SharedKeyLedger");
            Patch(AccessTools.Method(mod, "BroadcastWorldPacket"), null, "ChestBroadcast");
            Patch(AccessTools.Method(mod, "HandleEnvironmentRequest"), "NpcReceive", null);
            Patch(AccessTools.Method(mod, "ApplyEnvironmentRequest"), "ChestApplyBefore", "ChestApplyAfter");
            Patch(AccessTools.Method(ledger, "CommitReservation"), "ChestCommitBefore", "ChestCommitAfter");
        }
        else
        {
            Patch(AccessTools.Method(mod, "HandleEnvironmentState"), "NpcReceive", null);
            Patch(AccessTools.Method(mod, "HandleEnvironmentAck"), "NpcReceive", null);
            Patch(AccessTools.Method(mod, "TryHandleSharedKeyPacketFromHost"), null, "ChestSnapshotReceived");
        }
        Patch(AccessTools.Method(typeof(Chest), "Open", new[] { typeof(PlayerController) }), null, "ChestNativeOpen");
        Patch(AccessTools.Method(typeof(Chest), "DetermineContents"), null, "ChestLoot");
        chestKeyReady = true;
        Add("chest_key_sweep_probe_ready", "{\"ok\":true}");
    }

    public static void NpcDriverEvent(string __0, string __1)
    {
        var p = active;
        if (p == null || !(p.shrinePairReady || p.chestKeyReady)) return;
        try
        {
            // EmitEvent flushes the probe before writing the driver's next boundary.
            if (p.npc != null && p.npc.glass.Count != 0) p.PollGlass();
            if (__0 == "case_begin")
                p.npc = new NpcCase { name = ParseJsonString(__1, "\"caseId\":") };
            if (p.npc == null) return;
            if (__0 == "case_end" || __0 == "chest_terminal") p.npc = null;
            else if (__0 == "chest_fixture" && p.chestKeyReady)
            {
                p.npc.run = new Guid(ParseJsonString(__1, "\"runId\":"));
                p.npc.id = ParseJsonInt(__1, "\"envId\":");
            }
            else if (__0 == "shrine_fixture" && p.shrinePairReady)
                p.npc.id = ParseJsonInt(__1, "\"shrineId\":");
            else if (__0 == "shrine_attempt" && ParseJsonInt(__1, "\"pendingTxn\":") == 0)
                p.npc.step = ParseJsonString(__1, "\"step\":");
        }
        catch (Exception e) { p.Warn(p.chestKeyReady ? "chest_fixture" : "shrine_fixture", e); }
    }

    string NpcIdentity(int worldFloor)
    {
        return "{\"caseId\":" + Quote(npc.name) + ",\"floor\":" + Num(worldFloor)
            + (chestKeyReady ? ",\"envId\":" : ",\"shrineId\":") + Num(npc.id);
    }

    int NpcFloor(object mod)
    { return (int)PickupField(mod, role == "host" ? "hostFloorCounter" : "myFloor"); }

    public static void NpcTrySend(object __instance, byte[] __0, object __result, bool __runOriginal)
    {
        if (!__runOriginal || active == null || active.npc == null || __result == null || __0 == null || __0.Length < 8) return;
        byte code = __0[4];
        if (code != 0x96 && code != 0x97 && code != 0x7D && code != 0x85 && code != 0xA1) return;
        string result = __result.ToString();
        if (result == "Sent" || result == "BufferConsumed") active.NpcPacket(__instance, __0, "send");
    }

    public static void NpcReceive(object __instance, byte[] __0)
    {
        if (active != null) active.NpcPacket(__instance, __0, "recv");
    }

    // "send" is the product send/queue path, "recv" is handler dispatch, not settlement.
    void NpcPacket(object mod, byte[] b, string direction)
    {
        if (npc == null || npc.id <= 0 || b == null || b.Length < 8) return;
        try
        {
            int code = b[4];
            if (shrinePairReady)
            {
                bool use = code == 0x96;
                if (!(use && b.Length == 32 || code == 0x97 && b.Length == 31)
                    || BitConverter.ToInt32(b, 8) != npc.id) return;
                int slot = b[use ? 5 : 17];
                uint binding = BitConverter.ToUInt32(b, use ? 28 : 18);
                uint txn = BitConverter.ToUInt32(b, use ? 12 : 13);
                uint value = use ? BitConverter.ToUInt32(b, 24) : b[12];
                if (use && value == 1 && direction == "send" && role == "client") npc.requests++;
                // A host use has no uplink. A spent-state repeat is not a new transaction.
                string type = txn == UInt32.MaxValue ? "shrine_repeat_packet"
                    : slot == 0 ? "shrine_host_packet" : "shrine_packet";
                Add(type, PairIdentity(NpcFloor(mod), slot, binding, txn)
                    + ",\"code\":" + Num(code) + ",\"bytes\":" + Num(b.Length) + ",\"direction\":" + Quote(direction)
                    + ",\"flags\":" + Num(b[6]) + (use ? ",\"mode\":" + Num(value)
                        : ",\"verdict\":" + Num(value) + ",\"spent\":" + Yes((b[6] & 0x80) != 0)) + "}");
                return;
            }
            if (code == 0xA1) { ChestSnapshot(mod, b, 0, b.Length, direction); return; }
            if (b.Length != 40 || (code != 0x7D && code != 0x85)
                || BitConverter.ToInt32(b, code == 0x85 ? 12 : 8) != npc.id) return;
            string payload = NpcIdentity(NpcFloor(mod)) + ",\"code\":" + Num(code) + ",\"direction\":" + Quote(direction);
            if (code == 0x85)
                Add("chest_packet", payload + ",\"status\":" + Num(b[6]) + ",\"txn\":" + Num(BitConverter.ToUInt32(b, 8))
                    + ",\"reason\":" + Num(b[20]) + ",\"resolvedId\":" + Num(BitConverter.ToInt32(b, 21)) + "}");
            else if (b[25] == 5 && (b[24] == 4 || b[24] == 3))
            {
                uint serial = BitConverter.ToUInt32(b, 12);
                string fields = b[24] == 3 ? ",\"revision\":" + Num(serial)
                    : ",\"txn\":" + Num(serial) + ",\"slot\":" + Num(b[5]) + ",\"paidKey\":" + Yes(b[6] != 0)
                        + ",\"binding\":" + Num((uint)PickupField(mod, role == "host" ? "currentEnvelopeBinding" : "localOriginBinding"));
                Add("chest_packet", payload + ",\"kind\":5,\"status\":" + Num(b[24]) + fields + "}");
            }
        }
        catch (Exception e) { Warn(chestKeyReady ? "chest_packet" : "shrine_packet", e); }
    }

    string PairIdentity(int worldFloor, int slot, uint binding, uint txn)
    {
        return NpcIdentity(worldFloor) + ",\"slot\":" + Num(slot) + ",\"binding\":" + Num(binding)
            + ",\"txn\":" + Num(txn);
    }

    // The two-argument overload is the common decision point for local and remote uses,
    // including duplicate requests, denied retries and host-only reservations.
    public static void PairLedger(object __instance, object __0, object __result, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.id <= 0) return;
        try
        {
            object mod = Read(p.npcInstance, null);
            int id = (int)PickupField(__0, "shrineId");
            if (id != p.npc.id || !ReferenceEquals(__instance, PickupField(mod, "shrineLedger"))) return;
            int uses;
            ((Dictionary<int, int>)PickupField(__instance, "uses")).TryGetValue(id, out uses);
            p.Add("shrine_ledger", p.PairIdentity(p.NpcFloor(mod), (int)PickupField(__0, "requesterSlot"),
                (uint)PickupField(__0, "requesterBinding"), (uint)PickupField(__0, "txn"))
                + ",\"requestKind\":" + Num(Convert.ToInt32(PickupField(__0, "kind")))
                + ",\"verdict\":" + Num(Convert.ToInt32(PickupField(__result, "verdict")))
                + ",\"flags\":" + Num((byte)PickupField(__result, "stateFlags"))
                + ",\"duplicate\":" + Yes((bool)PickupField(__result, "duplicate"))
                + ",\"uses\":" + Num(uses) + ",\"grants\":" + Num((long)PickupField(__instance, "Grants"))
                + ",\"reserved\":" + Yes(((IDictionary)PickupField(__instance, "reservations")).Contains(id))
                + ",\"spent\":" + Yes(((HashSet<int>)PickupField(__instance, "spent")).Contains(id)) + "}");
        }
        catch (Exception e) { p.Warn("shrine_ledger", e); }
    }

    sealed class ShrineApplication
    {
        internal object invocation;
        internal string identity;
        internal int modifiers, stones, calls;
    }

    static int GlassCount(PlayerController player)
    { return player.passiveItems.Count(x => x != null && x.PickupObjectId == 565); }

    public static void PairNativeBefore(PlayerController __0, out int[] __state)
    {
        __state = null;
        var p = active;
        if (p == null || p.npc == null || p.npc.id <= 0 || __0 == null) return;
        try
        {
            object mod = Read(p.npcInstance, null);
            object invocation = PickupField(mod, "shrineNativeInvocation");
            if (invocation == null || !ReferenceEquals(PickupField(invocation, "player"), __0)) return;
            if (p.npc.application == null || !ReferenceEquals(p.npc.application.invocation, invocation))
            {
                object lease = PickupField(invocation, "lease");
                object transaction = PickupField(invocation, "transaction");
                object request = transaction == null ? null : PickupField(transaction, "request");
                // A deferred client invocation carries its exact pending lease, not a host transaction.
                if (request == null)
                    foreach (object pending in ((IDictionary)PickupField(mod, "pendingShrineUses")).Values)
                        if (ReferenceEquals(PickupField(pending, "lease"), lease)
                            && ReferenceEquals(PickupField(pending, "shrine"), PickupField(invocation, "shrine")))
                        { request = pending; break; }
                if (request == null || (int)PickupField(request, "shrineId") != p.npc.id) return;
                p.npc.application = new ShrineApplication { invocation = invocation,
                    identity = p.PairIdentity((int)PickupField(lease, "floor"), (int)PickupField(lease, "localSlot"),
                        (uint)PickupField(lease, "localBinding"), (uint)PickupField(request, "txn"))
                        + ",\"step\":" + Quote(p.npc.step) };
            }
            __state = new[] { __0.carriedConsumables.Currency, __0.ownerlessStatModifiers.Count, GlassCount(__0) };
        }
        catch (Exception e) { p.Warn("shrine_native_before", e); }
    }

    public static void PairNativeAfter(object __instance, PlayerController __0, int[] __state, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || __state == null || p == null || p.npc == null || p.npc.application == null) return;
        try
        {
            ShrineApplication a = p.npc.application;
            ShrineCost cost = __instance as ShrineCost;
            if (cost != null)
            {
                int delta = __0.carriedConsumables.Currency - __state[0];
                if (delta != 0) p.Add("shrine_effect", a.identity + ",\"effect\":\"cost\",\"walletDelta\":" + Num(delta)
                    + ",\"costType\":" + Quote(cost.costType.ToString()) + ",\"amount\":" + Num(cost.cost) + "}");
            }
            else
            {
                a.modifiers += __0.ownerlessStatModifiers.Count - __state[1];
                a.stones += GlassCount(__0) - __state[2];
                a.calls++;
            }
        }
        catch (Exception e) { p.Warn("shrine_native_after", e); }
    }

    // One invocation can execute several SPECIFIC_ITEM benefits. Report their measured
    // deltas together, never infer a reward from a Reserved or Granted packet.
    public static void PairNativeEnd(object __1)
    {
        var p = active;
        if (p == null || p.npc == null) return;
        ShrineApplication a = p.npc.application;
        if (a == null || !ReferenceEquals(a.invocation, __1)) return;
        p.npc.application = null;
        if (a.modifiers != 0 || a.stones != 0)
            p.Add("shrine_effect", a.identity + ",\"effect\":\"benefit\",\"calls\":" + Num(a.calls)
                + ",\"modifierDelta\":" + Num(a.modifiers) + ",\"item565Delta\":" + Num(a.stones) + "}");
    }

    sealed class GlassProxy
    {
        internal int slot, worldFloor, instanceId;
        internal uint binding, key, sequence;
        internal object proxy;
        internal GameObject view;
        internal string reason;
        internal bool retiring, destroyed;
        internal int retiredByEnds; // Local admission number, never the reusable wire sequence.
    }

    void GlassEvent(GlassProxy w, string phase, int code, uint seq, int wireItemId = 0, bool endsAccepted = false)
    {
        Add("shrine_orbital", NpcIdentity(w.worldFloor) + ",\"ownerSlot\":" + Num(w.slot)
            + ",\"binding\":" + Num(w.binding) + ",\"key\":" + Num(w.key) + ",\"phase\":" + Quote(phase)
            + ",\"kind\":2,\"itemId\":565,\"wireSeq\":" + Num(seq)
            + (code == 0 ? "" : ",\"code\":" + Num(code))
            + (code == 0x9E ? ",\"wireItemId\":" + Num(wireItemId) : "")
            + (code == 0x9F ? ",\"endsAccepted\":" + Yes(endsAccepted) : "")
            + (w.instanceId == 0 ? "" : ",\"instanceId\":" + Num(w.instanceId))
            + (w.reason == null && phase != "destroyed" ? "" : ",\"reason\":" + Quote(w.reason)) + "}");
    }

    public static void PairOrbital(object __instance, int __0, uint __1, byte __2, byte __3,
        byte[] __7, int __8, int __9, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.id <= 0 || p.npc.name != "glass_case"
            || __3 != 2 || __7 == null || __7.Length < 26 || __7[4] != 0x9E) return;
        try
        {
            var map = ((IDictionary)PickupField(__instance, "companionProxies"))[__0] as IDictionary;
            object proxy = map == null ? null : map[__1];
            uint seq = BitConverter.ToUInt32(__7, 8), binding = BitConverter.ToUInt32(__7, 16);
            int floor = BitConverter.ToInt32(__7, 12);
            if (proxy == null || (uint)PickupField(proxy, "lastStateSequence") != seq
                || (byte)PickupField(proxy, "kind") != 2 || !(bool)PickupField(proxy, "hasDefinition")
                || (int)PickupField(proxy, "itemId") != 565) return;
            GlassProxy w = p.npc.glass.Find(x => x.slot == __0 && x.binding == binding && x.worldFloor == floor
                && x.key == __1 && ReferenceEquals(x.proxy, proxy) && !x.retiring);
            if (w == null)
            {
                w = new GlassProxy { worldFloor = floor, slot = __0, binding = binding, key = __1, proxy = proxy };
                p.npc.glass.Add(w);
            }
            w.sequence = seq;
            if ((__2 & 1) != 0 && __9 >= 4 && __8 >= 26 && __8 <= __7.Length - __9)
                p.GlassEvent(w, "definition", 0x9E, seq, BitConverter.ToInt32(__7, __8));
            GameObject view = PickupField(proxy, "go") as GameObject;
            if (view == null || w.instanceId != 0) return;
            w.view = view;
            w.instanceId = view.GetInstanceID();
            p.GlassEvent(w, "created", 0, seq);
        }
        catch (Exception e) { p.Warn("companion_glass", e); }
    }

    // Packet admission precedes cursor.Accept(key). Only report after the key loop.
    public static void PairEndsBefore(out int __state)
    {
        var p = active;
        __state = p == null || p.npc == null ? 0 : p.npc.endsAdmission;
    }

    public static void PairEndsAdmitted(byte[] __0, bool __result, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || !__result || p == null || p.npc == null || p.npc.glass.Count == 0
            || __0 == null || __0.Length < 20 || __0[4] != 0x9F || __0.Length != 20 + 4 * __0[6]) return;
        p.npc.endsAdmission++;
    }

    public static void PairEnds(byte[] __0, int __state, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.endsAdmission == __state) return;
        uint seq = BitConverter.ToUInt32(__0, 8), binding = BitConverter.ToUInt32(__0, 16);
        int floor = BitConverter.ToInt32(__0, 12);
        for (int at = 20; at < __0.Length; at += 4)
        {
            uint key = BitConverter.ToUInt32(__0, at);
            GlassProxy w = p.npc.glass.FindLast(x => x.slot == __0[5] && x.binding == binding
                && x.worldFloor == floor && x.key == key);
            if (w == null) continue;
            bool accepted = w.retiredByEnds == p.npc.endsAdmission;
            w.retiredByEnds = 0; // A duplicate key in this packet cannot retire the same proxy twice.
            p.GlassEvent(w, "ends", 0x9F, seq, endsAccepted: accepted);
        }
    }

    public static void PairRetire(object __2, string __3, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.glass.Count == 0) return;
        foreach (GlassProxy w in p.npc.glass)
            if (!w.retiring && ReferenceEquals(w.proxy, __2))
            {
                w.retiring = true;
                w.reason = __3;
                if (__3 == "owner said gone") w.retiredByEnds = p.npc.endsAdmission;
            }
    }

    void PollGlass()
    {
        foreach (GlassProxy w in npc.glass)
        {
            if (!w.retiring || w.destroyed || w.instanceId == 0 || w.view != null) continue;
            w.destroyed = true; // Unity's deferred Destroy has now completed on this same object.
            GlassEvent(w, "destroyed", 0, w.sequence);
        }
    }

    public static void ChestSend(object __instance, byte[] __0, bool __runOriginal)
    { if (__runOriginal && active != null) active.NpcPacket(__instance, __0, "send"); }

    public static void ChestBroadcast(object __instance, byte[] __0, bool __result, bool __runOriginal)
    { if (__result) ChestSend(__instance, __0, __runOriginal); }

    public static void ChestSnapshotReceived(object __instance, byte[] __0, int __1, int __2, bool __result, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || !__result || p == null || p.npc == null || p.npc.id <= 0) return;
        try { p.ChestSnapshot(__instance, __0, __1, __2, "recv"); }
        catch (Exception e) { p.Warn("shared_key_snapshot", e); }
    }

    // 0xA1 is shared with door locks. A snapshot has no chest id or chest txn;
    // envId is a fixture association only, after matching the actual run and floor.
    void ChestSnapshot(object mod, byte[] b, int at, int length, string direction)
    {
        if (b == null || length != 104 || at < 0 || at > b.Length - length
            || b[at + 4] != 0xA1 || b[at + 5] != (byte)'K' || b[at + 6] != 8) return;
        byte[] bytes = new byte[16];
        Array.Copy(b, at + 8, bytes, 0, bytes.Length);
        Guid run = new Guid(bytes);
        int worldFloor = BitConverter.ToInt32(b, at + 24);
        if (run == Guid.Empty || run != npc.run || run != (Guid)PickupField(mod, "sharedKeyRun")
            || worldFloor != NpcFloor(mod) || worldFloor != (int)PickupField(mod, "sharedKeyFloor")) return;
        Add("chest_packet", NpcIdentity(worldFloor) + ",\"code\":161,\"direction\":" + Quote(direction)
            + ",\"phase\":8,\"runId\":" + Quote(run.ToString("D"))
            + ",\"keyVersion\":" + Num(BitConverter.ToInt64(b, at + 60))
            + ",\"balance\":" + Num(BitConverter.ToInt32(b, at + 68)) + "}");
    }

    // This scope exists only during the actual synchronous host operation. The
    // environment transaction and shared-key transaction have independent counters.
    public static void ChestApplyBefore(byte[] __0, uint __2, out uint __state)
    {
        __state = 0;
        var p = active;
        if (p == null || p.npc == null) return;
        __state = p.npc.applyingChestTxn;
        p.npc.applyingChestTxn = __0 != null && __0.Length == 40 && __0[4] == 0x7D
            && __0[25] == 5 && __0[24] == 4 && BitConverter.ToInt32(__0, 8) == p.npc.id ? __2 : 0u;
    }

    public static void ChestApplyAfter(uint __state)
    { if (active != null && active.npc != null) active.npc.applyingChestTxn = __state; }

    public static void ChestCommitBefore(object __instance, out long[] __state)
    {
        __state = null;
        var p = active;
        if (p == null || p.npc == null || p.npc.applyingChestTxn == 0) return;
        try
        {
            if (ReferenceEquals(__instance, PickupField(Read(p.npcInstance, null), "sharedKeyLedger")))
                __state = new long[] { (long)PickupField(__instance, "Version"), (int)PickupField(__instance, "SharedKeyCount") };
        }
        catch (Exception e) { p.Warn("shared_key_before", e); }
    }

    public static void ChestCommitAfter(object __instance, object __result, long[] __state, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || __state == null || p == null || p.npc == null) return;
        try
        {
            long version = (long)PickupField(__result, "Version");
            if (version <= __state[0] || Convert.ToInt32(PickupField(__result, "Phase")) != 4
                || Convert.ToInt32(PickupField(__result, "Category")) != 2
                || (long)PickupField(__result, "TargetId") != ((2L << 32) | (uint)p.npc.id)
                || (Guid)PickupField(__instance, "RunId") != p.npc.run) return;
            p.Add("chest_effect", p.NpcIdentity((int)PickupField(__instance, "FloorGeneration"))
                + ",\"txn\":" + Num(p.npc.applyingChestTxn) + ",\"effect\":\"key_commit\""
                + ",\"keyTxn\":" + Num((long)PickupField(__result, "TxId"))
                + ",\"balanceBefore\":" + Num(__state[1]) + ",\"balanceAfter\":" + Num((int)PickupField(__result, "Balance"))
                + ",\"versionBefore\":" + Num(__state[0]) + ",\"versionAfter\":" + Num(version) + "}");
        }
        catch (Exception e) { p.Warn("shared_key_commit", e); }
    }

    // A newly spawned chest may not be frozen until the next scene index rebuild.
    // Observe the product's lookup; calling EnvironmentId ourselves would alter counters.
    public static void ChestIdentity(byte __0, object __1, int __result, bool __runOriginal)
    {
        var p = active;
        if (__runOriginal && __0 == 5 && __result > 0 && p != null && p.npc != null && __result == p.npc.id)
            p.npc.observedChest = __1 as Chest;
    }

    bool ObservedChest(Chest chest)
    {
        if (chest == null) return false;
        if (ReferenceEquals(chest, npc.observedChest)) return true;
        int id;
        var frozen = (Dictionary<int, int>)GateField(StateOwner(Read(npcInstance, null), "environmentState"), "chestFrozenIdByInstance");
        return frozen.TryGetValue(chest.GetInstanceID(), out id) && id == npc.id;
    }

    public static void ChestNativeOpen(Chest __instance, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.id <= 0) return;
        try
        {
            if (p.ObservedChest(__instance) && (__instance.IsOpen || __instance.pickedUp))
                p.Add("chest_effect", p.NpcIdentity(p.NpcFloor(Read(p.npcInstance, null)))
                    + ",\"txn\":" + Num(p.npc.applyingChestTxn) + ",\"effect\":\"native_open\"}");
        }
        catch (Exception e) { p.Warn("chest_native_open", e); }
    }

    public static void ChestLoot(Chest __instance, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || p.npc == null || p.npc.id <= 0) return;
        try { if (p.ObservedChest(__instance)) p.npc.lootRolls++; }
        catch (Exception e) { p.Warn("chest_loot", e); }
    }

    sealed class Clone820Witness
    {
        internal int slot, objectId;
        internal uint floor, binding, key, sequence;
        internal GameObject view;
        internal string reason;
    }

    string clone820Actor;
    MethodInfo clone820Record;
    bool clone820Ready;
    int clone820Created, clone820Destroyed;
    float clone820LastRecord;
    readonly Dictionary<object, Clone820Witness> clone820Proxies = new Dictionary<object, Clone820Witness>();
    readonly List<Clone820Witness> clone820Retiring = new List<Clone820Witness>();

    void InstallClone820()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Type wire = AccessTools.TypeByName("EtgMultiplayer.CompanionsWire");
        if (mod == null || wire == null || AccessTools.Field(wire, "KindClone") == null)
            throw new MissingMemberException("Candidate does not expose companion kind 5");
        clone820Record = AccessTools.Method(wire, "TryReadRecord");
        if (clone820Record == null) throw new MissingMethodException("CompanionsWire.TryReadRecord");
        Patch(AccessTools.Method(mod, "ApplyCompanionRecord"), null, "Clone820Receive");
        Patch(AccessTools.Method(mod, "DriveClone820"), null, "Clone820Drive");
        Patch(AccessTools.Method(mod, "DestroyCompanionProxy"), null, "Clone820Retire");
        Patch(AccessTools.Method(mod, role == "host" ? "BroadcastWorldPacket" : "SendWorldPacket"),
            null, role == "host" ? "Clone820HostSend" : "Clone820ClientSend");
        clone820Ready = true;
    }

    public static void Clone820Begin(string actor)
    {
        var p = active;
        if (p == null || (actor != "host" && actor != "client")) return;
        p.clone820Actor = actor;
        p.clone820Created = p.clone820Destroyed = 0;
        p.clone820LastRecord = Time.unscaledTime;
        p.clone820Proxies.Clear();
        p.clone820Retiring.Clear();
        p.Add("clone820_probe", "{\"caseId\":\"active_820\",\"ready\":" + (p.clone820Ready ? "true" : "false")
            + ",\"actorRole\":" + Quote(actor) + "}");
    }

    // Poll through deferred Unity Destroy; inactivity alone cannot prove retirement.
    public static bool Clone820Settled()
    {
        var p = active;
        if (p == null || !p.clone820Ready || p.clone820Actor == null) return false;
        p.Clone820Poll();
        if (Time.unscaledTime - p.clone820LastRecord < 2f) return false;
        return p.role == p.clone820Actor || (p.clone820Created > 0
            && p.clone820Created == p.clone820Destroyed && p.clone820Retiring.Count == 0
            && !p.clone820Proxies.Values.Any(w => w.view != null));
    }

    public static bool Clone820End()
    {
        var p = active;
        if (p == null || p.clone820Actor == null) return false;
        p.Clone820Poll();
        bool missing = p.clone820Proxies.Values.Any(w => w.view != null) || p.clone820Retiring.Count != 0;
        bool settled = Clone820Settled();
        p.Add("clone820_boundary", "{\"caseId\":\"active_820\",\"unretired\":" + (missing ? "true" : "false")
            + ",\"settled\":" + (settled ? "true" : "false") + ",\"created\":" + Num(p.clone820Created)
            + ",\"destroyed\":" + Num(p.clone820Destroyed) + ",\"pendingDestroy\":" + Num(p.clone820Retiring.Count)
            + ",\"quietMs\":" + Num((long)((Time.unscaledTime - p.clone820LastRecord) * 1000f)) + "}");
        p.clone820Actor = null;
        p.clone820Proxies.Clear();
        p.clone820Retiring.Clear();
        return !missing && settled;
    }

    void Clone820Poll()
    {
        for (int i = clone820Retiring.Count - 1; i >= 0; --i)
        {
            Clone820Witness w = clone820Retiring[i];
            if (w.view != null) continue; // Native Unity Object.Destroy must have actually completed.
            Clone820Log("destroyed", w);
            clone820Retiring.RemoveAt(i);
        }
    }

    void Clone820Log(string phase, Clone820Witness w)
    {
        if (phase == "recv" || phase == "send") clone820LastRecord = Time.unscaledTime;
        if (phase == "created") clone820Created++;
        if (phase == "destroyed") clone820Destroyed++;
        Add("clone820", "{\"caseId\":\"active_820\",\"phase\":" + Quote(phase) + ",\"kind\":5,\"slot\":" + Num(w.slot)
            + ",\"floor\":" + Num(w.floor) + ",\"binding\":" + Num(w.binding) + ",\"key\":" + Num(w.key)
            + ",\"wireSeq\":" + Num(w.sequence) + ",\"objectId\":" + Num(w.objectId)
            + ",\"reason\":" + Quote(w.reason) + "}");
    }

    static Clone820Witness Clone820Wire(byte[] packet, uint key)
    {
        return new Clone820Witness { slot = packet[5], key = key, floor = BitConverter.ToUInt32(packet, 12),
            binding = BitConverter.ToUInt32(packet, 16), sequence = BitConverter.ToUInt32(packet, 8) };
    }

    public static void Clone820HostSend(byte[] __0, bool __result)
    { if (__result) Clone820Send(__0); }

    public static void Clone820ClientSend(byte[] __0)
    { Clone820Send(__0); }

    static void Clone820Send(byte[] packet)
    {
        var p = active;
        if (p == null || !p.clone820Ready || p.role != p.clone820Actor || packet == null
            || packet.Length < 26 || packet[4] != 0x9e || (p.role == "host" ? packet[5] != 0 : packet[5] == 0)) return;
        try
        {
            int at = 26;
            var found = new List<Clone820Witness>();
            object[] args = { packet, 0, 0, (byte)0, (byte)0, 0, 0, 0, 0, 0, 0 };
            for (int n = 0; n < packet[6]; ++n)
            {
                args[1] = at;
                if (!Equals(p.clone820Record.Invoke(null, args), true)) return;
                at = (int)args[10];
                if ((byte)args[4] == 5)
                    found.Add(Clone820Wire(packet, unchecked((uint)(int)args[2])));
            }
            if (at != packet.Length) return;
            foreach (Clone820Witness w in found) p.Clone820Log("send", w);
        }
        catch (Exception e) { p.Warn("clone820_send", e); }
    }

    public static void Clone820Receive(object __instance, int __0, uint __1, byte __3, byte[] __7, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.clone820Ready || p.clone820Actor == null || p.role == p.clone820Actor
            || !__runOriginal || __3 != 5 || __7 == null || __7.Length < 26
            || (p.clone820Actor == "host" ? __0 != 0 : __0 == 0)) return;
        try
        {
            var map = ((IDictionary)PickupField(__instance, "companionProxies"))[__0] as IDictionary;
            object proxy = map == null ? null : map[__1];
            if (proxy == null || (byte)PickupField(proxy, "kind") != 5
                || (uint)PickupField(proxy, "lastStateSequence") != BitConverter.ToUInt32(__7, 8)) return;
            Clone820Witness w = Clone820Wire(__7, __1), prior;
            if (p.clone820Proxies.TryGetValue(proxy, out prior))
            {
                if (prior.binding != w.binding || prior.floor != w.floor || prior.slot != w.slot || prior.key != w.key)
                { p.Warn("clone820_binding", new InvalidDataException("Companion identity changed")); return; }
                prior.sequence = w.sequence;
            }
            else p.clone820Proxies.Add(proxy, w);
            p.Clone820Log("recv", w);
        }
        catch (Exception e) { p.Warn("clone820_recv", e); }
    }

    public static void Clone820Drive(object __0)
    {
        var p = active;
        Clone820Witness w;
        if (p == null || p.clone820Actor == null || __0 == null || !p.clone820Proxies.TryGetValue(__0, out w)
            || w.view != null) return;
        try
        {
            var view = PickupField(__0, "go") as GameObject;
            var sprite = PickupField(__0, "sprite") as tk2dBaseSprite;
            if (view == null || !view.activeInHierarchy || sprite == null || sprite.renderer == null
                || !sprite.renderer.enabled) return;
            w.view = view;
            w.objectId = view.GetInstanceID();
            p.Clone820Log("created", w);
        }
        catch (Exception e) { p.Warn("clone820_create", e); }
    }

    public static void Clone820Retire(object __2, string __3)
    {
        var p = active;
        Clone820Witness w;
        if (p == null || p.clone820Actor == null || __2 == null || !p.clone820Proxies.TryGetValue(__2, out w)) return;
        p.clone820Proxies.Remove(__2);
        if (w.objectId == 0) return;
        w.reason = __3;
        p.clone820Retiring.Add(w);
        p.Clone820Poll();
    }

    // Read-only witnesses, armed by the paired lab driver after its role/save barriers.
    sealed class ShrineSaleTrace
    {
        internal int shrine, slot, operation, net, costs, sales, spawns, spawnAmount, uses;
        internal uint binding, txn;
        internal Guid owner;
        internal int outcomeSends, ledgerReplays, suppressedGrants, viewId;
        internal PickupObject saleView;
        internal float grantHoldUntil;
        internal bool granted, beginAck, removeAck, removed, dropReceipt, receivingDrop;
        internal Vector2 seller;
        internal readonly HashSet<uint> coins = new HashSet<uint>();
    }

    ShrineSaleTrace shrineSale;
    bool shrineSaleReady;
    public static bool SSReady() { return active != null && active.shrineSaleReady; }
    public static void SSArm(int shrine, int slot, uint binding, Guid owner, int operation, Vector2 seller)
    {
        if (!SSReady()) throw new InvalidOperationException("Shrine/sale probe unavailable");
        active.shrineSale = new ShrineSaleTrace { shrine = shrine, slot = slot, binding = binding,
            operation = operation, seller = seller, owner = owner };
    }
    public static void SSDisarm() { if (active != null) active.shrineSale = null; }
    public static long[] SSSnapshot()
    {
        ShrineSaleTrace t = SSActive();
        if (t == null) throw new InvalidOperationException("Shrine/sale probe not armed");
        return new long[] { t.txn,t.uses,t.granted ? 1 : 0,t.costs,t.net,
            t.beginAck ? 1 : 0,t.removeAck ? 1 : 0,t.removed ? 1 : 0,
            t.dropReceipt ? 1 : 0,t.sales,t.spawns,t.spawnAmount,t.outcomeSends,t.ledgerReplays,t.suppressedGrants };
    }
    static ShrineSaleTrace SSActive() { return active == null ? null : active.shrineSale; }

    void InstallShrineSale()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (mod == null) throw new MissingMemberException("EtgMultiplayerPlugin");
        Patch(AccessTools.Method(mod, "TrySendWorldPacketToPeer"), null, "SSTrySend");
        Type claims = mod.Assembly.GetType("EtgMultiplayer.CurrencyClaimCoordinator", true);
        Patch(AccessTools.Method(claims, "ApplyIncomeCommit"), "SSCreditBefore", "SSCreditAfter");
        if (role == "host")
        {
            Patch(AccessTools.Method(mod, "HandleShrineUsePacket"), "SSUseBefore", "SSUseAfter");
            Patch(AccessTools.Method(mod, "DecideShrineUse"), "SSDecideBefore", "SSDecideAfter");
            Patch(AccessTools.Method(mod, "HandlePickupDrop"), "SSDropBefore", "SSDropAfter");
            Patch(AccessTools.Method(mod, "SendPickupDropReceipt"), null, "SSDropReceipt");
            Patch(AccessTools.Method(mod, "BroadcastWorldPacket"), null, "SSBroadcast");
            Patch(AccessTools.Method(mod, "SendRunPacket"), null, "SSSend");
            Patch(AccessTools.Method(mod, "HandleSellControl"), null, "SSReceivedAck");
            Patch(AccessTools.Method(mod, "HandlePickupAck"), null, "SSReceivedAck");
            Type presentation = mod.Assembly.GetType("EtgMultiplayer.WorldCoinPresentation", true);
            Patch(AccessTools.Method(presentation, "RegisterHostWorldCoin"), null, "SSRegisterCoin");
            Patch(AccessTools.Method(typeof(LootEngine), "SpawnCurrency",
                new Type[] { typeof(Vector2), typeof(int), typeof(bool) }), "SSSpawnBefore", "SSSpawnAfter");
            Patch(AccessTools.Method(typeof(SellCellController), "AttemptSellItem",
                new Type[] { typeof(PickupObject) }), "SSSellBefore", "SSSellAfter");
        }
        else
        {
            Patch(AccessTools.Method(mod, "HandleShrineStatePacket"), "SSStateBefore", "SSStateAfter");
            Patch(AccessTools.Method(mod, "HandlePickupDropAck"), "SSClientReceiptBefore", "SSClientReceipt");
            Patch(AccessTools.Method(mod, "HandleSellPickup"), null, "SSReceive");
            Patch(AccessTools.Method(mod, "HandlePickupRemove"), null, "SSClientRemove");
            Patch(AccessTools.Method(typeof(ShrineCost), "ApplyCost",
                new Type[] { typeof(PlayerController) }), null, "SSCost");
        }
        shrineSaleReady = true;
        Add("shrine_sell_probe_ready", "{}");
    }

    public static void SSCost(ShrineCost __instance, PlayerController __0, bool __runOriginal)
    {
        ShrineSaleTrace t = SSActive();
        if (t != null && t.shrine > 0 && __runOriginal && __instance != null && __instance.cost == 5
            && __instance.costType == ShrineCost.CostType.MONEY_PER_CURSE && GameManager.HasInstance
            && __0 == GameManager.Instance.PrimaryPlayer) t.costs++;
    }

    static void SSLogPacket(int msg, string dir, int id, int kind, uint rev, uint bind, int op, bool sold,
        float scale, bool accepted = false)
    {
        active.Add("sale_packet", "{\"message\":" + Num(msg) + ",\"direction\":" + Quote(dir)
            + ",\"netId\":" + Num(id) + ",\"kind\":" + Num(kind) + ",\"revision\":" + Num(rev)
            + ",\"binding\":" + Num(bind) + ",\"operation\":" + Num(op) + ",\"sold\":" + (sold ? "true" : "false")
            + ",\"scale\":" + scale.ToString("R", CultureInfo.InvariantCulture)
            + ",\"accepted\":" + (accepted ? "true" : "false") + "}");
    }

    static void SSObserve(byte[] packet, string dir)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || packet == null || packet.Length < 24) return;
        int type = packet[4], id = BitConverter.ToInt32(packet, 8);
        if ((type == 0x96 || type == 0x97) && t.shrine > 0 && id == t.shrine)
        {
            bool use = type == 0x96;
            if (packet.Length < (use ? 32 : 31)) return;
            int slot = packet[use ? 5 : 17];
            uint txn = BitConverter.ToUInt32(packet, use ? 12 : 13);
            uint binding = BitConverter.ToUInt32(packet, use ? 28 : 18);
            if (slot != t.slot || binding != t.binding || txn == 0 || txn == UInt32.MaxValue) return;
            uint value = use ? BitConverter.ToUInt32(packet, 24) : packet[12];
            if (use && value == 1)
            {
                if (t.txn == 0) t.txn = txn;
                if (t.txn == txn) t.uses++;
            }
            if (use && value == 2 && txn == t.txn && dir == "send" && active.role == "client")
                t.outcomeSends++;
            if (!use && value == 0 && t.txn == txn) t.granted = true;
            active.Add(use ? "shrine_use" : "shrine_state", "{\"shrineId\":" + Num(id)
                + ",\"direction\":" + Quote(dir) + ",\"slot\":" + Num(slot) + ",\"binding\":" + Num(binding)
                + ",\"txn\":" + Num(txn) + (use ? ",\"mode\":" : ",\"verdict\":") + Num(value) + "}");
            return;
        }
        if (t.operation <= 0 || id <= 0) return;
        if (type == 0x5D && packet.Length >= 48)
        {
            if (active.role == "host" && !(t.receivingDrop || t.net == id)) return;
            if (active.role == "client" && t.net != 0 && t.net != id) return;
            byte[] owner = new byte[16];
            Array.Copy(packet, 24, owner, 0, owner.Length);
            if (new Guid(owner) != t.owner) return;
            int tail = 40 + BitConverter.ToUInt16(packet, 20);
            if (tail + 8 != packet.Length) return;
            float scale = BitConverter.ToSingle(packet, tail + 4);
            if (Single.IsNaN(scale) || Single.IsInfinity(scale) || scale < 0f || scale > 1f) return;
            SSLogPacket(type, dir, id, 0, BitConverter.ToUInt32(packet, tail), t.binding, t.operation, false, scale);
        }
        if (type == 0x53 && id == t.net && packet[23] == 1 && packet[22] == 255)
            SSLogPacket(type, dir, id, 0, 0, t.binding, t.operation, true, 0f);
    }

    public static void SSTrySend(byte[] __0, object __result)
    { if (__result != null && __result.ToString() == "Sent") SSObserve(__0, "send"); }
    public static void SSBroadcast(byte[] __0, bool __result)
    { if (__result) SSObserve(__0, "send"); }
    public static void SSSend(byte[] __0) { SSObserve(__0, "send"); }

    public static PickupObject SSSaleView() { return SSActive().saleView; }
    public static int SSSaleViewId() { return SSActive().viewId; }
    public static void SSReceive(object __instance, byte[] __0)
    {
        SSObserve(__0, "recv");
        ShrineSaleTrace t = SSActive();
        if (t == null || t.operation <= 0 || __0 == null || __0.Length < 48 || __0[4] != 0x5D) return;
        int id = BitConverter.ToInt32(__0, 8);
        if (id <= 0 || (t.net != 0 && t.net != id)) return;
        object entry = ((IDictionary)PickupField(__instance, "netPickupsById"))[id];
        PickupObject view = entry == null ? null : PickupField(entry, "pickup") as PickupObject;
        if (view == null || view.PickupObjectId != 51 || !view.IsBeingSold) return;
        t.saleView = view;
        t.viewId = id;
    }

    static bool SSShrineKey(ShrineSaleTrace t, byte[] data, bool use)
    {
        return t != null && t.shrine > 0 && data != null && data.Length == (use ? 32 : 31)
            && data[4] == (use ? 0x96 : 0x97)
            && data[use ? 5 : 17] == t.slot && BitConverter.ToInt32(data, 8) == t.shrine
            && BitConverter.ToUInt32(data, use ? 28 : 18) == t.binding;
    }

    static string SSShrineIdentity(ShrineSaleTrace t)
    {
        return "{\"shrineId\":" + Num(t.shrine) + ",\"slot\":" + Num(t.slot)
            + ",\"binding\":" + Num(t.binding) + ",\"txn\":" + Num(t.txn);
    }

    public static void SSUseBefore(object __instance, byte[] __0, out int __state)
    {
        ShrineSaleTrace t = SSActive();
        __state = SSShrineKey(t, __0, true)
            ? ((ICollection)PickupField(__instance, "pendingHostShrineUses")).Count : -1;
    }

    public static void SSUseAfter(object __instance, byte[] __0, int __state)
    {
        if (__state >= 0 && ((ICollection)PickupField(__instance, "pendingHostShrineUses")).Count == __state + 1)
            SSObserve(__0, "recv");
    }

    public static void SSDecideBefore(object __instance, object __0, out long __state)
    {
        __state = -1L;
        ShrineSaleTrace t = SSActive();
        if (t == null || t.shrine <= 0 || t.txn == 0 || __0 == null) return;
        byte[] data = PickupField(__0, "packet") as byte[];
        if (SSShrineKey(t, data, true) && BitConverter.ToUInt32(data, 12) == t.txn
            && BitConverter.ToUInt32(data, 24) == 2)
            __state = (long)PickupField(__instance, "shrineRequestsDuplicate");
    }

    public static void SSDecideAfter(object __instance, long __state, bool __runOriginal)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || __state < 0L || !__runOriginal
            || (long)PickupField(__instance, "shrineRequestsDuplicate") != __state + 1L) return;
        t.ledgerReplays++;
        active.Add("shrine_replay", SSShrineIdentity(t) + ",\"mode\":2,\"direction\":\"recv\",\"duplicate\":true}");
    }

    // Scenario-only fault: withhold the matching native terminal state just long enough for
    // the client's own retry loop to resend its outcome. Never construct or inject a packet.
    public static bool SSStateBefore(object __instance, byte[] __0, out object __state)
    {
        __state = null;
        ShrineSaleTrace t = SSActive();
        if (active == null || active.role != "client" || !SSShrineKey(t, __0, false)
            || t.txn == 0 || BitConverter.ToUInt32(__0, 13) != t.txn || __0[12] != 0
            || t.outcomeSends == 0) return true;
        object pending = ((IDictionary)PickupField(__instance, "pendingShrineUses"))[t.txn];
        if (pending == null || !(bool)PickupField(pending, "effectDone") || (bool)PickupField(pending, "cancelled")
            || (bool)PickupField(pending, "committed") || (int)PickupField(pending, "shrineId") != t.shrine)
            return true;
        // Product dispatch has already checked the session, floor, and transport handle.
        object host = ((IDictionary)PickupField(__instance, "remotePlayers"))[0];
        if (host == null || (uint)PickupField(host, "originBinding")
            != (uint)PickupField(__instance, "currentEnvelopeBinding")) return true;
        if (t.suppressedGrants == 0)
        {
            t.grantHoldUntil = Time.unscaledTime + 1.1f;
            t.suppressedGrants++;
            active.Add("shrine_ack_suppressed", SSShrineIdentity(t) + ",\"verdict\":0,\"direction\":\"recv\"}");
            return false;
        }
        if (t.outcomeSends < 2 && Time.unscaledTime < t.grantHoldUntil) return false;
        __state = pending;
        return true;
    }

    public static void SSStateAfter(byte[] __0, object __state, bool __runOriginal)
    {
        ShrineSaleTrace t = SSActive();
        if (!__runOriginal || !SSShrineKey(t, __0, false)) return;
        if (__0[12] == 0 && (__state == null || !(bool)PickupField(__state, "committed"))) return;
        SSObserve(__0, "recv");
    }

    public static void SSDropBefore(object __instance, byte[] __0)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || t.operation <= 0 || __0 == null || __0.Length < 40) return;
        t.receivingDrop = __0[4] == 0x50 && __0[22] == t.slot
            && BitConverter.ToInt32(__0, 8) == t.operation
            && (uint)PickupField(__instance, "currentEnvelopeBinding") == t.binding;
        if (t.receivingDrop) SSLogPacket(0x50, "recv", 0, 0, 0, t.binding, t.operation, false, 0f);
    }

    public static void SSDropAfter()
    { ShrineSaleTrace t = SSActive(); if (t != null) t.receivingDrop = false; }

    public static void SSDropReceipt(int __0, int __1, uint __3)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || !t.receivingDrop || __0 != t.operation || __1 <= 0 || __3 != t.binding) return;
        if (t.net != 0 && t.net != __1) { active.Warn("shrine_sell_drop", new InvalidOperationException("Drop rebound")); return; }
        t.net = __1; t.dropReceipt = true;
        SSLogPacket(0x56, "send", t.net, 0, 0, t.binding, t.operation, false, 0f);
    }

    public static void SSClientReceiptBefore(object __instance, byte[] __0, out bool __state)
    {
        ShrineSaleTrace t = SSActive();
        __state = t != null && t.operation > 0 && __0 != null && __0.Length >= 16
            && BitConverter.ToInt32(__0, 8) == t.operation
            && (uint)PickupField(__instance, "currentEnvelopeBinding") == t.binding
            && ((IDictionary)PickupField(__instance, "pendingDrops")).Contains(t.operation);
    }

    public static void SSClientReceipt(object __instance, byte[] __0, bool __state)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || !__state) return;
        int id = BitConverter.ToInt32(__0, 12);
        if (id <= 0 || ((IDictionary)PickupField(__instance, "pendingDrops")).Contains(t.operation)) return;
        if (t.net != 0 && t.net != id) { active.Warn("shrine_sell_drop", new InvalidOperationException("Receipt rebound")); return; }
        t.net = id; t.dropReceipt = true;
        SSLogPacket(0x56, "recv", id, 0, 0, t.binding, t.operation, false, 0f);
    }

    public static void SSClientRemove(object __instance, byte[] __0)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || t.net <= 0 || __0 == null || __0.Length < 24 || __0[23] != 1
            || BitConverter.ToInt32(__0, 8) != t.net || !((IDictionary)PickupField(__instance, "pickupOutcomes")).Contains(t.net)) return;
        t.removed = true;
        SSObserve(__0, "recv");
    }

    public static void SSReceivedAck(object __instance, byte[] __0)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || t.net <= 0 || __0 == null || __0.Length < 24 || BitConverter.ToInt32(__0, 8) != t.net
            || (uint)PickupField(__instance, "currentEnvelopeBinding") != t.binding) return;
        if (__0[4] == 0x64 && __0[6] == 1 && BitConverter.ToUInt32(__0, 12) == 1 && !t.beginAck)
        {
            object sale = ((IDictionary)PickupField(__instance, "sellPickupPresentations"))[t.net];
            if (sale == null || !((HashSet<uint>)PickupField(sale, "acknowledged")).Contains(t.binding)) return;
            t.beginAck = true;
            SSLogPacket(0x64, "recv", t.net, 1, 1, t.binding, t.operation, false, 0f, true);
        }
        if (__0[4] == 0x55 && !t.removeAck)
        {
            object outcome = ((IDictionary)PickupField(__instance, "pickupOutcomes"))[t.net];
            if (outcome == null || !((HashSet<Guid>)PickupField(outcome, "acknowledged")).Contains(t.owner)) return;
            t.removeAck = true;
            SSLogPacket(0x55, "recv", t.net, 0, 0, t.binding, t.operation, true, 0f, true);
        }
    }

    public static void SSSellBefore(SellCellController __instance, PickupObject __0, out bool __state)
    {
        ShrineSaleTrace t = SSActive();
        __state = false;
        if (t == null || t.operation <= 0 || __instance == null || __0 == null) return;
        try
        {
            Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            object manager = Read(PluginInstance(mod), null);
            if (manager == null) return;
            object entry = ((IDictionary)PickupField(manager, "netPickupsByObject"))[__0.GetInstanceID()];
            if (entry == null || (Guid)PickupField(entry, "owner") != t.owner) return;
            int net = (int)PickupField(entry, "netId");
            if (!(t.receivingDrop || t.net == net)) return;
            bool matched = ((Vector2)__instance.transform.position - t.seller).sqrMagnitude < 0.01f;
            bool intact = !(bool)PickupField(__instance, "m_isExploded");
            bool inside = __0.sprite != null && __instance.specRigidbody != null
                && __instance.specRigidbody.ContainsPoint(__0.sprite.WorldCenter, Int32.MaxValue, true);
            string gate = !matched ? "wrong_seller" : !intact ? "exploded" : !__0.CanBeSold ? "not_sellable"
                : __0.IsBeingSold ? "already_selling" : !inside ? "sprite_outside_trigger" : "eligible";
            Vector2 at = __0.sprite == null ? (Vector2)__0.transform.position : (Vector2)__0.sprite.WorldCenter;
            active.Add("sale_native_gate", "{\"caseId\":\"sellpit_case\",\"operation\":" + Num(t.operation)
                + ",\"binding\":" + Num(t.binding) + ",\"netId\":" + Num(net) + ",\"itemId\":" + Num(__0.PickupObjectId)
                + ",\"gate\":" + Quote(gate) + ",\"sellerObjectId\":" + Num(__instance.GetInstanceID())
                + ",\"itemObjectId\":" + Num(__0.GetInstanceID()) + ",\"x\":"
                + at.x.ToString("R", CultureInfo.InvariantCulture) + ",\"y\":" + at.y.ToString("R", CultureInfo.InvariantCulture) + "}");
            __state = matched && !__0.IsBeingSold;
        }
        catch (Exception e) { active.Warn("shrine_sell_native_gate", e); }
    }

    public static void SSSellAfter(PickupObject __0, bool __state, bool __runOriginal)
    {
        ShrineSaleTrace t = SSActive();
        if (t != null && __state && __runOriginal && __0 != null && __0.IsBeingSold) t.sales++;
    }

    [ThreadStatic] static int saleSpawnDepth;
    public static void SSSpawnBefore(Vector2 __0, int __1, bool __2, out bool __state)
    {
        ShrineSaleTrace t = SSActive();
        __state = t != null && t.net > 0 && t.sales == 1 && !__2 && (__0 - t.seller).sqrMagnitude < 16f;
        if (__state) { t.spawns++; t.spawnAmount += __1; saleSpawnDepth++; }
    }
    public static void SSSpawnAfter(bool __state) { if (__state) saleSpawnDepth--; }

    public static void SSRegisterCoin(object __0, CurrencyPickup __1)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || saleSpawnDepth == 0 || __1 == null || __1.IsMetaCurrency) return;
        try
        {
            object currency = PickupField(__0, "State");
            object entry = ((IDictionary)GateField(currency, "coinIdByObject"))[__1.GetInstanceID()];
            if (!(entry is uint) || !t.coins.Add((uint)entry)) return;
            active.Add("sale_coin", "{\"coinId\":" + Num((uint)entry) + ",\"value\":" + Num(__1.currencyValue) + "}");
        }
        catch (Exception e) { active.Warn("shrine_sell_coin", e); }
    }

    static long IncomeApplied(object port)
    {
        object progress = GateField(PickupField(port, "State"), "coinIncomeProgress");
        return (long)PickupField(progress, "IncomeAppliedDelta");
    }

    public static void SSCreditBefore(object __0, out long __state)
    {
        ShrineSaleTrace t = SSActive();
        __state = Int64.MinValue;
        if (t == null || t.operation <= 0) return;
        try { __state = IncomeApplied(__0); }
        catch (Exception e) { active.Warn("shrine_sell_credit_before", e); }
    }

    public static void SSCreditAfter(object __0, object __1, long __state, bool __runOriginal)
    {
        ShrineSaleTrace t = SSActive();
        if (t == null || __state == Int64.MinValue || !__runOriginal) return;
        try
        {
            uint coin = (uint)PickupField(__1, "CoinId");
            long delta = IncomeApplied(__0) - __state;
            if (coin == 0 || delta <= 0 || (active.role == "host" && !t.coins.Contains(coin))) return;
            active.Add("sale_credit", "{\"coinId\":" + Num(coin) + ",\"delta\":" + Num(delta) + "}");
        }
        catch (Exception e) { active.Warn("shrine_sell_credit_after", e); }
    }

    // The driver reads these witnesses; the probe never performs a pickup.
    readonly HashSet<int> pickupContacts = new HashSet<int>();
    readonly HashSet<int> pickupRemovals = new HashSet<int>();
    readonly Dictionary<int, int> pickupChildren = new Dictionary<int, int>();
    [ThreadStatic] static int materializingPickup;
    bool pickupReady;

    public static bool PickupReady() { return active != null && active.pickupReady; }
    public static bool PickupContactSeen(int objectId) { return active != null && active.pickupContacts.Contains(objectId); }
    public static bool PickupRemoveSeen(int netId) { return active != null && active.pickupRemovals.Contains(netId); }
    public static int PickupChildNetId(int objectId)
    {
        int netId;
        return active != null && active.pickupChildren.TryGetValue(objectId, out netId) ? netId : 0;
    }

    // #284: the passive may return without modifying a shot. Match the actual
    // change to this player's gun birth, never a different homing source or HP loss.
    sealed class HomingWatch
    {
        internal PlayerController player;
        internal Gun gun;
        internal HomingBulletsPassiveItem item;
        internal AIActor normal, hidden;
        internal Projectile pending, shot;
        internal HomingModifier modifier;
        internal int births, itemCalls, changes, id, modifierId, gathers, moves, first, hiddenQueued, unexpected;
        internal float beforeRadius, chanceScalar;
        internal bool owner, ended, hit, nearer, sawNormal, valid = true;

        internal bool Retired { get { return ended && (shot == null || !shot.gameObject.activeInHierarchy); } }

        internal void Trace(string stage, Projectile s, string extra)
        {
            active.Add("reg4_homing", "{\"tag\":\"homing-client\",\"stage\":" + Quote(stage)
                + ",\"shotId\":" + Num(s.GetInstanceID()) + ",\"modifierId\":" + Num(modifierId) + extra + "}");
        }

        internal void Birth(Projectile s)
        {
            if (s == null || s.Owner != player || player.CurrentGun != gun) return;
            births++;
            if (id != 0 || !ReferenceEquals(s, pending) || s.GetType() != typeof(Projectile)) return;
            shot = s;
            id = s.GetInstanceID();
            modifierId = modifier.GetInstanceID();
            owner = gun.CurrentOwner == player;
            shot.OnHitEnemy += Hit;
            shot.OnDestruction += Destroyed;
            Trace("proc", s, ",\"pickupId\":" + Num(item.PickupObjectId) + ",\"gunId\":" + Num(gun.PickupObjectId)
                + ",\"beforeRadius\":" + Float(beforeRadius) + ",\"radius\":" + Float(modifier.HomingRadius));
        }

        internal void Hit(Projectile s, SpeculativeRigidbody body, bool killed)
        {
            if (ended || !ReferenceEquals(s, shot) || body == null) return;
            if (ReferenceEquals(body.aiActor, hidden)) hiddenQueued++;
            if (!hit && moves > 0 && s.Owner == player && ReferenceEquals(body.aiActor, normal))
            {
                hit = true;
                Trace("hit", s, ",\"target\":" + Num(body.aiActor.GetInstanceID()));
            }
        }

        internal void Destroyed(Projectile s)
        {
            if (ended || !ReferenceEquals(s, shot)) return;
            ended = true;
            Trace("destroy", s, "");
        }

        internal static string Float(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    }

    static HomingWatch homing;
    static bool homingSites;

    // Called only on the five-bug client, after the mod has installed its target
    // redirects and before the passive registers its player event delegate.
    public static void InstallHoming()
    {
        active.Patch(AccessTools.Method(typeof(HomingBulletsPassiveItem), "PostProcessProjectile",
            new[] { typeof(Projectile), typeof(float) }), "BeforeHomingItem", "AfterHomingItem");
        active.harmony.Patch(AccessTools.Method(typeof(HomingModifier), "ModifyVelocity", new[] { typeof(Vector2) }),
            transpiler: new HarmonyMethod(typeof(RuntimeDiffProbe), "ObserveHoming")
                { priority = Priority.Last, after = new[] { "com.local.etg.multiplayer" } });
    }

    public static void BeginHoming(PlayerController player, Gun gun, HomingBulletsPassiveItem item, AIActor normal, AIActor hidden)
    {
        homing = new HomingWatch { player = player, gun = gun, item = item, normal = normal, hidden = hidden };
        if (gun != null) gun.PostProcessProjectile += homing.Birth;
    }

    public static bool HomingBound() { return homing.id != 0; }
    public static bool HomingRetired() { return homing.Retired; }

    public static string HomingResult()
    {
        var w = homing;
        return ",\"hooked\":" + Yes(homingSites) + ",\"births\":" + Num(w.births) + ",\"itemCalls\":" + Num(w.itemCalls)
            + ",\"changes\":" + Num(w.changes) + ",\"activationChance\":" + (w.item == null ? "null" : HomingWatch.Float(w.item.ActivationChance))
            + ",\"chanceScalar\":" + HomingWatch.Float(w.chanceScalar) + ",\"modifierId\":" + Num(w.modifierId)
            + ",\"shotId\":" + Num(w.id) + ",\"owned\":" + Yes(w.owner)
            + ",\"gathers\":" + Num(w.gathers) + ",\"moves\":" + Num(w.moves) + ",\"first\":" + Num(w.first)
            + ",\"hiddenNearer\":" + Yes(w.nearer) + ",\"hiddenQueued\":" + Num(w.hiddenQueued)
            + ",\"unexpected\":" + Num(w.unexpected) + ",\"normalHit\":" + Yes(w.hit)
            + ",\"fixture\":" + Yes(w.valid) + ",\"retired\":" + Yes(w.Retired);
    }

    public static void EndHoming()
    {
        var w = homing;
        homing = null;
        if (w == null) return;
        if (w.gun != null) w.gun.PostProcessProjectile -= w.Birth;
        if (w.shot != null) { w.shot.OnHitEnemy -= w.Hit; w.shot.OnDestruction -= w.Destroyed; }
    }

    public static void BeforeHomingItem(HomingBulletsPassiveItem __instance, Projectile __0, out float __state)
    {
        __state = -1;
        var w = homing;
        if (w == null || w.id != 0 || !ReferenceEquals(__instance, w.item) || __0 == null || __0.Owner != w.player) return;
        var m = __0.GetComponent<HomingModifier>();
        __state = m == null ? 0 : m.HomingRadius;
    }

    public static void AfterHomingItem(Projectile __0, float __1, float __state, bool __runOriginal)
    {
        if (__state < 0 || !__runOriginal) return;
        var w = homing;
        w.itemCalls++;
        w.pending = null;
        w.chanceScalar = __1;
        var m = __0.GetComponent<HomingModifier>();
        if (m == null || !(m.HomingRadius > __state)) return;
        w.changes++;
        w.beforeRadius = __state;
        w.pending = __0;
        w.modifier = m;
    }

    // Observe the filtered list on the evaluation stack before the product's
    // finalizer clears it. Read the native winner only on the successful radius
    // AND non-null branch; never rerun the selector or change its result.
    static IEnumerable<CodeInstruction> ObserveHoming(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        var query = AccessTools.Method(AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin"), "PlayerProjectileRoomTargets");
        var radius = AccessTools.Field(typeof(HomingModifier), "HomingRadius");
        var projectile = AccessTools.Field(typeof(HomingModifier), "m_projectile");
        var nonNull = AccessTools.Method(typeof(UnityEngine.Object), "op_Inequality");
        homingSites = false;
        if (query == null || radius == null || projectile == null || nonNull == null) return code;
        int gather = code.FindIndex(x => x.Calls(query)), winner = -1;
        if (gather < 0) return code;
        for (int i = gather + 2; i + 8 < code.Count; i++)
        {
            if (!code[i-2].LoadsField(radius) || (code[i-1].opcode != OpCodes.Bge_Un && code[i-1].opcode != OpCodes.Bge_Un_S)
                || !code[i].IsLdloc() || code[i+1].opcode != OpCodes.Ldnull
                || !code[i+2].Calls(nonNull) || (code[i+3].opcode != OpCodes.Brfalse && code[i+3].opcode != OpCodes.Brfalse_S)
                || !code[i+7].LoadsField(radius) || code[i+8].opcode != OpCodes.Div) continue;
            // HarmonyX allocates distinct labels even for branches to the same instruction.
            if (winner >= 0) return code;
            winner = i;
        }
        if (winner < 0) return code;
        code.InsertRange(winner + 4, new[] {
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, projectile),
            code[winner].Clone(), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RuntimeDiffProbe), "HomingChoice")) });
        code.InsertRange(gather + 1, new[] {
            new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, projectile),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RuntimeDiffProbe), "HomingQuery")) });
        homingSites = true;
        return code;
    }

    public static void HomingQuery(List<AIActor> targets, HomingModifier modifier, Projectile shot)
    {
        var w = homing;
        if (w == null || w.ended || !ReferenceEquals(w.shot, shot) || !ReferenceEquals(w.modifier, modifier)) return;
        w.owner &= shot.Owner == w.player;
        w.gathers++;
        w.valid &= w.hidden != null && !w.hidden.gameObject.activeInHierarchy && w.hidden.IsGone;
        w.sawNormal = false;
        if (targets == null) return;
        foreach (AIActor target in targets)
        {
            if (ReferenceEquals(target, w.normal)) w.sawNormal = true;
            if (ReferenceEquals(target, w.hidden)) w.hiddenQueued++;
        }
    }

    public static void HomingChoice(HomingModifier modifier, Projectile shot, AIActor selected)
    {
        var w = homing;
        if (w == null || w.ended || !ReferenceEquals(w.shot, shot) || !ReferenceEquals(w.modifier, modifier)) return;
        if (ReferenceEquals(selected, w.hidden)) w.hiddenQueued++;
        else if (!ReferenceEquals(selected, w.normal)) w.unexpected++;
        w.valid &= w.sawNormal && w.normal != null && !w.normal.IsGone && w.normal.gameObject.activeInHierarchy;
        if (++w.moves != 1 || selected == null || w.normal == null || w.hidden == null) return;
        w.first = selected.GetInstanceID();
        Vector2 pos = modifier.sprite != null ? modifier.sprite.WorldCenter : (Vector2)modifier.transform.position;
        float near = (pos - w.hidden.CenterPosition).sqrMagnitude, far = (pos - w.normal.CenterPosition).sqrMagnitude;
        w.nearer = near < far;
        w.Trace("choice", shot, ",\"target\":" + Num(w.first) + ",\"query\":" + Num(w.gathers)
            + ",\"normalPresent\":" + Yes(w.sawNormal) + ",\"hiddenDist2\":" + HomingWatch.Float(near)
            + ",\"normalDist2\":" + HomingWatch.Float(far));
    }

    void InstallPickupSync()
    {
        Patch(AccessTools.Method(typeof(KeyBulletPickup), "OnPreCollision"), "PickupTouch", null);
        Patch(AccessTools.Method(typeof(CurrencyPickup), "OnPreCollision"), "PickupTouch", null);
        Patch(AccessTools.Method(typeof(HealthPickup), "PrePickupLogic"), "PickupTouch", null);
        Patch(AccessTools.Method(typeof(AmmoPickup), "Interact"), "PickupInteract", null);
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (mod == null) throw new MissingMemberException("EtgMultiplayerPlugin");
        if (role == "host")
        {
            Patch(AccessTools.Method(mod, "CommitHostPickup"), "PickupCommitBefore", "PickupCommit");
            Type claims = mod.Assembly.GetType("EtgMultiplayer.CurrencyClaimCoordinator", true);
            Patch(AccessTools.Method(claims, "FinishCoin"), "CoinCommitBefore", "CoinCommit");
            Patch(AccessTools.Method(mod, "CreateOwnedSharedPickup"), null, "PickupCopy");
            MethodInfo materialize = AccessTools.Method(mod, "MaterializePersonalLoot");
            if (materialize == null) throw new MissingMethodException("MaterializePersonalLoot");
            harmony.Patch(materialize,
                prefix: new HarmonyMethod(typeof(RuntimeDiffProbe), "PickupMaterializeBefore"),
                finalizer: new HarmonyMethod(typeof(RuntimeDiffProbe), "PickupMaterializeAfter"));
        }
        else
            Patch(AccessTools.Method(mod, "HandlePickupRemove"), "PickupRemoveBefore", "PickupRemove");
        pickupReady = true;
        Add("pickup_probe_ready", "{}");
    }

    // The driver's EmitEvent flushes this row immediately before its matching boundary.
    // Read both roles, including the non-collector; contact alone cannot prove a gain.
    public static void PickupSnapshot(string __0, string __1)
    {
        var p = active;
        if (p == null || (__0 != "pickup_bound" && __0 != "pickup_observed")) return;
        int id = ParseJsonInt(__1, "\"pickupObjectId\":");
        if (id != 600 && id != 727 && id != 297 && id != 147 && id != 67) return;
        try
        {
            PlayerController pc = GameManager.Instance.PrimaryPlayer;
            var wallet = pc.carriedConsumables;
            Gun gun = pc.CurrentGun;
            Gun second = pc.inventory.AllGuns.FirstOrDefault(g => g != null && g != gun
                && g.CanGainAmmo && !g.InfiniteAmmo && !g.RequiresFundsToShoot);
            string meta = GameStatsManager.HasInstance ? GameStatsManager.Instance
                .GetPlayerStatValue(TrackedStats.META_CURRENCY).ToString("R", CultureInfo.InvariantCulture) : "null";
            p.Add("pickup_snapshot", "{\"caseId\":" + Quote(ParseJsonString(__1, "\"caseId\":"))
                + ",\"pickupObjectId\":" + Num(id) + ",\"stage\":" + Quote(__0 == "pickup_bound" ? "bound" : "observed")
                + ",\"ratKeys\":" + Num(wallet.ResourcefulRatKeys) + ",\"metaCurrency\":" + meta
                + ",\"keyBullets\":" + Num(wallet.KeyBullets) + ",\"currency\":" + Num(wallet.Currency)
                + ",\"hasGottenKeyThisRun\":" + Yes(pc.HasGottenKeyThisRun)
                + ",\"gunId\":" + Num(gun == null ? -1 : gun.PickupObjectId)
                + ",\"ammo\":" + Num(gun == null ? -1 : gun.CurrentAmmo)
                + ",\"capacity\":" + Num(gun == null ? -1 : gun.AdjustedMaxAmmo)
                + ",\"secondGunId\":" + Num(second == null ? -1 : second.PickupObjectId)
                + ",\"secondAmmo\":" + Num(second == null ? -1 : second.CurrentAmmo)
                + ",\"secondCapacity\":" + Num(second == null ? -1 : second.AdjustedMaxAmmo) + "}");
        }
        catch (Exception e) { p.Warn("pickup_snapshot", e); }
    }

    public static void PickupTouch(PickupObject __instance, SpeculativeRigidbody __0)
    {
        if (__0 != null) PickupInteract(__instance, __0.GetComponent<PlayerController>());
    }

    public static void PickupInteract(PickupObject __instance, PlayerController __0)
    {
        var p = active;
        if (p == null || __instance == null || __0 == null || !GameManager.HasInstance
            || __0 != GameManager.Instance.PrimaryPlayer) return;
        int id = __instance.GetInstanceID();
        if (p.pickupContacts.Add(id))
            p.Add("pickup_contact", "{\"objectId\":" + Num(id)
                + ",\"pickupObjectId\":" + Num(__instance.PickupObjectId)
                + ",\"path\":" + Quote(__instance is AmmoPickup ? "interact" : "collision") + "}");
    }

    static object PickupField(object obj, string name)
    {
        MemberInfo m = Member(obj.GetType(), name);
        if (m == null) throw new MissingMemberException(obj.GetType().FullName, name);
        return Read(m, obj);
    }

    public static void PickupCommitBefore(object __0, out bool __state)
    {
        __state = false;
        try { __state = __0 != null && !(bool)PickupField(__0, "claimed"); }
        catch (Exception e) { if (active != null) active.Warn("pickup_commit", e); }
    }

    public static void PickupCommit(object __0, byte __1, bool __state, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || !__state || __0 == null) return;
        try
        {
            if ((bool)PickupField(__0, "claimed"))
                p.Add("pickup_commit", "{\"domain\":\"pickup\",\"netId\":" + Num((int)PickupField(__0, "netId"))
                    + ",\"slot\":" + Num(__1) + "}");
        }
        catch (Exception e) { p.Warn("pickup_commit", e); }
    }

    public static void CoinCommitBefore(object __1, out bool __state)
    {
        __state = false;
        try { __state = __1 != null && (byte)PickupField(__1, "phase") == 1; }
        catch (Exception e) { if (active != null) active.Warn("pickup_commit", e); }
    }

    public static void CoinCommit(object __1, ulong __3, bool __state, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || !__state || __1 == null) return;
        try
        {
            if ((byte)PickupField(__1, "phase") == 3)
                p.Add("pickup_commit", "{\"domain\":\"coin\",\"netId\":" + Num((uint)PickupField(__1, "coinId"))
                    + ",\"slot\":" + Num((byte)PickupField(__1, "collectorSlot"))
                    + ",\"commitSeq\":" + __3.ToString(CultureInfo.InvariantCulture) + "}");
        }
        catch (Exception e) { p.Warn("pickup_commit", e); }
    }

    public static void PickupMaterializeBefore(object __0, out int __state)
    {
        __state = materializingPickup;
        materializingPickup = 0;
        try
        {
            var original = __0 == null ? null : PickupField(__0, "original") as PickupObject;
            if (original != null) materializingPickup = original.GetInstanceID();
        }
        catch (Exception e) { if (active != null) active.Warn("pickup_materialize", e); }
    }

    public static void PickupMaterializeAfter(int __state) { materializingPickup = __state; }

    public static void PickupCopy(object __result)
    {
        var p = active;
        if (p == null || materializingPickup == 0 || __result == null) return;
        try
        {
            int id = (int)PickupField(__result, "netId");
            int previous;
            if (p.pickupChildren.TryGetValue(materializingPickup, out previous) && previous != id)
            {
                p.pickupChildren[materializingPickup] = -1;
                return;
            }
            p.pickupChildren[materializingPickup] = id;
        }
        catch (Exception e) { p.Warn("pickup_materialize", e); }
    }

    public static void PickupRemoveBefore(object __instance, byte[] __0, out int __state)
    {
        __state = 0;
        if (__0 == null || __0.Length < 12 || active == null) return;
        try
        {
            int id = BitConverter.ToInt32(__0, 8);
            if (id > 0 && !((IDictionary)PickupField(__instance, "pickupOutcomes")).Contains(id))
                __state = id;
        }
        catch (Exception e) { active.Warn("pickup_remove", e); }
    }

    public static void PickupRemove(object __instance, int __state, bool __runOriginal)
    {
        var p = active;
        if (p == null || __state == 0 || !__runOriginal) return;
        try
        {
            object outcome = ((IDictionary)PickupField(__instance, "pickupOutcomes"))[__state];
            if (outcome == null || !p.pickupRemovals.Add(__state)) return;
            p.Add("pickup_remove", "{\"netId\":" + Num(__state)
                + ",\"slot\":" + Num((byte)PickupField(outcome, "slot")) + "}");
        }
        catch (Exception e) { p.Warn("pickup_remove", e); }
    }
    int hDiagId = -1;
    int hRemCalls, hRemMatch, hRemNullShadow, hRemStyleSkip, hRemChargedBeam, hRemRelay, hSampleCalls, hSamplePulse;
    readonly HashSet<int> hRemStyles = new HashSet<int>();
    readonly HashSet<int> hSamplePhases = new HashSet<int>();
    MethodInfo hShadowDraws;
    MemberInfo hModInstance;

    void InstallHostSyncDiag()
    {
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        hModInstance = PluginInstance(t);
        hShadowDraws = SyncMethod(t, "ShadowDrawsPlayerShot", typeof(bool), false,
            typeof(PlayerController), typeof(Projectile));
        Type drv = AccessTools.TypeByName("EtgLabDriver");
        if (drv != null)
        {
            MethodInfo emitEv = AccessTools.Method(drv, "EmitEvent", new[] { typeof(string), typeof(string) });
            if (emitEv != null) Patch(emitEv, "HostDiagDriverEvent", null);
        }
        MethodInfo rem = AccessTools.Method(t, "RememberFiredShot", new[] { typeof(Gun), typeof(ProjectileModule) });
        if (rem != null) Patch(rem, null, "HostDiagRememberShot");
        Type pulse = t.GetNestedType("ShadowShotPulse", BindingFlags.NonPublic);
        if (pulse != null)
        {
            foreach (MethodInfo m in pulse.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (m.Name == "Sample") { Patch(m, null, "HostDiagSample"); break; }
            }
        }
    }

    public static void HostDiagDriverEvent(string __0, string __1)
    {
        var p = active;
        if (p == null || __0 == null) return;
        if (__0 == "case_begin")
        {
            p.hDiagId = ParseJsonInt(__1, "\"pickupObjectId\":");
            p.hRemCalls = p.hRemMatch = p.hRemNullShadow = p.hRemStyleSkip = p.hRemChargedBeam = p.hRemRelay = p.hSampleCalls = p.hSamplePulse = 0;
            p.hRemStyles.Clear();
            p.hSamplePhases.Clear();
        }
        else if (__0 == "case_end" && p.hDiagId >= 0)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"pickupObjectId\":").Append(Num(p.hDiagId))
              .Append(",\"remCalls\":").Append(Num(p.hRemCalls))
              .Append(",\"remMatch\":").Append(Num(p.hRemMatch))
              .Append(",\"nullShadow\":").Append(Num(p.hRemNullShadow))
              .Append(",\"styleSkip\":").Append(Num(p.hRemStyleSkip))
              .Append(",\"chargedBeam\":").Append(Num(p.hRemChargedBeam))
              .Append(",\"relayReq\":").Append(Num(p.hRemRelay))
              .Append(",\"sampleCalls\":").Append(Num(p.hSampleCalls))
              .Append(",\"samplePulse\":").Append(Num(p.hSamplePulse))
              .Append(",\"styles\":[");
            bool first = true;
            foreach (int st in p.hRemStyles) { if (!first) sb.Append(','); sb.Append(Num(st)); first = false; }
            sb.Append("],\"phases\":[");
            first = true;
            foreach (int ph in p.hSamplePhases) { if (!first) sb.Append(','); sb.Append(Num(ph)); first = false; }
            sb.Append("]}");
            p.Add("host_sync_diag", sb.ToString());
            p.hDiagId = -1;
        }
    }

    public static void HostDiagRememberShot(Gun __0, ProjectileModule __1)
    {
        var p = active;
        if (p == null || p.hDiagId < 0 || __0 == null) return;
        p.hRemCalls++;
        if (__0.PickupObjectId != p.hDiagId) return;
        p.hRemMatch++;
        if (__1 != null)
        {
            p.hRemStyles.Add((int)__1.shootStyle);
            if (__1.shootStyle != ProjectileModule.ShootStyle.SemiAutomatic && __1.shootStyle != ProjectileModule.ShootStyle.Automatic)
                p.hRemStyleSkip++;
        }
        if (__0.HasShootStyle(ProjectileModule.ShootStyle.Charged) || __0.HasShootStyle(ProjectileModule.ShootStyle.Beam))
            p.hRemChargedBeam++;
        try
        {
            PlayerController pc = __0.CurrentOwner as PlayerController;
            Projectile lp = __0.LastProjectile;
            if (pc != null && lp != null)
            {
                object inst = Read(p.hModInstance, null);
                if (inst == null) throw new InvalidOperationException("Plugin.Instance unavailable");
                bool draws = (bool)p.hShadowDraws.Invoke(inst, new object[] { pc, lp });
                if (!draws) p.hRemRelay++;
            }
        }
        catch (Exception e) { p.Warn("host_sync_diag_relay", e); }
    }

    public static void HostDiagSample(Gun __0, byte __1, byte __result)
    {
        var p = active;
        if (p == null || p.hDiagId < 0 || __0 == null || __0.PickupObjectId != p.hDiagId) return;
        p.hSampleCalls++;
        p.hSamplePhases.Add(__1);
        if ((__result & 0x80) != 0) p.hSamplePulse++;
    }

    readonly HashSet<int> syncIds = new HashSet<int>();
    readonly HashSet<string> syncSeen = new HashSet<string>();
    readonly Dictionary<int, int> syncCounts = new Dictionary<int, int>();
    MethodInfo syncMap, syncShadow, syncLive, syncCurrent;
    MemberInfo syncLast;
    FieldInfo sf, sv, sp, sa, ss, sn, so, st, si;
    bool syncReady;
    int diagCaseId = -1;
    int diagEmitted, diagCapped, diagDriveCalls, diagDriveWrongGun, diagDriveFireBits;
    int diagAfterNull, diagAfterSame, diagAfterForeign, diagShot77Other, diagShot77Filtered;
    int diagAttackSuccess, diagAttackCooldown, diagAttackOther;
    readonly HashSet<int> diagObservedGuns = new HashSet<int>();
    readonly HashSet<int> diagShot77Ids = new HashSet<int>();
    static Gun diagAttackTarget;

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

    int proofIndex = -1, proofOrder, proofPeak;
    string proofFields;
    bool proofAction, proofOpen, proofReady;
    MemberInfo proofMod;
    Gun proofShadow;
    readonly Dictionary<Projectile, string> childBeams = new Dictionary<Projectile, string>();
    readonly HashSet<uint> proofMeshes = new HashSet<uint>(), proofShots = new HashSet<uint>();
    sealed class HoverProof
    {
        internal GameObject go;
        internal tk2dBaseSprite sprite;
        internal HoveringGunController native;
        internal int order, gun, id;
        internal uint wire;
        internal string fields;
    }
    readonly List<HoverProof> proofHovers = new List<HoverProof>(16);
    int ExpectedHover { get { return proofIndex == 230 ? 123 : proofIndex == 290 ? 18 : proofIndex == 437 ? 593 : -1; } }

    void InstallSynergyProof()
    {
        var m = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        var d = AccessTools.TypeByName("EtgLabDriver");
        if (m == null || d == null || (proofMod = PluginInstance(m)) == null)
            throw new MissingMemberException("Synergy proof context");
        Patch(AccessTools.Method(d, "EmitEvent", new[] { typeof(string), typeof(string) }), "ProofBoundary", null);
        Patch(AccessTools.Method(typeof(Gun), "ShootSingleProjectile",
            new[] { typeof(ProjectileModule), typeof(ProjectileData), typeof(GameObject) }), "ProofShotBefore", "ProofShotAfter");
        if (role == "host")
        {
            Patch(AccessTools.Method(typeof(FireSubBeamSynergyProcessor), "CreateSubBeam",
                new[] { typeof(Projectile), typeof(Vector2), typeof(Vector2) }), null, "ProofSubBeam");
            Patch(AccessTools.Method(m, "BuildPlayerMeshPacket"), null, "ProofSubBeamPacket");
            Patch(AccessTools.Method(typeof(HoveringGunSynergyProcessor), "Enable", new[] { typeof(int) }), null, "ProofHoverEnabled");
            Patch(AccessTools.Method(typeof(OnActiveItemUsedSynergyProcessor), "EnableHoveringGun", new[] { typeof(int) }), null, "ProofHoverEnabled");
            Patch(AccessTools.Method(m, "ReadLocalCompanionHoverState"), null, "ProofHoverWire");
            Patch(AccessTools.Method(typeof(PlayerController), "DoPostProcessProjectile", new[] { typeof(Projectile) }), null, "ProofReloadProjectile");
            var hoverShot = AccessTools.Method(typeof(HoveringGunController), "DoSingleProjectile");
            if (hoverShot == null) throw new MissingMethodException("HoveringGunController.DoSingleProjectile");
            harmony.Patch(hoverShot, prefix: new HarmonyMethod(typeof(RuntimeDiffProbe), "ProofReloadBefore"),
                finalizer: new HarmonyMethod(typeof(RuntimeDiffProbe), "ProofReloadEnd"));
        }
        else Patch(AccessTools.Method(m, "BuildCompanionHoverProxy"), null, "ProofHoverProxy");
        proofReady = true;
        Add("synergy_probe_ready", "{\"contract\":1}");
    }

    public static void ProofBoundary(string __0, string __1)
    {
        var p = active;
        if (p == null || !p.proofReady) return;
        try
        {
            if (__0 == "case_begin")
            {
                p.proofOpen = p.proofAction = false; p.proofShadow = null;
                p.childBeams.Clear(); p.proofMeshes.Clear(); p.proofShots.Clear(); p.proofPeak = 0;
                int i = ParseJsonInt(__1, "\"synergyIndex\":"), g = ParseJsonInt(__1, "\"primaryGunId\":"),
                    b = ParseJsonInt(__1, "\"partnerId\":");
                p.proofIndex = i; p.proofOrder = ParseJsonInt(__1, "\"index\":");
                if (!(i == 145 && g == 169 && b == 474) && !(i == 230 && g == 123 && b == 421)
                    && !(i == 290 && g == 18 && b == 69) && !(i == 437 && g == 58 && b == 593)) return;
                object mod = Read(p.proofMod, null);
                if (mod == null) return;
                int gen = (int)PickupField(mod, p.role == "host" ? "hostFloorCounter" : "myFloor");
                uint epoch = (uint)PickupField(mod, "sessionEpoch");
                if (gen < 1 || epoch == 0 || p.proofOrder < 0) return;
                p.proofFields = "{\"caseId\":" + Quote("syn_" + Num(i)) + ",\"synergyIndex\":" + Num(i)
                    + ",\"caseOrdinal\":" + Num(p.proofOrder) + ",\"primaryGunId\":" + Num(g) + ",\"partnerId\":" + Num(b)
                    + ",\"generation\":" + Num(gen) + ",\"epoch\":" + Num(epoch);
                p.proofOpen = true;
            }
            else if (p.proofOpen && __0 == "syn_action") p.proofAction = true;
            else if (p.proofOpen && __0 == "case_end")
            {
                p.PollProofHovers();
                if (p.ExpectedHover >= 0)
                    p.Add("synergy_probe_hover_peak", p.proofFields + ",\"targetGunId\":" + Num(p.ExpectedHover)
                        + ",\"peak\":" + Num(p.proofPeak) + "}");
                p.proofOpen = p.proofAction = false;
            }
        }
        catch (Exception e) { p.Warn("synergy_proof_boundary", e); }
    }

    bool ProofNativeOwner(GameActor owner)
    {
        var pc = owner as PlayerController;
        return proofOpen && pc != null && GameManager.HasInstance && pc == GameManager.Instance.PrimaryPlayer
            && pc.ActiveExtraSynergies != null && pc.ActiveExtraSynergies.Contains(proofIndex);
    }

    public static void ProofSubBeam(Projectile ___m_projectile, BeamController __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.proofReady || p.proofIndex != 145 || !__runOriginal || ___m_projectile == null
            || __result == null || __result.projectile == null || !p.ProofNativeOwner(___m_projectile.Owner)
            || __result.Owner != ___m_projectile.Owner || p.childBeams.Count >= 64) return;
        var gun = ___m_projectile.PossibleSourceGun ?? __result.Gun;
        Projectile child = __result.projectile;
        if (gun == null || gun.PickupObjectId != 169 || ReferenceEquals(child, ___m_projectile)) return;
        string fields = p.proofFields + ",\"parentProjectileId\":" + Num(___m_projectile.GetInstanceID())
            + ",\"subBeamId\":" + Num(__result.GetInstanceID()) + ",\"subBeamProjectileId\":" + Num(child.GetInstanceID());
        p.childBeams[child] = fields;
        p.Add("synergy_probe_subbeam", fields + "}");
    }

    public static void ProofSubBeamPacket(object __0, object __3, byte[] __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.proofOpen || p.childBeams.Count == 0 || !__runOriginal || __3 == null
            || __result == null || __result.Length < 6 || __result[4] != 0x79 || __result[5] != 0) return;
        try
        {
            Projectile child = PickupField(__3, "projectile") as Projectile;
            string fields;
            if (child == null || !p.childBeams.TryGetValue(child, out fields)) return;
            object shot = PickupField(__0, "shot");
            uint id = (uint)PickupField(shot, "id");
            if (id != 0 && p.proofMeshes.Count < 128 && p.proofMeshes.Add(id))
                p.Add("synergy_probe_subbeam_mesh", fields + ",\"meshId\":" + Num(id)
                    + ",\"ownerSlot\":0,\"messageCode\":121,\"wireGunId\":" + Num((ushort)PickupField(shot, "template")) + "}");
        }
        catch (Exception e) { p.Warn("synergy_subbeam_mesh", e); }
    }

    public struct ProofGunState { internal GameActor owner; internal Projectile previous; }
    public static void ProofShotBefore(Gun __instance, out ProofGunState __state)
    {
        __state = default(ProofGunState);
        var p = active;
        if (p == null || !p.proofOpen || p.proofIndex != 437 || __instance == null || __instance.PickupObjectId != 58) return;
        var owner = __instance.CurrentOwner;
        if (owner != null && (p.role == "host" ? p.ProofNativeOwner(owner)
            : p.proofAction && ReferenceEquals(p.proofShadow, __instance)))
        { __state.owner = owner; __state.previous = __instance.LastProjectile; }
    }

    public static void ProofShotAfter(Gun __instance, ProofGunState __state, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.proofOpen || !__runOriginal || __state.owner == null) return;
        var shot = __instance.LastProjectile;
        if (shot == null || ReferenceEquals(shot, __state.previous) || !ReferenceEquals(shot.Owner, __state.owner)) return;
        int id = shot.GetInstanceID();
        p.Add("synergy_probe_gun_shot", p.proofFields + ",\"gunId\":58,\"projectileId\":" + Num(id)
            + ",\"gunObjectId\":" + Num(__instance.GetInstanceID()) + ",\"ownerSlot\":0,\"shadow\":" + Yes(p.role == "client") + "}");
        if (p.role == "client") p.SyncEmit(58, "shadow_projectile", id, id);
    }

    public static void ProofHoverEnabled(object __instance, int __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.proofOpen || !__runOriginal || p.ExpectedHover < 0) return;
        try
        {
            var list = PickupField(__instance, "m_hovers") as IList;
            var h = list != null && __0 >= 0 && __0 < list.Count ? list[__0] as HoveringGunController : null;
            if (h == null || !h.isActiveAndEnabled || !p.ProofNativeOwner(PickupField(h, "m_owner") as PlayerController)
                || !((bool)PickupField(h, "m_initialized"))) return;
            var gun = PickupField(h, "m_targetGun") as Gun;
            if (gun != null && gun.PickupObjectId == p.ExpectedHover)
                p.TrackProofHover(h.gameObject, h.sprite, h, 0, __0, __instance is HoveringGunSynergyProcessor ? 0 : 1);
        }
        catch (Exception e) { p.Warn("synergy_hover_enable", e); }
    }

    public static void ProofHoverWire(object __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || p.proofHovers.Count == 0 || __0 == null) return;
        try
        {
            var h = PickupField(__0, "target") as HoveringGunController;
            var w = p.proofHovers.Find(x => ReferenceEquals(x.native, h));
            if (h == null || w == null || w.wire != 0 || (int)PickupField(__0, "hoverTargetGunId") != w.gun) return;
            uint key = (uint)PickupField(__0, "key");
            if (key == 0) return;
            w.wire = key;
            p.HoverEvent(w, "wire");
        }
        catch (Exception e) { p.Warn("synergy_hover_wire", e); }
    }

    public static void ProofHoverProxy(object __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.proofOpen || p.ExpectedHover < 0 || !__runOriginal || __0 == null) return;
        try
        {
            if ((int)PickupField(__0, "slot") != 0 || (byte)PickupField(__0, "kind") != 4
                || (int)PickupField(__0, "hoverGunId") != p.ExpectedHover) return;
            uint key = (uint)PickupField(__0, "key");
            var go = PickupField(__0, "go") as GameObject;
            if (key != 0 && go != null)
                p.TrackProofHover(go, PickupField(__0, "sprite") as tk2dBaseSprite, null, key,
                    (byte)PickupField(__0, "hoverCreatorIndex"), (byte)PickupField(__0, "hoverCreatorKind"));
        }
        catch (Exception e) { p.Warn("synergy_hover_proxy", e); }
    }

    void TrackProofHover(GameObject go, tk2dBaseSprite sprite, HoveringGunController native, uint wire, int index, int kind)
    {
        if (proofHovers.Count >= 64 || proofHovers.Exists(w => ReferenceEquals(w.go, go))) return;
        var h = new HoverProof { go = go, sprite = sprite, native = native, order = proofOrder,
            gun = ExpectedHover, id = go.GetInstanceID(), wire = wire,
            fields = proofFields + ",\"ownerSlot\":0,\"targetGunId\":" + Num(ExpectedHover)
                + ",\"objectId\":" + Num(go.GetInstanceID()) + ",\"creatorIndex\":" + Num(index) + ",\"creatorKind\":" + Num(kind) };
        proofHovers.Add(h); HoverEvent(h, native == null ? "proxy" : "enabled"); PollProofHovers();
    }

    static bool HoverDrawn(HoverProof w)
    {
        return w.go != null && w.go.activeInHierarchy && w.sprite != null && w.sprite.isActiveAndEnabled
            && w.sprite.renderer != null && w.sprite.renderer.enabled
            && (ReferenceEquals(w.native, null) || w.native != null && w.native.isActiveAndEnabled);
    }

    void HoverEvent(HoverProof w, string phase)
    {
        Add("synergy_probe_hover", w.fields + ",\"phase\":" + Quote(phase) + ",\"wireKey\":" + Num(w.wire)
            + ",\"objectDestroyed\":" + Yes(w.go == null) + ",\"rendererVisible\":" + Yes(HoverDrawn(w)) + "}");
    }

    void PollProofHovers()
    {
        int live = 0;
        for (int i = proofHovers.Count - 1; i >= 0; i--)
        {
            var h = proofHovers[i];
            if (h.go == null) { HoverEvent(h, "retired"); proofHovers.RemoveAt(i); }
            else if (h.order == proofOrder && HoverDrawn(h)) live++;
        }
        if (proofOpen) proofPeak = Math.Max(proofPeak, live);
    }

    [ThreadStatic] static HoveringGunController proofReloadHover;
    public static void ProofReloadBefore(HoveringGunController __instance, PlayerController __1, out HoveringGunController __state)
    {
        __state = proofReloadHover; proofReloadHover = null;
        var p = active;
        if (p == null || p.proofIndex != 437 || !p.ProofNativeOwner(__1) || __1.CurrentGun == null
            || __1.CurrentGun.PickupObjectId != 58 || !__1.CurrentGun.IsReloading) return;
        if (p.proofHovers.Exists(w => w.order == p.proofOrder && ReferenceEquals(w.native, __instance) && w.gun == 593))
            proofReloadHover = __instance;
    }
    public static void ProofReloadEnd(HoveringGunController __state) { proofReloadHover = __state; }

    public static void ProofReloadProjectile(PlayerController __instance, Projectile __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || proofReloadHover == null || !__runOriginal || __0 == null || __0.Owner != __instance
            || !p.ProofNativeOwner(__instance)) return;
        p.Add("synergy_probe_reload_projectile", p.proofFields + ",\"gunId\":593,\"reloadGunId\":58,\"ownerSlot\":0"
            + ",\"hoverObjectId\":" + Num(proofReloadHover.gameObject.GetInstanceID())
            + ",\"projectileId\":" + Num(__0.GetInstanceID()) + ",\"duringReload\":true}");
    }

    readonly bool synMode = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "synergy_sweep";
    readonly bool itemMode = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "item_sweep";
    int synIndex = -1, synPrimary = -1, synMeshes;
    long synHoverStart;
    MemberInfo syncModInst;
    FieldInfo syncHoverProxy;
    bool synObserving;
    bool itemObserving;
    int itemCaseId = -1, itemShot77, itemMesh79, itemShadowProj, itemShadowBeam;
    int itemEnvAckApplied, itemEnvAckOther, itemBlankAckAccepted, itemBlackHoleUplink, itemHostShotsReceived;
    string itemCaseKind = "", itemCaseKey = "";
    static readonly string[] ItemCounterNames = new string[] {
        "activeItemUseSent", "activeItemUseAccepted", "activeItemUseRejected", "activeItemUseExecuted",
        "activeItemPresentationPlayed", "activeItemPresentationFailed",
        "activeItemGoopCircleAccepted", "activeItemGoopLineAccepted", "activeItemStrikeAccepted",
        "activeItemRadialControlAccepted", "activeItemShieldAccepted", "activeItemHealAccepted", "activeItemHealApplied",
        "companionStatesSent", "companionStateReceived", "companionSpawned", "companionDestroyed",
        "companionHoverProxyCreated", "companionPrefabUnresolved", "companionStateRejected",
        "environmentRequestCounter", "goopRequestsReceived"
    };
    ItemCounter[] itemCounterFields;
    long[] itemCounterBase;
    readonly HashSet<int> synPrim = new HashSet<int>(), synSecond = new HashSet<int>();
    readonly Dictionary<int, int> synSpj = new Dictionary<int, int>(),
        synSbm = new Dictionary<int, int>(), synS77 = new Dictionary<int, int>();

    long ReadClientHoverProxies()
    {
        if (syncModInst == null || syncHoverProxy == null) return 0;
        object inst = Read(syncModInst, null);
        if (inst == null) return 0;
        object v = syncHoverProxy.GetValue(inst);
        return v is long ? (long)v : 0;
    }

    static string SynArray(HashSet<int> a)
    {
        return "[" + String.Join(",", a.OrderBy(x => x).Select(x => Num(x)).ToArray()) + "]";
    }

    static string SynMap(Dictionary<int, int> a)
    {
        return "{" + String.Join(",", a.OrderBy(x => x.Key)
            .Select(x => Quote(Num(x.Key)) + ":" + Num(x.Value)).ToArray()) + "}";
    }

    void SynEvent(string kind, string json)
    {
        if (kind == "case_begin")
        {
            synIndex = ParseJsonInt(json, "\"synergyIndex\":");
            synPrimary = ParseJsonInt(json, "\"primaryGunId\":");
            synObserving = false;
            synPrim.Clear(); synSecond.Clear(); synSpj.Clear(); synSbm.Clear(); synS77.Clear();
            syncSeen.Clear(); synMeshes = 0;
            synHoverStart = ReadClientHoverProxies();
        }
        else if (kind == "syn_action")
        {
            synObserving = synIndex >= 0 && synPrimary >= 0
                && synIndex == ParseJsonInt(json, "\"synergyIndex\":");
        }
        else if (kind == "case_end" && synObserving)
        {
            synObserving = false;
            long hoverDelta = ReadClientHoverProxies() - synHoverStart;
            PollProofHovers();
            int hoverCount = proofReady && ExpectedHover >= 0 && proofIndex == synIndex
                ? proofPeak : (int)Math.Max(0L, hoverDelta);
            Add("client_synergy_obs", "{\"synergyIndex\":" + Num(synIndex)
                + ",\"primaryGunId\":" + Num(synPrimary)
                + ",\"observedPrimaryGuns\":" + SynArray(synPrim)
                + ",\"observedSecondaryGuns\":" + SynArray(synSecond)
                + ",\"shadowProjGuns\":" + SynMap(synSpj)
                + ",\"shadowBeamGuns\":" + SynMap(synSbm)
                + ",\"shot77Guns\":" + SynMap(synS77)
                + ",\"mesh79Count\":" + Num(synMeshes)
                + ",\"clientHoverCount\":" + Num(hoverCount) + "}");
            synIndex = -1;
        }
    }

    // Cache the path, not the plugin or its mutable state. Only an absent container
    // permits legacy flat fields; a broken path must not become zero evidence.
    sealed class ItemCounter
    {
        readonly FieldInfo owner, value;
        readonly PropertyInfo current;

        internal ItemCounter(Type mod, string name)
        {
            bool cursor = name == "environmentRequestCounter";
            string state = cursor ? "environmentState" :
                name == "goopRequestsReceived" ? "goopState" :
                name.StartsWith("activeItem", StringComparison.Ordinal) ? "activeEffectsState" : null;
            owner = state == null ? null : mod.GetField(state, InstanceFields);
            Type type = owner == null ? mod : owner.FieldType;
            string field = cursor ? "environmentRequestCursor" : name;
            value = type.GetField(field, InstanceFields);
            if (cursor && owner == null && value == null)
                value = type.GetField(name, InstanceFields); // Legacy flat numeric counter.
            if (value == null) throw new MissingFieldException(type.FullName, field);
            if (cursor && value.Name == "environmentRequestCursor")
            {
                current = value.FieldType.GetProperty("Current", InstanceFields);
                if (current == null || !current.CanRead || current.PropertyType != typeof(uint))
                    throw new MissingMemberException(value.FieldType.FullName, "Current");
            }
            else if (value.FieldType != typeof(long) && value.FieldType != typeof(uint) && value.FieldType != typeof(int))
                throw new InvalidOperationException("Unexpected item counter type: " + name);
        }

        internal long Sample(object mod)
        {
            object raw = value.GetValue(StateOwner(mod, owner));
            if (current != null) raw = current.GetValue(raw, null);
            return Convert.ToInt64(raw);
        }
    }

    void BindItemCounters(Type mod)
    {
        itemCounterFields = new ItemCounter[ItemCounterNames.Length];
        itemCounterBase = new long[ItemCounterNames.Length];
        for (int i = 0; i < ItemCounterNames.Length; i++)
            itemCounterFields[i] = new ItemCounter(mod, ItemCounterNames[i]);
    }

    static string ParseJsonString(string json, string key)
    {
        if (String.IsNullOrEmpty(json)) return "";
        int idx = json.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return "";
        idx += key.Length;
        if (idx >= json.Length || json[idx] != '"') return "";
        idx++;
        int end = json.IndexOf('"', idx);
        return end > idx ? json.Substring(idx, end - idx) : "";
    }

    void ItemEvent(string kind, string json)
    {
        if (kind == "case_begin")
        {
            itemCaseId = ParseJsonInt(json, "\"pickupObjectId\":");
            itemCaseKind = ParseJsonString(json, "\"kind\":");
            itemCaseKey = ParseJsonString(json, "\"caseId\":");
            itemShot77 = itemMesh79 = itemShadowProj = itemShadowBeam = 0;
            itemEnvAckApplied = itemEnvAckOther = itemBlankAckAccepted = itemBlackHoleUplink = itemHostShotsReceived = 0;
            syncSeen.Clear();
            object mod = Read(syncModInst, null);
            for (int i = 0; i < itemCounterFields.Length; i++)
                itemCounterBase[i] = itemCounterFields[i].Sample(mod);
            itemObserving = itemCaseId >= 0;
        }
        else if (kind == "case_end" && itemObserving)
        {
            itemObserving = false;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"caseId\":").Append(Quote(itemCaseKey))
              .Append(",\"kind\":").Append(Quote(itemCaseKind))
              .Append(",\"pickupObjectId\":").Append(Num(itemCaseId))
              .Append(",\"shot77\":").Append(Num(itemShot77))
              .Append(",\"mesh79\":").Append(Num(itemMesh79))
              .Append(",\"shadowProj\":").Append(Num(itemShadowProj))
              .Append(",\"shadowBeam\":").Append(Num(itemShadowBeam))
              .Append(",\"envAckApplied\":").Append(Num(itemEnvAckApplied))
              .Append(",\"envAckOther\":").Append(Num(itemEnvAckOther))
              .Append(",\"blankAckAccepted\":").Append(Num(itemBlankAckAccepted))
              .Append(",\"blackHoleUplink\":").Append(Num(itemBlackHoleUplink))
              .Append(",\"hostShotsReceived\":").Append(Num(itemHostShotsReceived));
            object mod = Read(syncModInst, null);
            for (int i = 0; i < ItemCounterNames.Length; i++)
            {
                // Signed end minus baseline, including cursor jumps/resets/wrap.
                // environmentRequestCounter tracks a high-water mark, NOT packets sent.
                long delta = itemCounterFields[i].Sample(mod) - itemCounterBase[i];
                sb.Append(",\"").Append(ItemCounterNames[i]).Append("\":").Append(Num(delta));
            }
            sb.Append("}");
            Add("item_sync_end", sb.ToString());
            itemCaseId = -1;
        }
    }

    void InstallHostItemSync()
    {
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        // InstallClientSync below binds both roles to the same counter paths.
        MethodInfo envAck = AccessTools.Method(t, "SendEnvironmentAck");
        if (envAck != null) Patch(envAck, null, "HostEnvAckPost");
        MethodInfo blankAck = AccessTools.Method(t, "SendBlankAck");
        if (blankAck != null) Patch(blankAck, null, "HostBlankAckPost");
        MethodInfo bhUplink = AccessTools.Method(t, "HandleBlackHoleUplink");
        if (bhUplink != null) Patch(bhUplink, null, "HostBlackHolePost");
        MethodInfo hostShots = t.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "HandlePlayerShots" && m.GetParameters().Length == 2);
        if (hostShots != null) Patch(hostShots, null, "HostShotPost");
        InstallClientSync(); // host also observes reverse shot/mesh/shadow routes
    }

    public static void HostEnvAckPost(byte status)
    {
        if (active == null || !active.itemObserving) return;
        if (status == 1) active.itemEnvAckApplied++;
        else active.itemEnvAckOther++;
    }

    public static void HostBlankAckPost(byte status)
    {
        if (active == null || !active.itemObserving) return;
        if (status == 1 || status == 2) active.itemBlankAckAccepted++;
    }

    public static void HostBlackHolePost()
    {
        if (active == null || !active.itemObserving) return;
        active.itemBlackHoleUplink++;
    }

    public static void HostShotPost(bool __result)
    {
        if (active == null || !active.itemObserving) return;
        if (__result) active.itemHostShotsReceived++;
    }

    // One native firing leg. A rendered object stays under observation after table
    // removal, until it really stops rendering; Unity pool objects are never destroyed here.
    int remoteSlot, gateId = -1;
    string gateCase;
    GameActor gateOwner;
    Gun gateGun;
    bool gateLocal, gateArmed, gateSeen, gateFlashSeen;
    int gateSourceShot; // Native shot life and drawable muzzle are independent evidence.
    readonly HashSet<Projectile> gateProjectiles = new HashSet<Projectile>();
    // Capture provenance while still parented: TrailController.Start can detach the native VFX.
    sealed class TrailWitness
    {
        internal string Case, Terminal, TerminalPayload, LastRegistrationReceipt;
        internal int Slot, TrailId, SourceId, Gen, FilterId, Part = -1;
        internal uint Wire;
        internal Projectile Source;
        internal MeshFilter Filter;
        internal object Capture;
        internal Dictionary<Projectile, int> OtherBirths;
        internal bool HadIndices, TerminalSent;
        internal MeshFilter BirthFilter;
        internal int BirthFrame, BirthFilterId, Epoch, BirthRendererId, BirthBodyRendererId;
        internal Renderer BirthRenderer, BirthBodyRenderer;
        internal bool RevivalSent;
        internal bool RegistrationConflict, Shadow, ConflictSent, BirthRooted;
        internal int BirthPart = -1;
    }
    readonly Dictionary<TrailController, TrailWitness> gateTrails = new Dictionary<TrailController, TrailWitness>();
    readonly Dictionary<ulong,int> trailViewParts = new Dictionary<ulong,int>();
    readonly Dictionary<ulong,int> trailViewRenderers = new Dictionary<ulong,int>();
    readonly HashSet<ulong> trailPositive = new HashSet<ulong>();
    readonly HashSet<uint> trailReceivedShots = new HashSet<uint>();
    void ClearTrailWitnesses() { gateTrails.Clear(); trailViewParts.Clear(); trailViewRenderers.Clear(); trailPositive.Clear(); trailReceivedShots.Clear(); trailRegistration = FreezeTrailRegistration; }
    void RecordTrailReceiverView(ulong key, int part, int renderer, bool primary, bool ended, bool fireDraw)
    {
        int prior;
        if (trailViewParts.TryGetValue(key, out prior) && prior != part) part = -1;
        trailViewParts[key] = part;
        // A hidden replacement is still a replacement. Conflict is sticky for this leg.
        if (part < 0 || primary || renderer == 0 || ended
            || (trailViewRenderers.TryGetValue(key, out prior) && prior != renderer))
        {
            trailViewRenderers[key] = 0;
            trailPositive.Remove(key);
            return;
        }
        trailViewRenderers[key] = renderer;
        if (fireDraw) trailPositive.Add(key);
    }
    void TrackTrailBirth(TrailController trail, Projectile source, int gen, bool shadow = false)
    {
        // The observed component, not its possibly pooled source, owns this witness.
        if (trail == null) return;
        TrailWitness prior;
        if (gateTrails.TryGetValue(trail, out prior))
        {
            // A detached old trail is not claimed merely because its source was reused.
            // A second native birth actually observing this component is independent evidence.
            if (!ReferenceEquals(prior.Source, source) || (gen > 0 && gen != prior.Gen))
            {
                if (prior.OtherBirths == null) prior.OtherBirths = new Dictionary<Projectile, int>();
                prior.OtherBirths[source] = gen;
            }
            return;
        }
        gateTrails.Add(trail, new TrailWitness { Case = gateCase, Slot = gateSlot, TrailId = trail.GetInstanceID(),
            Source = source, SourceId = source.GetInstanceID(), Gen = gen,
            BirthFrame = Time.frameCount, BirthFilter = trail.GetComponent<MeshFilter>(), Epoch = derivedEpoch, Shadow = shadow });
        var w = gateTrails[trail];
        w.BirthFilterId = w.BirthFilter == null ? 0 : w.BirthFilter.GetInstanceID();
        w.BirthRenderer = trail.GetComponent<Renderer>();
        w.BirthBodyRenderer = source.sprite == null ? null : source.sprite.renderer;
        if (!shadow && gen > 0 && RootedParent(source, gen))
        {
            w.BirthRooted = true;
            var sprite = trail.GetComponent<tk2dBaseSprite>();
            var members = source.GetComponentsInChildren<tk2dBaseSprite>(true);
            if (sprite != null && members.Length > 0)
            {
                var root = source.sprite != null ? source.sprite : members[0];
                for (int i=0; i<members.Length && i<32; ++i)
                    if (ReferenceEquals(members[i], sprite))
                        w.BirthPart = ReferenceEquals(root, sprite) ? 0 : i+1;
            }
        }
        w.BirthRendererId = w.BirthRenderer == null ? 0 : w.BirthRenderer.GetInstanceID();
        w.BirthBodyRendererId = w.BirthBodyRenderer == null ? 0 : w.BirthBodyRenderer.GetInstanceID();
        Add(shadow ? "shadow_trail_birth" : "trail_component_birth", TrailLifetimeFields(w) + "}");
    }
    string TrailLifetimeFields(TrailWitness w)
    {
        return "{\"caseId\":" + Quote(w.Case) + ",\"ownerSlot\":" + Num(w.Slot)
            + ",\"sourceShot\":" + Num(w.SourceId) + ",\"borrowGen\":" + Num(w.Gen)
            + ",\"trail\":" + Num(w.TrailId) + ",\"birthFrame\":" + Num(w.BirthFrame)
            + ",\"birthFilter\":" + Num(w.BirthFilterId) + ",\"trailEpoch\":" + Num(w.Epoch)
            + ",\"birthRenderer\":" + Num(w.BirthRendererId) + ",\"bodyRenderer\":" + Num(w.BirthBodyRendererId)
            + ",\"observedFrame\":" + Num(Time.frameCount);
    }
    bool IndependentTrailRenderer(TrailWitness w, Renderer renderer)
    {
        return renderer != null && ReferenceEquals(w.BirthRenderer, renderer)
            && !ReferenceEquals(w.BirthBodyRenderer, renderer)
            && (w.Source == null || w.Source.sprite == null || !ReferenceEquals(w.Source.sprite.renderer, renderer));
    }
    void FreezeTrailRegistration(MeshFilter filter, object captured, Projectile source, int gen, uint wire, int part, bool valid, bool eligible)
    {
        var trail = filter.GetComponent<TrailController>();
        TrailWitness w;
        foreach (var t in gateTrails.Values)
            if (t.Wire == wire) t.RegistrationConflict = true; // Any later reuse, even across source/filter.
        if (trail == null || !gateTrails.TryGetValue(trail, out w)) return;
        bool live = valid && w.Gen == gen && RootedParent(source, gen);
        bool late = false;
        if (!live && eligible && w.BirthRooted && w.Gen > 0 && w.BirthPart == part
            && ReferenceEquals(w.BirthRenderer,trail.GetComponent<Renderer>()))
        {
            object ticket = GateField(captured, "registeringTrail");
            if (ticket != null && (bool)GateField(ticket,"originalEnded")
                && ReferenceEquals(GateField(ticket,"component"),trail) && ReferenceEquals(GateField(ticket,"filter"),filter)
                && ReferenceEquals(GateField(ticket,"projectile"),source) && Convert.ToInt32(GateField(ticket,"resolvedPart"))==part
                && Convert.ToUInt64(GateField(ticket,"lease")) != 0 && !(bool)GateField(ticket,"beamSource"))
            {
                uint shotWire=Convert.ToUInt32(GateField(ticket,"shotId")); int birthGen,instance;
                late = confirmedSource.Contains(shotWire) && captureBorrow.TryGetValue(shotWire,out birthGen)
                    && birthGen == w.Gen && captureInstance.TryGetValue(shotWire,out instance) && instance == w.SourceId;
            }
        }
        if ((!live && !late) || w.Shadow || w.Epoch != derivedEpoch || w.Case != gateCase || w.Slot != gateSlot
            || !ReferenceEquals(w.Source, source)
            || !ReferenceEquals(w.BirthFilter, filter) || w.OtherBirths != null || w.Capture != null)
        { w.RegistrationConflict = true; return; }
        w.Capture = captured; w.Wire = wire; w.Part = part; w.Filter = filter; w.FilterId = filter.GetInstanceID();
        var mesh = filter.sharedMesh;
        int indices = EffectiveTrailIndices(mesh);
        string binding = ",\"boundFilter\":" + Num(w.FilterId) + ",\"boundWire\":" + Num(wire) + ",\"boundPart\":" + Num(part);
        string stem = TrailLifetimeFields(w) + binding;
        Add("trail_component_register", stem + "}");
        Add("owned_trail_sample", stem + ",\"phase\":\"register\",\"currentFilter\":" + Num(w.FilterId)
            + ",\"currentWire\":" + Num(wire) + ",\"currentPart\":" + Num(part) + ",\"wire\":" + Num(wire)
            + ",\"part\":" + Num(part) + ",\"bindingState\":\"verified\",\"ownerVerified\":true"
            + ",\"sameGen\":" + Yes(live) + ",\"sourceMatch\":true,\"ownerMatch\":" + Yes(live) + ",\"frozenBirthProof\":" + Yes(late) + ",\"filterMatch\":true"
            + ",\"effectiveIndices\":" + Num(indices) + ",\"vertices\":" + Num(mesh == null ? -1 : mesh.vertexCount)
            + ",\"drawing\":" + Yes(indices > 0 && trail.gameObject.activeInHierarchy
                && IndependentTrailRenderer(w, trail.GetComponent<Renderer>()) && Visible(w.BirthRenderer)) + "}");
        w.HadIndices = indices > 0;
    }
    int gateSlot;
    readonly HashSet<ulong> gateMeshViews = new HashSet<ulong>();
    readonly HashSet<ulong> gateMeshEnds = new HashSet<ulong>();
    readonly List<Renderer> gateBeamChildren = new List<Renderer>();
    readonly HashSet<GameObject> gateFlash = new HashSet<GameObject>();
    readonly HashSet<Renderer> gateRenderers = new HashSet<Renderer>();
    readonly HashSet<int> gateLive = new HashSet<int>();
    readonly HashSet<int> gateDrawn = new HashSet<int>();

    static bool ArmoredPair(Gun gun, int source, int effective)
    {
        var a = gun == null ? null : gun.GetComponent<ArmoredGunModifier>();
        return a != null && source >= 0 && effective >= 0 && source != effective
            && a.ArmoredId == source && a.UnarmoredId == effective;
    }
    public static string GunGateMuzzleCandidates(Gun g)
    {
        if(active==null || !active.gateLocal || g==null || !ReferenceEquals(active.gateGun,g))return "";
        try {
            var pc=g.CurrentOwner as PlayerController;
            if(pc==null || !ReferenceEquals(pc,active.gateOwner) || !ReferenceEquals(pc.CurrentGun,g))return "";
            var map=NativeMember(Read(active.syncModInst,null),"transformedGunTargetIds") as IDictionary;
            int inst=g.GetInstanceID(); object transformed=map==null?null:map[inst];
            string effective=map==null?"null":transformed==null?Num(g.PickupObjectId):transformed is int?Num((int)transformed):"null";
            var mod=g.DefaultModule; var volley=g.Volley;
            string guard=mod==null?"missing_module":g.modifiedFinalVolley!=null?"modified_final_volley":
                g.OptionalReloadVolley!=null?"optional_reload_volley":g.alternateVolley!=null?"alternate_volley":
                volley!=null&&(volley.projectiles==null||volley.projectiles.Count!=1||!ReferenceEquals(volley.projectiles[0],mod))?"multiple_or_unbound_modules":
                mod.shootStyle==ProjectileModule.ShootStyle.Charged?"charge_selection_unobserved":
                mod.usesOptionalFinalProjectile?"optional_final_projectile":
                g.finalMuzzleFlashEffects==null||g.finalMuzzleFlashEffects.type!=VFXPoolType.None?"final_pool_possible":
                g.CriticalMuzzleFlashEffects==null||g.CriticalMuzzleFlashEffects.type!=VFXPoolType.None?"critical_pool_possible":
                g.muzzleFlashEffects==null?"missing_pool":g.muzzleFlashEffects.type!=VFXPoolType.None&&g.muzzleFlashEffects.effects==null?"missing_effects":"default_candidate";
            var sb=new StringBuilder();
            Action<string,VFXPool> candidate=(name,pool)=>{if(sb.Length!=0)sb.Append(",");sb.Append("{\"source\":").Append(Quote(name))
                .Append(",\"groups\":").Append(pool==null||pool.effects==null?"null":Num(pool.effects.Length))
                .Append(MuzzleFields(pool)).Append("}");};
            candidate("default",g.muzzleFlashEffects);candidate("final",g.finalMuzzleFlashEffects);candidate("critical",g.CriticalMuzzleFlashEffects);
            if(mod!=null && mod.chargeProjectiles!=null) foreach(var charge in mod.chargeProjectiles)
                if(charge!=null && charge.UsesOverrideMuzzleFlashVfxPool)candidate("charge_override",charge.OverrideMuzzleFlashVfxPool);
            return ",\"muzzleGunInstance\":"+Num(inst)+",\"muzzleSourceGun\":"+Num(g.PickupObjectId)
                +",\"muzzleEffectiveGun\":"+effective+",\"muzzleSelectionGuard\":"+Quote(guard)+",\"muzzleCandidates\":["+sb+"]";
        } catch(Exception){return ",\"muzzleSelectionGuard\":\"unreadable\"";}
    }
    bool GateMatches(int id)
    {
        if (gateId == id || (gateId == 59 && id == 699)) return true;
        return ArmoredPair(PickupObjectDatabase.GetById(gateId) as Gun, gateId, id);
    }
    public static void GunGateFormBirth(Projectile shot, Gun gun, int effective)
    {
        var p=active; int gen;
        if (p==null || !p.gateLocal || !p.gateArmed || shot==null || gun==null || !ReferenceEquals(gun,p.gateGun)
            || !ReferenceEquals(gun.CurrentOwner,p.gateOwner) || !p.GateOwnerMatches(shot)
            || !p.gateBorrow.TryGetValue(shot,out gen) || gen<=0 || !ArmoredPair(gun,gun.PickupObjectId,effective)) return;
        p.Add("gun_form_birth","{\"caseId\":"+Quote(p.gateCase)+",\"sourceGun\":"+Num(gun.PickupObjectId)
            +",\"effectiveGun\":"+Num(effective)+",\"gunInstance\":"+Num(gun.GetInstanceID())+",\"relation\":\"armored\""
            +",\"instance\":"+Num(shot.GetInstanceID())+",\"borrowGen\":"+Num(gen)+"}",p.roomName,Time.frameCount,p.floor);
    }

    public static void BeginGunGate(string tag, int id, int slot, bool local, Gun gun)
    {
        var p = active;
        p.gateCase = tag;
        p.p4Prefabs.Clear();

        p.frozenCaptures.Clear(); p.beamGenerations.Clear(); p.derivedBirths.Clear(); p.derivedEpoch++; p.ClearMeshBirths();
        p.gateId = id;
        p.gateSlot = slot;
        p.gateMeshViews.Clear(); p.gateMeshEnds.Clear();
        p.remoteSlot = local ? -1 : slot;
        p.gateLocal = local;
        p.gateArmed = p.gateSeen = p.gateFlashSeen = false;
        p.gateSourceShot = 0;
        p.gateGun = local ? gun : null;
        p.gateOwner = local ? gun.CurrentOwner : null;
        p.ClearTrailWitnesses();
        p.gateProjectiles.Clear();
        p.gateRenderers.Clear();
        p.gateFlash.Clear();
        p.syncSeen.Clear();
        p.tracedSent.Clear();
        p.tracedBirth.Clear(); p.gateBorrow.Clear(); p.captureBorrow.Clear(); p.captureInstance.Clear(); p.nativeBorrow.Clear(); p.pendingSource.Clear();
        p.confirmedSource.Clear(); p.publishedSource.Clear(); p.motionPoisonedGenerations.Clear();
    }

    readonly HashSet<int> derivedBirths = new HashSet<int>();
    int derivedEpoch;

    public static void SetItemObserverSlot(int slot) { active.remoteSlot = slot; }
    public static void GunGateFire() { active.gateArmed = true; }
    public static void GunGateBirth(Projectile shot)
    {
        if (active == null || !active.gateLocal || !active.gateArmed || shot == null || active.gateGun == null) return;
        active.gateProjectiles.Add(shot);
        int borrow = active.GateOwnerMatches(shot) ? active.ObserveNativeBorrow(shot) : 0;
        if (borrow != 0) active.nativeBorrow.Add(borrow);
        foreach (var trail in shot.GetComponentsInChildren<TrailController>(true))
            active.TrackTrailBirth(trail, shot, borrow);
        // Join this native birth to the independently observed pool lifetime, even without verbose tracing.
        active.Add("shot_native", "{\"caseId\":" + Quote(active.gateCase) + ",\"instance\":" + shot.GetInstanceID()
                + ",\"borrowGen\":" + Num(borrow) + DistanceField(shot) + ",\"name\":" + Quote(shot.name) + ",\"gun\":" + active.gateGun.PickupObjectId
                + ",\"sprite\":" + Yes(shot.sprite != null) + ",\"drawing\":" + Yes(shot.sprite != null && Visible(shot.sprite.renderer)) + "}");
        List<uint> wires;
        if (borrow != 0 && active.pendingSource.TryGetValue(borrow, out wires))
        {
            // Birth confirms the gun; it cannot supply a missing capture-time epoch.
            foreach (uint wire in wires)
            {
                int instance = shot.GetInstanceID(), gen;
                if (active.captureInstance[wire] != instance || active.captureBorrow[wire] != borrow) continue;
                active.confirmedSource.Add(wire);
                if (active.TryPublishBoundSource(wire, instance, out gen)) active.PublishFrozen(shot, wire, gen);
            }
            active.pendingSource.Remove(borrow);
        }
    }

    // Read optional native fields/properties without writing or inferring a missing value.
    static object NativeMember(object source, string name)
    {
        if (source == null) return null;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        try { for (Type t=source.GetType(); t!=null; t=t.BaseType) {
            var f=t.GetField(name,flags); if(f!=null)return f.GetValue(source);
            var prop=t.GetProperty(name,flags); if(prop!=null && prop.CanRead && prop.GetIndexParameters().Length==0)return prop.GetValue(source,null);
        } } catch(Exception) {}
        return null;
    }
    static string DistanceField(Projectile shot)
    {
        object v=shot==null ? null : NativeMember(shot,"SkipDistanceElapsedCheck");
        return ",\"skipDistCheck\":" + (v is bool ? Yes((bool)v) : "null");
    }

    bool traceShotPath, traceNativeView;
    readonly HashSet<uint> tracedSent = new HashSet<uint>();
    readonly HashSet<uint> tracedBirth = new HashSet<uint>();

    // Immutable pool lifetime. A missed spawn/capture is unknown, never reconstructed by census order.
    int nextBorrow;
    readonly Dictionary<Projectile,int> gateBorrow = new Dictionary<Projectile,int>();
    readonly Dictionary<uint,int> captureBorrow = new Dictionary<uint,int>(), captureInstance = new Dictionary<uint,int>();
    Action<int,int> p4CaptureConflict;
    readonly HashSet<uint> confirmedSource = new HashSet<uint>(), publishedSource = new HashSet<uint>();
    readonly HashSet<int> nativeBorrow = new HashSet<int>();
    readonly Dictionary<int,List<uint>> pendingSource = new Dictionary<int,List<uint>>();
    bool GateOwnerMatches(Projectile shot)
    {
        return gateOwner != null && gateGun != null && ReferenceEquals(gateGun.CurrentOwner, gateOwner)
            && ReferenceEquals(shot.Owner, gateOwner)
            && (ReferenceEquals(shot.PossibleSourceGun, null) || ReferenceEquals(shot.PossibleSourceGun, gateGun));
    }
    int ObserveNativeBorrow(Projectile shot)
    {
        int gen;
        if (!gateBorrow.TryGetValue(shot, out gen)) gateBorrow[shot] = gen = checked(++nextBorrow);
        return gen;
    }
    // Product capture can run in the player postfix before the gun's birth callback.
    public static void GatePostprocessBefore(PlayerController __instance, Projectile __0)
    {
        var p = active;
        if (p != null && p.gateLocal && p.gateArmed && __instance != null && __0 != null
            && ReferenceEquals(__instance, p.gateOwner) && ReferenceEquals(__instance.CurrentGun, p.gateGun)
            && p.GateOwnerMatches(__0)) p.ObserveNativeBorrow(__0);
    }
    // Only capture or a matching native birth can confirm the captured wire.
    // A zero generation is a latched conflict, never positive evidence.
    bool TryPublishBoundSource(uint wire, int instance, out int gen)
    {
        int bound;
        gen = 0;
        if (!captureInstance.TryGetValue(wire, out bound) || bound != instance
            || !captureBorrow.TryGetValue(wire, out gen) || (gen != 0 && !confirmedSource.Contains(wire))) return false;
        if (publishedSource.Add(wire))
            Add("shot_source_wire", "{\"caseId\":" + Quote(gateCase) + ",\"wire\":" + wire
                + ",\"instance\":" + Num(instance) + ",\"borrowGen\":" + Num(gen) + "}");
        return true;
    }
    public static void GatePoolSpawn(Projectile __instance) { AllocatePoolBorrow(__instance); }
    readonly HashSet<int> motionPoisonedGenerations = new HashSet<int>();
    static int AllocatePoolBorrow(Projectile __instance)
    {
        var p = active;
        if (p != null && p.gateArmed && __instance != null)
        {
            int prior;
            if (p.gateBorrow.TryGetValue(__instance, out prior))
            {
                p.ForgetFrozen(prior); // Read its wire list before removing it.
                p.pendingSource.Remove(prior);
            }
            int next=checked(++p.nextBorrow);
            p.gateBorrow[__instance]=next;
            return next;
        }
        return 0;
    }
    public static void GatePoolEnd(Projectile __instance)
    {
        var p = active;
        if (p == null || __instance == null) return;
        int gen;
        if (p.gateBorrow.TryGetValue(__instance, out gen))
        {
            p.ForgetFrozen(gen); p.pendingSource.Remove(gen); p.nativeBorrow.Remove(gen); p.gateBorrow.Remove(__instance);
        }
        p.gateProjectiles.Remove(__instance); // Do not carry visual membership into another borrow.
    }
    static uint GateMappedWire(object mod, Projectile proj)
    {
        object row = ((IDictionary)GateField(mod, "localPlayerShots"))[proj];
        if (row == null) return 0;
        object f = GateField(row, "frame");
        return ReferenceEquals(GateField(f, "projectile"), proj) ? (uint)GateField(f, "id") : 0;
    }
    public static void GateCaptureBefore(object __instance, Projectile __0, out ulong __state)
    {
        __state = 0;
        int gen;
        var p = active;
        if (p == null || !p.gateLocal || !p.gateArmed || __0 == null || !p.GateOwnerMatches(__0)
            || !p.gateBorrow.TryGetValue(__0, out gen)) return;
        try { __state = ((ulong)(uint)gen << 32) | GateMappedWire(__instance, __0); }
        catch (Exception e) { p.SyncFault(e); }
    }
    public static void GateCaptureAfter(object __instance, Projectile __0, ulong __state, bool __runOriginal)
    {
        int gen;
        var p = active;
        if (!__runOriginal || __state == 0 || p == null || __0 == null || !p.gateArmed
            || !p.gateLocal || !p.GateOwnerMatches(__0)
            || !p.gateBorrow.TryGetValue(__0, out gen) || gen != (int)(__state >> 32)) return;
        try
        {
            uint wire = GateMappedWire(__instance, __0);
            if (wire == 0 || wire == (uint)__state) return;
            int instance = __0.GetInstanceID();
            int previous;
            if (p.captureBorrow.TryGetValue(wire, out previous))
            {
                if (previous != gen || p.captureInstance[wire] != instance)
                {
                    if(previous>0) p.motionPoisonedGenerations.Add(previous);
                    p.motionPoisonedGenerations.Add(gen);
                    if (p.p4CaptureConflict != null) p.p4CaptureConflict(previous, gen);
                    if (previous != 0) p.publishedSource.Remove(wire); // invalidate an earlier positive publication
                    p.DiscardFrozen(wire); p.confirmedSource.Remove(wire);
                    p.captureBorrow[wire] = 0;
                    int poison;
                    p.TryPublishBoundSource(wire, p.captureInstance[wire], out poison);
                    return;
                }
            }
            else { p.captureBorrow.Add(wire, gen); p.captureInstance.Add(wire, instance); }
            if (p.nativeBorrow.Contains(gen) || ReferenceEquals(__0.PossibleSourceGun, p.gateGun))
                p.confirmedSource.Add(wire);
            int observed;
            if (!p.TryPublishBoundSource(wire, instance, out observed))
            {
                List<uint> wires;
                if (!p.pendingSource.TryGetValue(gen, out wires))
                    p.pendingSource[gen] = wires = new List<uint>();
                if (!wires.Contains(wire)) wires.Add(wire);
            }
            p.TraceBoundCaptureView(__0, wire, gen);
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    void TraceProduction(object mod)
    {
        foreach (object entry in ((IDictionary)GateField(mod, "playerShotProduction")).Values)
        {
            object shot = GateField(GateField(entry, "Local"), "value");
            if (shot == null) continue;
            object frame = sf.GetValue(shot);
            uint wire = (uint)si.GetValue(frame);
            // Sending can precede source confirmation. Only skip both witnesses when both exist.
            bool sent = tracedSent.Contains(wire);
            if (sent && tracedBirth.Contains(wire)) continue;
            var projectile = GateField(frame, "projectile") as Projectile;
            int gen;
            if (projectile != null && TryPublishBoundSource(wire, projectile.GetInstanceID(), out gen)
                && traceShotPath && !traceNativeView && tracedBirth.Add(wire))
            {
                int at = Time.frameCount;
                Add("shot_capture", "{\"caseId\":" + Quote(gateCase) + ",\"wire\":" + wire + ",\"nativeFrame\":" + Num(at)
                    + ",\"instance\":" + (projectile == null ? "null" : Num(projectile.GetInstanceID()))
                    + ",\"borrowGen\":" + Num(gen) + ",\"template\":" + SyncGun(mod, (ushort)st.GetValue(frame)) + ",\"sprite\":" + GateField(frame, "spriteId")
                    + ",\"flags\":" + GateField(frame, "flags") + ",\"position\":" + Quote(GateField(frame, "position").ToString()) + "}", roomName, at);

            }
            if (!traceShotPath || sent) continue;
            if ((int)GateField(entry, "targetCount") == 1 && (bool)GateField(GateField(entry, "target0"), "birthSent"))
            {
                tracedSent.Add(wire);
                Add("shot_sent", "{\"caseId\":" + Quote(gateCase) + ",\"wire\":" + wire + "}");
            }
        }
    }

    public static void EndGunGate()
    {
        active.FlushTrailWitnesses();
        active.frozenCaptures.Clear(); active.beamGenerations.Clear(); active.ClearMeshBirths();
        active.gateId = -1;
        active.gateCase = null;
        active.gateArmed = false;
        active.gateGun = null;
        active.gateOwner = null;
        active.ClearTrailWitnesses();
        active.gateProjectiles.Clear();
        active.gateRenderers.Clear();
        active.gateFlash.Clear();
    }

    static bool Visible(Renderer r) { return r != null && r.enabled && r.gameObject.activeInHierarchy; }

    // All census members are fields. Property-first lookup produces Harmony warnings
    // every frame, even on a successful field fallback. A missing field is a sync fault.
    static object GateField(object obj, string name)
    {
        var f = AccessTools.Field(obj.GetType(), name);
        if (f == null) throw new MissingFieldException(obj.GetType().FullName, name);
        return f.GetValue(obj);
    }

    void TrackFlash(GameObject fx, GameObject hand, int operation, string route)
    {
        if (fx == null || !fx.activeInHierarchy) return;
        gateFlash.Add(fx); // keep watching even after the table drops the root
        if (!gateArmed || gateFlashSeen || hand == null || operation == 0) return;
        Renderer r = fx.GetComponentsInChildren<Renderer>().FirstOrDefault(Visible);
        if (r == null) return;
        gateFlashSeen = true;
        SyncEmit(gateGun.PickupObjectId, route, fx.GetInstanceID(), r.GetInstanceID(),
            hand.GetInstanceID(), operation);
    }

    // Structural capability, not a claim that a renderer spawned. Never call GetEffect:
    // it advances the real sequence/RNG. Single and All select only group zero.
    static string MuzzleFields(VFXPool pool, string existing = "")
    {
        string kind = null;
        int count = 0;
        bool? spawnable = null;
        try
        {
            if (pool != null)
            {
                kind = Enum.GetName(typeof(VFXPoolType), pool.type); // null for an undefined numeric value
                bool first = pool.type == VFXPoolType.Single || pool.type == VFXPoolType.All;
                bool group = pool.type == VFXPoolType.SequentialGroups || pool.type == VFXPoolType.RandomGroups;
                if (pool.type == VFXPoolType.None) spawnable = false;
                else if ((first || group) && pool.effects != null)
                {
                    spawnable = false;
                    int groups = pool.effects.Length;
                    for (int i = 0; i < (first ? Math.Min(1, groups) : groups); i++)
                    {
                        VFXComplex c = pool.effects[i];
                        if (c == null) continue; // GetEffect returned null.
                        if (c.effects == null) { if (spawnable != true) spawnable = null; continue; }
                        foreach (VFXObject entry in c.effects)
                        {
                            // Native code dereferences the entry then skips null prefabs.
                            if (entry == null) { if (spawnable != true) spawnable = null; break; }
                            if (entry.effect == null) continue;
                            if (entry.effect.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                            count++; spawnable = true;
                        }
                    }
                }
            }
        }
        catch (Exception) { spawnable = null; }
        return MissingMuzzleField(existing, "muzzleSpawnable", spawnable.HasValue ? Yes(spawnable.Value) : "null")
            + MissingMuzzleField(existing, "muzzlePoolType", Quote(kind))
            + MissingMuzzleField(existing, "muzzleEffectCount", spawnable.HasValue ? Num(count) : "null");
    }

    // Driver payload is a JSON object. Only real top-level member names count (including present null).
    static string MissingMuzzleField(string json, string key, string value)
    {
        string quoted = Quote(key);
        int depth = 0;
        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];
            if (c == '{' || c == '[') depth++;
            else if (c == '}' || c == ']') depth--;
            else if (c == '"')
            {
                int start = i++;
                while (i < json.Length && json[i] != '"') { if (json[i] == '\\') i++; i++; }
                if (depth != 1 || i - start + 1 != quoted.Length || String.CompareOrdinal(json,start,quoted,0,quoted.Length) != 0) continue;
                int j = i + 1;
                while (j < json.Length && Char.IsWhiteSpace(json[j])) j++;
                if (j < json.Length && json[j] == ':') return "";
            }
        }
        return "," + quoted + ":" + value;
    }

    // Before firing no RNG or module state may be advanced to predict a selection.
    // If native HandleShootEffects can substitute another pool, do not call the
    // default pool authoritative. A changed current configuration is re-read at census.
    string CurrentMuzzleFields(string existing = "", bool activity = false)
    {
        try
        {
            Gun g = gateGun;
            PlayerController pc = gateOwner as PlayerController;
            if (gateLocal && g != null && pc != null && ReferenceEquals(pc.CurrentGun,g)
                && !g.usesContinuousMuzzleFlash && !activity && !gateFlashSeen) return "";
            if (gateLocal && g != null && pc != null && ReferenceEquals(pc.CurrentGun, g)
                && g.finalMuzzleFlashEffects != null && g.finalMuzzleFlashEffects.type == VFXPoolType.None
                && g.CriticalMuzzleFlashEffects != null && g.CriticalMuzzleFlashEffects.type == VFXPoolType.None
                && g.DefaultModule != null && g.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged
                && (g.Volley == null || (g.Volley.projectiles != null && g.Volley.projectiles.Count == 1))
                && g.modifiedFinalVolley == null && g.OptionalReloadVolley == null && g.alternateVolley == null
                && !g.DefaultModule.usesOptionalFinalProjectile
                && (g.DefaultModule.chargeProjectiles == null || !g.DefaultModule.chargeProjectiles.Any(c =>
                    c == null || c.UsesOverrideMuzzleFlashVfxPool)))
                return MuzzleFields(g.muzzleFlashEffects, existing);
        }
        catch (Exception) { }
        return MuzzleFields(null, existing);
    }

    void WatchFlash(VFXPool pool, GameObject hand = null, int operation = 0)
    {
        if (pool == null || pool.effects == null) return;
        foreach (var fx in pool.effects)
        {
            if (fx == null) continue;
            var list = (List<GameObject>)GateField(fx, "m_spawnedObjects");
            if (list != null)
                foreach (var go in list) TrackFlash(go, hand, operation, "muzzle_beam");
        }
    }

    // ShadowGunShootEffectsPrefix deliberately suppresses the shadow's native pool.
    // The drawn primary hand owns captured non-beam roots (#217) or a beam wrapper
    // pool (#222). Never use the off-hand key ~slot, a prefab or a counter as a hit.
    int WatchRemoteFlash(object mod, object weapons, object visual, GameObject hand, int operation)
    {
        int claims = 0;
        bool firing = (byte)GateField(visual, "lastPhase") == 1 && operation != 0;
        var lease = ((IDictionary)GateField(weapons, "remoteGunVfxLeases"))[remoteSlot];
        if (lease != null && ReferenceEquals(GateField(lease, "go"), hand))
        {
            claims = (int)GateField(lease, "continuousRoots");
            bool current = firing && !(bool)GateField(lease, "muzzleEnded")
                && (ushort)GateField(lease, "muzzleOperation") == operation;
            var owners = (IDictionary)GateField(weapons, "remoteGunVfxOwners");
            foreach (object root in (IEnumerable)GateField(lease, "spawned"))
            {
                if (!(bool)GateField(root, "continuous")) continue;
                var fx = (GameObject)GateField(root, "instance");
                bool bound = current && fx != null && ReferenceEquals(owners[fx], lease);
                TrackFlash(fx, hand, bound ? operation : 0, "muzzle_lease");
            }
        }
        object presentation = GateField(GateField(mod, "remoteWeaponVisuals"), "gunPresentation");
        var beam = ((IDictionary)GateField(presentation, "remoteGunPresentations"))[remoteSlot];
        if (beam != null && (ushort)GateField(beam, "gunId") == gateGun.PickupObjectId
            && (bool)GateField(beam, "active"))
        {
            claims++;
            bool current = firing && (ushort)GateField(beam, "operationId") == operation;
            WatchFlash((VFXPool)GateField(beam, "muzzlePool"), hand, current ? operation : 0);
        }
        return claims;
    }

    void WatchShot(Projectile s)
    {
        if (s == null || !s.gameObject.activeInHierarchy) return;
        // Visual census only. Membership is not source provenance.
        if ((gateOwner != null && ReferenceEquals(s.Owner, gateOwner)) ||
            (gateGun != null && ReferenceEquals(s.PossibleSourceGun, gateGun)))
            gateProjectiles.Add(s);
    }

    void WatchRenderer(Renderer r)
    {
        if (r != null) gateRenderers.Add(r);
    }

    // Stamp the actual 0x79 registry admission. A census alone cannot distinguish
    // a retained row from a new registration after a pooled projectile is borrowed again.
    static object ChainOrigin(MeshFilter filter, Projectile source, object row)
    {
        var sprite=GateField(row,"sprite") as tk2dTiledSprite;
        if(sprite==null || !ReferenceEquals(sprite.GetComponent<MeshFilter>(),filter)) return null;
        object found=null;
        foreach(var mod in source.GetComponents<ChainLightningModifier>())
            if(mod!=null && ReferenceEquals(mod.projectile,source) && ReferenceEquals(GateField(mod,"m_extantLink"),sprite))
            { if(found!=null) return null; found=mod; }
        return found;
    }
    sealed class MeshBirth
    {
        internal object Registry, Row;
        internal Projectile Source;
        internal MeshFilter Filter;
        internal int Gen, Part, Epoch, Slot;
        internal string Case;
        internal object Chain;
        internal bool Sent;
    }
    private delegate void TrailRegistration(MeshFilter filter, object captured, Projectile source, int gen, uint wire, int part, bool valid, bool eligible);
    TrailRegistration trailRegistration = null;
    readonly Dictionary<uint,MeshBirth> meshBirths = new Dictionary<uint,MeshBirth>();
    void ClearMeshBirths() { meshBirths.Clear(); chainCandidate=null; }
    // Confirm() is one accepted stock-shadow discharge per sample for this exact hand.
    Projectile chainCandidate;
    int chainCandidateGen;
    static void ChainShotConfirmed(Gun __0, Projectile __1, bool __result, bool __runOriginal)
    {
        var p=active;
        if(p==null || !p.gateLocal || !p.gateArmed || !__runOriginal || !__result || __1==null
            || !ReferenceEquals(__0,p.gateGun) || !p.GateOwnerMatches(__1)) return;
        p.chainCandidate=__1; p.chainCandidateGen=p.ObserveNativeBorrow(__1);
    }
    static void ChainPulseSample(Gun __0, ushort __2, byte __result, bool __runOriginal)
    {
        var p=active; int gen;
        if(p==null || !p.gateLocal || !p.gateArmed || !__runOriginal || !ReferenceEquals(p.gateGun,__0)) return;
        var shot=p.chainCandidate; p.chainCandidate=null;
        if(shot==null || (__result & 128)==0 || __2==0 || !p.GateOwnerMatches(shot)
            || !p.MeshEpoch(shot,out gen) || gen!=p.chainCandidateGen) return;
        p.Add("chain_source_operation","{\"caseId\":"+Quote(p.gateCase)+",\"actorSlot\":"+Num(p.gateSlot)
            +",\"sourceShot\":"+Num(shot.GetInstanceID())+",\"borrowGen\":"+Num(gen)+",\"operationId\":"+Num(__2)+"}");
    }
    Func<MeshFilter,Projectile,object,object> chainOrigin=null;
    bool MeshEpoch(Projectile source, out int gen)
    {
        if (!gateBorrow.TryGetValue(source, out gen) || gen <= 0) return false;
        bool found = false;
        foreach (var e in gateBorrow)
            if (e.Value == gen)
            {
                if (!ReferenceEquals(e.Key, source)) return false;
                found = true;
            }
        return found;
    }
    bool UniqueMeshWire(IDictionary live, MeshFilter filter, uint wire)
    {
        foreach (DictionaryEntry entry in live)
        {
            if (ReferenceEquals(entry.Key, filter) || entry.Value == null) continue;
            object f = GateField(entry.Value, "frame");
            object h = f == null ? null : GateField(f, "shot");
            if (h != null && (uint)GateField(h, "id") == wire) return false;
        }
        return true;
    }
    bool MeshOrigin(MeshFilter filter, Projectile source, int gen)
    {
        if (source == null || filter == null || gen <= 0 || !GateOwnerMatches(source)) return false;
        var trail = filter.GetComponent<TrailController>();
        TrailWitness w;
        if (trail != null && gateTrails.TryGetValue(trail, out w))
            return w.Case == gateCase && w.Slot == gateSlot && w.Gen == gen
                && ReferenceEquals(w.Source, source) && w.OtherBirths == null;
        return ReferenceEquals(filter.GetComponentInParent<Projectile>(), source);
    }
    static void MeshRegistered(object __instance, MeshFilter __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (!__runOriginal || p == null || !p.gateLocal || !p.gateArmed || String.IsNullOrEmpty(p.gateCase)
            || __0 == null || __1 == null) return;
        try
        {
            if (!ReferenceEquals(((IDictionary)__instance)[__0], __1)) return;
            object frame = GateField(__1, "frame");
            object header = frame == null ? null : GateField(frame, "shot");
            uint wire = header == null ? 0 : (uint)GateField(header, "id");
            if (wire == 0) return;
            // A reused mesh wire in this case is ambiguous, even if its new source is ineligible.
            bool unique = !p.meshBirths.ContainsKey(wire) && p.UniqueMeshWire((IDictionary)__instance, __0, wire);
            MeshBirth previous;
            if(p.meshBirths.TryGetValue(wire,out previous) && previous!=null && previous.Part==33)
                p.Add("chain_mesh_conflict","{\"caseId\":"+Quote(p.gateCase)+",\"meshWire\":"+Num(wire)+"}");
            p.meshBirths[wire] = null;
            var source = GateField(__1, "projectile") as Projectile;
            int gen = 0, part = Convert.ToInt32(GateField(frame, "part"));
            object chain = part==33 && source!=null && p.chainOrigin!=null ? p.chainOrigin(__0,source,__1) : null;
            bool valid = unique && source != null && source.GetInstanceID() != 0 && __0.GetInstanceID() != 0
                && p.MeshEpoch(source, out gen) && (part==33 ? chain!=null && p.GateOwnerMatches(source) : p.MeshOrigin(__0, source, gen))
                && part >= 0 && part <= 255 && !(bool)GateField(frame, "primaryBeam");
            if (p.trailRegistration != null) p.trailRegistration(__0, __1, source, gen, wire, part, valid,
                unique && part >= 0 && part <= 32 && !(bool)GateField(frame,"primaryBeam"));
            if (!valid) return;
            p.meshBirths[wire] = new MeshBirth { Registry = __instance, Row = __1, Source = source,
                Filter = __0, Gen = gen, Part = part, Case=p.gateCase, Slot=p.gateSlot, Epoch=p.derivedEpoch, Chain=chain };
            if(part==33)
                p.Add("chain_mesh_birth","{\"caseId\":"+Quote(p.gateCase)+",\"actorSlot\":"+Num(p.gateSlot)
                    +",\"sourceShot\":"+Num(source.GetInstanceID())+",\"borrowGen\":"+Num(gen)
                    +",\"meshWire\":"+Num(wire)+",\"part\":"+Num(part)+",\"filter\":"+Num(__0.GetInstanceID())
                    +",\"leaseEpoch\":"+Num(p.derivedEpoch)+"}");
        }
        catch (Exception e) { p.SyncFault(e); }
    }
    void ObserveMeshSources(object mod)
    {
        if (!gateLocal || !gateArmed || String.IsNullOrEmpty(gateCase) || meshBirths.Count == 0) return;
        var live = (IDictionary)GateField(mod, "localPlayerMeshes");
        foreach (var kv in meshBirths)
        {
            var b = kv.Value;
            if (b == null || b.Sent || b.Filter == null || b.Source == null || !ReferenceEquals(live, b.Registry)
                || !ReferenceEquals(live[b.Filter], b.Row) || !ReferenceEquals(GateField(b.Row, "projectile"), b.Source)) continue;
            int gen;
            object f = GateField(b.Row, "frame");
            object h = f == null ? null : GateField(f, "shot");
            if (h == null || (bool)GateField(f, "primaryBeam") || Convert.ToInt32(GateField(f, "part")) != b.Part
                || (uint)GateField(h, "id") != kv.Key || !UniqueMeshWire(live, b.Filter, kv.Key)
                || !MeshEpoch(b.Source, out gen) || gen != b.Gen || !RootedParent(b.Source, gen)
                || b.Case!=gateCase || b.Slot!=gateSlot || b.Epoch!=derivedEpoch
                || (b.Part==33 ? chainOrigin==null || !ReferenceEquals(b.Chain,chainOrigin(b.Filter,b.Source,b.Row)) : !MeshOrigin(b.Filter, b.Source, gen))) continue;
            Add("mesh_source_wire", "{\"caseId\":" + Quote(gateCase) + ",\"actorSlot\":" + Num(gateSlot)
                + ",\"sourceShot\":" + Num(b.Source.GetInstanceID()) + ",\"borrowGen\":" + Num(gen)
                + ",\"meshWire\":" + Num(kv.Key) + ",\"part\":" + Num(b.Part) + ",\"filter\":" + Num(b.Filter.GetInstanceID()) + "}");
            b.Sent = true; // Frozen source/gen/filter/part and case-local unique wire: exact tuple.
        }
    }

    sealed class DerivedEdge
    {
        internal Projectile Parent, Child;
        internal int ParentGen, ChildGen, Epoch; internal bool Accepted;
    }
    bool RootedParent(Projectile p, int gen)
    {
        return derivedBirths.Contains(gen) || (!p.SpawnedFromOtherPlayerProjectile && nativeBorrow.Contains(gen));
    }
    // Called only at the unique flagged, freshly instantiated child's native birth, never at census.
    static DerivedEdge BeginDerived(Projectile parent, Projectile child)
    {
        var p = active;
        int gen;
        if (p == null || !p.gateLocal || !p.gateArmed || p.gateGun == null || p.gateOwner == null
            || !ReferenceEquals(p.gateGun.CurrentOwner, p.gateOwner) || parent == null || child == null
            || ReferenceEquals(parent, child) || !child.SpawnedFromOtherPlayerProjectile
            || !ReferenceEquals(parent.Owner, p.gateOwner) || !p.gateBorrow.TryGetValue(parent, out gen)
            || gen <= 0 || !p.RootedParent(parent, gen)) return null;
        return new DerivedEdge { Parent = parent, Child = child, ParentGen = gen,
            ChildGen = p.ObserveNativeBorrow(child), Epoch = p.derivedEpoch };
    }
    static void FinishDerived(DerivedEdge edge)
    {
        var p = active;
        int pg, cg;
        if (edge == null || p == null || !p.gateLocal || !p.gateArmed || p.gateGun == null || p.gateOwner == null
            || !ReferenceEquals(p.gateGun.CurrentOwner, p.gateOwner) || edge.Epoch != p.derivedEpoch
            || edge.Parent == null || edge.Child == null || !edge.Child.SpawnedFromOtherPlayerProjectile
            || !ReferenceEquals(edge.Parent.Owner, p.gateOwner) || !ReferenceEquals(edge.Child.Owner, p.gateOwner)
            || !p.gateBorrow.TryGetValue(edge.Parent, out pg) || pg != edge.ParentGen || pg <= 0
            || !p.gateBorrow.TryGetValue(edge.Child, out cg) || cg != edge.ChildGen || cg <= 0 || cg == pg
            || !p.RootedParent(edge.Parent, pg) || !p.derivedBirths.Add(cg)) return;
        p.Add("shot_derived", "{\"caseId\":" + Quote(p.gateCase) + ",\"actorSlot\":" + Num(p.gateSlot)
            + ",\"gun\":" + Num(p.gateGun.PickupObjectId) + ",\"parentInstance\":" + Num(edge.Parent.GetInstanceID())
            + ",\"parentBorrowGen\":" + Num(pg) + ",\"childInstance\":" + Num(edge.Child.GetInstanceID())
            + ",\"childBorrowGen\":" + Num(cg) + "}");
        edge.Accepted=true;
    }
    // The method is void: a postfix has no child result and argument 0 is only the prefab.
    // Keep the actual flag receiver and the two epochs in an IL local unique to this invocation.
    static IEnumerable<CodeInstruction> ObserveDerivedSpawn(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        var flag = AccessTools.Field(typeof(Projectile), "SpawnedFromOtherPlayerProjectile");
        var parent = AccessTools.Field(typeof(SpawnProjModifier), "p");
        var spawn = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
            new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        int mark = code.FindIndex(x => x.opcode == OpCodes.Stfld && Equals(x.operand, flag));
        int born = code.FindIndex(x => x.Calls(spawn));
        if (flag == null || parent == null || born < 1 || mark < born + 3 || code[born-1].opcode != OpCodes.Ldc_I4_1
            || code.Count(x => x.Calls(spawn)) != 1 || code.Count(x => x.opcode == OpCodes.Stfld && Equals(x.operand, flag)) != 1
            || !code[mark-2].IsLdloc() || code[mark-1].opcode != OpCodes.Ldc_I4_1
            || code.Count(x => x.opcode == OpCodes.Ret) != 1 || code.Any(x => x.blocks.Count != 0))
            throw new InvalidOperationException("SpawnProjModifier.SpawnProjectile: unsupported derived-birth IL");
        var state = generator.DeclareLocal(typeof(DerivedEdge));
        var ret = code.Single(x => x.opcode == OpCodes.Ret);
        var load = new CodeInstruction(OpCodes.Ldloc, state);
        load.labels.AddRange(ret.labels); ret.labels.Clear();
        code.InsertRange(code.IndexOf(ret), new[] { load,
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RuntimeDiffProbe), "FinishDerived")) });
        code.InsertRange(mark + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, parent),
            new CodeInstruction(code[mark-2].opcode, code[mark-2].operand),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RuntimeDiffProbe), "BeginDerived")), new CodeInstruction(OpCodes.Stloc, state) });
        code.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldnull), new CodeInstruction(OpCodes.Stloc, state) });
        return code;
    }

    string ViewBorrowField(Component source)
    {
        var shot = source as Projectile;
        var beam = source as BeamController;
        int gen;
        if (beam != null)
        {
            int known;
            if (!BeamScope(beam) || !beamGenerations.TryGetValue(beam, out known)
                || !gateBorrow.TryGetValue(beam.projectile, out gen) || gen != known || gen <= 0) return "";
            return ",\"borrowGen\":" + Num(gen);
        }
        return gateLocal && shot != null && gateOwner != null && ReferenceEquals(shot.Owner, gateOwner)
            && gateBorrow.TryGetValue(shot, out gen) && gen > 0 ? ",\"borrowGen\":" + Num(gen) : "";
    }

    void TraceNativeView(Component source, string phase, int sampleFrame, string extra = "")
    {
        SampleNativeView(source, phase, extra, value => Add("shot_view", value, roomName, sampleFrame, floor));
    }

    sealed class AliasLease
    {
        internal int Epoch, Gen, Op; internal BeamController Beam; internal Projectile Shot;
        internal Dictionary<int,Renderer> Children = new Dictionary<int,Renderer>();
    }
    readonly Dictionary<int,AliasLease> aliasLeases=new Dictionary<int,AliasLease>();
    int aliasEpoch=-1;
    string AliasFields(Component source, Renderer renderer, string phase)
    {
        if(gateLocal || !gateArmed || renderer==null || string.IsNullOrEmpty(phase)) return "";
        var shot=source as Projectile;
        var beam=source as BeamController;
        if(beam==null && shot!=null) beam=shot.GetComponent<BeamController>();
        if(beam==null || !ShadowScope(beam) || !ReferenceEquals(beam.gameObject,source.gameObject)) return "";
        if(shot==null) shot=beam.projectile;
        int gen;
        if(shot==null || !ReferenceEquals(shot,beam.projectile) || !gateBorrow.TryGetValue(shot,out gen) || gen<=0) return "";
        int op=FrozenBeamOperation(beam,gen);
        if(op<=0) return "";
        if(aliasEpoch!=derivedEpoch) {aliasLeases.Clear();aliasEpoch=derivedEpoch;}
        AliasLease l; int id=beam.GetInstanceID();
        if(!aliasLeases.TryGetValue(id,out l) || l.Gen!=gen) {
            if(phase!="fire" || aliasLeases.Count>=512) return "";
            l=new AliasLease {Beam=beam,Shot=shot,Gen=gen,Op=op,Epoch=derivedEpoch};aliasLeases[id]=l;
        }
        if(!ReferenceEquals(l.Beam,beam) || !ReferenceEquals(l.Shot,shot) || l.Op!=op) return "";
        int ri=renderer.GetInstanceID();
        if(!l.Children.ContainsKey(ri) && l.Children.Count<64) l.Children.Add(ri,renderer);
        string retired="";
        foreach(var item in l.Children)
            if(item.Value==null || !item.Value.gameObject.activeInHierarchy || !item.Value.transform.IsChildOf(beam.transform))
                retired+=(retired.Length==0 ? "" : ",")+Num(item.Key);
        string role=ReferenceEquals(renderer.transform,beam.transform) ? "root" :
            (ImpactField(beam,renderer).EndsWith(":true",StringComparison.Ordinal) && renderer.transform.IsChildOf(beam.transform) ? "impact" : "");
        return ",\"aliasBeam\":"+Num(id)+",\"aliasShot\":"+Num(shot.GetInstanceID())+",\"aliasGen\":"+Num(gen)
            +",\"aliasOp\":"+Num(op)+",\"aliasRole\":"+Quote(role)+",\"retiredRenderers\":["+retired+"]";
    }
    void SampleNativeView(Component source, string phase, string extra, Action<string> emit)
    {
        var missile = source as RobotechProjectile;
        string fields = "{\"caseId\":" + Quote(gateCase) + ",\"phase\":" + Quote(phase)
            + ",\"instance\":" + Num(source.GetInstanceID()) + ",\"kind\":" + Quote(source.GetType().Name)
            + ",\"object\":" + Num(source.gameObject.GetInstanceID()) + ",\"position\":" + Quote(source.transform.position.ToString());
        var beam = source as BeamController;
        fields += ",\"isBeamController\":" + Yes(beam != null) + DistanceField(source as Projectile ?? (beam == null ? null : beam.projectile));
        fields += ViewBorrowField(source);
        int chainGen;
        if(!gateLocal && source is Projectile && GateOwnerMatches((Projectile)source)
            && gateBorrow.TryGetValue((Projectile)source,out chainGen) && chainGen>0) fields+=",\"chainBorrowGen\":"+Num(chainGen);
        if (beam != null && !gateLocal) fields += ShadowFields(beam);
        fields += extra;
        if (missile != null)
            fields += ",\"mode\":" + Quote(GateField(missile, "m_mode").ToString())
                + ",\"hasTarget\":" + Yes(GateField(missile, "m_currentTarget") != null)
                + ",\"distance\":" + missile.GetElapsedDistance().ToString(CultureInfo.InvariantCulture)
                + ",\"range\":" + missile.baseData.range.ToString(CultureInfo.InvariantCulture);
        var renderers = source.GetComponentsInChildren<Renderer>(phase == "capture");
        bool sampled = false;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue; // Includes destroyed Unity wrappers.
            var material = renderer.sharedMaterial;
            var shader = material == null ? null : material.shader;
            sampled = true;
            emit(fields + AliasFields(source,renderer,phase) + (beam == null ? "" : ImpactField(beam, renderer) + ReceiverRendererFields(beam, renderer)) + ",\"renderer\":" + Num(renderer.GetInstanceID()) + ",\"type\":" + Quote(renderer.GetType().Name)
                + ",\"layer\":" + Num(renderer.gameObject.layer) + ",\"drawing\":" + Yes(Visible(renderer))
                + ",\"seenByCamera\":" + Yes(renderer.isVisible) + ",\"shader\":" + Quote(shader == null ? null : shader.name) + "}");
        }
        if (!sampled) emit(fields + ",\"renderer\":null}");
    }

    sealed class FrozenCapture
    {
        internal Projectile Source;
        internal int Gen, Epoch, Frame, Floor;
        internal string Room, Capture;
        internal string[] Views;
    }
    readonly Dictionary<uint,FrozenCapture> frozenCaptures = new Dictionary<uint,FrozenCapture>();
    void DiscardFrozen(uint wire) { frozenCaptures.Remove(wire); }
    void ForgetFrozen(int gen)
    {
        List<uint> wires;
        if (pendingSource.TryGetValue(gen,out wires)) foreach (uint wire in wires) DiscardFrozen(wire);
    }
    void PublishFrozen(Projectile source, uint wire, int gen)
    {
        FrozenCapture shot;
        int live;
        if (!frozenCaptures.TryGetValue(wire,out shot) || !confirmedSource.Contains(wire) || source == null
            || !ReferenceEquals(shot.Source,source) || shot.Gen != gen || shot.Epoch != derivedEpoch || !GateOwnerMatches(source)
            || !gateBorrow.TryGetValue(source,out live) || live != gen || !tracedBirth.Add(wire)) return;
        DiscardFrozen(wire);
        Add("shot_capture",shot.Capture,shot.Room,shot.Frame,shot.Floor);
        foreach (string view in shot.Views) Add("shot_view",view,shot.Room,shot.Frame,shot.Floor);
    }
    // Freeze at the actual mapping change. Nothing is emitted until this exact lifetime is confirmed.
    void TraceBoundCaptureView(Projectile source, uint wire, int gen)
    {
        int live;
        if (!traceNativeView || source == null || gen <= 0 || !GateOwnerMatches(source)
            || !gateBorrow.TryGetValue(source, out live) || live != gen || tracedBirth.Contains(wire)) return;
        if (frozenCaptures.ContainsKey(wire)) { PublishFrozen(source,wire,gen); return; }
        object mod = Read(syncModInst, null);
        object row = ((IDictionary)GateField(mod, "localPlayerShots"))[source];
        if (row == null) return;
        object f = sf.GetValue(row);
        if (f == null || (uint)si.GetValue(f) != wire || !ReferenceEquals(GateField(f, "projectile"), source)) return;
        int at = Time.frameCount;
        string meta = ",\"wire\":" + Num(wire) + ",\"nativeFrame\":" + Num(at)
            + ",\"template\":" + Num(SyncGun(mod, (ushort)st.GetValue(f))) + ",\"sprite\":" + GateField(f, "spriteId")
            + ",\"flags\":" + GateField(f, "flags");
        var views = new List<string>();
        SampleNativeView(source, "capture", meta, views.Add);
        frozenCaptures.Add(wire,new FrozenCapture { Source=source, Gen=gen, Epoch=derivedEpoch, Frame=at, Floor=floor, Room=roomName,
            Capture="{\"caseId\":" + Quote(gateCase) + ",\"instance\":" + Num(source.GetInstanceID()) + ",\"borrowGen\":" + Num(gen)
                + meta + ",\"position\":" + Quote(GateField(f, "position").ToString()) + "}", Views=views.ToArray() });
        PublishFrozen(source,wire,gen);
    }

    readonly List<int> trailIndices = new List<int>();
    int EffectiveTrailIndices(Mesh mesh)
    {
        if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles) return -1;
        trailIndices.Clear();
        mesh.GetTriangles(trailIndices, 0);
        int used = trailIndices.Count;
        if (used % 6 != 0) return -1;
        while (used >= 6)
        {
            bool padding = true;
            for (int i = used - 6; i < used; i++) if (trailIndices[i] != 0) padding = false;
            if (!padding) break;
            used -= 6;
        }
        for (int i = 0; i < used; i += 3)
        {
            int a = trailIndices[i], b = trailIndices[i + 1], c = trailIndices[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= mesh.vertexCount || b >= mesh.vertexCount || c >= mesh.vertexCount
                || a == b || b == c || a == c) return -1;
        }
        return used;
    }
    // Read the mesh attached to THIS receiving renderer. Wire vertex capacity
    // and Renderer.enabled are not evidence of submitted triangles.
    string ReceiverTrailGeometry(Renderer renderer) { return ",\"effectiveIndices\":" + Num(ReceiverTrailIndices(renderer)); }
    int ReceiverTrailIndices(Renderer renderer)
    {
        int indices = -1;
        if (renderer != null)
        {
            try
            {
                var filter = renderer.GetComponent<MeshFilter>();
                indices = EffectiveTrailIndices(filter == null ? null : filter.sharedMesh);
            }
            catch (Exception) { } // The census still reports its other fields; geometry is unknown.
        }
        return indices;
    }
    // Source loss alone is not retirement. Require a *finished* native trail:
    // a completed source lifetime, detached component, no bones, no regrowth,
    // and a readable, exhausted draw buffer after previously seeing geometry.
    bool TrailFinished(TrailController trail, TrailWitness w, MeshFilter filter, int indices, bool currentGen)
    {
        if (currentGen || !trail.gameObject.activeInHierarchy || !w.HadIndices || indices != 0
            || w.Wire == 0 || !ReferenceEquals(w.Filter, filter)
            || (w.Source != null && trail.transform.IsChildOf(w.Source.transform))) return false;
        var bones = GateField(trail, "m_bones") as ICollection;
        return bones != null && bones.Count == 0 && (bool)GateField(trail, "destroyOnEmpty");
    }
    void PublishPendingTrailEvents(TrailWitness w)
    {
        if (w.TerminalPayload == null || w.TerminalSent) return;
        Add("owned_trail_terminal", w.TerminalPayload);
        w.TerminalSent = true;
    }
    void FlushTrailWitnesses()
    {
        foreach (var w in gateTrails.Values) PublishPendingTrailEvents(w);
    }
    void ObserveTrails(object mod, string phase, bool publish)
    {
        foreach (var row in gateTrails)
        {
            TrailController trail = row.Key;
            TrailWitness w = row.Value;
            if (publish) PublishPendingTrailEvents(w);
            if (w.Shadow)
            {
                ObserveShadowTrail(trail, w);
                continue;
            }
            bool destroyed = trail == null;
            // Observe the product's accepted Start, not a guess from renderer visibility.
            // The scan may miss short lifetimes; missing observations cannot establish a rejection.
            var accepted = (IDictionary)GateField(mod, "localPlayerTrails");
            object admission = destroyed ? null : accepted[trail];
            if (admission != null)
            {
                string phaseName = Convert.ToString(GateField(admission, "phase"));
                string first = Convert.ToString(GateField(admission, "firstReject"));
                bool retired = (bool)GateField(admission, "originalEnded");
                string receipt = phaseName + "/" + first + "/" + retired;
                if (receipt != w.LastRegistrationReceipt)
                {
                    w.LastRegistrationReceipt = receipt;
                    Add("trail_admission_observed", TrailLifetimeFields(w)
                        + ",\"admissionPhase\":" + Quote(phaseName) + ",\"firstReject\":" + Quote(first)
                        + ",\"originalTicketEnded\":" + Yes(retired) + ",\"shotId\":" + Num(Convert.ToInt64(GateField(admission,"shotId")))
                        + ",\"productionLease\":" + Quote(Convert.ToString(GateField(admission,"lease"))) + "}");
                }
            }
            MeshFilter filter = destroyed ? null : trail.GetComponent<MeshFilter>();
            if (!destroyed && !ReferenceEquals(filter, w.BirthFilter)) w.RegistrationConflict = true;
            if ((w.RegistrationConflict || w.OtherBirths != null) && !w.ConflictSent)
            {
                Add("trail_component_conflict", TrailLifetimeFields(w) + "}");
                w.ConflictSent = true;
            }
            if (destroyed && w.TerminalPayload != null) continue;
            Mesh mesh = filter == null ? null : filter.sharedMesh;
            int indices = EffectiveTrailIndices(mesh);
            if (w.TerminalPayload != null)
            {
                if (w.Terminal == "indices_exhausted" && indices > 0 && !w.RevivalSent)
                {
                    if (!w.TerminalSent) PublishPendingTrailEvents(w);
                    Add("trail_component_revived", TrailLifetimeFields(w) + ",\"effectiveIndices\":" + Num(indices) + "}");
                    w.RevivalSent = true;
                }
                continue;
            }
            Renderer renderer = destroyed ? null : trail.GetComponent<Renderer>();
            bool drawing = indices > 0 && trail.gameObject.activeInHierarchy
                && IndependentTrailRenderer(w, renderer) && Visible(renderer);
            object captured = filter == null ? null : ((IDictionary)GateField(mod, "localPlayerMeshes"))[filter];
            object frame = captured == null ? null : GateField(captured, "frame");
            object shot = frame == null ? null : GateField(frame, "shot");
            uint wire = shot == null ? 0 : (uint)GateField(shot, "id");
            int part = frame == null ? -1 : Convert.ToInt32(GateField(frame, "part"));
            Projectile source = captured == null ? null : GateField(captured, "projectile") as Projectile;
            int gen = 0;
            bool sameGen = w.Gen > 0 && w.Source != null && gateBorrow.TryGetValue(w.Source, out gen) && gen == w.Gen;
            bool sourceMatch = !ReferenceEquals(source, null) && ReferenceEquals(source, w.Source);
            bool ownerMatch = source != null && gateOwner != null && ReferenceEquals(source.Owner, gateOwner);
            bool competing = false;
            if (w.OtherBirths != null)
                foreach (var other in w.OtherBirths)
                {
                    int live;
                    if (other.Key != null && other.Key.gameObject.activeInHierarchy
                        && (other.Value == 0 || (gateBorrow.TryGetValue(other.Key, out live) && live == other.Value)))
                    { competing = true; break; }
                }
            bool current = sameGen && sourceMatch && ownerMatch && !competing && !w.RegistrationConflict
                && filter != null && wire != 0 && part >= 0;
            bool filterMatch = filter != null && ReferenceEquals(w.Filter, filter);
            bool frozen = w.Capture != null && ReferenceEquals(w.Capture, captured) && filterMatch
                && w.Wire == wire && w.Part == part;
            bool verified = current && frozen;
            // Only GatePoolEnd removes a native birth within this case. A missing lookup alone is not departure.
            bool departed = sourceMatch && (source == null || gen > w.Gen
                || (!sameGen && w.Gen > 0 && !nativeBorrow.Contains(w.Gen))
                || (gateOwner != null && ReferenceEquals(source.Owner, null) && !source.gameObject.activeInHierarchy));
            bool retained = frozen && !competing && !w.RegistrationConflict && (!sameGen || !ownerMatch) && departed;
            if (indices > 0 && w.Wire != 0 && ReferenceEquals(w.Filter, filter)) w.HadIndices = true;
            if (w.Terminal == null)
            {
                if (destroyed) w.Terminal = "destroyed";
                else if (TrailFinished(trail, w, filter, indices, sameGen)) w.Terminal = "indices_exhausted";
            }
            if (w.Wire == 0)
                Add("trail_component_frame", TrailLifetimeFields(w)
                    + ",\"currentFilter\":" + Num(filter == null ? 0 : filter.GetInstanceID())
                    + ",\"sameFilter\":" + Yes(filter != null && ReferenceEquals(filter, w.BirthFilter))
                    + ",\"effectiveIndices\":" + Num(indices) + ",\"destroyed\":" + Yes(destroyed)
                    + ",\"drawing\":" + Yes(drawing)
                    + ",\"currentRenderer\":" + Num(renderer == null ? 0 : renderer.GetInstanceID())
                    + ",\"captured\":" + Yes(captured != null) + ",\"competing\":" + Yes(w.OtherBirths != null) + "}");
            if (!publish && w.Terminal == null) continue;
            string state = captured == null ? "missing" : verified ? "verified" : retained ? "retained" : "conflict";
            string fields = "{\"caseId\":" + Quote(w.Case) + ",\"phase\":" + Quote(phase) + ",\"ownerSlot\":" + Num(w.Slot)
                + ",\"observedFrame\":" + Num(Time.frameCount) + ",\"trailEpoch\":" + Num(w.Epoch)
                + ",\"sourceShot\":" + Num(w.SourceId) + ",\"trail\":" + Num(w.TrailId) + ",\"borrowGen\":" + Num(w.Gen)
                + ",\"boundFilter\":" + Num(w.FilterId) + ",\"boundWire\":" + Num(w.Wire) + ",\"boundPart\":" + Num(w.Part)
                + ",\"currentFilter\":" + Num(filter == null ? 0 : filter.GetInstanceID()) + ",\"currentWire\":" + Num(wire)
                + ",\"currentPart\":" + Num(part) + ",\"bindingState\":" + Quote(state)
                + ",\"sameGen\":" + Yes(sameGen) + ",\"sourceMatch\":" + Yes(sourceMatch)
                + ",\"ownerMatch\":" + Yes(ownerMatch) + ",\"filterMatch\":" + Yes(filterMatch)
                + ",\"effectiveIndices\":" + Num(indices);
            if (w.Terminal != null)
            {
                w.TerminalPayload = fields + ",\"wire\":" + Num(w.Wire) + ",\"part\":" + Num(w.Part)
                    + ",\"reason\":" + Quote(w.Terminal) + "}";
                if (publish) PublishPendingTrailEvents(w);
                continue;
            }
            string sample = fields + ",\"part\":" + Num(verified ? part : -1) + ",\"ownerVerified\":" + Yes(verified)
                + ",\"wire\":" + Num(verified ? wire : 0) + ",\"vertices\":" + Num(mesh == null ? -1 : mesh.vertexCount)
                + ",\"drawing\":" + Yes(drawing) + "}";
            if (publish) Add("owned_trail_sample", sample);
        }
    }

    void ObserveShadowTrail(TrailController trail, TrailWitness w)
    {
        bool destroyed = trail == null;
        var filter = destroyed ? null : trail.GetComponent<MeshFilter>();
        var renderer = destroyed ? null : trail.GetComponent<Renderer>();
        w.RegistrationConflict |= w.OtherBirths != null || (!destroyed &&
            (w.TerminalSent || !ReferenceEquals(filter, w.BirthFilter) || !IndependentTrailRenderer(w, renderer)));
        if (w.RegistrationConflict)
        {
            if (!w.ConflictSent)
            {
                Add("shadow_trail_conflict", TrailLifetimeFields(w) + "}");
                w.ConflictSent = true;
            }
            return;
        }
        if (destroyed)
        {
            if (w.TerminalSent) return;
            w.TerminalSent = true;
            Add("shadow_trail_end", TrailLifetimeFields(w) + ",\"reason\":\"destroyed\"}");
            return;
        }
        int indices = EffectiveTrailIndices(filter == null ? null : filter.sharedMesh);
        if (trail.gameObject.activeInHierarchy && indices > 0 && Visible(renderer))
            Add("shadow_trail_draw", TrailLifetimeFields(w) + ",\"effectiveIndices\":" + Num(indices)
                + ",\"currentFilter\":" + Num(filter.GetInstanceID()) + ",\"sameFilter\":true"
                + ",\"renderer\":" + Num(renderer.GetInstanceID()) + ",\"drawing\":true}");
    }

    // Called by the Driver every update, with no witness cap. A wire key is
    // (slot << 32) | id, not an id. Counts are local, not cross-process IDs.
    public static int[] GunGateCensus(string phase, int epoch, bool publish)
    {
        var p = active;
        try { return p.Census(phase, epoch, publish); }
        catch (Exception e) { p.SyncFault(e); return new int[9]; }
    }

    // A chain attachment earns a draw only for submitted triangles of its own filter.
    string ChainReceiverFields(Renderer renderer, int frameVertices)
    {
        int used = -1;
        try
        {
            var filter = renderer == null ? null : renderer.GetComponent<MeshFilter>();
            used = EffectiveTrailIndices(filter == null ? null : filter.sharedMesh);
        }
        catch (Exception) { } // Unreadable is not geometric evidence.
        return ",\"drawing\":" + Yes(Visible(renderer) && frameVertices > 0 && used > 0)
            + ",\"effectiveIndices\":" + Num(used);
    }

    void AddCensusView(string type, string payload, string phase, int sampleFrame)
    {
        Add(type, payload + ",\"phase\":" + Quote(phase) + "}", roomName, sampleFrame, floor);
    }

    void AddCensus(string payload, int sampleFrame)
    {
        Add("shot_census", payload + ",\"nativeFrame\":" + Num(sampleFrame) + "}", roomName, sampleFrame, floor);
    }

    int[] Census(string phase, int epoch, bool publish)
    {
        if (!syncReady || syncModInst == null) return new int[9];
        int sampleFrame = Time.frameCount;
        sampledBeams.Clear();
        object mod = Read(syncModInst, null);
        gateLive.Clear();
        if (gateArmed && gateLocal) TraceProduction(mod);
        if (gateArmed && gateLocal) ObserveMeshSources(mod);
        gateDrawn.Clear();
        int shadow = 0, wire = 0, mesh = 0, hidden = 0, flashes = 0, example = 0;
        bool traceView = traceNativeView && gateArmed && publish;
        if (gateArmed && gateTrails.Count != 0) ObserveTrails(mod, phase, publish);
        if (traceView && gateLocal && gateGun != null && gateGun.ActiveBeams != null)
            foreach (var module in gateGun.ActiveBeams)
                if (module.beam != null) TraceCensusBeam(module.beam, phase, sampleFrame);
        foreach (Projectile s in StaticReferenceManager.AllProjectiles) WatchShot(s);
        // Reconcile active orphans, even if both the native registry and sync table have already forgotten one.
        if (publish) foreach (Projectile s in UnityEngine.Object.FindObjectsOfType<Projectile>()) WatchShot(s);
        if (!gateLocal)
        {
            foreach (Projectile s in (IEnumerable)GateField(mod, "shadowProjectiles")) WatchShot(s);
            foreach (BeamController b in (IEnumerable)GateField(mod, "shadowBeams"))
                if (b != null && b.gameObject.activeInHierarchy && gateOwner != null
                    && (ReferenceEquals(b.Owner, gateOwner) || ReferenceEquals(b.Gun, gateGun)))
                {
                    gateLive.Add(b.gameObject.GetInstanceID()); // Raw occupancy is not a view witness.
                    if (gateArmed && !CurrentCensusBeam(b)) continue;
                    if (gateArmed && gateGun != null && ReferenceEquals(b.Owner, gateOwner)
                        && ReferenceEquals(b.Gun, gateGun))
                    {
                        gateBeamChildren.Clear();
                        b.GetComponentsInChildren<Renderer>(true, gateBeamChildren);
                        Renderer draw = null;
                        foreach (var child in gateBeamChildren) { WatchRenderer(child); if (draw == null && Visible(child)) draw = child; }
                        gateBeamChildren.Clear();
                        if (draw != null) SyncEmit(gateGun.PickupObjectId, "shadow_beam", b.GetInstanceID(), draw.GetInstanceID(), proof: ShadowFields(b) + ImpactField(b,draw) + ReceiverRendererFields(b,draw), sampleFrame: sampleFrame);
                    }
                    if (traceView) TraceCensusBeam(b, phase, sampleFrame);
                }
            foreach (DictionaryEntry row in (IDictionary)GateField(mod, "teammateShots"))
            {
                ulong k = (ulong)row.Key;
                if ((int)(k >> 32) != remoteSlot) continue;
                object f = sf.GetValue(row.Value);
                if (f == null || (int)so.GetValue(f) != remoteSlot || (uint)si.GetValue(f) != (uint)k)
                    throw new InvalidOperationException("shot77 binding");
                tk2dSprite s = sv.GetValue(row.Value) as tk2dSprite;
                Renderer r = s == null ? null : s.renderer;
                if (publish && gateArmed && phase == "fire" && r != null && SyncGun(mod, (ushort)st.GetValue(f)) == gateId)
                    trailReceivedShots.Add((uint)k);
                if (publish && traceShotPath && gateArmed && r != null)
                {
                    var material = r.sharedMaterial;
                    AddCensusView("shot_visual", "{\"caseId\":" + Quote(gateCase) + ",\"wire\":" + (uint)k
                        + ",\"template\":" + SyncGun(mod, (ushort)st.GetValue(f)) + ",\"shell\":" + Yes((bool)ss.GetValue(row.Value))
                        + ",\"layer\":" + s.gameObject.layer + ",\"sprite\":" + s.spriteId + ",\"alpha\":" + (int)(255 * s.color.a)
                        + ",\"shader\":" + Quote(material == null ? "" : material.shader.name) + ",\"drawing\":" + Yes(Visible(r))
                        + ",\"seenByCamera\":" + Yes(r.isVisible) + ",\"bounds\":" + Quote(r.bounds.ToString())
                        + ",\"position\":" + Quote(s.transform.position.ToString()) + ",\"scale\":" + Quote(s.scale.ToString())
                        + ",\"collection\":" + Quote(s.Collection.name) + ",\"renderer\":" + Num(r.GetInstanceID())
                        + ",\"visual\":" + s.GetInstanceID(), phase, sampleFrame);
                }
                WatchRenderer(r);
                if (Visible(r)) wire++;
                else if ((bool)sa.GetValue(row.Value)) wire++;
                else hidden++; // silent hide alone cannot prove retirement
            }
            foreach (DictionaryEntry row in (IDictionary)GateField(mod, "teammateMeshes"))
            {
                if ((int)((ulong)row.Key >> 32) != remoteSlot) continue;
                Renderer r = GateField(row.Value, "renderer") as Renderer;
                if (publish && gateArmed && r != null)
                {
                    gateMeshViews.Add((ulong)row.Key);
                    object frame = GateField(row.Value, "frame");
                    int part = Convert.ToInt32(GateField(frame, "part"));
                    int vertices = Convert.ToInt32(GateField(frame, "vertexCount"));
                    bool primary = ((byte)GateField(frame, "flags") & 16) != 0;
                    ulong key = (ulong)row.Key;
                    RecordTrailReceiverView(key, part, r.GetInstanceID(), primary, gateMeshEnds.Contains(key),
                        phase == "fire" && !primary && part != 33 && vertices > 0 && Visible(r) && ReceiverTrailIndices(r) > 0);
                    string geo = part == 33 ? ChainReceiverFields(r, vertices) + ",\"seenByCamera\":"
                        : ",\"drawing\":" + Yes(Visible(r)) + ReceiverTrailGeometry(r) + ",\"seenByCamera\":";
                    AddCensusView("mesh_view", "{\"caseId\":" + Quote(gateCase)
                        + ",\"ownerSlot\":" + Num(gateSlot) + ",\"primary\":" + Yes(((byte)GateField(frame, "flags") & 16) != 0) + ",\"key\":" + Num((uint)(ulong)row.Key) + ",\"part\":" + GateField(frame, "part")
                        + ",\"vertices\":" + Num(vertices) + ",\"generation\":" + GateField(row.Value, "generation")
                        + ",\"epoch\":" + Num(epoch) + ",\"renderer\":" + Num(r.GetInstanceID())
                        + geo + Yes(r.isVisible) + ",\"bounds\":" + Quote(r.bounds.ToString()), phase, sampleFrame);
                }
                WatchRenderer(r);
                if (Visible(r)) mesh++;
            }
            if (publish && gateMeshViews.Count != 0)
            {
                var ends = (HashSet<ulong>)GateField(mod, "endedPlayerMeshes");
                foreach (ulong key in gateMeshViews)
                    if (ends.Contains(key) && gateMeshEnds.Add(key))
                        Add("mesh_end", "{\"caseId\":" + Quote(gateCase) + ",\"wire\":" + Num((uint)key)
                            + ",\"ownerSlot\":" + Num(gateSlot) + ",\"epoch\":" + Num(epoch)
                            + ",\"part\":" + Num(trailViewParts[key]) + "}", roomName, sampleFrame, floor);
            }
            object receiver = GateField(mod, "genericBeamReceiver");
            if (receiver != null)
                foreach (DictionaryEntry row in (IDictionary)GateField(receiver, "active"))
                    if ((int)((ulong)row.Key >> 32) == remoteSlot)
                    {
                        mesh++;
                        if (!publish || !gateArmed) continue;
                        object handle = GateField(row.Value, "RenderHandle");
                        var renderer = handle == null ? null : GateField(handle, "Renderer") as Renderer;
                        object header = GateField(GateField(row.Value, "Frame"), "Header");
                        AddCensusView("mesh_view", "{\"caseId\":" + Quote(gateCase)
                            + ",\"ownerSlot\":" + Num(gateSlot) + ",\"primary\":" + Yes(((byte)GateField(header, "Flags") & 16) != 0)
                            + ",\"key\":" + Num((uint)(ulong)row.Key) + ",\"part\":" + GateField(header, "Part")
                            + ",\"drawing\":" + Yes(Visible(renderer)), phase, sampleFrame);
                    }
        }
        else if (gateGun != null && (bool)syncLive.Invoke(null, new object[] { gateGun }))
            gateLive.Add(gateGun.GetInstanceID());
        foreach (Projectile s in gateProjectiles)
        {
            if (s == null || !s.gameObject.activeInHierarchy) continue;
            if (s.Owner != null && gateOwner != null && !ReferenceEquals(s.Owner, gateOwner)) continue;
            if (motionTrace && gateLocal && publish) SampleMotion(s,mod,phase,sampleFrame);
            if (traceView) TraceNativeView(s, phase, sampleFrame);
            gateLive.Add(s.gameObject.GetInstanceID());
            if (s.sprite != null) WatchRenderer(s.sprite.renderer);
            if (!gateLocal)
            {
                shadow++;
                if (gateArmed && gateSourceShot == 0 && gateGun != null
                    && ReferenceEquals(s.Owner, gateOwner) && (ReferenceEquals(s.PossibleSourceGun, gateGun)
                        || ReferenceEquals(s, Read(syncLast, gateGun))))
                    gateSourceShot = s.GetInstanceID();
                if (gateArmed && !gateSeen && s.sprite != null && Visible(s.sprite.renderer)
                    && gateGun != null && ReferenceEquals(s.PossibleSourceGun, gateGun))
                    SyncEmit(gateGun.PickupObjectId, "shadow_projectile", s.GetInstanceID(), s.sprite.GetInstanceID());
            }
        }
        if (traceView) TraceBoundBeams(phase, sampleFrame);
        foreach (Renderer r in gateRenderers)
            if (Visible(r)) gateDrawn.Add(r.gameObject.GetInstanceID());
        gateLive.UnionWith(gateDrawn);
        if (gateLive.Count != 0) example = gateLive.First();
        bool continuous = gateGun != null && gateGun.usesContinuousMuzzleFlash;
        if (continuous)
        {
            WatchFlash(gateGun.muzzleFlashEffects);
            WatchFlash(gateGun.finalMuzzleFlashEffects);
            WatchFlash(gateGun.CriticalMuzzleFlashEffects);
        }
        int operation = 0, claims = 0;
        bool viewBound = false;
        if (!gateLocal && gateGun != null && continuous)
        {
            object weapons = StateOwner(mod, "weaponsState");
            object visual = ((IDictionary)GateField(weapons, "remoteGunVisuals"))[remoteSlot];
            if (visual != null && (ushort)GateField(visual, "gunId") == gateGun.PickupObjectId)
            {
                var hand = (GameObject)GateField(visual, "go");
                viewBound = hand != null && hand.activeInHierarchy && (bool)GateField(visual, "drawReady");
                if (viewBound) operation = (ushort)GateField(visual, "lastOperationId");
                if (viewBound) claims = WatchRemoteFlash(mod, weapons, visual, hand, operation);
            }
        }
        foreach (GameObject fx in gateFlash)
        {
            if (fx == null || !fx.activeInHierarchy) continue;
            bool attached = gateGun != null && fx.transform.IsChildOf(gateGun.transform);
            if (attached || fx.GetComponentsInChildren<Renderer>().Any(Visible))
            { flashes++; example = fx.GetInstanceID(); }
        }
        bool lit = continuous && (bool)GateField(gateGun, "m_isContinuousMuzzleFlashOut");
        // A stale boolean without a live attached/drawable object is not proof of a visible leak.
        if ((lit || claims > 0) && flashes == 0) hidden++;
        if (gateLocal && gateArmed && flashes > 0) gateFlashSeen = true;
        // Missing visuals can never become a successful zero-vs-zero proof.
        int live = Math.Max(gateLive.Count, Math.Max(wire, mesh));
        if (p4Trace && gateArmed && publish) SampleP4(mod, phase);
        if (publish)
            AddCensus("{\"caseId\":" + Quote(gateCase) + ",\"phase\":" + Quote(phase)
                + ",\"epoch\":" + Num(epoch) + ",\"alive\":" + Num(live) + ",\"drawable\":" + Num(gateDrawn.Count)
                + ",\"muzzle\":" + Num(flashes) + ",\"muzzleFlag\":" + Yes(lit) + ",\"continuous\":" + Yes(continuous)
                + ",\"muzzleSeen\":" + Yes(gateFlashSeen) + ",\"gunBound\":" + Yes(gateGun != null)
                + (gateLocal && gateGun != null ? ",\"reloading\":" + Yes(gateGun.IsReloading) + CurrentMuzzleFields("", flashes > 0 || lit || claims > 0) + GunGateMuzzleCandidates(gateGun) : "")
                + ",\"viewBound\":" + Yes(viewBound) + ",\"operationId\":" + Num(operation)
                + ",\"muzzleClaims\":" + Num(claims) + ",\"sourceShot\":" + Num(gateSourceShot)
                + ",\"shadow\":" + Num(shadow) + ",\"shot77\":" + Num(wire) + ",\"mesh79\":" + Num(mesh)
                + ",\"hidden\":" + Num(hidden) + ",\"example\":" + Num(example), sampleFrame);
        return new[] { live, flashes, gateSeen ? 1 : 0, 1, hidden, gateFlashSeen ? 1 : 0,
            gateSourceShot, viewBound ? 1 : 0, gateDrawn.Count };
    }

    // Raw P4 witnesses only. Unknown identities remain null: these samples are not
    // a completed window and do not authorize a zero count for another channel.
    bool p4Trace;
    sealed class P4SpawnWitness
    {
        internal Projectile Shot;
        internal string Prefab;
        internal GameObject Template;
        internal bool DuringRelease;
        internal int Gen, Operation, Instance;
        internal bool Retired, Native;
        internal int BirthFrame, EndFrame, NativeBirthFrame = -1;
        internal List<Dictionary<string, object>> Parts;
    }
    // A generator on one endpoint cannot name the other endpoint's pooled object.
    // Keep a fixture-local history as active projectile references may be reused.
    readonly List<P4SpawnWitness> p4History = new List<P4SpawnWitness>();
    P4SpawnWitness p4Pending;
    string p4Fields, p4Kind;
    sealed class P4WireLife
    {
        internal object Record;
        internal bool Conflict, Ended, Visible;
        internal int FirstFrame, EndFrame;
    }
    readonly Dictionary<uint, P4WireLife> p4WireLives = new Dictionary<uint, P4WireLife>();
    readonly HashSet<int> p4PoisonedGenerations = new HashSet<int>();
    public static void P4Fixture(string fields, string kind)
    {
        var p = active;
        if (p == null) return;
        p.p4Fields = fields; p.p4Kind = kind; p.p4Pending = null;
        p.p4History.Clear(); p.p4Prefabs.Clear(); p.p4WireLives.Clear(); p.p4PoisonedGenerations.Clear();
    }

    // This identity handoff carries no receiver observations. Each endpoint closes
    // its own window; no equality of process-local instance or generation is assumed.
    public static void P4OwnerBirth(Projectile shot)
    {
        var p = active; P4SpawnWitness b; int gen;
        if (p != null && p.p4Fields != null && p.gateLocal && p.gateArmed && shot != null
            && p.GateOwnerMatches(shot) && p.gateBorrow.TryGetValue(shot, out gen) && p.nativeBorrow.Contains(gen)
            && p.p4Prefabs.TryGetValue(shot, out b) && b.Gen == gen && ReferenceEquals(b.Shot, shot))
        { b.Native = true; b.NativeBirthFrame = Time.frameCount; }
    }
    public static void P4HeldSwing(string clip, int clipFrame, int expectedOperation)
    {
        var p = active;
        if (p == null || p.p4Fields == null || p.p4Kind != "charged_melee" || !p.gateArmed || p.gateGun == null
            || String.IsNullOrEmpty(clip) || clip != p.gateGun.shootAnimation || clip == p.gateGun.idleAnimation || clipFrame < 0) return;
        var latest = p.p4History.Where(x => x.Operation > 0 && !x.Retired
            && (p.gateLocal ? x.DuringRelease && x.Native : expectedOperation == x.Operation)).ToArray();
        if (latest.Length != 1) return;
        int at = Time.frameCount;
        p.Add("p4_melee", p.p4Fields + ",\"gun\":" + Num(p.gateId) + ",\"operationId\":" + Num(latest[0].Operation)
            + ",\"hand\":\"main\",\"kind\":\"swing\",\"phase\":\"swing\",\"held\":true,\"drawing\":true,\"clip\":" + Quote(clip)
            + ",\"clipFrame\":" + Num(clipFrame) + ",\"frame\":" + Num(at) + ",\"observedFrame\":" + Num(at) + "}", p.roomName, at);
    }

    // The confirmed capture table retains the exact instance/generation after
    // OnDespawned. Resolve here so a short borrow between censuses is not lost.
    static bool P4ResolveWire(int instance, int gen, Dictionary<uint,int> generations,
        Dictionary<uint,int> instances, HashSet<uint> confirmed, HashSet<int> poisoned, out uint wire)
    {
        wire = 0;
        if (poisoned.Contains(gen)) return false;
        foreach (var captured in generations)
        {
            if (captured.Value != gen) continue;
            int obj;
            if (captured.Key == 0 || wire != 0 || !confirmed.Contains(captured.Key)
                || !instances.TryGetValue(captured.Key, out obj) || obj != instance) return false;
            wire = captured.Key;
        }
        return true; // Zero only when no capture was observed for this generation.
    }

    public static string P4BorrowKeys()
    {
        var p = active;
        var keys = new List<string>();
        if (p == null || !p.p4Trace || !p.gateLocal || p.p4Fields == null) return "";
        foreach (var b in p.p4History)
        {
            if (!b.Native || !b.Retired || String.IsNullOrEmpty(b.Prefab)) continue;
            uint wire;
            if (!P4ResolveWire(b.Instance, b.Gen, p.captureBorrow, p.captureInstance,
                p.confirmedSource, p.p4PoisonedGenerations, out wire)) continue;
            if (wire == 0 && (b.Operation <= 0 || p.p4History.Count(x => x.Operation == b.Operation) != 1)) continue;
            keys.Add(Num(b.Gen) + ":" + Num(b.Operation) + ":" + Num(wire) + ":" +
                Convert.ToBase64String(Encoding.UTF8.GetBytes(b.Prefab)));
        }
        return String.Join(";", keys.ToArray());
    }

    public static void P4CloseBorrows(string keys)
    {
        var p = active;
        if (p == null || !p.p4Trace || !p.gateArmed || p.p4Fields == null || String.IsNullOrEmpty(keys)) return;
        var all = keys.Split(';');
        var nativeRows = new List<KeyValuePair<int,string>>();
        foreach (var key in all)
        {
            var s = key.Split(':');
            int gen, op; uint wire;
            if (s.Length != 4 || !Int32.TryParse(s[0], out gen) || gen <= 0 || !Int32.TryParse(s[1], out op)
                || op < 0 || op > 65535 || !UInt32.TryParse(s[2], out wire)) continue;
            string prefab = Encoding.UTF8.GetString(Convert.FromBase64String(s[3]));
            P4SpawnWitness b = null;
            P4WireLife w = null;
            if (p.gateLocal)
            {
                var owners = p.p4History.Where(x => x.Native && x.Retired && x.Gen == gen && x.Prefab == prefab).ToArray();
                if (owners.Length != 1) continue;
                b = owners[0];
            }
            else if (wire != 0)
            {
                if (!p.p4WireLives.TryGetValue(wire, out w) || !w.Ended || w.Conflict) continue;
            }
            else if (op > 0 && all.Count(x => x.Split(':')[1] == s[1]) == 1)
            {
                var matches = p.p4History.Where(x => x.Operation == op).ToArray();
                if (matches.Length == 1 && matches[0].Retired && matches[0].Prefab == prefab) b = matches[0];
            }
            if (b == null && w == null) continue;
            int at = Time.frameCount;
            var evidence = new Dictionary<string, object>();
            p.P4Context(evidence, "fixture_close");
            evidence["sourceBorrowGen"] = gen; evidence["operationId"] = op == 0 ? null : (object)op;
            evidence["sourcePrefab"] = prefab; evidence["sourceWire"] = wire == 0 ? null : (object)wire;
            evidence["localBorrowGen"] = b == null ? null : (object)b.Gen;
            evidence["firstFrame"] = b == null ? w.FirstFrame : b.BirthFrame;
            evidence["terminalFrame"] = b == null ? w.EndFrame : b.EndFrame;
            evidence["sampledParts"] = b == null ? null : b.Parts;
            evidence["wireSpriteDrawObserved"] = w == null ? null : (object)w.Visible;
            p.Add("p4_bound_retirement", P4Json(evidence), p.roomName, at);
            if (op > 0 && p.p4Kind == "charged_melee" && p.gateLocal && b != null && b.NativeBirthFrame >= 0)
            {
                string stem = p.p4Fields + ",\"gun\":" + Num(p.gateId) + ",\"operationId\":" + Num(op)
                    + ",\"hand\":\"main\",\"instance\":" + Num(b.Instance) + ",\"borrowGen\":" + Num(gen);
                nativeRows.Add(new KeyValuePair<int,string>(b.NativeBirthFrame, stem + ",\"kind\":\"birth\",\"frame\":" + Num(b.NativeBirthFrame)
                    + ",\"observedFrame\":" + Num(b.NativeBirthFrame) + "}"));
                nativeRows.Add(new KeyValuePair<int,string>(b.EndFrame, stem + ",\"kind\":\"retire\",\"frame\":" + Num(b.EndFrame)
                    + ",\"observedFrame\":" + Num(b.EndFrame) + "}"));
            }
            if (op == 0 || p.p4Kind != "non_tk2d") continue;
            object viewBound = null;
            if (!p.gateLocal)
            {
                var mod = Read(p.syncModInst, null);
                var m = AccessTools.Method(mod.GetType(), "WeaponOwnerForSlot", new[] { typeof(int) });
                var peer = m == null ? null : m.Invoke(mod, new object[] { p.remoteSlot });
                var lease = GunNoSpriteWitness.Capture(p.remoteSlot, peer, StateOwner(mod,"weaponsState"), b == null ? null : b.Prefab, null);
                if (!object.Equals(lease["operationId"], (ushort)op) || !object.Equals(lease["effectiveGun"], (ushort)p.gateId)) continue;
                lease["borrowGen"] = b == null ? null : (object)b.Gen;
                lease["sourceBorrowGen"] = gen;
                p.P4Context(lease, "fixture_close"); p.Add("p4_lease_sample", P4Json(lease), p.roomName, at);
                if (object.Equals(lease["handOperation"], (ushort)op) && object.Equals(lease["handGun"], (ushort)p.gateId))
                    viewBound = lease["drawReady"];
            }
            // Identity and terminal are known; uninstrumented channels remain open.
            evidence["op"] = op; evidence["prefab"] = prefab; evidence["borrowGen"] = gen;
            evidence["slot"] = p.gateSlot; evidence["viewBound"] = viewBound;
            evidence["body"] = new Dictionary<string,object> { { "complete", false }, { "terminalFrame", evidence["terminalFrame"] } };
            evidence.Remove("caseId"); evidence.Remove("actorSlot");
            p.Add("p4_non_tk2d", p.p4Fields + "," + P4Json(evidence).Substring(1), p.roomName, at);
        }
        foreach (var ev in nativeRows.OrderBy(x => x.Key))
            p.Add("p4_melee", ev.Value, p.roomName, ev.Key);
    }

    static void P4Confirmed(Gun __0, Projectile __1, bool __result, bool __runOriginal)
    {
        var p = active;
        P4SpawnWitness b;
        int gen;
        if (p == null || !p.p4Trace || p.p4Fields == null || !p.gateArmed || !p.gateLocal
            || !__runOriginal || !__result || !ReferenceEquals(p.gateGun, __0)) return;
        p.p4Pending = __1 != null && p.GateOwnerMatches(__1) && p.p4Prefabs.TryGetValue(__1, out b)
            && p.gateBorrow.TryGetValue(__1, out gen) && gen > 0 && gen == b.Gen ? b : null;
    }
    static void P4Pulse(Gun __0, ushort __2, byte __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.gateLocal || !ReferenceEquals(p.gateGun, __0)) return;
        var b = p.p4Pending; p.p4Pending = null;
        int gen;
        if (b != null && p.p4Fields != null && p.gateArmed && __runOriginal && (__result & 128) != 0
            && __2 != 0 && b.Shot != null && p.gateBorrow.TryGetValue(b.Shot, out gen)
            && gen == b.Gen && p.GateOwnerMatches(b.Shot)) b.Operation = __2;
    }
    readonly Dictionary<Projectile, P4SpawnWitness> p4Prefabs = new Dictionary<Projectile, P4SpawnWitness>();

    bool p4Releasing;
    public static void P4ReleaseScope(bool value)
    {
        if (active != null) active.p4Releasing = value && active.p4Trace && active.gateArmed && active.gateLocal;
    }

    // A real SpawnManager argument is stronger than stripping "(Clone)" from
    // the instance name. Do not create a generation when the native hook missed it.
    static void P4SpawnAfter(GameObject __0, GameObject __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.p4Trace || !p.gateArmed || !__runOriginal || __0 == null || __result == null) return;
        var shot = __result.GetComponent<Projectile>();
        if (shot == null) return;
        int gen;
        if (p.p4Fields == null || !p.gateBorrow.TryGetValue(shot, out gen) || gen <= 0) return;
        var b = new P4SpawnWitness { Shot = shot, Prefab = __0.name, Template = __0, Instance = shot.GetInstanceID(),
            DuringRelease = p.p4Releasing, Gen = gen, BirthFrame = Time.frameCount };
        p.p4Prefabs[shot] = b;
        p.p4History.Add(b);
    }

    static string P4Json(object value)
    {
        if (value == null) return "null";
        if (value is string) return Quote((string)value);
        if (value is bool) return Yes((bool)value);
        if (value is byte || value is sbyte || value is short || value is ushort
            || value is int || value is uint || value is long || value is ulong)
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        var map = value as IDictionary;
        if (map != null)
        {
            var fields = new List<string>();
            foreach (DictionaryEntry entry in map)
                fields.Add(Quote((string)entry.Key) + ":" + P4Json(entry.Value));
            return "{" + String.Join(",", fields.ToArray()) + "}";
        }
        var sequence = value as IEnumerable;
        if (sequence != null)
        {
            var rows = new List<string>();
            foreach (object item in sequence) rows.Add(P4Json(item));
            return "[" + String.Join(",", rows.ToArray()) + "]";
        }
        return Quote(Convert.ToString(value, CultureInfo.InvariantCulture));
    }

    void P4Context(Dictionary<string, object> row, string phase)
    {
        row["role"] = role;
        row["side"] = gateLocal ? "source" : "peer";
        row["caseId"] = gateCase;
        row["actorSlot"] = gateSlot;
        row["phaseName"] = phase;
        row["observedFrame"] = Time.frameCount;
    }

    void SampleP4(object mod, string phase)
    {
        if (!gateLocal)
        {
            var method = AccessTools.Method(mod.GetType(), "WeaponOwnerForSlot", new[] { typeof(int) });
            object peer = method == null ? null : method.Invoke(mod, new object[] { remoteSlot });
            object weapons = StateOwner(mod, "weaponsState");
            // The actual emitted projectile/template and draw refusal are not
            // inferable from a footer or a gun's selected resource.
            var witness = GunNoSpriteWitness.Capture(remoteSlot, peer, weapons, null, null);
            var descriptors = GateField(weapons, "remoteGunDescriptors") as IDictionary;
            var descriptor = descriptors == null ? null : descriptors[remoteSlot];
            var origin = AccessTools.Method(mod.GetType(), "WeaponDescriptorOriginCurrent");
            witness["descriptorCurrent"] = peer == null || descriptor == null || origin == null ? null
                : (object)(bool)origin.Invoke(mod, new object[] { peer, descriptor });
            // Only a discharge actually observed in DriveShadowGun, with a unique
            // native spawn for this accepted operation, supplies the local generation.
            P4SpawnWitness bound = null;
            foreach (var b in p4History)
                if (b.Operation > 0 && object.Equals(witness["operationId"], (ushort)b.Operation)
                    && object.Equals(witness["effectiveGun"], (ushort)gateId))
                { if (bound != null) { bound = null; break; } bound = b; }
            witness["actualPrefab"] = bound == null ? null : bound.Prefab;
            witness["borrowGen"] = bound == null ? null : (object)bound.Gen;
            witness["generationScope"] = "receiver-local";
            P4Context(witness, phase);
            Add("p4_lease_sample", P4Json(witness), roomName, Time.frameCount);
        }
        foreach (Projectile shot in gateProjectiles)
        {
            if (shot == null || !shot.gameObject.activeInHierarchy || gateOwner == null
                || !ReferenceEquals(shot.Owner, gateOwner)) continue;
            int gen;
            bool known = gateBorrow.TryGetValue(shot, out gen) && gen > 0;
            // Scene object names are diagnostics, not prefab identities.
            var row = new Dictionary<string, object>();
            P4Context(row, phase);
            row["instance"] = shot.GetInstanceID();
            row["runtimeObjectName"] = shot.name;
            P4SpawnWitness birth = null;
            // Only a source generation independently captured at native spawn
            // can bind the prefab a later sample saw. Remote shadow births do not
            // yet have the required wire-to-borrow identity.
            row["actualPrefab"] = known && p4Prefabs.TryGetValue(shot, out birth)
                && ReferenceEquals(birth.Shot, shot) && birth.Gen == gateBorrow[shot] ? birth.Prefab : null;
            row["borrowGen"] = known ? (object)gateBorrow[shot] : null;
            row["operationId"] = row["actualPrefab"] != null && birth.Operation > 0 ? (object)birth.Operation : null;
            row["sourceMatches"] = gateGun != null && ReferenceEquals(shot.PossibleSourceGun, gateGun);
            if (row["actualPrefab"] != null && (bool)row["sourceMatches"] && birth != null)
            {
                uint wire = gateLocal ? GateMappedWire(mod, shot) : 0;
                int bound;
                if (wire != 0 && TryPublishBoundSource(wire, shot.GetInstanceID(), out bound) && bound == birth.Gen)
                    row["sourceWire"] = wire;
                if (gateLocal && nativeBorrow.Contains(birth.Gen)) birth.Native = true;
                var module = gateGun.DefaultModule;
                if (birth.DuringRelease && module != null && module.shootStyle == ProjectileModule.ShootStyle.Charged
                    && module.chargeProjectiles != null)
                {
                    int matches = 0, nativeIndex = -1;
                    for (int i = 0; i < module.chargeProjectiles.Count; ++i)
                    {
                        var tier = module.chargeProjectiles[i];
                        if (tier != null && tier.Projectile != null && tier.Projectile.gameObject == birth.Template)
                        { matches++; nativeIndex = i; }
                    }
                    row["actualReleaseTierIndex"] = matches == 1 ? (object)nativeIndex : null;
                    row["actualPrefabInstance"] = birth.Template == null ? null : (object)birth.Template.GetInstanceID();
                }
            }
            row["tk2d"] = shot.sprite != null;
            row["spriteDrawing"] = shot.sprite != null && Visible(shot.sprite.renderer);
            var parts = new List<Dictionary<string, object>>();
            foreach (Renderer renderer in shot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                var mesh = filter == null ? null : filter.sharedMesh;
                var part = new Dictionary<string, object>();
                part["renderer"] = renderer.GetInstanceID();
                part["type"] = renderer.GetType().Name;
                part["enabledActive"] = Visible(renderer);
                part["seenByCamera"] = renderer.isVisible;
                part["meshVertices"] = mesh == null ? null : (object)mesh.vertexCount;
                parts.Add(part);
            }
            row["parts"] = parts;
            if (birth != null && row["actualPrefab"] != null && (bool)row["sourceMatches"])
                birth.Parts = parts;
            Add("p4_body_sample", P4Json(row), roomName, Time.frameCount);
        }
    }

    // Capture the exact live generation before GatePoolEnd clears the maps.
    // A prefix alone is not a terminal witness; publish only after native return.
    static void P4RetireBefore(Projectile __instance, out Dictionary<string, object> __state)
    {
        __state = null;
        var p = active;
        int gen;
        if (p == null || !p.p4Trace || p.p4Fields == null || !p.gateArmed || __instance == null
            || !p.gateBorrow.TryGetValue(__instance, out gen) || !p.GateOwnerMatches(__instance)) return;
        P4SpawnWitness b;
        if (p.gateLocal && !p.nativeBorrow.Contains(gen)) return;
        if (!p.gateLocal && (!p.p4Prefabs.TryGetValue(__instance, out b) || b.Gen != gen || b.Operation <= 0)) return;
        __state = new Dictionary<string, object>();
        p.P4Context(__state, "pool_end");
        __state["instance"] = __instance.GetInstanceID();
        __state["borrowGen"] = gen;
    }

    static void P4RetireAfter(Dictionary<string, object> __state, bool __runOriginal)
    {
        var p = active;
        if (p != null && __runOriginal && __state != null)
        {
            int gen = (int)__state["borrowGen"];
            foreach (var b in p.p4History)
                if (b.Gen == gen && b.Instance == (int)__state["instance"])
                { b.Retired = true; b.Native = p.gateLocal; b.EndFrame = (int)__state["observedFrame"]; }
            p.Add(p.gateLocal ? "p4_native_retire" : "p4_shadow_retire", P4Json(__state),
                p.roomName, (int)__state["observedFrame"]);
        }
    }

    // S4 motion observations never contribute to occupancy, retirement gates or cleanup.
    sealed class MotionObservation
    {
        public int Epoch, Gen, Instance; public string Fields;
        public Projectile Source; public PathologicalGames.PrefabPool Pool;
    }
    bool motionTrace;
    readonly Dictionary<Projectile,MotionObservation> motionReturned = new Dictionary<Projectile,MotionObservation>();
    static string MotionValue(object owner, string field)
    {
        object x = NativeMember(owner,field);
        if (x is bool) return Yes((bool)x);
        if (x is int) return Num((int)x);
        if (x is float && !Single.IsNaN((float)x) && !Single.IsInfinity((float)x))
            return ((float)x).ToString("R",CultureInfo.InvariantCulture);
        return "null";
    }
    MotionObservation MotionSnapshot(Projectile s, object mod)
    {
        int gen;
        if (!gateArmed || !gateLocal || s == null || !gateBorrow.TryGetValue(s,out gen) || gen <= 0
            || !RootedParent(s,gen)) return null;
        object module=NativeMember(s,"OverrideMotionModule");
        var orbit=module as OrbitProjectileMotionModule;
        var momentum=s as MomentumProjectile;
        BecomeOrbitProjectileModifier orbitModifier=null;
        bool? modifier=null;
        try { orbitModifier=s.GetComponent<BecomeOrbitProjectileModifier>(); modifier=orbitModifier!=null; } catch(Exception) {}
        if (orbit==null && momentum==null && modifier!=true) return null;
        object data=NativeMember(s,"baseData");
        object flag=NativeMember(s,"SkipDistanceElapsedCheck");
        var owned=NativeMember(mod,"playerShotRangeOverrides") as HashSet<Projectile>;
        bool? member=owned==null ? (bool?)null : owned.Contains(s);
        string ownership=!(flag is bool) || !member.HasValue || (member.Value && !(bool)flag)
            ? "unknown" : member.Value ? "mod_override" : "not_mod_override";
        int id=s.GetInstanceID();
        string key="{\"caseId\":"+Quote(gateCase)+",\"ownerSlot\":"+Num(gateSlot)+",\"instance\":"+Num(id)
            +",\"borrowGen\":"+Num(gen)+",\"metadataFrame\":"+Num(Time.frameCount);
        return new MotionObservation {Epoch=derivedEpoch,Gen=gen,Instance=id,Source=s,Fields=key
            +",\"projectileType\":"+Quote(s.GetType().FullName)+",\"motionModuleType\":"+Quote(module==null?null:module.GetType().FullName)
            +",\"normalMoveDespiteOverride\":"+MotionValue(s,"m_usesNormalMoveRegardless")
            +",\"becomeOrbitModifier\":"+(modifier.HasValue?Yes(modifier.Value):"null")
            +",\"modifierMinRadius\":"+MotionValue(orbitModifier,"MinRadius")+",\"modifierMaxRadius\":"+MotionValue(orbitModifier,"MaxRadius")
            +",\"modifierOrbitGroup\":"+MotionValue(orbitModifier,"OrbitGroup")+",\"triggerOnBounce\":"+MotionValue(orbitModifier,"TriggerOnBounce")
            +",\"orbitLifespan\":"+MotionValue(orbit,"lifespan")+",\"orbiting\":"+MotionValue(orbit,"m_isOrbiting")
            +",\"orbitGroup\":"+MotionValue(orbit,"OrbitGroup")+",\"minRadius\":"+MotionValue(orbit,"MinRadius")
            +",\"maxRadius\":"+MotionValue(orbit,"MaxRadius")+",\"usesAlternateOrbitTarget\":"+MotionValue(orbit,"usesAlternateOrbitTarget")
            +",\"momentum\":"+Yes(momentum!=null)+",\"momentumFraction\":"+MotionValue(momentum,"momentumFraction")
            +",\"currentSpeed\":"+MotionValue(s,"m_currentSpeed")+",\"baseSpeed\":"+MotionValue(data,"speed")
            +",\"damping\":"+MotionValue(data,"damping")+",\"elapsed\":"+MotionValue(s,"m_timeElapsed")
            +",\"distance\":"+MotionValue(s,"m_distanceElapsed")+",\"range\":"+MotionValue(data,"range")
            +",\"skipDistCheck\":"+(flag is bool?Yes((bool)flag):"null")
            +",\"rangeOverrideMember\":"+(member.HasValue?Yes(member.Value):"null")+",\"skipDistOwnership\":"+Quote(ownership)};
    }
    string MotionFields(MotionObservation row)
    {
        uint wire;
        bool unique=P4ResolveWire(row.Instance,row.Gen,captureBorrow,captureInstance,confirmedSource,motionPoisonedGenerations,out wire);
        return row.Fields+",\"wire\":"+(unique && wire!=0 ? Num(wire) : "null");
    }
    void SampleMotion(Projectile s,object mod,string phase,int at)
    {
        var row=MotionSnapshot(s,mod);
        if(row!=null) Add("shot_native_motion",MotionFields(row)+",\"phase\":"+Quote(phase)+"}",roomName,at,floor);
    }
    static class MotionBoundary
    {
        static bool Open(RuntimeDiffProbe p,MotionObservation row)
        { return p!=null && p.gateArmed && p.gateLocal && row!=null && row.Epoch==p.derivedEpoch; }
        static MotionObservation Snapshot(RuntimeDiffProbe p,Projectile s)
        { return p==null || !p.gateArmed || !p.gateLocal ? null : p.MotionSnapshot(s,p.syncModInst==null?null:Read(p.syncModInst,null)); }
        static void Emit(RuntimeDiffProbe p,MotionObservation row,string reason,bool terminal,string transition="")
        {
            p.Add("shot_native_motion_boundary",p.MotionFields(row)+transition+",\"reason\":"+Quote(reason)
                +",\"terminal\":"+Yes(terminal)+"}",p.roomName,Time.frameCount,p.floor);
        }

        internal static void Before(Projectile __instance,out MotionObservation __state)
        { __state=Snapshot(active,__instance); }
        internal static void After(MethodBase __originalMethod,MotionObservation __state,bool __runOriginal)
        {
            var p=active;
            if(!__runOriginal || !Open(p,__state)) return;
            // HandleDestruction can return with DestroyMode.None: it is not an actual OnDestroy.
            bool destroyed=__originalMethod.Name=="OnDestroy";
            Emit(p,__state,destroyed?"component_destroyed":"destruction_callback",destroyed);
        }

        internal static void BeforeReturn(PathologicalGames.PrefabPool __instance,Transform __0,out MotionObservation __state)
        {
            __state=null;
            if(active==null || !active.gateArmed || !active.gateLocal || __0==null || !__instance.spawned.Contains(__0)
                || __instance.despawned.Contains(__0)) return;
            __state=Snapshot(active,__0.GetComponent<Projectile>());
            if(__state!=null) __state.Pool=__instance;
        }
        internal static void AfterReturn(Transform __0,MotionObservation __state,bool __result,bool __runOriginal)
        {
            var p=active;
            if(!__runOriginal || !__result || !Open(p,__state) || __0==null || __0.gameObject.activeSelf
                || __state.Pool.spawned.Contains(__0) || !__state.Pool.despawned.Contains(__0)) return;
            var shot=__0.GetComponent<Projectile>();
            int gen;
            if(!ReferenceEquals(shot,__state.Source) || (p.gateBorrow.TryGetValue(shot,out gen) && gen!=__state.Gen)) return;
            p.motionReturned[shot]=__state;
            Emit(p,__state,"pool_return",true);
        }

        internal sealed class SpawnCall { public MotionObservation Row; public int Next; public bool Returned; }
        internal static void BeforeSpawn(Projectile __instance,out SpawnCall __state)
        {
            __state=null;
            var p=active; MotionObservation old;
            if(p!=null && p.gateArmed && p.gateLocal && __instance!=null)
            {
                if(p.motionReturned.TryGetValue(__instance,out old))
                {
                    p.motionReturned.Remove(__instance);
                    int current;
                    if(Open(p,old) && ReferenceEquals(old.Source,__instance)
                        && (!p.gateBorrow.TryGetValue(__instance,out current) || current==old.Gen)
                        && old.Pool.spawned.Contains(__instance.transform) && !old.Pool.despawned.Contains(__instance.transform))
                        __state=new SpawnCall {Row=old,Returned=true};
                }
                if(__state==null && (old=Snapshot(p,__instance))!=null) __state=new SpawnCall {Row=old};
            }
            // This call, not a later lookup of a numerically greater generation, supplies Next.
            int next=AllocatePoolBorrow(__instance);
            if(__state!=null) __state.Next=next;
        }
        internal static void AfterSpawn(Projectile __instance,SpawnCall __state,bool __runOriginal)
        {
            var p=active; int current;
            if(!__runOriginal || __state==null || !Open(p,__state.Row) || __instance==null
                || !ReferenceEquals(__instance,__state.Row.Source) || __state.Next<=0
                || !p.gateBorrow.TryGetValue(__instance,out current) || current!=__state.Next) return;
            var pool=__state.Row.Pool;
            bool reborrow=__state.Returned && pool.spawned.Contains(__instance.transform) && !pool.despawned.Contains(__instance.transform);
            Emit(p,__state.Row,reborrow?"reborrow":"spawn_callback",reborrow,",\"nextBorrowGen\":"+Num(__state.Next));
        }
    }
    static void CloseMotionWindow()
    {
        var p=active;
        if(p==null) return;
        if(p.gateLocal && p.gateArmed)
        {
            object mod=p.syncModInst==null?null:Read(p.syncModInst,null);
            foreach(var s in p.gateProjectiles)
            {
                if(s==null || !s.gameObject.activeInHierarchy) continue;
                var row=p.MotionSnapshot(s,mod);
                if(row!=null) p.Add("shot_native_motion_window_end",p.MotionFields(row)+",\"reason\":\"fixture_window_closed\",\"terminal\":false}",p.roomName,Time.frameCount,p.floor);
            }
        }
        p.motionReturned.Clear();
    }

    void InstallClientSync()
    {
        if (!synMode && !itemMode)
        {
            string raw = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "pickup_sweep"
                ? "177,345,21" : Environment.GetEnvironmentVariable("ETG_LAB_SWEEP_IDS");
            if (String.IsNullOrEmpty(raw)) throw new InvalidOperationException("Missing sweep IDs");
            foreach (string s in raw.Split(','))
            {
                int id;
                if (!Int32.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id)
                    || id < 0 || !syncIds.Add(id) || syncIds.Count > 500)
                    throw new InvalidOperationException("Invalid sweep IDs");
            }
        }
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        syncModInst = PluginInstance(t);
        string motionScenario = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO");
        motionTrace = motionScenario=="gun_sweep" || motionScenario=="gun_p4";
        syncHoverProxy = t.GetField("companionHoverProxyCreated", BindingFlags.NonPublic | BindingFlags.Instance);
        if (itemMode) BindItemCounters(t);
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
        if (!synMode && !itemMode)
        {
            MethodInfo spawn = AccessTools.Method(typeof(Projectile), "OnSpawned", Type.EmptyTypes);
            MethodInfo end = AccessTools.Method(typeof(Projectile), "OnDespawned", Type.EmptyTypes);
            MethodInfo capture = SyncMethod(t, "CaptureLocalPlayerShot", typeof(void), false, typeof(Projectile));
            if (motionTrace)
            {
                harmony.Patch(spawn,prefix:new HarmonyMethod(typeof(MotionBoundary),"BeforeSpawn"){priority=Priority.First},
                    postfix:new HarmonyMethod(typeof(MotionBoundary),"AfterSpawn"));
                Patch(end, "GatePoolEnd", null);
                foreach (var boundary in new[] { AccessTools.Method(typeof(Projectile),"OnDestroy",Type.EmptyTypes),
                    AccessTools.Method(typeof(Projectile),"HandleDestruction",new[]{typeof(CollisionData),typeof(bool),typeof(bool)}) })
                    harmony.Patch(boundary,prefix:new HarmonyMethod(typeof(MotionBoundary),"Before"){priority=Priority.First+2},
                        postfix:new HarmonyMethod(typeof(MotionBoundary),"After"));
                var returned=AccessTools.Method(typeof(PathologicalGames.PrefabPool),"DespawnInstance",new[]{typeof(Transform),typeof(bool)});
                harmony.Patch(returned,prefix:new HarmonyMethod(typeof(MotionBoundary),"BeforeReturn"),
                    postfix:new HarmonyMethod(typeof(MotionBoundary),"AfterReturn"));
                Patch(AccessTools.Method(typeof(RuntimeDiffProbe),"EndGunGate"),"CloseMotionWindow",null);
            }
            else { Patch(spawn, "GatePoolSpawn", null); Patch(end, "GatePoolEnd", null); }
            foreach (string name in new[] { "DoPostProcessProjectile", "CustomPostProcessProjectile" })
                Patch(AccessTools.Method(typeof(PlayerController), name), "GatePostprocessBefore", null);
            Patch(capture, "GateCaptureBefore", "GateCaptureAfter");
            if (Environment.GetEnvironmentVariable("ETG_LAB_DERIVED_TRACE")=="1") InstallLife(t,capture,spawn);
            var localMesh = t.GetNestedType("LocalPlayerMesh", BindingFlags.NonPublic);
            var registry = localMesh == null ? null : localMesh.GetNestedType("Registry", BindingFlags.Public);
            if (registry == null) throw new TypeLoadException("LocalPlayerMesh.Registry");
            Patch(AccessTools.Method(registry, "Register"), null, "MeshRegistered");
            Patch(AccessTools.Method(registry, "Register"), null, "P3BeamMesh");
            Patch(AccessTools.Method(typeof(BasicBeamController), "CreateReflectedBeam"), null, "P3Reflected");
            Patch(AccessTools.Method(typeof(FireSubBeamSynergyProcessor), "CreateSubBeam", new[] { typeof(Projectile), typeof(Vector2), typeof(Vector2) }), null, "P3SubBeam");
            Patch(spawn, null, "P3PoolBorn");
            chainOrigin=ChainOrigin;
            var shotHand=t.GetNestedType("ShadowShotHand",BindingFlags.NonPublic);
            Patch(AccessTools.Method(shotHand,"Confirm"),null,"ChainShotConfirmed");
            Patch(AccessTools.Method(shotHand,"Sample"),null,"ChainPulseSample");
            Patch(AccessTools.Method(typeof(Gun), "BeginFiringBeam", new[] { typeof(ProjectileModule) }), "P3RootBefore", "P3RootAfter");
            harmony.Patch(drive, prefix: new HarmonyMethod(typeof(BeamDriveHook), "Before"),
                finalizer: new HarmonyMethod(typeof(BeamDriveHook), "End"));
            Patch(AccessTools.Method(t, "LocalBeamStarted"), null, "P3BeamStarted");
            Patch(AccessTools.Method(t, "LocalBeamDestroying"), "P3BeamEnd", null);
            var derive = SyncMethod(typeof(SpawnProjModifier), "SpawnProjectile", typeof(void), false,
                typeof(Projectile), typeof(Vector3), typeof(float), typeof(SpeculativeRigidbody));
            harmony.Patch(derive, transpiler: new HarmonyMethod(typeof(RuntimeDiffProbe), "ObserveDerivedSpawn"));
        }
        Patch(drive, "SyncBefore", "SyncAfter");
        Patch(tick, null, "SyncShot");
        Patch(SyncMethod(t, "ReleaseTeammateShotToPool", typeof(void), false, shot), "BeforeVisualRelease", "AfterVisualRelease");
        Patch(mesh, null, "SyncMesh");
        string traceScenario = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO");
        traceShotPath = (traceScenario == "gun_sweep" || traceScenario == "gun_p4")
            && File.Exists(Path.Combine(Environment.GetEnvironmentVariable("ETG_LAB_OUT_DIR"), "shot-trace.test"));
        traceNativeView = traceShotPath;
        p4Trace = traceShotPath && traceScenario == "gun_p4";
        if (p4Trace)
        {
            MethodInfo nativeEnd = AccessTools.Method(typeof(Projectile), "OnDespawned", Type.EmptyTypes);
            if (nativeEnd == null) throw new MissingMethodException("Projectile.OnDespawned");
            MethodInfo spawnPrefab = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
                new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            if (spawnPrefab == null || spawnPrefab.ReturnType != typeof(GameObject))
                throw new MissingMethodException("SpawnManager.SpawnProjectile");
            p4CaptureConflict = (prior, current) =>
            {
                if (p4Fields == null) return;
                if (prior > 0) p4PoisonedGenerations.Add(prior);
                p4PoisonedGenerations.Add(current);
            };
            Patch(spawnPrefab, null, "P4SpawnAfter");
            var handType = t.GetNestedType("ShadowShotHand", BindingFlags.NonPublic);
            Patch(AccessTools.Method(handType, "Confirm"), null, "P4Confirmed");
            Patch(AccessTools.Method(handType, "Sample"), null, "P4Pulse");
            harmony.Patch(nativeEnd, prefix: new HarmonyMethod(typeof(RuntimeDiffProbe), "P4RetireBefore")
                { priority = Priority.First + 1 }, postfix: new HarmonyMethod(typeof(RuntimeDiffProbe), "P4RetireAfter"));
        }
        Type drv = AccessTools.TypeByName("EtgLabDriver");
        MethodInfo emitEv = drv == null ? null : AccessTools.Method(drv, "EmitEvent", new[] { typeof(string), typeof(string) });
        if ((synMode || itemMode) && emitEv == null) throw new MissingMethodException("EtgLabDriver.EmitEvent");
        if (emitEv != null) Patch(emitEv, "SyncDriverEvent", null);
        MethodInfo gunAtk = AccessTools.Method(typeof(Gun), "Attack", new[] { typeof(ProjectileData), typeof(GameObject) });
        if (gunAtk != null) Patch(gunAtk, null, "SyncGunAttack");
        syncReady = true;
        Add("client_sync_capability", "{\"version\":1,\"shadow\":true,\"shot77\":true,\"mesh79\":true}");
    }

    public static void SyncDriverEvent(string __0, ref string __1)
    {
        var p = active;
        if (p == null || !p.syncReady || __0 == null) return;
        if (p.synMode)
        {
            try { p.SynEvent(__0, __1); }
            catch (Exception e) { p.SyncFault(e); }
            return;
        }
        if (p.itemMode)
        {
            try { p.ItemEvent(__0, __1); }
            catch (Exception e) { p.SyncFault(e); }
            return;
        }
        // EmitEvent is the driver's existing logging adapter. Only its JSON argument
        // changes; the barrier and gun readiness/decisions are not modified.
        if (__0 == "gun_armed" && p.gateLocal && __1 != null && __1.EndsWith("}", StringComparison.Ordinal))
            __1 = __1.Substring(0, __1.Length - 1) + p.CurrentMuzzleFields(__1) + "}";
        if (__0 == "case_begin" || __0 == "gun_begin")
        {
            if(Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO")=="site7_trio"){
                p.trioAudioCase=ParseJsonString(__1,"\"caseId\":");p.trioAudioSlot=ParseJsonInt(__1,"\"actorSlot\":");
            }
            p.BeginSite7Details();
            p.beamGenerations.Clear(); p.shadowBirths.Clear(); p.beamEdges.Clear();
            p.syncCounts.Clear();
            p.syncSeen.Clear();
            p.diagCaseId = ParseJsonInt(__1, "\"pickupObjectId\":");
            p.diagEmitted = p.diagCapped = p.diagDriveCalls = p.diagDriveWrongGun = p.diagDriveFireBits = 0;
            p.diagAfterNull = p.diagAfterSame = p.diagAfterForeign = p.diagShot77Other = p.diagShot77Filtered = 0;
            p.diagAttackSuccess = p.diagAttackCooldown = p.diagAttackOther = 0;
            p.diagObservedGuns.Clear();
            p.diagShot77Ids.Clear();
        }
        else if ((__0 == "case_end" || __0 == "gun_end") && p.diagCaseId >= 0)
        {
            if (p.diagEmitted == 0 || Environment.GetEnvironmentVariable("ETG_LAB_SYNC_DIAG") == "1")
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\"pickupObjectId\":").Append(Num(p.diagCaseId))
                  .Append(",\"emitted\":").Append(Num(p.diagEmitted))
                  .Append(",\"capped\":").Append(Num(p.diagCapped))
                  .Append(",\"driveCalls\":").Append(Num(p.diagDriveCalls))
                  .Append(",\"driveWrongGun\":").Append(Num(p.diagDriveWrongGun))
                  .Append(",\"driveFireBits\":").Append(Num(p.diagDriveFireBits))
                  .Append(",\"atkOk\":").Append(Num(p.diagAttackSuccess))
                  .Append(",\"atkCd\":").Append(Num(p.diagAttackCooldown))
                  .Append(",\"atkOther\":").Append(Num(p.diagAttackOther))
                  .Append(",\"afterNull\":").Append(Num(p.diagAfterNull))
                  .Append(",\"afterSame\":").Append(Num(p.diagAfterSame))
                  .Append(",\"afterForeign\":").Append(Num(p.diagAfterForeign))
                  .Append(",\"shot77Other\":").Append(Num(p.diagShot77Other))
                  .Append(",\"shot77Filtered\":").Append(Num(p.diagShot77Filtered))
                  .Append(",\"driveGuns\":[");
                bool first = true;
                foreach (int gid in p.diagObservedGuns) { if (!first) sb.Append(','); sb.Append(Num(gid)); first = false; }
                sb.Append("],\"shot77Guns\":[");
                first = true;
                foreach (int gid in p.diagShot77Ids) { if (!first) sb.Append(','); sb.Append(Num(gid)); first = false; }
                sb.Append("]}");
                p.Add("client_sync_diag", sb.ToString());
            }
            p.TrySite7AudioSummary(__1);p.trioAudioCase=null;
            p.diagCaseId = -1;
        }
    }

    void BeginSite7Details()
    {
        if(Environment.GetEnvironmentVariable("ETG_LAB_SYNC_DIAG")!="1" && Environment.GetEnvironmentVariable("ETGM_AUDIO_TRACE")!="1")return;
        try {
            object mod=Read(syncModInst,null);
            object state=Read(Member(mod.GetType(),"authoredAudioTransportState"),mod);
            object trace=Read(Member(state.GetType(),"site7"),state);
            var wire=Member(mod.GetType(),"wireSessionId");var epoch=Member(mod.GetType(),"sessionEpoch");
            var context=new Func<string>(delegate{return "frame="+Time.frameCount+" floor="+floor+" epoch="+Read(epoch,mod)+" wire="+Read(wire,mod);});
            trace.GetType().GetMethod("BeginDetails",InstanceFields).Invoke(trace,new object[]{context});
        } catch(Exception e){Warn("site7_detail_begin",e);}
    }

    void TrySite7AudioSummary(string endJson)
    {
        try
        {
            if (!running || String.IsNullOrEmpty(path)) return;
            string tag = ParseJsonString(endJson, "\"caseId\":");
            int slot = ParseJsonInt(endJson, "\"actorSlot\":");
            if (String.IsNullOrEmpty(tag) || slot < 0) return;
            object mod = Read(syncModInst, null);
            object state = mod == null ? null : Read(Member(mod.GetType(), "authoredAudioTransportState"), mod);
            object trace = state == null ? null : Read(Member(state.GetType(), "site7"), state);
            MethodInfo method = trace == null ? null : trace.GetType().GetMethod("Summary", InstanceFields, null, Type.EmptyTypes, null);
            string summary = method != null && method.ReturnType == typeof(string) ? (string)method.Invoke(trace, null) : null;
            if (summary == null) return;
            string sidecar = EventPath(Path.GetDirectoryName(path), path + ".site7_summary.ndjson");
            if (sidecar == null) return;
            MethodInfo drain = trace.GetType().GetMethod("EndDetails", InstanceFields);
            if (drain != null)
            {
                // Case-bound batch (2048 rows plus overflow). Open the sidecar before draining:
                // even a completely full ordinary event queue must not consume or drop these rows.
                string prefix = "{\"role\":" + Quote(role) + ",\"tMonoMs\":" + Num((long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)))
                    + ",\"frame\":" + Num(frame) + ",\"floor\":" + Num(floor) + ",\"room\":" + Quote(roomName)
                    + ",\"type\":\"site7_audio_detail\",\"payload\":{\"caseId\":" + Quote(tag) + ",\"actorSlot\":" + Num(slot) + ",\"detail\":\"";
                try
                {
                    using (var writer = new StreamWriter(sidecar, true, Utf8))
                    foreach (string row in (string[])drain.Invoke(trace, null))
                    {
                        writer.Write(prefix);
                        for (int i = 0; i < row.Length; i += 1536)
                        {
                            string q = Quote(row.Substring(i, Math.Min(1536, row.Length - i)));
                            writer.Write(q.Substring(1, q.Length - 2));
                        }
                        writer.WriteLine("\"}}");
                    }
                }
                catch (IOException e) { Logger.LogWarning("Site7 detail sidecar: " + e.Message); return; }
            }
            var json = new StringBuilder("{\"case\":").Append(Quote(tag)).Append(",\"slot\":").Append(Num(slot)).Append(",\"summary\":\"");
            for (int i = 0; i < summary.Length; i += 1536) // Quote caps each input at 1536; preserve the full snapshot.
            {
                string q = Quote(summary.Substring(i, Math.Min(1536, summary.Length - i)));
                json.Append(q, 1, q.Length - 2);
            }
            File.AppendAllText(sidecar, "{\"role\":" + Quote(role)
                + ",\"tMonoMs\":" + Num((long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)))
                + ",\"frame\":" + Num(frame) + ",\"floor\":" + Num(floor) + ",\"room\":" + Quote(roomName)
                + ",\"type\":\"site7_audio_summary\",\"payload\":" + json.Append("\"}").ToString() + "}" + Environment.NewLine, Utf8);
        }
        catch (Exception) { } // Optional telemetry must not fault the probe or the driver's case.
    }

    static int ParseJsonInt(string json, string key)
    {
        if (string.IsNullOrEmpty(json)) return -1;
        int idx = json.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return -1;
        idx += key.Length;
        int val = 0;
        bool any = false;
        while (idx < json.Length && json[idx] >= '0' && json[idx] <= '9')
        {
            val = val * 10 + (json[idx] - '0');
            any = true;
            idx++;
        }
        return any ? val : -1;
    }

    void SyncFault(Exception e) { syncReady = false; Warn("client_sync", e); }

    int SyncGun(object mod, ushort wire)
    {
        if (wire == UInt16.MaxValue) return -1;
        ushort id = (ushort)syncMap.Invoke(mod, new object[] { (int)wire });
        return id == UInt16.MaxValue ? -1 : id;
    }

    void SyncEmit(int gun, string route, long entity, int visual, int hand = 0, int operation = 0, bool primary = false, string proof = "", int? sampleFrame = null)
    {
        if (synMode)
        {
            if (!syncReady || !synObserving || gun < 0 || entity == 0 || visual == 0
                || !syncSeen.Add(Num(gun) + ":" + route + ":" + Num(entity))) return;
            if (route.StartsWith("mesh79_", StringComparison.Ordinal)) { synMeshes++; return; }
            var map = route == "shot77" ? synS77 : (route == "shadow_beam" ? synSbm : synSpj);
            int n0;
            map.TryGetValue(gun, out n0);
            map[gun] = n0 + 1;
            return;
        }
        if (itemMode)
        {
            if (!syncReady || !itemObserving || gun < 0 || entity == 0 || visual == 0
                || !syncSeen.Add(Num(gun) + ":" + route + ":" + Num(entity))) return;
            if (route.StartsWith("mesh79_", StringComparison.Ordinal)) itemMesh79++;
            else if (route == "shot77") itemShot77++;
            else if (route == "shadow_beam") itemShadowBeam++;
            else itemShadowProj++;
            return;
        }
        if (!syncReady || !gateArmed || gateLocal || !GateMatches(gun) || entity == 0 || visual == 0) return;
        if (hand == 0) gateSeen = true; // a muzzle does not prove a projectile
        if (!syncSeen.Add(Num(gun) + ":" + route + ":" + Num(entity))) return;
        diagEmitted++;
        Add("client_sync_witness", "{\"version\":2,\"remoteSlot\":" + Num(remoteSlot) + ",\"caseId\":" + Quote(gateCase)
            + ",\"pickupObjectId\":" + Num(gun) + ",\"route\":" + Quote(route)
            + ",\"entityId\":" + Num(entity) + ",\"visualId\":" + Num(visual) + ",\"primary\":" + Yes(primary)
            + (hand == 0 ? "" : ",\"handId\":" + Num(hand) + ",\"operationId\":" + Num(operation)) + proof + "}", roomName, sampleFrame, floor);
    }

    public static string RegisteredTrailOffer()
    {
        var p = active;
        if (p == null || !p.gateArmed || !p.gateLocal) return "";
        var rows = new List<string>();
        foreach (var t in p.gateTrails.Values)
        {
            uint shot;
            if (t.Shadow || t.Case != p.gateCase || t.Slot != p.gateSlot || t.Epoch != p.derivedEpoch
                || t.Wire == 0 || t.Part < 0 || t.Capture == null || !t.TerminalSent || t.RegistrationConflict
                || t.OtherBirths != null || t.RevivalSent || !P4ResolveWire(t.SourceId,t.Gen,p.captureBorrow,p.captureInstance,
                    p.confirmedSource,p.motionPoisonedGenerations,out shot) || !p.tracedBirth.Contains(shot)) continue;
            rows.Add(t.SourceId + ":" + t.Gen + ":" + shot + ":" + t.Wire + ":" + t.Part);
        }
        return string.Join(";",rows.ToArray());
    }
    public static void ReceiveRegisteredTrailOffer(string offer, int offerEpoch)
    {
        var p=active;
        if (p==null || !p.gateArmed || p.gateLocal || string.IsNullOrEmpty(offer)) return;
        foreach (string item in offer.Split(';'))
        {
            string[] a=item.Split(':'); int instance,gen,part,draw,actual; uint shot,mesh;
            if(a.Length!=5 || !int.TryParse(a[0],out instance) || instance==0 || !int.TryParse(a[1],out gen) || gen<=0
                || !uint.TryParse(a[2],out shot) || shot==0 || !uint.TryParse(a[3],out mesh) || mesh==0 || !int.TryParse(a[4],out part)) continue;
            ulong key=((ulong)(uint)p.gateSlot<<32)|mesh;
            if(!p.trailReceivedShots.Contains(shot) || !p.gateMeshEnds.Contains(key) || !p.trailViewParts.TryGetValue(key,out actual)
                || actual!=part || !p.trailPositive.Contains(key) || !p.trailViewRenderers.TryGetValue(key,out draw) || draw==0
                || p.syncSeen.Contains(Num(p.gateId)+":shot77:"+Num(shot))) continue;
            p.SyncEmit(p.gateId,"registered_trail",shot,draw,proof:",\"sourceShot\":"+Num(instance)+",\"borrowGen\":"+Num(gen)
                +",\"meshWire\":"+Num(mesh)+",\"part\":"+Num(part)+",\"offerEpoch\":"+Num(offerEpoch),sampleFrame:Time.frameCount);
        }
    }
    public struct SyncState { internal bool valid, beam; internal Projectile previous; internal int id, operation; }
    public static void SyncBefore(int __0, object __1, Gun __2, ushort __6, byte __8, ushort __10, out SyncState __state)
    {
        __state = default(SyncState);
        var p = active;
        if (p == null || !p.syncReady || __0 != p.remoteSlot || __2 == null) return;
        try
        {
            if (!p.synMode && !p.itemMode && p.diagCaseId >= 0)
            {
                p.diagDriveCalls++;
                if (p.diagObservedGuns.Count < 8) p.diagObservedGuns.Add(__2.PickupObjectId);
                if (__2.PickupObjectId != p.diagCaseId) p.diagDriveWrongGun++;
                else if ((__8 & 0x81) != 0) p.diagDriveFireBits++;
            }
            if (p.synMode ? !p.synObserving
                : (p.itemMode ? !p.itemObserving
                : (!p.syncIds.Contains(__2.PickupObjectId) && !p.GateMatches(__2.PickupObjectId)))) return;
            if (__2.CurrentOwner == null
                || !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            if (!p.itemMode && !p.synMode && p.GateMatches(__2.PickupObjectId))
            {
                p.gateGun = __2;
                p.gateOwner = __2.CurrentOwner;
            }
            if (p.synMode && __1 != null)
            {
                bool isSecondary = ReferenceEquals(__2, AccessTools.Field(__1.GetType(), "secondaryGun").GetValue(__1));
                if (!isSecondary && !ReferenceEquals(__2, AccessTools.Field(__1.GetType(), "activeGun").GetValue(__1))) return;
                (isSecondary ? p.synSecond : p.synPrim).Add(__2.PickupObjectId);
                if (!isSecondary) p.proofShadow = __2;
            }
            __state.id = __2.PickupObjectId;
            __state.operation = (__8 & 128)!=0 ? __10 : 0;
            __state.previous = Read(p.syncLast, __2) as Projectile;
            __state.beam = (bool)p.syncLive.Invoke(null, new object[] { __2 });
            __state.valid = true;
            if (__2.PickupObjectId == p.diagCaseId) diagAttackTarget = __2;
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncGunAttack(Gun __instance, Gun.AttackResult __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || diagAttackTarget == null || !ReferenceEquals(__instance, diagAttackTarget)) return;
        if (__result == Gun.AttackResult.Success) p.diagAttackSuccess++;
        else if (__result == Gun.AttackResult.OnCooldown) p.diagAttackCooldown++;
        else p.diagAttackOther++;
    }

    public static void SyncAfter(int __0, Gun __2, bool __runOriginal, SyncState __state)
    {
        diagAttackTarget = null;
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || !__state.valid || __0 != p.remoteSlot || __2 == null) return;
        try
        {
            if (__2.PickupObjectId != __state.id || __2.CurrentOwner == null ||
                !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            var v = Read(p.syncLast, __2) as Projectile;
            if (v != null && !ReferenceEquals(v, __state.previous) && ReferenceEquals(v.Owner, __2.CurrentOwner))
            {
                if (p.gateArmed && p.GateMatches(__state.id))
                {
                    p.gateProjectiles.Add(v);
                    if (!p.gateLocal && __0 == p.gateSlot && ReferenceEquals(p.gateGun, __2)
                        && p.GateOwnerMatches(v) && v.gameObject.activeInHierarchy)
                    {
                        int gen = p.ObserveNativeBorrow(v);
                        P4SpawnWitness birth;
                        if (p.p4Trace && p.p4Fields != null && __state.operation > 0 && p.p4Prefabs.TryGetValue(v, out birth)
                            && birth.Gen == gen && ReferenceEquals(birth.Shot, v)) birth.Operation = __state.operation;
                        if(__state.operation>0) p.Add("chain_shadow_birth","{\"caseId\":"+Quote(p.gateCase)+",\"ownerSlot\":"+Num(p.gateSlot)
                            +",\"instance\":"+Num(v.GetInstanceID())+",\"borrowGen\":"+Num(gen)+",\"operationId\":"+Num(__state.operation)+"}");
                        p.Add("shadow_trail_source", "{\"caseId\":" + Quote(p.gateCase) + ",\"ownerSlot\":" + Num(p.gateSlot)
                            + ",\"sourceShot\":" + Num(v.GetInstanceID()) + ",\"borrowGen\":" + Num(gen)
                            + ",\"trailEpoch\":" + Num(p.derivedEpoch) + ",\"gun\":" + Num(__state.id) + "}");
                        foreach (var trail in v.GetComponentsInChildren<TrailController>(true))
                            if (trail != null && trail.transform.IsChildOf(v.transform)) p.TrackTrailBirth(trail, v, gen, true);
                    }
                    if (p.gateSourceShot == 0 && ReferenceEquals(p.gateGun, __2) && v.gameObject.activeInHierarchy)
                        p.gateSourceShot = v.GetInstanceID();
                }
                if (!p.gateArmed || v.GetComponentsInChildren<Renderer>().Any(Visible))
                    p.SyncEmit(__state.id, "shadow_projectile", v.GetInstanceID(), v.GetInstanceID());
            }
            else if (__state.id == p.diagCaseId)
            {
                if (v == null) p.diagAfterNull++;
                else if (ReferenceEquals(v, __state.previous)) p.diagAfterSame++;
                else if (!ReferenceEquals(v.Owner, __2.CurrentOwner)) p.diagAfterForeign++;
            }
            if (!__state.beam && (p.synMode || p.itemMode) && (bool)p.syncLive.Invoke(null, new object[] { __2 }))
                p.SyncEmit(__state.id, "shadow_beam", __2.GetInstanceID(), __2.GetInstanceID());
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public struct VisualRelease { public uint wire; public int visual; public bool p4; }
    public static void BeforeVisualRelease(object __0, out VisualRelease __state)
    {
        __state = default(VisualRelease);
        var p = active;
        if (p == null || !p.gateArmed || p.gateLocal || __0 == null) return;
        try
        {
            object f = p.sf.GetValue(__0);
            var v = p.sv.GetValue(__0) as tk2dSprite;
            if (f == null || (v == null && !p.p4Trace) || (int)p.so.GetValue(f) != p.remoteSlot) return;
            __state.wire = (uint)p.si.GetValue(f); __state.visual = v == null ? 0 : v.GetInstanceID();
            __state.p4 = p.p4Trace;
        }
        catch (Exception e) { p.SyncFault(e); }
    }
    public static void AfterVisualRelease(object __0, bool __runOriginal, VisualRelease __state)
    {
        var p = active;
        if (!__runOriginal || __state.wire == 0 || p == null) return;
        try
        {
            if (__state.p4)
            {
                object after = p.sf.GetValue(__0);
                if (after == null || (uint)p.si.GetValue(after) != __state.wire || (int)p.so.GetValue(after) != p.remoteSlot)
                {
                    var evidence = new Dictionary<string, object>();
                    p.P4Context(evidence, "release");
                    evidence["wire"] = __state.wire;
                    P4WireLife life;
                    if (p.p4WireLives.TryGetValue(__state.wire, out life))
                    {
                        if (life.Ended || !ReferenceEquals(life.Record, __0)) life.Conflict = true;
                        else { life.Ended = true; life.EndFrame = Time.frameCount; }
                    }
                    p.Add("p4_receiver_retired", P4Json(evidence), p.roomName, Time.frameCount);
                }
            }
            if (__state.visual != 0 && p.sv.GetValue(__0) as tk2dSprite == null)
                p.Add("shot_visual_retired", "{\"caseId\":" + Quote(p.gateCase) + ",\"wire\":" + Num(__state.wire)
                    + ",\"visual\":" + Num(__state.visual) + "}");
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncShot(object __instance, ulong __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || __1 == null) return;
        try
        {
            var f = p.sf.GetValue(__1);
            int mapped = f != null ? p.SyncGun(__instance, (ushort)p.st.GetValue(f)) : -1;
            if (p.diagCaseId >= 0 && mapped >= 0 && p.diagShot77Ids.Count < 8) p.diagShot77Ids.Add(mapped);
            // Record the authenticated slot/wire even when its template has no gun
            // mapping. Only a matching source capture can later attribute this row.
            if (p.p4Trace && p.p4Fields != null && p.gateArmed && !p.gateLocal && f != null
                && (int)p.so.GetValue(f) == p.remoteSlot)
            {
                uint wire = (uint)p.si.GetValue(f);
                if (wire != 0 && __0 == (((ulong)(uint)p.remoteSlot << 32) | wire)
                    && (bool)p.syncCurrent.Invoke(__instance, new object[] { __0, __1 }))
                {
                    var evidence = new Dictionary<string, object>();
                    p.P4Context(evidence, "receiver_tick");
                    evidence["wire"] = wire;
                    evidence["wireTemplate"] = (ushort)p.st.GetValue(f);
                    evidence["observedGunId"] = mapped;
                    P4WireLife life;
                    if (!p.p4WireLives.TryGetValue(wire, out life))
                        p.p4WireLives[wire] = life = new P4WireLife { Record = __1, FirstFrame = Time.frameCount };
                    if (!ReferenceEquals(life.Record, __1) || life.Ended) life.Conflict = true;
                    var sprite = p.sv.GetValue(__1) as tk2dSprite;
                    bool drawn = sprite != null && Visible(sprite.renderer) && (bool)p.sp.GetValue(__1) && (bool)p.sa.GetValue(__1);
                    if (drawn) life.Visible = true;
                    evidence["spriteDrawing"] = drawn;
                    evidence["visualPrimed"] = (bool)p.sp.GetValue(__1);
                    evidence["appliedVisible"] = (bool)p.sa.GetValue(__1);
                    p.Add("p4_receiver_wire", P4Json(evidence), p.roomName, Time.frameCount);
                }
            }
            if ((bool)p.ss.GetValue(__1) || (bool)p.sn.GetValue(__1) ||
                !(bool)p.sp.GetValue(__1) || !(bool)p.sa.GetValue(__1))
            {
                if (p.diagCaseId >= 0 && mapped == p.diagCaseId) p.diagShot77Filtered++;
                return;
            }
            if (f == null || (int)p.so.GetValue(f) != p.remoteSlot) return;
            uint id = (uint)p.si.GetValue(f);
            if (id == 0 || __0 != (((ulong)(uint)p.remoteSlot << 32) | id) ||
                !(bool)p.syncCurrent.Invoke(__instance, new object[] { __0, __1 })) return;
            var v = p.sv.GetValue(__1) as tk2dSprite;
            if (v == null || v.renderer == null || !v.renderer.enabled || !v.gameObject.activeInHierarchy)
            {
                if (p.diagCaseId >= 0 && mapped == p.diagCaseId) p.diagShot77Filtered++;
                return;
            }
            if (p.diagCaseId >= 0 && mapped != p.diagCaseId) p.diagShot77Other++;
            if (p.proofAction && p.proofIndex == 437 && mapped == 593 && p.proofShots.Count < 128 && p.proofShots.Add(id))
                p.Add("synergy_probe_shot77_visible", p.proofFields + ",\"ownerSlot\":0,\"messageCode\":119"
                    + ",\"gunId\":593,\"projectileWireId\":" + Num(id) + ",\"visualId\":" + Num(v.GetInstanceID()) + "}");
            if (p.gateArmed && !p.gateLocal && !p.synMode && !p.itemMode && mapped >= 0 && !p.GateMatches(mapped))
            {
                int visual = v.GetInstanceID();
                // This is an applied receiver mapping, NOT a witness for the selected gun.
                if (visual != 0 && p.syncSeen.Add("candidate:" + Num(id) + ":" + Num(mapped) + ":" + Num(visual)))
                    p.Add("shot77_candidate", "{\"caseId\":" + Quote(p.gateCase) + ",\"remoteSlot\":" + Num(p.remoteSlot)
                        + ",\"wire\":" + Num(id) + ",\"template\":" + Num(mapped) + ",\"visual\":" + Num(visual) + "}",
                        p.roomName, Time.frameCount, p.floor);
            }
            if (p.gateArmed && p.GateMatches(mapped)) p.WatchRenderer(v.renderer);
            p.SyncEmit(mapped, "shot77", id, v.GetInstanceID());
        }
        catch (Exception e) { p.SyncFault(e); }
    }

    public static void SyncMesh(object __instance, int __1, uint __2, ushort __3,
                                byte __5, Renderer __6, bool __runOriginal)
    {
        var p = active;
        if (p == null || !p.syncReady || !__runOriginal || __1 != p.remoteSlot || __2 == 0 || __6 == null) return;
        try
        {
            bool generic = __6.gameObject.name.StartsWith("EtgmGenericBeamMesh_", StringComparison.Ordinal);
            if ((__5 & 1) == 0 || !__6.enabled || !__6.gameObject.activeInHierarchy || __6.sharedMaterial == null) return;
            var f = __6.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null || f.sharedMesh.vertexCount == 0) return;
            if (p.proofAction && p.proofIndex == 145 && p.proofMeshes.Count < 128 && p.proofMeshes.Add(__2))
                p.Add("synergy_probe_mesh_visible", p.proofFields + ",\"ownerSlot\":0,\"messageCode\":121"
                    + ",\"meshId\":" + Num(__2) + ",\"visualId\":" + Num(__6.GetInstanceID())
                    + ",\"wireGunId\":" + Num(__3) + ",\"flags\":" + Num(__5)
                    + ",\"vertices\":" + Num(f.sharedMesh.vertexCount) + ",\"rendererVisible\":true}");
            if (p.gateArmed && p.GateMatches(p.SyncGun(__instance, __3))) p.WatchRenderer(__6);
            if (generic || (__5 & 16) != 0)
                p.SyncEmit(p.SyncGun(__instance, __3), generic ? "mesh79_generic" : "mesh79_primary",
                    __2, __6.GetInstanceID(), 0, 0, (__5 & 16) != 0);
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
        {
            if (string.IsNullOrEmpty(stack) && Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "kickable")
                stack = Environment.StackTrace;
            Add("unity_error", "{\"level\":" + Quote(type.ToString()) + ",\"message\":" + Quote(message) + ",\"stack\":" + Quote(stack) + "}");
        }
    }

    const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static object StateOwner(object mod, string state)
    {
        if (mod == null) throw new InvalidOperationException("Plugin.Instance unavailable");
        return StateOwner(mod, mod.GetType().GetField(state, InstanceFields));
    }

    static object StateOwner(object mod, FieldInfo state)
    {
        if (mod == null) throw new InvalidOperationException("Plugin.Instance unavailable");
        if (state == null) return mod;
        object owner = state.GetValue(mod);
        if (owner == null) throw new InvalidOperationException("Missing state: " + state.Name);
        return owner;
    }

    static MemberInfo PluginInstance(Type type)
    {
        if (type == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        MemberInfo member = (MemberInfo)type.GetField("Instance", flags) ?? type.GetProperty("Instance", flags);
        if (member == null) throw new MissingMemberException(type.FullName, "Instance");
        return member;
    }

    static MemberInfo Member(Type type, string name)
    {
        // Walk base types for private inherited members without Harmony miss warnings.
        const BindingFlags flags = InstanceFields | BindingFlags.Static | BindingFlags.DeclaredOnly;
        for (; type != null; type = type.BaseType)
        {
            MemberInfo member = (MemberInfo)type.GetField(name, flags) ?? type.GetProperty(name, flags);
            if (member != null) return member;
        }
        return null;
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
            { Patch(m, "AudioBefore", "AudioPost"); posts++; }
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
        if (Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO") == "pickup_sweep")
            Add("pickup_audio_ready", "{\"version\":2,\"overloads\":" + posts + "}");
    }

    static int AudioEmitter(GameObject go) { return go == null ? 0 : go.GetInstanceID(); }

    // Other prefixes can skip PostEvent too. Observe the actual shadow decision,
    // then require this same two-argument call to finish skipped with ID zero.
    [ThreadStatic] static bool shadowMuted;
    bool sawShadowMute, sawLoopMute, sawBoreDiscard;

    void InstallShadowAudio()
    {
        Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Patch(SyncMethod(mod, "ShadowAudioSuppressPrefix", typeof(bool), true,
            typeof(GameObject), typeof(uint).MakeByRefType()), null, "ShadowMuteDecision");
        harmony.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent", new[] { typeof(string), typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RuntimeDiffProbe), "ShadowPostBefore") { priority = Priority.First + 1 },
            postfix: new HarmonyMethod(typeof(RuntimeDiffProbe), "ShadowPostAfter") { priority = Priority.Last });
        Patch(SyncMethod(mod, "DisarmShadowCerebralBore", typeof(void), true,
            typeof(CerebralBoreProjectile), typeof(bool)), null, "ShadowBoreDisarmed");
    }

    public static void ShadowPostBefore(out bool __state)
    {
        __state = shadowMuted;
        shadowMuted = false;
    }

    public static void ShadowMuteDecision(bool __result, bool __runOriginal)
    {
        shadowMuted = __runOriginal && !__result;
    }

    public static void ShadowPostAfter(string __0, GameObject __1, uint __result, bool __runOriginal, bool __state)
    {
        bool muted = shadowMuted;
        shadowMuted = __state;
        var p = active;
        if (p != null && muted && !__runOriginal && __result == 0 && !String.IsNullOrEmpty(__0))
            p.ShadowSuppressed(__0, __1, true);
    }

    public static void ShadowBoreDisarmed(CerebralBoreProjectile __0, bool __1, bool __runOriginal)
    {
        var p = active;
        if (p != null && __runOriginal && __1 && __0 != null && __0.explosionData != null
            && !__0.explosionData.playDefaultSFX)
            p.ShadowSuppressed(CerebralLoop, __0.gameObject, false);
    }

    void ShadowSuppressed(string name, GameObject emitter, bool post)
    {
        lock (gate)
        {
            if (!synObserving || wwiseCase < 0 || synIndex != wwiseCase) return;
            // An unrelated mute must not consume the loop-specific witness.
            bool loop = String.Equals(name, CerebralLoop, StringComparison.OrdinalIgnoreCase);
            if (!post) { if (sawBoreDiscard) return; sawBoreDiscard = true; }
            else if (loop) { if (sawLoopMute) return; sawLoopMute = true; }
            else { if (sawShadowMute) return; sawShadowMute = true; }
            Add("shadow_wwise_suppressed", "{\"synergyIndex\":" + Num(wwiseCase)
                + ",\"eventName\":" + Quote(name) + ",\"emitterId\":" + Num(AudioEmitter(emitter))
                + ",\"reason\":" + Quote(post ? "shadow_player_mute" : "cerebral_bore_suppress")
                + ",\"postAttempted\":" + Yes(post) + ",\"playingId\":" + (post ? "0" : "null") + "}");
        }
    }

    const string CerebralLoop = "Play_WPN_cerebralbore_loop_01";
    sealed class WwiseLoop
    {
        internal int origin, emitter, frame;
        internal uint playing, expectedEvent;
        internal ulong expectedObject;
        internal long serial;
        internal bool baseline, reused;
    }
    readonly List<WwiseLoop> wwiseLoops = new List<WwiseLoop>();
    readonly Dictionary<uint, WwiseLoop> wwisePids = new Dictionary<uint, WwiseLoop>();
    int wwiseCase = -1;
    long wwiseSerial;
    bool wwiseOverflow;
    float wwiseNext;

    public static void SynAudioCase(int index)
    {
        var p = active;
        if (p == null) return;
        lock (p.gate)
        {
            p.wwiseCase = index == 182 || index == 369 ? index : -1;
            p.sawShadowMute = p.sawLoopMute = p.sawBoreDiscard = false;
        }
    }

    void WwisePost(string name, GameObject go, uint playing)
    {
        if (playing == 0 || (wwiseCase < 0 && wwisePids.Count == 0)) return;
        bool target = String.Equals(name, CerebralLoop, StringComparison.OrdinalIgnoreCase);
        WwiseLoop prior;
        int emitter = AudioEmitter(go);
        if (wwisePids.TryGetValue(playing, out prior))
        {
            if (target && prior.origin == wwiseCase && prior.emitter == emitter && prior.frame == frame) return;
            prior.reused = true;
        }
        if (!target || wwiseCase < 0) return;
        if (wwiseLoops.Count >= 96)
        {
            if (!wwiseOverflow)
                Warn("synergy_wwise", new InvalidOperationException("Cerebral Bore evidence capacity exceeded"));
            wwiseOverflow = true;
            return;
        }
        var w = new WwiseLoop { origin = wwiseCase, emitter = emitter, frame = frame,
            playing = playing, serial = ++wwiseSerial, reused = prior != null };
        try
        {
            if (go != null && AkSoundEngine.IsInitialized())
            {
                w.expectedEvent = AkSoundEngine.GetIDFromString(name);
                w.expectedObject = AkSoundEngine.GetAkGameObjectID(go);
            }
        }
        catch (Exception e) { Warn("synergy_wwise", e); }
        wwiseLoops.Add(w);
        wwisePids[playing] = w;
        WwiseLog(w, "post", 0, 0u, 0UL);
        WwiseRead(w, 0);
    }

    void WwiseLog(WwiseLoop w, string stage, int round, uint eid, ulong go)
    {
        Add("synergy_wwise", "{\"synergyIndex\":" + Num(w.origin) + ",\"serial\":" + Num(w.serial)
            + ",\"stage\":" + Quote(stage) + ",\"round\":" + Num(round)
            + ",\"eventName\":" + Quote(CerebralLoop) + ",\"playingId\":" + Num(w.playing)
            + ",\"emitterId\":" + Num(w.emitter) + ",\"expectedEvent\":" + Num(w.expectedEvent)
            + ",\"expectedObject\":" + w.expectedObject.ToString(CultureInfo.InvariantCulture)
            + ",\"eventId\":" + Num(eid) + ",\"akObjectId\":" + go.ToString(CultureInfo.InvariantCulture) + "}");
    }

    void WwiseRead(WwiseLoop w, int round)
    {
        uint eid = 0;
        ulong go = 0;
        string stage = "unknown";
        try
        {
            if (!w.reused && w.expectedEvent != 0 && w.expectedObject != 0
                && w.expectedObject != UInt64.MaxValue && AkSoundEngine.IsInitialized())
            {
                eid = AkSoundEngine.GetEventIDFromPlayingID(w.playing);
                go = AkSoundEngine.GetGameObjectFromPlayingID(w.playing);
                if (eid == w.expectedEvent && go == w.expectedObject) stage = round == 0 ? "baseline" : "active";
                else if (eid == 0 && (go == 0 || go == UInt64.MaxValue)) stage = "gone";
                else stage = "conflict";
            }
            else if (w.reused) stage = "reused";
        }
        catch (Exception e) { Warn("synergy_wwise", e); }
        if (round == 0)
        {
            if (stage != "baseline") return;
            w.baseline = true;
        }
        WwiseLog(w, stage, round, eid, go);
    }

    public static void SynAudioSample(int round)
    {
        var p = active;
        if (p == null || (round != 1 && round != 2)) return;
        lock (p.gate)
        {
            foreach (WwiseLoop w in p.wwiseLoops) p.WwiseRead(w, round);
            p.Add("synergy_wwise_round", "{\"round\":" + Num(round)
                + ",\"complete\":" + (p.wwiseOverflow ? "false" : "true") + "}");
        }
    }

    sealed class BeamEdge { internal int Parent, Child, Pg, Cg, Epoch, BirthOperationId; internal bool Shadow; internal BeamController ParentBeam; }
    readonly Dictionary<BeamController,int> beamGenerations = new Dictionary<BeamController,int>();
    readonly Dictionary<BeamController, BeamEdge> beamEdges = new Dictionary<BeamController, BeamEdge>();
    bool BeamScope(BeamController b)
    {
        return gateLocal && gateArmed && b != null && b.projectile != null
            && GateOwnerMatches(b.projectile) && ReferenceEquals(b.Owner, gateOwner);
    }
    static string ImpactField(BeamController beam, Renderer sampled)
    {
        object value=NativeMember(beam,"ImpactRenderer");
        Renderer impact=value as Renderer;
        // Some engines expose the impact sprite/object, not the Renderer itself.
        if (impact==null && value!=null) impact=NativeMember(value,"renderer") as Renderer;
        return ",\"isImpactRenderer\":" + (sampled==null || impact==null ? "null" : Yes(ReferenceEquals(impact,sampled)));
    }
    string ReceiverRendererFields(BeamController beam, Renderer draw)
    {
        if(gateLocal || beam==null || draw==null || beam.transform==null || draw.transform==null) return "";
        bool root=ReferenceEquals(beam.transform,draw.transform);
        if(!root && !draw.transform.IsChildOf(beam.transform))return "";
        string role=null;
        if(ReferenceEquals(NativeMember(NativeMember(beam,"m_beamSprite"),"renderer"),draw)
            || (beam.projectile!=null && beam.projectile.sprite!=null && ReferenceEquals(beam.projectile.sprite.renderer,draw))) role="body";
        else if(ReferenceEquals(NativeMember(NativeMember(beam,"m_impactSprite"),"renderer"),draw)) role="impact";
        else if(ReferenceEquals(NativeMember(NativeMember(beam,"m_beamMuzzleSprite"),"renderer"),draw)) role="muzzle";
        return ",\"isChildRenderer\":"+Yes(!root)+",\"renderParentBeam\":"+Num(beam.GetInstanceID())
            +",\"renderRole\":"+Quote(role);
    }
    struct DriveBirth { internal Gun Gun; internal int Slot, Epoch, Operation; }
    static class BeamDriveHook
    {
        [ThreadStatic] internal static DriveBirth Current;
        public static void Before(int __0, Gun __2, ushort __10, out DriveBirth __state)
        {
            __state=Current; Current=default(DriveBirth);
            var p=active;
            if (p!=null && !p.gateLocal && p.gateArmed && __2!=null)
                Current=new DriveBirth { Gun=__2, Slot=__0, Epoch=p.derivedEpoch, Operation=__10 };
        }
        public static void End(DriveBirth __state) { Current=__state; }
    }
    struct BeamBirth { internal DriveBirth Drive; internal int Gen; internal Projectile Shot; internal bool VerifiedRoot; }
    readonly Dictionary<BeamController,BeamBirth> shadowBirths = new Dictionary<BeamController,BeamBirth>();
    int shadowBirthEpoch = -1;
    // Native BeginFiringBeam writes this invocation's module row and LastProjectile,
    // then appends that very row. Do not adopt an old beam in the gun's list.
    struct RootBefore { internal ModuleShootData Row; internal BeamController Prior; internal int Count, Epoch; internal DriveBirth Drive; }
    static void P3RootBefore(Gun __instance, ProjectileModule __0, out RootBefore __state)
    {
        __state=default(RootBefore); var p=active; ModuleShootData row;
        if (p==null || !p.gateArmed || p.gateLocal || __instance==null || !ReferenceEquals(p.gateGun,__instance)
            || __0==null || __instance.ActiveBeams==null || __instance.RuntimeModuleData==null
            || !__instance.RuntimeModuleData.TryGetValue(__0,out row) || row==null) return;
        __state=new RootBefore { Row=row, Prior=row.beam, Count=__instance.ActiveBeams.Count,
            Epoch=p.derivedEpoch, Drive=BeamDriveHook.Current };
    }
    static void P3RootAfter(Gun __instance, ProjectileModule __0, RootBefore __state, bool __runOriginal)
    {
        var p=active; var row=__state.Row; ModuleShootData current;
        if (!__runOriginal || p==null || row==null || p.derivedEpoch!=__state.Epoch || __instance==null
            || !ReferenceEquals(p.gateGun,__instance) || __instance.RuntimeModuleData==null
            || !__instance.RuntimeModuleData.TryGetValue(__0,out current) || !ReferenceEquals(current,row)
            || __instance.ActiveBeams==null || __instance.ActiveBeams.Count!=__state.Count+1
            || !ReferenceEquals(__instance.ActiveBeams[__state.Count],row)) return;
        var beam=row.beam;
        if (!p.ShadowScope(beam) || ReferenceEquals(beam,__state.Prior)
            || !ReferenceEquals(beam.projectile,__instance.LastProjectile)) return;
        var d=__state.Drive;
        if (d.Gun!=null && (!ReferenceEquals(d.Gun,__instance) || d.Epoch!=p.derivedEpoch || d.Slot!=p.remoteSlot)) return;
        if (d.Gun==null) d=new DriveBirth { Gun=__instance, Epoch=p.derivedEpoch, Slot=p.remoteSlot }; // operation unknown
        if (p.shadowBirthEpoch!=p.derivedEpoch) { p.shadowBirths.Clear(); p.shadowBirthEpoch=p.derivedEpoch; }
        int currentGen, registered;
        // Module rows may alias the same live root. Its first verified borrow owns the operation.
        if (p.gateBorrow.TryGetValue(beam.projectile,out currentGen)
            && p.beamGenerations.TryGetValue(beam,out registered) && currentGen==registered) return;
        int gen=p.ObserveNativeBorrow(beam.projectile);
        p.shadowBirths[beam]=new BeamBirth { Drive=d, Gen=gen, Shot=beam.projectile, VerifiedRoot=true };
        p.beamGenerations[beam]=gen; p.gateProjectiles.Add(beam.projectile);
    }

    readonly HashSet<BeamController> sampledBeams = new HashSet<BeamController>();
    void TraceCensusBeam(BeamController beam,string phase,int sampleFrame)
    {
        if (beam!=null && sampledBeams.Add(beam)) TraceNativeView(beam,phase,sampleFrame);
    }
    bool CurrentCensusBeam(BeamController b)
    {
        int current, registered;
        return b!=null && b.projectile!=null && b.gameObject.activeInHierarchy
            && ReferenceEquals(b.gameObject,b.projectile.gameObject) && gateProjectiles.Contains(b.projectile)
            && (gateLocal ? BeamScope(b) && ReferenceEquals(b.Gun,gateGun) : ShadowScope(b))
            && gateBorrow.TryGetValue(b.projectile,out current) && current>0
            && beamGenerations.TryGetValue(b,out registered) && registered==current;
    }
    readonly List<BeamController> boundBeamScratch = new List<BeamController>();
    void TraceBoundBeams(string phase,int sampleFrame)
    {
        boundBeamScratch.Clear();
        foreach (var b in beamGenerations.Keys)
            if (CurrentCensusBeam(b)) boundBeamScratch.Add(b);
        foreach (var b in boundBeamScratch) TraceCensusBeam(b,phase,sampleFrame);
        boundBeamScratch.Clear();
    }
    // Postfix of the actual OnSpawned borrow, inside the receiving DriveShadowGun call.
    // The explicit operation argument belongs to that drive; never sample a hand later.
    static void P3PoolBorn(Projectile __instance, bool __runOriginal)
    {
        var p=active; var d=BeamDriveHook.Current; int gen;
        if (!__runOriginal || p==null || p.gateLocal || !p.gateArmed || d.Gun==null || d.Slot!=p.remoteSlot
            || d.Epoch!=p.derivedEpoch || __instance==null || !p.gateBorrow.TryGetValue(__instance,out gen)) return;
        var beam=__instance.GetComponent<BeamController>();
        if (beam==null) return;
        if (p.shadowBirthEpoch!=p.derivedEpoch) { p.shadowBirths.Clear(); p.shadowBirthEpoch=p.derivedEpoch; }
        BeamBirth prior;
        if (p.shadowBirths.TryGetValue(beam,out prior) && prior.Gen==gen) return;
        p.shadowBirths[beam]=new BeamBirth { Drive=d, Gen=gen, Shot=__instance };
    }
    bool ShadowScope(BeamController b)
    {
        return !gateLocal && gateArmed && b!=null && b.projectile!=null && gateOwner!=null && gateGun!=null
            && ReferenceEquals(b.Owner,gateOwner) && ReferenceEquals(b.Gun,gateGun) && GateOwnerMatches(b.projectile);
    }
    int FrozenBeamOperation(BeamController beam,int gen)
    {
        BeamEdge e; BeamBirth b;
        if (beamEdges.TryGetValue(beam,out e) && e.Shadow && e.Epoch==derivedEpoch && e.Cg==gen)
            return e.BirthOperationId; // Inherit even unknown; the child's drive is never an alternative.
        if (!shadowBirths.TryGetValue(beam,out b) || b.Gen!=gen || b.Drive.Epoch!=derivedEpoch
            || b.Drive.Slot!=remoteSlot || !ReferenceEquals(b.Shot,beam.projectile) || !ReferenceEquals(b.Drive.Gun,gateGun)) return 0;
        // A root must really be a beam of the gun driven by that operation, not a bystander spawned inside the call.
        if (b.VerifiedRoot) return b.Drive.Operation;
        if (gateGun.ActiveBeams!=null)
            foreach (var data in gateGun.ActiveBeams) if (data!=null && ReferenceEquals(data.beam,beam))
            { b.VerifiedRoot=true; shadowBirths[beam]=b; beamGenerations[beam]=gen; gateProjectiles.Add(beam.projectile); return b.Drive.Operation; }
        return 0;
    }
    bool ShadowParentCurrent(BeamEdge e)
    {
        int pg;
        return ShadowScope(e.ParentBeam) && gateBorrow.TryGetValue(e.ParentBeam.projectile,out pg) && pg==e.Pg;
    }
    string ShadowFields(BeamController child)
    {
        BeamEdge e; int cg;
        if(!ShadowScope(child) || !gateBorrow.TryGetValue(child.projectile,out cg) || cg<=0)return "";
        int op=FrozenBeamOperation(child,cg);
        string basis=(op>0 ? ",\"operationId\":"+Num(op) : "")+",\"beamInstance\":"+Num(child.GetInstanceID())+",\"borrowGen\":"+Num(cg);
        if(!beamEdges.TryGetValue(child,out e) || !e.Shadow || e.Epoch!=derivedEpoch || e.Cg!=cg || !ShadowParentCurrent(e))return basis;
        return basis+",\"parentInstance\":"+Num(e.Parent)+",\"parentBorrowGen\":"+Num(e.Pg)
            +",\"childInstance\":"+Num(e.Child)+",\"childBorrowGen\":"+Num(cg);
    }
    static void P3BeamStarted(BeamController __0)
    {
        var p = active;
        if (p != null && p.BeamScope(__0) && ReferenceEquals(__0.Gun, p.gateGun))
            p.beamGenerations[__0] = p.ObserveNativeBorrow(__0.projectile);
        else if (p!=null && p.ShadowScope(__0))
        {
            int gen;
            if (p.gateBorrow.TryGetValue(__0.projectile,out gen)) p.FrozenBeamOperation(__0,gen);
        }
    }
    void EmitBeamEdge(BeamEdge e, string why)
    {
        int at=Time.frameCount;
        string eventName=e.Shadow ? "shadow_beam_derived" : "beam_derived";
        Add(eventName, "{\"event\":"+Quote(eventName)+(e.BirthOperationId>0 ? ",\"operationId\":"+Num(e.BirthOperationId) : "")+",\"case\":" + Quote(gateCase) + ",\"slot\":" + Num(gateSlot)
            + ",\"frame\":" + Num(at) + ",\"floor\":" + Num(floor) + ",\"room\":" + Quote(roomName)
            + ",\"parentInstance\":" + Num(e.Parent) + ",\"parentBorrowGen\":" + Num(e.Pg)
            + ",\"childInstance\":" + Num(e.Child) + ",\"childBorrowGen\":" + Num(e.Cg) + ",\"reason\":" + Quote(why) + "}", roomName, at, floor);
    }
    void BeamFactory(BeamController parent, BeamController child, string why)
    {
        if (gateLocal ? (!BeamScope(parent) || !BeamScope(child)) :
            (why!="reflected_birth" || !ShadowScope(parent) || !ShadowScope(child))) return;
        if (parent == child || parent.projectile == child.projectile) return;
        int pg;
        if (!gateBorrow.TryGetValue(parent.projectile, out pg) || pg <= 0 || !ReferenceEquals(parent.Gun, gateGun)) return;
        int cg = ObserveNativeBorrow(child.projectile);
        BeamEdge prior;
        if (cg == pg || (beamEdges.TryGetValue(child, out prior) && prior.Epoch == derivedEpoch && prior.Cg == cg)) return;
        var e = new BeamEdge { Parent=parent.GetInstanceID(), Child=child.GetInstanceID(), Pg=pg, Cg=cg, Epoch=derivedEpoch, Shadow=!gateLocal, BirthOperationId=gateLocal ? 0 : FrozenBeamOperation(parent,pg), ParentBeam=parent };
        beamGenerations[child]=cg; gateProjectiles.Add(child.projectile); beamEdges[child]=e; EmitBeamEdge(e,why);
    }
    static void P3Reflected(BasicBeamController __instance, BasicBeamController __result, bool __runOriginal)
    {
        if (active != null && __runOriginal) active.BeamFactory(__instance,__result,"reflected_birth");
    }
    static void P3SubBeam(Projectile ___m_projectile, BeamController __result, bool __runOriginal)
    {
        if (active != null && __runOriginal && ___m_projectile != null)
            active.BeamFactory(___m_projectile.GetComponent<BeamController>(),__result,"subbeam_birth");
    }
    static void P3BeamEnd(BeamController __0)
    {
        var p=active; BeamEdge e; int cg;
        if (p == null || __0 == null) return;
        p.beamGenerations.Remove(__0); p.shadowBirths.Remove(__0);
        if (!p.beamEdges.TryGetValue(__0,out e)) return;
        bool valid=!e.Shadow || (p.ShadowScope(__0) && p.ShadowParentCurrent(e));
        p.beamEdges.Remove(__0);
        if (valid && p.gateArmed && e.Epoch == p.derivedEpoch && __0.projectile != null
            && p.gateBorrow.TryGetValue(__0.projectile,out cg) && cg == e.Cg) p.EmitBeamEdge(e,"destroying");
    }
    static void P3BeamMesh(object __instance, MeshFilter __0, object __1, bool __runOriginal)
    {
        var p=active;
        if (p == null || !p.gateArmed || !p.gateLocal || !__runOriginal || __0 == null || __1 == null) return;
        try {
            var live=(IDictionary)__instance;
            if (!ReferenceEquals(live[__0],__1)) return;
            object tracked=GateField(__1,"trackedBeam");
            if (tracked==null) return;
            var beam=GateField(tracked,"beam") as BeamController;
            var sprite=GateField(__1,"sprite") as tk2dBaseSprite;
            int gen;
            if (!p.BeamScope(beam) || !ReferenceEquals(beam.Gun,p.gateGun) || !p.MeshEpoch(beam.projectile,out gen)
                || !ReferenceEquals(beam.projectile,GateField(tracked,"projectile")) || !ReferenceEquals(beam.projectile,GateField(__1,"projectile"))
                || sprite==null || sprite.renderer==null || !ReferenceEquals(sprite.GetComponent<MeshFilter>(),__0)) return;
            bool body=ReferenceEquals(sprite,GateField(tracked,"bodySprite"));
            if (!body && !(bool)GateField(__1,"isSubSprite")) return;
            int confirmed;
            if (!p.beamGenerations.TryGetValue(beam,out confirmed) || confirmed != gen) return;
            BeamEdge edge;
            bool child = p.beamEdges.TryGetValue(beam,out edge) && edge.Epoch == p.derivedEpoch
                && edge.Child == beam.GetInstanceID() && edge.Cg == gen;
            // The registry marks reflected bodies as non-sub-beams. Only the factory proves lineage.
            if (body && !child && (bool)GateField(tracked,"isSubBeam")) return;
            string role = !body ? "extra" : child ? "child" : "main";
            object f=GateField(__1,"frame"); uint wire=(uint)GateField(GateField(f,"shot"),"id");
            if (wire==0 || !p.UniqueMeshWire(live,__0,wire)) return;
            p.Add("beam_mesh_bind","{\"event\":\"beam_mesh_bind\",\"case\":"+Quote(p.gateCase)+",\"slot\":"+Num(p.gateSlot)
                +",\"frame\":"+Num(Time.frameCount)+",\"beamInstance\":"+Num(beam.GetInstanceID())+",\"beamBorrowGen\":"+Num(gen)
                +ImpactField(beam,sprite.renderer)+",\"partRole\":"+Quote(role)+",\"renderer\":"+Num(sprite.renderer.GetInstanceID())+",\"meshWire\":"+Num(wire)
                +",\"part\":"+Num(Convert.ToInt32(GateField(f,"part")))+"}");
        } catch(Exception e) { p.Warn("beam_mesh_bind",e); }
    }

    string trioAudioCase;
    int trioAudioSlot;
    int audioGameThread;
    void TraceAudioAttempt(string op, string name, GameObject emitter, uint? id, bool executed)
    {
        if (((!gateArmed || String.IsNullOrEmpty(gateCase)) && trioAudioCase!="fairness")
            || System.Threading.Thread.CurrentThread.ManagedThreadId != audioGameThread) return;
        try
        {
            string attachments = "null";
            if (emitter != null)
            {
                var names = new List<string>();
                foreach (Component c in emitter.GetComponents<Component>())
                    if (c != null) names.Add(Quote(c.GetType().Name));
                attachments = "[" + String.Join(",", names.ToArray()) + "]";
            }
            Add("audio_post_attempt", "{\"caseId\":" + Quote(trioAudioCase ?? gateCase) + ",\"actorSlot\":" + Num(trioAudioCase==null?gateSlot:trioAudioSlot)
                + ",\"op\":" + Quote(op) + ",\"eventName\":" + Quote(name) + ",\"playingId\":" + (id.HasValue ? Num(id.Value) : "null")
                + ",\"executedOriginal\":" + Yes(executed) + ",\"emitterId\":" + (emitter == null ? "null" : Num(AudioEmitter(emitter)))
                + ",\"emitterComponents\":" + attachments + ",\"reason\":" + Quote(op == "post" ? null : op) + "}");
        }
        catch (Exception e) { Warn("audio_post_attempt", e); }
    }

    string audioFields;
    [ThreadStatic] static int postDepth;
    int postChain;

    public static void BeginPickupAudio(string fields) { active.audioFields = fields; }
    public static void EndPickupAudio() { active.audioFields = null; }
    public static void AudioBefore() { postDepth++; }

    public static void AudioPost(string __0, GameObject __1, uint __result, bool __runOriginal)
    {
        // Nested Wwise overload forwarding is one call. Two top-level calls are two,
        // even when headless playback returns zero for both in the same frame.
        bool outer = --postDepth == 0;
        var p = active;
        if (p == null || string.IsNullOrEmpty(__0)) return;
        if (outer) p.TraceAudioAttempt(__0.StartsWith("Stop", StringComparison.OrdinalIgnoreCase) ? "stop_name" : "post", __0, __1, __result, __runOriginal);
        if (outer && (__0 == "Play_OBJ_key_pickup_01" || __0.StartsWith("Play_OBJ_coin_", StringComparison.Ordinal)))
            p.Add("pickup_audio", (p.audioFields == null ? "{" : p.audioFields + ",")
                + "\"eventName\":" + Quote(__0) + ",\"playingId\":" + Num(__result)
                + ",\"executedOriginal\":" + Yes(__runOriginal) + ",\"role\":" + Quote(p.role)
                + ",\"callChain\":" + Num(++p.postChain) + ",\"emitterId\":" + Num(AudioEmitter(__1)) + "}");
        if (!__runOriginal) return;
        lock (p.gate) p.WwisePost(__0, __1, __result);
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
            p.TraceAudioAttempt("stop_id", null, null, __0, true);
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
        {
            p.TraceAudioAttempt("stop_all_go", null, __0, null, true);
            p.Add("audio_event", "{\"op\":\"stop_all_go\",\"emitterId\":" + Num(AudioEmitter(__0)) + "}");
        }
    }

    public static void AudioStopAllGlobal(bool __runOriginal)
    {
        var p = active;
        if (p != null && __runOriginal)
        {
            p.TraceAudioAttempt("stop_all", null, null, null, true);
            p.Add("audio_event", "{\"op\":\"stop_all\"}");
        }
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
        int expected = cur != null && cur.frames != null && cur.frames.Length > 0 ? a.CurrentFrame : -1;
        if (expected < 0)
        {
            // Pending poses are diagnostics, not animator_sample evidence for compare_run.
            Add("animator_pending", "{\"objectId\":" + Num(id) + ",\"displayFrame\":-1,\"expectedDisplayFrame\":-1}");
            return false;
        }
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
            if (a != null && ((tk2dSpriteAnimator)a).Playing && (clip == null || Read(clip, a) != null) && rolling != null)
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

    // #3400: only install native callbacks for an explicit lab run. The ledger is
    // bounded per case and per generation. Absence, censoring and null mesh are not death.
    sealed class Life
    {
        internal DerivedEdge Edge; internal string Key; internal int Born, Last=-1, Outcomes;
        internal bool Registered, Entered, Drawn, Camera, Collision, Ended, Returned, Finished, Fault;
        internal PathologicalGames.PrefabPool Pool;
    }
    Dictionary<Projectile,Life> life; int lifeEpoch, lifeQueued;
    // Separate ordinary admission, shared FIFO: opt-in rows can delay writer throughput.
    sealed class LifeBudget {
        internal int Lines,Objects; internal long OverflowLines,OverflowObjects;
        internal bool TakeLine(){if(Lines>=2047){OverflowLines++;return false;}Lines++;return true;}
        internal bool TakeObject(){if(Objects>=256){OverflowObjects++;return false;}Objects++;return true;}
    }
    LifeBudget lifeBudget=new LifeBudget();
    static bool LifeScale(float x,float y,float z){return x!=0f && y!=0f && z!=0f && !(float.IsNaN(x)||float.IsNaN(y)||float.IsNaN(z)||float.IsInfinity(x)||float.IsInfinity(y)||float.IsInfinity(z));}
    Life LifeFind(Projectile s, bool allowEnded=false)
    {
        Life w; int g;
        if (life==null || !gateArmed || !gateLocal || s==null || !life.TryGetValue(s,out w) || !w.Finished
            || w.Edge.Epoch!=derivedEpoch || !ReferenceEquals(s,w.Edge.Child) || (!allowEnded && w.Ended)) return null;
        return gateBorrow.TryGetValue(s,out g) && g==w.Edge.ChildGen ? w : null;
    }
    void LifeEmit(Life w,string stage,string extra)
    {
        int at=Time.frameCount;
        string payload="{"+w.Key+",\"stage\":"+Quote(stage)+",\"ageFrames\":"+Num(at-w.Born)
            +",\"lastAliveFrame\":"+(w.Last<0?"null":Num(w.Last))+",\"capturePrefixObserved\":"+Yes(w.Entered)
            +",\"drawableObserved\":"+Yes(w.Drawn)+",\"cameraObserved\":"+Yes(w.Camera)
            +",\"collisionArgCallObserved\":"+Yes(w.Collision)+extra+"}";
        lock (gate)
        {
            if (!running || !lifeBudget.TakeLine()) return;
            rows.Enqueue(new Row {stamp=Stopwatch.GetTimestamp(),frame=at,floor=floor,room=roomName,type="derived_life",payload=payload});
            lifeQueued++;
        }
    }
    static void LifeReturn(DerivedEdge __0,bool __runOriginal)
    {
        var p=active; var e=__0;
        if(!__runOriginal||p==null||e==null||!e.Accepted||p.life==null||e.Child==null||e.Parent==null||e.Epoch!=p.derivedEpoch)return;
        e.Accepted=false;
        if(p.lifeEpoch!=e.Epoch){p.life.Clear();p.lifeBudget=new LifeBudget();p.lifeEpoch=e.Epoch;}
        if(!p.lifeBudget.TakeObject())return;
        var w=new Life { Edge=e,Finished=true,Born=Time.frameCount,Key="\"caseId\":"+Quote(p.gateCase)+",\"ownerSlot\":"+Num(p.gateSlot)
            +",\"parentInstance\":"+Num(e.Parent.GetInstanceID())+",\"parentBorrowGen\":"+Num(e.ParentGen)
            +",\"childInstance\":"+Num(e.Child.GetInstanceID())+",\"childBorrowGen\":"+Num(e.ChildGen)};
        p.life[e.Child]=w;
        p.LifeSample(w,"spawn_return");
    }
    static string LifePosition(Vector3 v)
    {
        if(float.IsNaN(v.x)||float.IsNaN(v.y)||float.IsNaN(v.z)||float.IsInfinity(v.x)||float.IsInfinity(v.y)||float.IsInfinity(v.z))return "null";
        return "["+v.x.ToString("R",CultureInfo.InvariantCulture)+","+v.y.ToString("R",CultureInfo.InvariantCulture)+","+v.z.ToString("R",CultureInfo.InvariantCulture)+"]";
    }
    void LifeSample(Life w,string stage)
    {
        try {
            Projectile s=w.Edge.Child;
            if(s==null || !ReferenceEquals(LifeFind(s),w)) return;
            if(s.gameObject.activeInHierarchy) w.Last=Time.frameCount;
            if(stage==null && w.Drawn && w.Camera) return;
            var sprite=s.sprite!=null ? s.sprite : s.GetComponentInChildren<tk2dBaseSprite>(true);
            var rs=s.GetComponentsInChildren<Renderer>(true);
            string parts=""; bool drawable=false,camera=false;
            for(int j=0;j<rs.Length && j<32;j++){
                var r=rs[j]; if(r==null || !ReferenceEquals(r.GetComponentInParent<Projectile>(),s)) continue;
                // A co-located filter is the geometry source only for MeshRenderer.
                Mesh m=null;
                if(r is MeshRenderer){
                    var f=r.GetComponent<MeshFilter>(); if(f!=null) m=f.sharedMesh;
                }else if(r is SkinnedMeshRenderer){
                    m=((SkinnedMeshRenderer)r).sharedMesh;
                }
                int n=-1, valid=-1, verts=m==null?-1:m.vertexCount;
                if(m!=null && m.isReadable){
                    var vs=m.vertices; n=0;valid=0;
                    for(int k=0;k<m.subMeshCount;k++){
                        if(m.GetTopology(k)!=MeshTopology.Triangles) continue;
                        var ix=m.GetTriangles(k); n+=ix.Length;
                        for(int t=0;t+2<ix.Length;t+=3){
                            int a=ix[t],b=ix[t+1],c=ix[t+2];
                            if(a>=0 && a<vs.Length && b>=0 && b<vs.Length && c>=0 && c<vs.Length
                              && Vector3.Cross(vs[b]-vs[a],vs[c]-vs[a]).sqrMagnitude>0f){valid++;break;}
                        }
                    }
                }
                var scale=r.transform.lossyScale;
                bool d=Visible(r)&&valid>0&&LifeScale(scale.x,scale.y,scale.z); drawable|=d; camera|=d&&r.isVisible;
                var sp=r.GetComponent<tk2dBaseSprite>();
                parts+=(parts.Length==0?"":",")+"{\"renderer\":"+Num(r.GetInstanceID())+",\"enabled\":"+Yes(r.enabled)
                  +",\"active\":"+Yes(r.gameObject.activeInHierarchy)+",\"layer\":"+Num(r.gameObject.layer)
                  +",\"rendererType\":"+Quote(r.GetType().FullName)+",\"readableMesh\":"+(m==null?"null":Yes(m.isReadable))+",\"lossyScale\":"+LifePosition(scale)
                  +",\"spriteId\":"+(sp==null?"null":Num(sp.spriteId))+",\"verts\":"+(verts<0?"null":Num(verts))
                  +",\"triangleIndices\":"+(n<0?"null":Num(n))+",\"nondegenerateTriangle\":"+(valid<0?"null":Yes(valid>0))
                  +",\"position\":"+LifePosition(r.transform.position)+",\"seenByCamera\":"+Yes(r.isVisible)+"}";
            }
            bool first=drawable&&!w.Drawn, firstCam=camera&&!w.Camera;
            w.Drawn|=drawable;w.Camera|=camera;
            if(stage!=null || first || firstCam) LifeEmit(w,stage??(first?"first_geometry":"first_camera"),
                ",\"firstGeometry\":"+Yes(first)+",\"firstCamera\":"+Yes(firstCam)+",\"active\":"+Yes(s.gameObject.activeInHierarchy)
                +",\"position\":"+LifePosition(s.transform.position)+",\"spriteId\":"+(sprite==null?"null":Num(sprite.spriteId))
                +",\"rendererScanTruncated\":"+Yes(rs.Length>32)+",\"renderers\":["+parts+"]");
        } catch(Exception ex){if(!w.Fault){w.Fault=true;LifeEmit(w,"sample_unknown",",\"reason\":"+Quote(ex.GetType().Name));}}
    }
    void LateUpdate()
    {
        if(life==null || !gateArmed || !gateLocal) return;
        foreach(var w in life.Values){
            var s=w.Edge.Child;if(s==null || !ReferenceEquals(LifeFind(s),w)) continue;
            if(!w.Registered && StaticReferenceManager.AllProjectiles.Contains(s)){
                w.Registered=true;LifeEmit(w,"first_registry_alive","");}
            LifeSample(w,null);
        }
    }
    static void LifeCapture(Projectile __0)
    {
        var p=active; if(p==null||__0==null)return;var w=p.LifeFind(__0);if(w==null||w.Entered)return;
        w.Entered=true;p.LifeEmit(w,"capture_prefix",",\"capture_guard_detail_available\":false,\"source\":\"capture_hook\"");
    }
    static void LifeAdmission(Projectile __0,bool __result,bool __runOriginal)
    {
        if(active==null || !__runOriginal) return; var w=active.LifeFind(__0);if(w==null)return;
        int bit=__result?1:2;if((w.Outcomes&bit)!=0)return;w.Outcomes|=bit;
        active.LifeEmit(w,"capture_admission",",\"admitted\":"+Yes(__result)+",\"capacity\":null");
    }
    static void LifeReject(string __1,Projectile __2)
    {
        var p=active;if(p==null)return;var w=p.LifeFind(__2);if(w==null || (w.Outcomes&4)!=0)return;
        w.Outcomes|=4;p.LifeEmit(w,"first_native_reject",",\"reason\":"+Quote(__1));
    }
    static void LifeCaptureReturn(object __instance,Projectile __0,bool __runOriginal)
    {
        var p=active;if(p==null || !__runOriginal)return;var w=p.LifeFind(__0);if(w==null)return;
        try {uint id=GateMappedWire(__instance,__0);int bit=id==0?8:16;
            if((w.Outcomes&bit)!=0)return;w.Outcomes|=bit;
            p.LifeEmit(w,"capture_return",",\"capture_guard_detail_available\":false,\"source\":\"capture_hook\",\"mappedWire\":"+(id==0?"null":Num(id)));}
        catch(Exception){if((w.Outcomes&32)==0){w.Outcomes|=32;p.LifeEmit(w,"capture_map_unreadable","");}}
    }
    static void LifeShadow(Projectile __1,bool __result,bool __runOriginal)
    {
        var p=active; if(p==null||!__runOriginal)return;var w=p.LifeFind(__1);if(w==null)return;
        string source=null;
        foreach(var f in new StackTrace().GetFrames()??new StackFrame[0]){
            var m=f.GetMethod();if(m==null)continue;
            if(m.Name=="CaptureLocalPlayerShot"){source="capture_hook";break;}
            if(m.Name=="DiscoverLocalPlayerMeshesListReuse"){source="periodic_scan";break;}}
        if(source==null)return;
        int bit=source=="capture_hook"?64:128;if((w.Outcomes&bit)!=0)return;w.Outcomes|=bit;
        p.LifeEmit(w,"shadow_predicate",",\"source\":"+Quote(source)+",\"shadow\":"+Yes(__result));
    }
    static void LifeCollision(Projectile __instance,CollisionData __0)
    {
        var p=active; if(p==null||__0==null)return;var w=p.LifeFind(__instance);
        if(w==null||w.Collision)return;w.Collision=true;p.LifeEmit(w,"collision_arg_call",",\"causedEnd\":null");
    }
    static void LifeDestroyBefore(Projectile __instance,out Life __state){__state=active==null?null:active.LifeFind(__instance);}
    static void LifeDestroyed(Life __state,bool __runOriginal)
    {
        if(!__runOriginal||active==null||__state==null||__state.Ended)return;
        __state.Ended=true;active.LifeEmit(__state,"native_destroy",",\"collisionCausedEnd\":null");
    }
    static void LifePoolBefore(PathologicalGames.PrefabPool __instance,Transform __0,out Life __state)
    {
        __state=active==null||__0==null||!__instance.spawned.Contains(__0)||__instance.despawned.Contains(__0)?null:active.LifeFind(__0.GetComponent<Projectile>());
    }
    static void LifePoolAfter(PathologicalGames.PrefabPool __instance,Transform __0,Life __state,bool __result,bool __runOriginal)
    {
        if(!__runOriginal||!__result||active==null||__state==null||__state.Ended||__0==null||__0.gameObject.activeSelf
            || __instance.spawned.Contains(__0)||!__instance.despawned.Contains(__0)||!ReferenceEquals(__0.GetComponent<Projectile>(),__state.Edge.Child))return;
        int g;if(active.gateBorrow.TryGetValue(__state.Edge.Child,out g)&&g!=__state.Edge.ChildGen)return;
        __state.Pool=__instance;__state.Returned=__state.Ended=true;active.LifeEmit(__state,"pool_return",",\"collisionCausedEnd\":null");
    }
    sealed class LifeSpawnCall { internal Life Old; internal int Next; }
    static void LifeSpawnBefore(Projectile __instance,out LifeSpawnCall __state) {
        __state=null;var p=active;Life w;int old;
        if(p==null||!p.gateArmed||!p.gateLocal||p.life==null||__instance==null||!p.life.TryGetValue(__instance,out w)||!w.Returned
            ||w.Edge.Epoch!=p.derivedEpoch||!ReferenceEquals(w.Edge.Child,__instance)
            ||(p.gateBorrow.TryGetValue(__instance,out old)&&old!=w.Edge.ChildGen)
            ||!w.Pool.spawned.Contains(__instance.transform)||w.Pool.despawned.Contains(__instance.transform))return;
        w.Returned=false;__state=new LifeSpawnCall {Old=w,Next=checked(p.nextBorrow+1)};
    }
    static bool LifeNext(int old,int frozen,int current){return old>0&&frozen>old&&current==frozen;}
    static void LifeSpawned(Projectile __instance,LifeSpawnCall __state,bool __runOriginal)
    {
        var p=active;Life w;int g;
        if(!__runOriginal||__state==null||p==null||p.life==null||__instance==null||!p.life.TryGetValue(__instance,out w)
            ||!ReferenceEquals(w,__state.Old)||w.Edge.Epoch!=p.derivedEpoch||!ReferenceEquals(w.Edge.Child,__instance)||!p.gateBorrow.TryGetValue(__instance,out g)
            ||!LifeNext(w.Edge.ChildGen,__state.Next,g)||!w.Pool.spawned.Contains(__instance.transform)||w.Pool.despawned.Contains(__instance.transform))return;
        p.LifeEmit(w,"next_borrow",",\"nextBorrowGen\":"+Num(g));
    }
    static void LifeClose()
    {
        var p=active;if(p==null||p.life==null)return;
        foreach(var w in p.life.Values)if(!w.Ended)p.LifeEmit(w,"window_closed",",\"terminal\":null");
        if(p.lifeEpoch==p.derivedEpoch && p.lifeBudget.Objects!=0) lock(p.gate) {
            var b=p.lifeBudget;
            p.rows.Enqueue(new Row {stamp=Stopwatch.GetTimestamp(),frame=Time.frameCount,floor=p.floor,room=p.roomName,type="derived_life",
                payload="{\"stage\":\"window_summary\",\"caseId\":"+Quote(p.gateCase)+",\"ownerSlot\":"+Num(p.gateSlot)
                    +",\"overflow_lines\":"+Num(b.OverflowLines)+",\"overflow_objects\":"+Num(b.OverflowObjects)
                    +",\"objects\":"+Num(b.Objects)+",\"lines\":"+Num(b.Lines+1)+"}" });p.lifeQueued++;
        }
        p.life.Clear();p.lifeBudget=new LifeBudget();
    }
    void InstallLife(Type t,MethodInfo capture,MethodInfo spawn)
    {
        life=new Dictionary<Projectile,Life>();
        // Only the successful FinishDerived path permits life registration.
        Patch(AccessTools.Method(typeof(RuntimeDiffProbe),"FinishDerived"),null,"LifeReturn");
        Patch(capture,"LifeCapture","LifeCaptureReturn");
        Patch(AccessTools.Method(t,"BeginPlayerShotCapture"),null,"LifeAdmission");
        Patch(AccessTools.Method(AccessTools.TypeByName("EtgMultiplayer.PlayerShotProductionFlow"),"LogBeginCaptureReject"),"LifeReject",null);
        Patch(AccessTools.Method(t,"ShadowDrawsPlayerShot",new[]{typeof(PlayerController),typeof(Projectile)}),null,"LifeShadow");
        Patch(AccessTools.Method(typeof(Projectile),"HandleDestruction",new[]{typeof(CollisionData),typeof(bool),typeof(bool)}),"LifeCollision",null);
        Patch(AccessTools.Method(typeof(Projectile),"OnDestroy",Type.EmptyTypes),"LifeDestroyBefore","LifeDestroyed");
        Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool),"DespawnInstance",new[]{typeof(Transform),typeof(bool)}),"LifePoolBefore","LifePoolAfter");
        harmony.Patch(spawn,prefix:new HarmonyMethod(typeof(RuntimeDiffProbe),"LifeSpawnBefore"){priority=Priority.First+4},postfix:new HarmonyMethod(typeof(RuntimeDiffProbe),"LifeSpawned"));
        Patch(AccessTools.Method(typeof(RuntimeDiffProbe),"EndGunGate"),"LifeClose",null);
    }

    bool sampleWarned, writeWarned;
    void Update()
    {
        if (!running) return;
        frame = Time.frameCount;
        if (proofHovers.Count != 0) PollProofHovers();
        if (muleWatch && enemyBindWires.Count != 0) PollMuleRenderers();
        if (npc != null && npc.glass.Count != 0) PollGlass();
        if (wwiseLoops.Count > 0 && Time.unscaledTime >= wwiseNext)
        {
            wwiseNext = Time.unscaledTime + 0.05f;
            lock (gate)
                foreach (WwiseLoop w in wwiseLoops)
                    if (!w.baseline && !w.reused) WwiseRead(w, 0);
        }
        if (arenaEnabled)
        {
            if (arenaBodies != null && Stopwatch.GetTimestamp() >= arenaNext)
            {
                ArenaPoll(false);
                arenaNext = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 10;
            }
        }
        else if (Time.unscaledTime >= sampleAt)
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
        EndHoming();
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
