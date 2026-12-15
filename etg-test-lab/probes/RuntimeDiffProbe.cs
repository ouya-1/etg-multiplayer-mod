using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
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
        string labScenario = Environment.GetEnvironmentVariable("ETG_LAB_SCENARIO");
        if (labScenario == "pickup_sweep")
        {
            Install("pickup_sync", InstallPickupSync);
            return;
        }
        if (role == "client" && (labScenario == "gun_sweep" || labScenario == "synergy_sweep"
            || labScenario == "item_sweep"))
            Install("client_sync", InstallClientSync);
        if (role == "host" && labScenario == "item_sweep")
            Install("host_item_sync", InstallHostItemSync);
        if (role == "host" && labScenario == "gun_sweep"
            && Environment.GetEnvironmentVariable("ETG_LAB_SYNC_DIAG") == "1")
            Install("host_sync_diag", InstallHostSyncDiag);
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
            Patch(AccessTools.Method(mod, "FinishCoin"), "CoinCommitBefore", "CoinCommit");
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

    public static void CoinCommitBefore(object __0, out bool __state)
    {
        __state = false;
        try { __state = __0 != null && (byte)PickupField(__0, "phase") == 1; }
        catch (Exception e) { if (active != null) active.Warn("pickup_commit", e); }
    }

    public static void CoinCommit(object __0, ulong __2, bool __state, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || !__state || __0 == null) return;
        try
        {
            if ((byte)PickupField(__0, "phase") == 3)
                p.Add("pickup_commit", "{\"domain\":\"coin\",\"netId\":" + Num((uint)PickupField(__0, "coinId"))
                    + ",\"slot\":" + Num((byte)PickupField(__0, "collectorSlot"))
                    + ",\"commitSeq\":" + __2.ToString(CultureInfo.InvariantCulture) + "}");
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

    void InstallHostSyncDiag()
    {
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        Type drv = AccessTools.TypeByName("EtgLabDriver");
        if (drv != null)
        {
            MethodInfo emitEv = AccessTools.Method(drv, "EmitEvent", new[] { typeof(string), typeof(string) });
            if (emitEv != null) Patch(emitEv, "HostDiagDriverEvent", null);
        }
        MethodInfo rem = AccessTools.Method(t, "RememberFiredShot", new[] { typeof(Gun), typeof(ProjectileModule) });
        if (rem != null) Patch(rem, null, "HostDiagRememberShot");
        hShadowDraws = AccessTools.Method(t, "ShadowDrawsPlayerShot", new[] { typeof(PlayerController), typeof(Projectile) });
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
            Type plug = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            object inst = plug != null ? AccessTools.Property(plug, "Instance").GetValue(null, null) : null;
            if (inst != null && p.hShadowDraws != null && pc != null && lp != null)
            {
                bool draws = (bool)p.hShadowDraws.Invoke(inst, new object[] { pc, lp });
                if (!draws) p.hRemRelay++;
            }
        }
        catch { }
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
    FieldInfo[] itemCounterFields;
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
            int hoverCount = hoverDelta > 0 ? (int)hoverDelta : UnityEngine.Object.FindObjectsOfType<HoveringGunController>().Length;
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

    long ReadModLong(FieldInfo fi)
    {
        if (syncModInst == null || fi == null) return 0;
        object inst = Read(syncModInst, null);
        if (inst == null) return 0;
        object v = fi.GetValue(inst);
        if (v is long) return (long)v;
        if (v is uint) return (long)(uint)v;
        if (v is int) return (long)(int)v;
        return 0;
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
            if (itemCounterFields != null && itemCounterBase != null)
            {
                for (int i = 0; i < itemCounterFields.Length; i++)
                    itemCounterBase[i] = ReadModLong(itemCounterFields[i]);
            }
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
            if (itemCounterFields != null && itemCounterBase != null)
            {
                for (int i = 0; i < ItemCounterNames.Length; i++)
                {
                    long delta = ReadModLong(itemCounterFields[i]) - itemCounterBase[i];
                    sb.Append(",\"").Append(ItemCounterNames[i]).Append("\":").Append(Num(delta));
                }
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
        syncModInst = Member(t, "Instance");
        itemCounterFields = new FieldInfo[ItemCounterNames.Length];
        itemCounterBase = new long[ItemCounterNames.Length];
        for (int i = 0; i < ItemCounterNames.Length; i++)
            itemCounterFields[i] = t.GetField(ItemCounterNames[i], BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo envAck = AccessTools.Method(t, "SendEnvironmentAck");
        if (envAck != null) Patch(envAck, null, "HostEnvAckPost");
        MethodInfo blankAck = AccessTools.Method(t, "SendBlankAck");
        if (blankAck != null) Patch(blankAck, null, "HostBlankAckPost");
        MethodInfo bhUplink = AccessTools.Method(t, "HandleBlackHoleUplink");
        if (bhUplink != null) Patch(bhUplink, null, "HostBlackHolePost");
        MethodInfo hostShots = t.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "HandlePlayerShots" && m.GetParameters().Length == 2);
        if (hostShots != null) Patch(hostShots, null, "HostShotPost");
        Type drv = AccessTools.TypeByName("EtgLabDriver");
        MethodInfo emitEv = drv == null ? null : AccessTools.Method(drv, "EmitEvent", new[] { typeof(string), typeof(string) });
        if (emitEv == null) throw new MissingMethodException("EtgLabDriver.EmitEvent");
        Patch(emitEv, "SyncDriverEvent", null);
        syncReady = true;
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

    void InstallClientSync()
    {
        if (!synMode && !itemMode)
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
        }
        Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (t == null) throw new TypeLoadException("EtgMultiplayerPlugin");
        syncModInst = Member(t, "Instance");
        syncHoverProxy = t.GetField("companionHoverProxyCreated", BindingFlags.NonPublic | BindingFlags.Instance);
        if (itemMode)
        {
            itemCounterFields = new FieldInfo[ItemCounterNames.Length];
            itemCounterBase = new long[ItemCounterNames.Length];
            for (int i = 0; i < ItemCounterNames.Length; i++)
                itemCounterFields[i] = t.GetField(ItemCounterNames[i], BindingFlags.NonPublic | BindingFlags.Instance);
        }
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
        Type drv = AccessTools.TypeByName("EtgLabDriver");
        MethodInfo emitEv = drv == null ? null : AccessTools.Method(drv, "EmitEvent", new[] { typeof(string), typeof(string) });
        if ((synMode || itemMode) && emitEv == null) throw new MissingMethodException("EtgLabDriver.EmitEvent");
        if (emitEv != null) Patch(emitEv, "SyncDriverEvent", null);
        MethodInfo gunAtk = AccessTools.Method(typeof(Gun), "Attack", new[] { typeof(ProjectileData), typeof(GameObject) });
        if (gunAtk != null) Patch(gunAtk, null, "SyncGunAttack");
        syncReady = true;
        Add("client_sync_capability", "{\"version\":1,\"shadow\":true,\"shot77\":true,\"mesh79\":true}");
    }

    public static void SyncDriverEvent(string __0, string __1)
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
        if (__0 == "case_begin")
        {
            p.syncCounts.Clear();
            p.syncSeen.Clear();
            p.diagCaseId = ParseJsonInt(__1, "\"pickupObjectId\":");
            p.diagEmitted = p.diagCapped = p.diagDriveCalls = p.diagDriveWrongGun = p.diagDriveFireBits = 0;
            p.diagAfterNull = p.diagAfterSame = p.diagAfterForeign = p.diagShot77Other = p.diagShot77Filtered = 0;
            p.diagAttackSuccess = p.diagAttackCooldown = p.diagAttackOther = 0;
            p.diagObservedGuns.Clear();
            p.diagShot77Ids.Clear();
        }
        else if (__0 == "case_end" && p.diagCaseId >= 0)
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
            p.diagCaseId = -1;
        }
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

    void SyncEmit(int gun, string route, long entity, int visual)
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
        if (!syncReady || (!syncIds.Contains(gun) && !(diagCaseId == 545 && gun == 544 && route == "shadow_projectile")) || entity == 0 || visual == 0) return;
        int n;
        syncCounts.TryGetValue(gun, out n);
        if (n >= 16) { if (diagCaseId == gun) diagCapped++; return; }
        if (!syncSeen.Add(Num(gun) + ":" + route + ":" + Num(entity))) return;
        syncCounts[gun] = n + 1;
        if (diagCaseId == gun) diagEmitted++;
        Add("client_sync_witness", "{\"version\":1,\"remoteSlot\":0,\"caseId\":" + Quote("gun_" + Num(gun))
            + ",\"pickupObjectId\":" + Num(gun) + ",\"route\":" + Quote(route)
            + ",\"entityId\":" + Num(entity) + ",\"visualId\":" + Num(visual) + "}");
    }

    public struct SyncState { internal bool valid, beam; internal Projectile previous; internal int id; }
    public static void SyncBefore(int __0, object __1, Gun __2, ushort __6, byte __8, out SyncState __state)
    {
        __state = default(SyncState);
        var p = active;
        if (p == null || !p.syncReady || __0 != 0 || __2 == null) return;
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
                : (!p.syncIds.Contains(__2.PickupObjectId) && !(p.diagCaseId == 545 && __2.PickupObjectId == 544)))) return;
            if (__2.CurrentOwner == null
                || !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            if (p.synMode && __1 != null)
            {
                bool isSecondary = ReferenceEquals(__2, AccessTools.Field(__1.GetType(), "secondaryGun").GetValue(__1));
                if (!isSecondary && !ReferenceEquals(__2, AccessTools.Field(__1.GetType(), "activeGun").GetValue(__1))) return;
                (isSecondary ? p.synSecond : p.synPrim).Add(__2.PickupObjectId);
            }
            __state.id = __2.PickupObjectId;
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
        if (p == null || !p.syncReady || !__runOriginal || !__state.valid || __0 != 0 || __2 == null) return;
        try
        {
            if (__2.PickupObjectId != __state.id || __2.CurrentOwner == null ||
                !(bool)p.syncShadow.Invoke(null, new object[] { __2.CurrentOwner })) return;
            var v = Read(p.syncLast, __2) as Projectile;
            if (v != null && !ReferenceEquals(v, __state.previous) && ReferenceEquals(v.Owner, __2.CurrentOwner))
                p.SyncEmit(__state.id, "shadow_projectile", v.GetInstanceID(), v.GetInstanceID());
            else if (__state.id == p.diagCaseId)
            {
                if (v == null) p.diagAfterNull++;
                else if (ReferenceEquals(v, __state.previous)) p.diagAfterSame++;
                else if (!ReferenceEquals(v.Owner, __2.CurrentOwner)) p.diagAfterForeign++;
            }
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
            var f = p.sf.GetValue(__1);
            int mapped = f != null ? p.SyncGun(__instance, (ushort)p.st.GetValue(f)) : -1;
            if (p.diagCaseId >= 0 && mapped >= 0 && p.diagShot77Ids.Count < 8) p.diagShot77Ids.Add(mapped);
            if ((bool)p.ss.GetValue(__1) || (bool)p.sn.GetValue(__1) ||
                !(bool)p.sp.GetValue(__1) || !(bool)p.sa.GetValue(__1))
            {
                if (p.diagCaseId >= 0 && mapped == p.diagCaseId) p.diagShot77Filtered++;
                return;
            }
            if (f == null || (int)p.so.GetValue(f) != 0) return;
            uint id = (uint)p.si.GetValue(f);
            if (id == 0 || __0 != (ulong)id ||
                !(bool)p.syncCurrent.Invoke(__instance, new object[] { __0, __1 })) return;
            var v = p.sv.GetValue(__1) as tk2dSprite;
            if (v == null || v.renderer == null || !v.renderer.enabled || !v.gameObject.activeInHierarchy)
            {
                if (p.diagCaseId >= 0 && mapped == p.diagCaseId) p.diagShot77Filtered++;
                return;
            }
            if (p.diagCaseId >= 0 && mapped != p.diagCaseId) p.diagShot77Other++;
            p.SyncEmit(mapped, "shot77", id, v.GetInstanceID());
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
