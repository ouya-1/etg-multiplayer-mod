using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Brave.BulletScript;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RuntimeDiffProbe
{
    // Packet counts refer to inner product packets, not UDP datagrams.
    // No writes, JSON, delegates or per-frame lists on the frame collection path.
    const int PoFrames = 120 + 3000;
    struct PoFrame
    {
        internal int frame, gc0, gc1, gc2, live, pending, prepared, native, drawable, colliding;
        internal int born, removed, packets30, bytes30, packets31, bytes31, udpPendingBytes;
        internal int goopCells, vfxQueue, vfxPending, transportRecovery;
        internal long elapsed, heap, flushTicks, removeTicks;
    }

    struct PoMark
    {
        internal int stage, frame, total, owner, bank;
        internal uint id, group;
        internal long ticks, elapsed;
        internal bool drawable;
        internal string script;
    }

    // 0..4 are the product's capture, send, receive, prepare and first-visible contract.
    // 5/6: authoritative unlink / applied tombstone; 7: one actual commit call;
    // 8: native bullet bank and source; 9: non-authoritative client retirement.
    sealed class PoSession
    {
        internal readonly PoFrame[] frames = new PoFrame[PoFrames];
        internal readonly PoMark[] marks = new PoMark[65536];
        internal readonly Dictionary<Transform, BulletScriptSource> roots = new Dictionary<Transform, BulletScriptSource>();
        internal IDictionary live, pending, prepared;
        internal IDictionary<Projectile, uint> ids;
        internal FieldInfo owner, projectile;
        internal PlayerController player;
        internal RoomHandler chamber;
        internal AIActor boss;
        internal Gun gun;
        internal int wire, count, used, commits;
        internal bool host;
        internal string lost;
        internal long last;
        internal System.Net.Sockets.UdpClient udp;
        internal ICollection vfxQueue, vfxPending, recovering;
        internal int shots, moving;
        internal Vector2 lastPosition;
        internal void Shot(Projectile shot) { if (shot != null) shots++; }
        internal PoFrame current;

        internal void Mark(int stage, uint id, uint group, int total, long elapsed, int ownerId,
            bool visible, string script, int bank)
        {
            if (used == marks.Length) { lost = "mark capacity"; return; }
            marks[used++] = new PoMark { stage = stage, frame = Time.frameCount, id = id, group = group,
                total = total, ticks = Stopwatch.GetTimestamp(), elapsed = elapsed, owner = ownerId,
                drawable = visible, script = script, bank = bank };
        }

        internal void Sample()
        {
            if (count == PoFrames || lost != null) return;
            long now = Stopwatch.GetTimestamp();
            if (last == 0) { last = now; current = new PoFrame(); return; }
            var gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused || gm.PrimaryPlayer != player || player == null
                || player.CurrentRoom != chamber || player.IsGhost || player.IsInputOverridden
                || player.healthHaver.IsDead || player.healthHaver.GetCurrentHealth() <= 0 || player.CurrentGun != gun
                || boss == null || boss.healthHaver == null || boss.healthHaver.IsDead
                || (boss.behaviorSpeculator != null && boss.behaviorSpeculator.enabled) != host
                || Application.targetFrameRate != 60 || QualitySettings.vSyncCount != 0
                || Screen.width != 1280 || Screen.height != 720)
            { lost = "life/room/AI/display changed"; return; }
            current.frame = Time.frameCount;
            current.elapsed = now - last;
            last = now;
            current.live = live.Count;
            current.pending = pending.Count;
            current.prepared = prepared.Count;
            current.udpPendingBytes = udp.Available;
            current.goopCells = DeadlyDeadlyGoopManager.allGoopPositionMap.Count;
            current.vfxQueue = vfxQueue.Count;
            current.vfxPending = vfxPending.Count;
            current.transportRecovery = recovering.Count;
            Vector2 position = player.CenterPosition;
            if (count >= 120 && (position - lastPosition).sqrMagnitude > .0001f) moving++;
            lastPosition = position;
            var shots = StaticReferenceManager.AllProjectiles;
            for (int i = 0; i < shots.Count; i++)
            {
                Projectile shot = shots[i];
                if (shot == null || !shot.gameObject.activeInHierarchy) continue;
                current.native++;
                if (PoDrawn(shot)) current.drawable++;
                if (shot.specRigidbody != null && shot.specRigidbody.enabled
                    && shot.specRigidbody.CollideWithOthers) current.colliding++;
            }
            current.gc0 = GC.CollectionCount(0);
            current.gc1 = GC.CollectionCount(1);
            current.gc2 = GC.CollectionCount(2);
            current.heap = GC.GetTotalMemory(false);
            frames[count++] = current;
            current = new PoFrame();
        }
    }

    static PoSession po;
    static bool poInstalled;
    partial void InstallPerfOutlineProbe(string labScenario)
    {
        if (labScenario != "old_king_perf" && labScenario != "highlight") return;
        Install("perf_outline", delegate {
            Type plugin = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            if (plugin == null) throw new TypeLoadException("EtgMultiplayerPlugin");
            if (labScenario == "old_king_perf")
            {
                Patch(AccessTools.Method(plugin, "LateUpdate"), null, "PoLate");
                Patch(AccessTools.Method(plugin, "BirthGroupTraceRecord"), "PoTrace", null);
                if (role == "host")
                {
                    Patch(AccessTools.Method(plugin, "FlushBirthGroupBatch"), "PoStartClock", "PoFlush");
                    Patch(AccessTools.Method(plugin, "RemoveHostProjectile"), "PoStartClock", "PoRemoveTime");
                    Patch(AccessTools.Method(plugin, "UnlinkHostProjectile"), null, "PoUnlinked");
                    Patch(AccessTools.Method(plugin, "BroadcastProjectilePacket"), null, "PoBroadcast");
                    Patch(AccessTools.Method(typeof(BulletScriptSource), "Update"), "PoSource", null);
                    Patch(AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler"), null, "PoSpawned");
                }
                else
                {
                    Patch(AccessTools.Method(plugin, "CommitBirthGroupMembers"), "PoGroupBegin", "PoGroupEnd");
                    Patch(AccessTools.Method(plugin, "DestroyRemoteProjectile"), "PoStartClock", "PoDestroyed");
                    Patch(AccessTools.Method(plugin, "HandleProjectileSnapshot"), "PoPacket", null);
                    Patch(AccessTools.Method(plugin, "HandleProjectileRemove"), "PoPacket", null);
                }
            }
            else
            {
                MethodInfo flash = AccessTools.Method(typeof(HealthHaver), "FlashOnHit",
                    new Type[] { typeof(DamageCategory), typeof(PixelCollider) });
                Patch(AccessTools.EnumeratorMoveNext(flash), null, "PoFlashStep");
                Patch(flash, null, "PoFlashCreated");
            }
            poInstalled = true;
            Add("po_ready", "{\"scenario\":" + Quote(labScenario) + "}");
        });
    }

    static bool PoDrawn(Projectile p)
    {
        return p != null && p.sprite != null && p.sprite.spriteId >= 0 && p.sprite.renderer != null
            && p.sprite.renderer.enabled && p.sprite.gameObject.activeInHierarchy;
    }

    static object PoRequired(object obj, string name)
    {
        object value = Read(Member(obj.GetType(), name), obj);
        if (value == null) throw new MissingMemberException(obj.GetType().FullName, name);
        return value;
    }

    internal static Func<int> PoBegin(AIActor boss, int wire)
    {
        if (!poInstalled || po != null) throw new InvalidOperationException("No unique perf probe");
        Type plugin = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        object mod = Read(PluginInstance(plugin), null);
        object state = PoRequired(mod, "projectilesState");
        bool host = active.role == "host";
        var live = (IDictionary)PoRequired(state, host ? "hostProjectiles" : "remoteProjectiles");
        Type entry = live.GetType().GetGenericArguments()[1];
        var player = GameManager.Instance.PrimaryPlayer;
        var udp = PoRequired(mod, "udpTransport");
        var session = new PoSession {
            host = host, wire = wire, boss = boss, player = player, chamber = player.CurrentRoom,
            gun = player.CurrentGun, live = live, pending = (IDictionary)PoRequired(state, "pendingProjectiles"),
            prepared = (IDictionary)PoRequired(state, "preparedProjectiles"),
            ids = (IDictionary<Projectile, uint>)PoRequired(state, "hostProjectileIds"),
            owner = entry.GetField("owner", InstanceFields), projectile = entry.GetField("projectile", InstanceFields),
            udp = (System.Net.Sockets.UdpClient)PoRequired(udp, "client"),
            vfxQueue = (ICollection)PoRequired(mod, "enemyVfxQueue"),
            vfxPending = (ICollection)PoRequired(mod, "enemyVfxPending"),
            recovering = (ICollection)PoRequired(mod, "pendingTransportRecovery")
        };
        if (session.owner == null || session.projectile == null) throw new MissingMemberException("NetworkProjectile");
        session.gun.PostProcessProjectile += session.Shot;
        po = session;
        return delegate { return session.lost != null ? -1 : session.count; };
    }

    static void PoLate()
    {
        if (po == null) return;
        try { po.Sample(); }
        catch (Exception e) { po.lost = e.Message; }
    }

    static void PoSource(BulletScriptSource __instance)
    {
        if (po == null || __instance.RootBullet == null || __instance.RootBullet.RootTransform == null) return;
        po.roots[__instance.RootBullet.RootTransform] = __instance;
    }

    static void PoSpawned(AIBulletBank __instance, Bullet bullet)
    {
        if (po == null || po.boss == null || __instance == null || bullet == null
            || bullet.Projectile == null || bullet.RootTransform == null) return;
        BulletScriptSource source;
        uint id;
        if (!po.ids.TryGetValue(bullet.Projectile, out id)) return;
        if (!po.roots.TryGetValue(bullet.RootTransform, out source))
            source = bullet.RootTransform.GetComponent<BulletScriptSource>();
        if (source == null || source.RootBullet == null || source.BulletManager != __instance
            || source.RootBullet.RootTransform != bullet.RootTransform) return;
        int owner = __instance.aiActor == po.boss || __instance == po.boss.bulletBank ? po.wire : -1;
        po.Mark(8, id, 0, source.RootBullet.Tick, 0, owner, false,
            source.RootBullet.GetType().Name, __instance.GetInstanceID());
    }

    static void PoTrace(byte __0, uint __1, uint __2, int __4)
    {
        if (po == null) return;
        int owner = -1;
        bool drawn = false;
        if (__0 == 1 || __0 == 4)
        {
            object entry = po.live[__1];
            if (entry == null) { po.lost = "missing live trace entry"; return; }
            owner = (int)po.owner.GetValue(entry);
            drawn = PoDrawn((Projectile)po.projectile.GetValue(entry));
            po.current.born++;
            if (__0 == 4) po.commits++;
        }
        po.Mark(__0, __1, __2, __4, 0, owner, drawn, null, 0);
    }

    struct PoCommitClock { internal long start; internal int before; }
    static void PoGroupBegin(out PoCommitClock __state)
    {
        __state = new PoCommitClock { start = Stopwatch.GetTimestamp(), before = po == null ? 0 : po.commits };
    }
    static void PoGroupEnd(uint __0, PoCommitClock __state)
    {
        if (po == null || po.commits == __state.before) return;
        po.Mark(7, 0, __0, po.commits - __state.before, Stopwatch.GetTimestamp() - __state.start,
            -1, false, null, 0);
    }
    static void PoStartClock(out long __state) { __state = Stopwatch.GetTimestamp(); }
    static void PoFlush(long __state)
    {
        if (po != null) po.current.flushTicks += Stopwatch.GetTimestamp() - __state;
    }
    static void PoRemoveTime(long __state)
    {
        if (po != null) po.current.removeTicks += Stopwatch.GetTimestamp() - __state;
    }
    static void PoUnlinked(uint __0)
    {
        if (po == null) return;
        po.current.removed++;
        po.Mark(5, __0, 0, 0, 0, -1, false, null, 0);
    }
    static void PoDestroyed(uint __0, bool __1, long __state)
    {
        if (po == null) return;
        po.current.removeTicks += Stopwatch.GetTimestamp() - __state;
        if (__1) po.current.removed++;
        bool remains = po.live.Contains(__0) || po.pending.Contains(__0) || po.prepared.Contains(__0);
        po.Mark(__1 ? 6 : 9, __0, 0, 0, 0, -1, remains, null, 0);
    }
    static void PoBroadcast(byte[] __0, bool __result)
    {
        if (po == null) return;
        if (!__result) po.lost = "projectile broadcast failed";
        PoPacket(__0);
    }
    static void PoPacket(byte[] __0)
    {
        if (po == null || __0 == null || __0.Length < 5) return;
        if (__0[4] == 0x30) { po.current.packets30++; po.current.bytes30 += __0.Length; }
        if (__0[4] == 0x31) { po.current.packets31++; po.current.bytes31 += __0.Length; }
    }

    internal static string PoEnd()
    {
        PoSession s = po;
        po = null;
        if (s.gun != null) s.gun.PostProcessProjectile -= s.Shot;
        var b = new StringBuilder(1024 * 1024);
        b.Append("{\"frequency\":").Append(Stopwatch.Frequency).Append(",\"lost\":").Append(Quote(s.lost));
        b.Append(",\"shots\":").Append(s.shots).Append(",\"movingFrames\":").Append(s.moving);
        b.Append(",\"columns\":\"frame elapsed gc0 gc1 gc2 heap live pending prepared native drawable colliding born removed packets30 bytes30 packets31 bytes31 flushTicks removeTicks udpPendingBytes goopCells vfxQueue vfxPending transportRecovery\",\"frames\":[");
        for (int i = 0; i < s.count; i++)
        {
            PoFrame f = s.frames[i];
            if (i != 0) b.Append(',');
            b.Append('[').Append(f.frame).Append(',').Append(f.elapsed).Append(',').Append(f.gc0).Append(',')
                .Append(f.gc1).Append(',').Append(f.gc2).Append(',').Append(f.heap).Append(',').Append(f.live)
                .Append(',').Append(f.pending).Append(',').Append(f.prepared).Append(',').Append(f.native)
                .Append(',').Append(f.drawable).Append(',').Append(f.colliding).Append(',').Append(f.born)
                .Append(',').Append(f.removed).Append(',').Append(f.packets30).Append(',').Append(f.bytes30)
                .Append(',').Append(f.packets31).Append(',').Append(f.bytes31).Append(',').Append(f.flushTicks)
                .Append(',').Append(f.removeTicks).Append(',').Append(f.udpPendingBytes)
                .Append(',').Append(f.goopCells).Append(',').Append(f.vfxQueue)
                .Append(',').Append(f.vfxPending).Append(',').Append(f.transportRecovery).Append(']');
        }
        b.Append("],\"marks\":[");
        for (int i = 0; i < s.used; i++)
        {
            PoMark m = s.marks[i];
            if (i != 0) b.Append(',');
            b.Append('[').Append(m.stage).Append(',').Append(m.frame).Append(',').Append(m.id).Append(',')
                .Append(m.group).Append(',').Append(m.total).Append(',').Append(m.ticks).Append(',')
                .Append(m.elapsed).Append(',').Append(m.owner).Append(',').Append(Yes(m.drawable))
                .Append(',').Append(Quote(m.script)).Append(',').Append(m.bank).Append(']');
        }
        return b.Append("]}").ToString();
    }

    // OverrideColorOverridden is shared with non-hit effects. Observe the local
    // native iterator itself: creating it isn't a flash until MoveNext yields.
    static HealthHaver poFlashOwner;
    static IEnumerator poFlashRoutine;
    static bool poFlashActive;

    static void PoFlashCreated(HealthHaver __instance, IEnumerator __result)
    {
        var player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null || player.healthHaver != __instance) return;
        poFlashOwner = __instance;
        poFlashRoutine = __result;
        poFlashActive = false;
    }

    static void PoFlashStep(object __instance, bool __result)
    {
        if (!ReferenceEquals(poFlashRoutine, __instance)) return;
        poFlashActive = __result;
        if (!__result) poFlashRoutine = null;
    }

    internal static bool PoFlashing(HealthHaver health)
    {
        return poFlashActive && poFlashOwner == health;
    }

    static string PoColor(Color c)
    {
        return String.Format(CultureInfo.InvariantCulture, "[{0:R},{1:R},{2:R},{3:R}]", c.r, c.g, c.b, c.a);
    }

    // Read the actual direct child and sharedMaterial: renderer.material itself
    // would instantiate a new material, invalidating the ownership test.
    static string PoOutline(tk2dBaseSprite body, int slot)
    {
        if (body == null || body.renderer == null || body.Collection == null) return "null";
        int children = 0;
        tk2dBaseSprite edge = null;
        for (int i = 0; i < body.transform.childCount; i++)
        {
            var child = body.transform.GetChild(i).GetComponent<tk2dBaseSprite>();
            if (child == null || !child.IsBraveOutlineSprite || !child.IsOutlineSprite) continue;
            children++;
            edge = child;
        }
        Renderer r = edge == null ? null : edge.renderer;
        Material mat = r == null ? null : r.sharedMaterial;
        return "{\"slot\":" + slot + ",\"body\":" + body.GetInstanceID()
            + ",\"bodyVisible\":" + Yes(body.renderer.enabled && body.gameObject.activeInHierarchy)
            + ",\"atlas\":" + body.Collection.GetInstanceID() + ",\"sprite\":" + body.spriteId
            + ",\"children\":" + children + ",\"edge\":" + (edge == null ? 0 : edge.GetInstanceID())
            + ",\"edgeVisible\":" + Yes(r != null && r.enabled && r.gameObject.activeInHierarchy)
            + ",\"material\":" + (mat == null ? 0 : mat.GetInstanceID())
            + ",\"shader\":" + Quote(mat == null || mat.shader == null ? null : mat.shader.name)
            + ",\"linked\":" + Yes(edge != null && edge.Collection == body.Collection && edge.spriteId == body.spriteId)
            + ",\"rgba\":" + (mat == null || !mat.HasProperty("_OverrideColor")
                ? "null" : PoColor(mat.GetColor("_OverrideColor"))) + "}";
    }

    internal static string PoHighlight(string stage, string saved)
    {
        if (!poInstalled) throw new InvalidOperationException("Highlight probe unavailable");
        Type plugin = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        object mod = Read(PluginInstance(plugin), null);
        var p = GameManager.Instance.PrimaryPlayer;
        int slot = active.role == "host" ? 0 : (byte)PoRequired(mod, "mySlot");
        int other = 1 - slot;
        var ghost = ((IDictionary)PoRequired(mod, "ghosts"))[other] as GameObject;
        object peer = ((IDictionary)PoRequired(mod, "remotePlayers"))[other];
        if (peer == null || ghost == null || Convert.ToInt32(PoRequired(peer, "assignedSlot")) != other)
            throw new InvalidOperationException("Missing bound peer");
        var remote = (tk2dBaseSprite)AccessTools.Method(plugin, "BodySpriteFor").Invoke(mod, new object[] { other, ghost });
        var lives = (IDictionary)PoRequired(mod, "coopLives");
        var b = new StringBuilder("{\"stage\":").Append(Quote(stage)).Append(",\"saved\":").Append(Quote(saved))
            .Append(",\"self\":").Append(Yes((bool)PoRequired(PoRequired(mod, "cfgHighlightSelf"), "Value")))
            .Append(",\"team\":").Append(Yes((bool)PoRequired(PoRequired(mod, "cfgHighlightTeammates"), "Value")))
            .Append(",\"native\":").Append(PoColor(p.outlineColor))
            .Append(",\"flash\":").Append(Yes(PoFlashing(p.healthHaver)))
            .Append(",\"overrideColor\":").Append(Yes(p.OverrideColorOverridden))
            .Append(",\"alternate\":").Append(Yes(p.IsUsingAlternateCostume))
            .Append(",\"stealth\":").Append(Yes(p.IsStealthed))
            .Append(",\"remoteStealth\":").Append(Yes((bool)PoRequired(peer, "remoteStealthed")))
            .Append(",\"remoteHidden\":").Append(Yes((bool)PoRequired(peer, "remoteBodyHidden")))
            .Append(",\"localDown\":").Append(Yes((bool)PoRequired(mod, "localDowned")))
            .Append(",\"hostDown\":").Append(Yes((bool)PoRequired(lives[0], "downed")))
            .Append(",\"deaths\":").Append(PoRequired(lives[0], "deaths"))
            .Append(",\"revived\":").Append(PoRequired(lives[0], "revivedDeaths"))
            .Append(",\"local\":").Append(PoOutline(p.sprite, slot))
            .Append(",\"remote\":").Append(PoOutline(remote, other));
        if (stage == "both_on" || stage == "warm")
        {
            b.Append(",\"outlineFrames\":").Append(PoRequired(mod, "outlineFrames"))
                .Append(",\"coldFrames\":").Append(PoRequired(mod, "outlineColdFrames"))
                .Append(",\"warmMs\":[");
            float[] sample = (float[])PoRequired(mod, "outlineCpuMs");
            int count = (int)PoRequired(mod, "outlineCpuCount");
            int head = (int)PoRequired(mod, "outlineCpuCursor");
            for (int i = 0; i < count; i++)
            {
                if (i != 0) b.Append(',');
                b.Append(sample[(head - count + i + sample.Length) % sample.Length].ToString("R", CultureInfo.InvariantCulture));
            }
            b.Append(']');
        }
        return b.Append('}').ToString();
    }
}
