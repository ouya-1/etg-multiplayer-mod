using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public sealed partial class RuntimeDiffProbe
{
    MemberInfo cvPlugin;
    MethodInfo cvMap, cvEnvironmentId;

    partial void InstallChestVolleyProbe(string labScenario)
    {
        if (labScenario == "volley") Install("volley", delegate {
            Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            cvPlugin = PluginInstance(mod);
            cvMap = SyncMethod(mod, "FromWireGunId", typeof(ushort), false, typeof(int));
            // Observe each setter invocation, not a before/after LastProjectile snapshot.
            Patch(AccessTools.PropertySetter(typeof(Gun), "LastProjectile"), null, "CvGenerated");
            Patch(AccessTools.Method(mod, "TickTeammateShot"), null, "CvRelay");
            Patch(AccessTools.Method(mod, "ForgetLocalPlayerShot"), "CvBeforeForget", null);
            StartCoroutine(CvPoll());
            cvReady = true;
            Add("volley_probe_ready", "{\"ok\":true,\"setter\":true,\"shadow\":true,\"shot77\":true}");
        });
        if (labScenario == "chest_key_sweep") Install("chest_visual", delegate {
            Type mod = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            Type driver = AccessTools.TypeByName("EtgLabDriver");
            cvPlugin = PluginInstance(mod);
            cvEnvironmentId = SyncMethod(mod, "EnvironmentId", typeof(int), true, typeof(byte), typeof(Component));
            Patch(cvEnvironmentId, null, "CvChestIdentity");
            Patch(AccessTools.Method(driver, "EmitEvent"), null, "CvBoundary");
            Patch(AccessTools.Method(driver, "NpcBarrier"), null, "CvExtendBarrier");
            Patch(AccessTools.Method(AccessTools.TypeByName("EtgMultiplayer.CompatChestReconnectApplier"),
                "ApplySilentTerminalState"), null, "CvReconnected");
            Patch(AccessTools.Method(typeof(RuntimeDiffProbe), "NpcPacket"), "CvWoodPacket", null);
            Add("chest_visual_ready", "{\"ok\":true,\"reconnectHook\":true}");
        });
    }

    static string CvReal(float n)
    {
        return Single.IsNaN(n) || Single.IsInfinity(n) ? "null" : n.ToString("R", CultureInfo.InvariantCulture);
    }

    sealed class CvShot
    {
        internal string route;
        internal Projectile projectile;
        internal tk2dBaseSprite sprite;
        internal uint wire;
        internal int id, born, first = -1, retired = -1, samples, rendererId, gunId, ownerSlot;
        internal bool suppressed, live, visible, haveDirection;
        internal Vector2 direction, origin, firstPosition, motion;
        internal bool substitute;
    }

    bool cvReady, cvLocal;
    int cvSlot, cvFrames;
    string cvFields;
    Gun cvGun;
    PlayerController cvOwner;
    readonly List<CvShot> cvShots = new List<CvShot>();

    internal static bool CvArm(string fields, int slot, bool local, Gun gun, int gunId)
    {
        var p = active;
        if (p == null || !p.cvReady || p.cvFields != null) return false;
        object mod = Read(p.cvPlugin, null);
        if (!local)
        {
            object rig = ((IDictionary)GateField(mod, "shadowPeers"))[slot];
            if (rig == null) return false;
            p.cvOwner = GateField(rig, "pc") as PlayerController;
            gun = GateField(rig, "activeGun") as Gun;
        }
        else p.cvOwner = GameManager.Instance.PrimaryPlayer;
        if (gun == null || gun.PickupObjectId != gunId || p.cvOwner == null || gun.CurrentOwner != p.cvOwner)
            return false;
        // No existing relay rows or shadow objects can be adopted into this trigger.
        foreach (DictionaryEntry pair in (IDictionary)GateField(mod, "teammateShots"))
            if ((int)((ulong)pair.Key >> 32) == slot) return false;
        foreach (Projectile shot in (IEnumerable)GateField(mod, "shadowProjectiles"))
            if (shot != null && shot.Owner == p.cvOwner && shot.gameObject.activeInHierarchy) return false;
        if (local && ((IDictionary)GateField(mod, "localPlayerShots")).Count != 0) return false;
        p.cvGun = gun;
        p.cvLocal = local;
        p.cvSlot = slot;
        p.cvFrames = 0;
        p.cvShots.Clear();
        p.cvFields = fields;
        // Observe the same per-projectile callback as the driver's birth counter.
        // LastProjectile's setter alone can miss the whole discharge on Mono.
        if (local) gun.PostProcessProjectile += p.CvBirth;
        p.Add("volley_armed", fields + ",\"local\":" + Yes(local) + ",\"gunObject\":" + Num(gun.GetInstanceID()) + "}");
        return true;
    }

    static void CvGenerated(Gun __instance, Projectile __0, bool __runOriginal)
    {
        var p = active;
        if (p == null || p.cvFields == null || !__runOriginal || __instance != p.cvGun) return;
        p.CvBirth(__0);
    }

    void CvBirth(Projectile projectile)
    {
        if (projectile == null) return;
        try { CvNative(projectile); } // Both hooks may see the same live object.
        catch (Exception e) { Warn("volley_birth", e); }
    }

    void CvNative(Projectile projectile)
    {
        foreach (var seen in cvShots)
            if (ReferenceEquals(seen.projectile, projectile) && seen.retired < 0) return;
        var shot = new CvShot { route = cvLocal ? "native" : "shadow", projectile = projectile,
            id = projectile.GetInstanceID(), born = Time.frameCount, gunId = cvGun.PickupObjectId,
            ownerSlot = projectile.Owner == cvOwner ? cvSlot : -1, origin = projectile.transform.position,
            suppressed = !cvLocal && !projectile.enabled && !Visible(projectile.sprite == null ? null : projectile.sprite.renderer) };
        cvShots.Add(shot);
    }

    static void CvBeforeForget(Projectile __0)
    {
        var p = active;
        if (p == null || p.cvFields == null || !p.cvLocal || ReferenceEquals(__0, null)) return;
        try
        {
            foreach (CvShot s in p.cvShots)
                if (ReferenceEquals(s.projectile, __0) && s.retired < 0)
                    CvLocalWire(s, (IDictionary)GateField(Read(p.cvPlugin, null), "localPlayerShots"));
        }
        catch (Exception e) { p.Warn("volley_wire", e); }
    }

    static void CvLocalWire(CvShot s, IDictionary local)
    {
        object row = local[s.projectile];
        if (row != null) s.wire = (uint)GateField(GateField(row, "frame"), "id");
    }

    static void CvRelay(object __instance, ulong __0, object __1, bool __runOriginal)
    {
        var p = active;
        if (p == null || !__runOriginal || p.cvFields == null || p.cvLocal || (int)(__0 >> 32) != p.cvSlot) return;
        try
        {
            var table = (IDictionary)GateField(__instance, "teammateShots");
            if (ReferenceEquals(table[__0], __1)) p.CvWire(__instance, __0, __1);
        }
        catch (Exception e) { p.Warn("volley_relay", e); }
    }

    void CvWire(object mod, ulong keyId, object row)
    {
        object f = GateField(row, "frame");
        uint wire = (uint)GateField(f, "id");
        int slot = (int)GateField(f, "owner");
        if (wire == 0 || wire != (uint)keyId || slot != cvSlot)
            throw new InvalidOperationException("Unbound volley relay");
        CvShot shot = null;
        foreach (var s in cvShots)
            if (s.route == "shot77" && s.wire == wire && s.retired < 0) { shot = s; break; }
        if (shot == null)
        {
            int template = (ushort)GateField(f, "template");
            shot = new CvShot { route = "shot77", wire = wire, born = Time.frameCount, ownerSlot = slot,
                gunId = (ushort)cvMap.Invoke(mod, new object[] { template }), origin = (Vector3)GateField(f, "position") };
            cvShots.Add(shot);
        }
        shot.substitute |= (bool)GateField(row, "shell") || (bool)GateField(row, "neutralVisual");
        var sprite = GateField(row, "visual") as tk2dBaseSprite;
        if (sprite != null)
        {
            if (shot.id != 0 && shot.id != sprite.GetInstanceID())
                throw new InvalidOperationException("Relay changed live sprite");
            shot.id = sprite.GetInstanceID();
            shot.sprite = sprite;
        }
        CvDirection(shot, (Vector2)GateField(f, "velocity"));
    }

    static void CvDirection(CvShot shot, Vector2 velocity)
    {
        if (shot.haveDirection || !(velocity.sqrMagnitude > .0001f)) return;
        shot.direction = velocity.normalized;
        shot.haveDirection = true;
    }

    IEnumerator CvPoll()
    {
        while (running)
        {
            yield return null;
            if (cvFields == null || !cvReady) continue;
            try { CvSample(); }
            catch (Exception e) { cvReady = false; Warn("volley_sample", e); }
        }
    }

    void CvSample()
    {
        object mod = Read(cvPlugin, null);
        var remote = (IDictionary)GateField(mod, "teammateShots");
        var local = (IDictionary)GateField(mod, "localPlayerShots");
        if (!cvLocal)
        {
            // Secondary census includes every active replica, even if no shot was
            // visible, or a shadow was also drawn for an authoritative wire row.
            foreach (DictionaryEntry pair in remote)
                if ((int)((ulong)pair.Key >> 32) == cvSlot) CvWire(mod, (ulong)pair.Key, pair.Value);
            foreach (Projectile proj in (IEnumerable)GateField(mod, "shadowProjectiles"))
                if (proj != null && proj.Owner == cvOwner && proj.PossibleSourceGun == cvGun
                    && proj.gameObject.activeInHierarchy) CvNative(proj);
        }
        cvFrames++;
        foreach (CvShot s in cvShots)
        {
            if (s.retired >= 0) continue;
            bool relay = s.route == "shot77";
            var proj = s.projectile;
            if (relay)
                s.live = remote.Contains(((ulong)(uint)cvSlot << 32) | s.wire);
            else
            {
                bool present = proj != null && proj.gameObject.activeInHierarchy;
                if (cvLocal) CvLocalWire(s, local);
                s.live = present || (cvLocal && local.Contains(proj));
                if (present)
                {
                    if (proj.Owner == cvOwner) s.ownerSlot = cvSlot;
                    if (proj.PossibleSourceGun != null) s.gunId = proj.PossibleSourceGun.PickupObjectId;
                    s.sprite = proj.sprite;
                    if (proj.specRigidbody != null) CvDirection(s, proj.specRigidbody.Velocity);
                    CvDirection(s, proj.Direction);
                    if (!cvLocal && s.samples == 0 && !proj.enabled && !Visible(s.sprite == null ? null : s.sprite.renderer))
                        s.suppressed = true;
                }
            }
            Renderer r = s.sprite == null ? null : s.sprite.renderer;
            s.visible = Visible(r) && s.sprite.spriteId >= 0 && s.sprite.Collection != null;
            if (s.visible && s.live)
            {
                // Cross-check transmitted or simulated velocity against actual renderer travel.
                Vector2 position = r.transform.position;
                if (s.first < 0) { s.first = Time.frameCount; s.firstPosition = position; }
                else if (s.motion == Vector2.zero && (position - s.firstPosition).sqrMagnitude >= .0025f)
                    s.motion = (position - s.firstPosition).normalized;
                s.samples++;
                s.rendererId = r.GetInstanceID();
                s.suppressed = false;
            }
            if (!s.live && !s.visible) s.retired = Time.frameCount;
        }
    }

    internal static void CvClose()
    {
        var p = active;
        if (p != null && p.cvLocal && p.cvGun != null) p.cvGun.PostProcessProjectile -= p.CvBirth;
        if (p == null || p.cvFields == null || !p.cvReady) throw new InvalidOperationException("Volley probe failed");
        p.CvSample();
        foreach (CvShot s in p.cvShots)
            p.Add("volley_shot", p.cvFields + ",\"source\":" + Quote(s.route)
                + ",\"ownerSlot\":" + Num(s.ownerSlot) + ",\"sourceGun\":" + Num(s.gunId)
                + ",\"objectId\":" + Num(s.id) + ",\"wireId\":" + Num(s.wire)
                + ",\"born\":" + Num(s.born) + ",\"x\":" + CvReal(s.origin.x) + ",\"y\":" + CvReal(s.origin.y)
                + ",\"dx\":" + (s.haveDirection ? CvReal(s.direction.x) : "null")
                + ",\"dy\":" + (s.haveDirection ? CvReal(s.direction.y) : "null")
                + ",\"moveX\":" + CvReal(s.motion.x) + ",\"moveY\":" + CvReal(s.motion.y)
                + ",\"substitute\":" + Yes(s.substitute)
                + ",\"rendererId\":" + Num(s.rendererId) + ",\"firstVisible\":" + Num(s.first)
                + ",\"visibleSamples\":" + Num(s.samples) + ",\"retired\":" + Num(s.retired)
                + ",\"suppressed\":" + Yes(s.suppressed) + ",\"activeAtEnd\":" + Yes(s.live)
                + ",\"visibleAtEnd\":" + Yes(s.visible) + "}");
        p.Add("volley_census", p.cvFields + ",\"count\":" + Num(p.cvShots.Count)
            + ",\"samples\":" + Num(p.cvFrames) + ",\"frameEnd\":" + Num(Time.frameCount) + "}");
        p.cvShots.Clear();
        p.cvFields = null;
        p.cvGun = null;
        p.cvOwner = null;
    }

    // The existing C fixture releases the chest after a one-second animation wait.
    // Extend only the lab iterator; never delay or invoke a game transaction/animation.
    readonly Dictionary<int, Chest> cvChests = new Dictionary<int, Chest>();
    Chest cvBox;
    int cvBoxId, cvSource, cvMajorId, cvReconnect;
    bool cvWood;
    string cvCase;
    Dungeonator.RoomHandler cvRoom;

    static void CvChestIdentity(byte __0, Component __1, int __result)
    {
        var p = active;
        if (p != null && __0 == 5 && __result > 0 && __1 is Chest)
            p.cvChests[__result] = (Chest)__1;
    }

    static void CvBoundary(string __0, string __1)
    {
        var p = active;
        if (p == null) return;
        try
        {
            if (__0 == "chest_fixture")
            {
                p.cvBoxId = ParseJsonInt(__1, "\"envId\":");
                p.cvCase = ParseJsonString(__1, "\"caseId\":");
                p.cvWood = p.cvCase == "chest_mimic_wood_case";
                p.cvBox = p.cvChests[p.cvBoxId];
                p.cvSource = p.cvBox.GetInstanceID();
                p.cvRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                var major = p.cvBox.GetComponent<MajorBreakable>();
                p.cvMajorId = major == null ? 0 : (int)p.cvEnvironmentId.Invoke(null, new object[] { (byte)2, major });
                p.cvReconnect = 0;
                if (!p.cvWood) p.CvChestFrame("fixture", null);
            }
            else if (__0 == "chest_terminal" && p.cvCase != null) p.CvChestFrame("final", null);
            else if (__0 == "case_end")
            {
                p.cvBox = null;
                p.cvCase = null;
                p.cvRoom = null;
                p.cvChests.Clear();
            }
        }
        catch (Exception e) { p.Warn("chest_visual_boundary", e); }
    }

    static void CvExtendBarrier(string __0, ref IEnumerable __result)
    {
        var p = active;
        if (p != null && p.cvCase != null && __0 == (p.cvWood ? "mimic-retired" : "chest-settled"))
            __result = p.CvObserveChest(__result);
    }

    IEnumerable CvObserveChest(IEnumerable original)
    {
        foreach (object wait in original) yield return wait;
        float start = BraveTime.ScaledTimeSinceStartup, wall = Time.realtimeSinceStartup;
        float next = start + 1f;
        // First let the authored animation settle, then span more than a full
        // native 3 s breathing interval in BOTH game time and wall time.
        while (BraveTime.ScaledTimeSinceStartup - start < 4.6f || Time.realtimeSinceStartup - wall < 4.6f)
        {
            if (BraveTime.ScaledTimeSinceStartup >= next)
            {
                try
                {
                    if (cvWood) CvRetiredFrame();
                    else CvChestFrame("sample", null);
                }
                catch (Exception e) { Warn("chest_visual_sample", e); break; }
                next = BraveTime.ScaledTimeSinceStartup + .09f;
            }
            yield return null;
        }
    }

    static void CvWoodPacket(object __0, byte[] __1, string __2)
    {
        var p = active;
        if (p == null || !p.cvWood || p.cvCase == null || p.npc == null || __1 == null
            || __1.Length != 40 || __1[4] != 0x7D || __1[25] != 5 || __1[24] != 12
            || BitConverter.ToInt32(__1, 8) != p.cvBoxId) return;
        try
        {
            p.Add("chest_packet", p.NpcIdentity(p.NpcFloor(__0)) + ",\"code\":125,\"direction\":" + Quote(__2)
                + ",\"kind\":5,\"status\":12,\"revision\":" + Num(BitConverter.ToUInt32(__1, 12)) + "}");
        }
        catch (Exception e) { p.Warn("chest_visual_mimic", e); }
    }

    static void CvReconnected(Chest __0, bool __3, bool __result, bool __runOriginal)
    {
        var p = active;
        if (p == null || p.cvCase == null || p.cvWood || !__runOriginal || !ReferenceEquals(__0, p.cvBox)) return;
        try
        {
            p.cvReconnect++;
            p.CvChestFrame("reconnect", ",\"restoreOpen\":" + Yes(__3) + ",\"applied\":" + Yes(__result));
        }
        catch (Exception e) { p.Warn("chest_visual_reconnect", e); }
    }

    string CvChestFields(object mod)
    {
        return "{\"caseId\":" + Quote(cvCase) + ",\"envId\":" + Num(cvBoxId) + ",\"floor\":" + Num(NpcFloor(mod))
            + ",\"runId\":" + Quote(((Guid)PickupField(mod, "sharedKeyRun")).ToString("D"))
            + ",\"epoch\":" + Num((uint)PickupField(mod, "sessionEpoch")) + ",\"objectId\":" + Num(cvSource)
            + ",\"gameMs\":" + Num((long)(BraveTime.ScaledTimeSinceStartup * 1000f))
            + ",\"wallMs\":" + Num((long)(Time.realtimeSinceStartup * 1000f)) + ",\"frame\":" + Num(Time.frameCount);
    }

    void CvRetiredFrame()
    {
        bool registered = cvRoom.IsRegistered(cvBox);
        foreach (Chest c in StaticReferenceManager.AllChests)
            if (ReferenceEquals(c, cvBox)) registered = true;
        Add("chest_source_retired", CvChestFields(Read(cvPlugin, null)) + ",\"sourceDestroyed\":" + Yes(cvBox == null)
            + ",\"registered\":" + Yes(registered) + ",\"lootRolls\":" + Num(ChestKeyLootRolls()) + "}");
    }

    void CvChestFrame(string phaseName, string extra)
    {
        var box = cvBox;
        object mod = Read(cvPlugin, null);
        var states = (IDictionary)GateField(StateOwner(mod, "environmentState"), "environmentStates");
        object state = states[cvBoxId], majorState = states[cvMajorId];
        if (box == null)
        {
            Add("chest_visual", CvChestFields(mod) + ",\"phase\":" + Quote(phaseName) + ",\"missing\":true}");
            return;
        }
        var major = box.GetComponent<MajorBreakable>();
        var animator = box.spriteAnimator;
        var current = animator == null ? null : animator.CurrentClip;
        var sprite = box.sprite;
        var collection = sprite == null ? null : sprite.Collection;
        bool destroyed = major != null && major.IsDestroyed;
        bool broken = box.IsBroken || destroyed;
        string openOverride = (string)GateField(box, "overrideOpenAnimName");
        object fuse = GateField(box, "extantFuse");
        bool hasFuse = fuse != null && (!(fuse is UnityEngine.Object) || (UnityEngine.Object)fuse != null);
        string target = String.IsNullOrEmpty(openOverride) ? box.openAnimName : openOverride;
        if (broken)
        {
            string name = (string)GateField(box, "overrideBreakAnimName");
            target = String.IsNullOrEmpty(name) ? box.breakAnimName : name;
        }
        var expected = animator == null || String.IsNullOrEmpty(target) ? null : animator.GetClipByName(target);
        int last = expected == null || expected.frames == null ? -1 : expected.frames.Length - 1;
        var goal = last < 0 ? null : expected.frames[last];
        var atlas = goal == null ? null : goal.spriteCollection ?? collection;
        bool lockVisible = box.LockAnimator != null && Visible(box.LockAnimator.renderer);
        int displayed = last < 0 ? -1 : DisplayedFrame(sprite, expected.frames, last);
        if (goal != null && goal.spriteCollection == null && sprite != null && sprite.spriteId == goal.spriteId
            && collection != null) displayed = last;
        Add("chest_visual", CvChestFields(mod) + ",\"phase\":" + Quote(phaseName)
            + ",\"missing\":false,\"majorId\":" + Num(cvMajorId) + ",\"hasMajor\":" + Yes(major != null)
            + ",\"majorRevision\":" + (majorState == null ? "null" : Num((uint)PickupField(majorState, "revision")))
            + ",\"revision\":" + (state == null ? "null" : Num((uint)PickupField(state, "revision")))
            + ",\"status\":" + (state == null ? "null" : Num((byte)PickupField(state, "lastStatus")))
            + ",\"isOpen\":" + Yes(box.IsOpen) + ",\"pickedUp\":" + Yes(box.pickedUp)
            + ",\"isBroken\":" + Yes(box.IsBroken) + ",\"majorDestroyed\":" + Yes(destroyed)
            + ",\"fuse\":" + Yes(hasFuse) + ",\"mimic\":" + Yes(box.IsMimic)
            + ",\"locked\":" + Yes(box.IsLocked) + ",\"lockVisible\":" + Yes(lockVisible)
            + ",\"registered\":" + Yes(cvRoom.IsRegistered(box)) + ",\"sameRoom\":" + Yes(cvRoom == GameManager.Instance.PrimaryPlayer.CurrentRoom)
            + ",\"collision\":" + Yes(box.specRigidbody != null && box.specRigidbody.enabled)
            + ",\"visible\":" + Yes(sprite != null && Visible(sprite.renderer))
            + ",\"collection\":" + Quote(collection == null ? null : collection.name)
            + ",\"collectionId\":" + Num(collection == null ? 0 : collection.GetInstanceID())
            + ",\"spriteId\":" + Num(sprite == null ? -1 : sprite.spriteId)
            + ",\"clip\":" + Quote(current == null ? null : current.name)
            + ",\"playing\":" + Yes(animator != null && animator.Playing)
            + ",\"animatorFrame\":" + Num(current == null ? -1 : animator.CurrentFrame)
            + ",\"expectedClip\":" + Quote(target) + ",\"expectedFrame\":" + Num(last)
            + ",\"displayedFrame\":" + Num(displayed) + ",\"expectedSpriteId\":" + Num(goal == null ? -1 : goal.spriteId)
            + ",\"expectedCollection\":" + Quote(atlas == null ? null : atlas.name)
            + ",\"expectedCollectionId\":" + Num(atlas == null ? 0 : atlas.GetInstanceID())
            + ",\"reconnects\":" + Num(cvReconnect) + extra + "}");
    }
}
