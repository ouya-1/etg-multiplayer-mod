using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

public sealed partial class GunSyncFixture
{
    private StreamWriter frames, visuals, wire;
    private int frameRows, screenshotCount, visualRows;
    private long previousFrameTick;
    private float nextVisualSample, nextScreenshot;
    private readonly Dictionary<string, string> lastChildren = new Dictionary<string, string>();
    private readonly HashSet<string> visualChildErrors = new HashSet<string>();
    private readonly Dictionary<string, int> nativeCalls = new Dictionary<string, int>();
    // A1: the native Gun.Attack result the action gun answered (owner-side empty-click negative
    // control).  Counted by result name so the action stage can diff one window; observation only.
    private readonly Dictionary<string, int> attackResults = new Dictionary<string, int>();
    private bool functional;
    private int footerOffset, phaseOffset, secondaryOffset, wireRows;
    private static readonly string[] GunObservedMethods = {
        "Attack", "ContinueAttack", "CeaseAttack", "Reload", "HandleShootAnimation",
        "ShootSingleProjectile", "BeginFiringBeam", "SpawnShellCasingAtPosition",
        "SpawnClipAtPosition", "HandleSlash", "HandleChargeIntensity", "DoScreenShake"
    };

    private void InstallObservers()
    {
        functional = request.observation == "functional";
        frames = new StreamWriter(Path.Combine(output, "gun-frames.tsv"));
        frames.WriteLine("utcTicks\tframe\tseconds\tphase\tdeltaMs\tgc0");
        if (!functional) return;
        visuals = new StreamWriter(Path.Combine(output, "gun-visuals.tsv"));
        visuals.WriteLine("utcTicks\tframe\tphase\tside\tgunId\tcollection\tspriteId\tvisible\tangle"
            + "\trootX\trootY\tmuzzleX\tmuzzleY\tammo\tclip\tcharging\treloading\tfiring"
            + "\tlightPresent\tlightEnabled\tlightIntensity\tlightX\tlightY\thandedness\tadditionalHands");
        wire = new StreamWriter(Path.Combine(output, "gun-wire.tsv"));
        // B1: footer phase/opId/flags are the operation surface this case reads; the last column
        // carries what the product ingested for that peer on receive rows (never raw bytes alone).
        wire.WriteLine("utcTicks\tframe\tstage\tpacketHash\tgunId\tspriteId\tphase\toperation\tflags\tpeer"
            + "\tsecondaryFlags\tsecondarySpriteId\tsecondaryAngle\tsecondaryPhase\tsecondaryOperation");
        Type product = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Require(product != null, "Weapon wire observation type missing.");
        footerOffset = Convert.ToInt32(ReadStatic(product, "WeaponFooterOffset"));
        phaseOffset = Convert.ToInt32(ReadStatic(product, "WeaponPhaseOffset"));
        // #225: the secondary per-sample block is appended inside the extended footer (fixed
        // reflection name).  Reading it here makes a layout drift fail in this fixture instead of
        // silently shifting the appended gun-wire columns.
        secondaryOffset = Convert.ToInt32(ReadStatic(product, "WeaponSecondaryOffset"));
        // Room footprint is the final inner-pose writer; the weapon writer runs before it.
        foreach (string name in new string[] { "WriteRoomFootprint", "IngestWeaponFooter" })
        {
            MethodInfo method = AccessTools.Method(product, name);
            Require(method != null, "Weapon wire observation entry missing: " + name);
            harmony.Patch(method, finalizer: new HarmonyMethod(typeof(GunSyncFixture), "ObserveWeaponWire"));
        }
        foreach (string name in GunObservedMethods)
        {
            int hooks = 0;
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(Gun)))
            {
                if (method.Name != name || method.IsStatic) continue;
                harmony.Patch(method, finalizer: new HarmonyMethod(typeof(GunSyncFixture), "ObserveGunCall"));
                hooks++;
            }
            Require(hooks > 0, "Native gun observation entry missing: " + name);
            Note("hook", "Gun." + name + " overloads=" + hooks);
        }
        // A1 empty-click negative control: a postfix only reads the native AttackResult for the
        // action gun; it changes no behaviour, input or damage path.
        int attackHooks = 0;
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(Gun)))
        {
            if (method.Name != "Attack" || method.IsStatic) continue;
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveGunAttack"));
            attackHooks++;
        }
        Require(attackHooks > 0, "Native gun observation entry missing: Attack result.");
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(VFXPool)))
        {
            if (method.Name != "SpawnAtPosition" && method.Name != "SpawnAtLocalPosition"
                && method.Name != "DestroyAll" && method.Name != "ToggleRenderers") continue;
            harmony.Patch(method, finalizer: new HarmonyMethod(typeof(GunSyncFixture), "ObservePool"));
        }
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(AkSoundEngine)))
        {
            ParameterInfo[] args = method.GetParameters();
            if (method.Name == "PostEvent" && args.Length >= 2
                && args[1].ParameterType == typeof(GameObject) && method.ReturnType == typeof(uint))
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveAudio"));
            if (method.Name == "SetSwitch" && args.Length == 3 && args[2].ParameterType == typeof(GameObject))
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveSwitch"));
        }
        Note("observer-boundary", "VFX/audio rows are real native calls in the case window, not proof of pixels/sound;"
            + " pool rows may include unrelated world effects; correlate resource, position and operation.");
    }

    public static Exception ObserveWeaponWire(MethodBase __originalMethod, object[] __args, Exception __exception)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return __exception;
        try
        {
            byte[] packet = null;
            foreach (object arg in __args) if (arg is byte[]) packet = (byte[])arg;
            if (packet == null || packet.Length < p.phaseOffset + 4) { p.observationDrops++; return __exception; }
            if (p.wireRows++ >= 30000) { p.observationDrops++; return __exception; }
            string hash;
            using (SHA256 sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(packet)).Replace("-", "");
            bool send = __originalMethod.Name == "WriteRoomFootprint";
            // B1: the footer flags byte rides the same layout the product reads (write :297,
            // receive :852); receive rows also name the product-side peer state after ingest.
            string peerText = "NA";
            if (!send)
            {
                object peerArg = null;
                foreach (object arg in __args)
                    if (arg != null && arg.GetType().Name == "Peer") peerArg = arg;
                if (peerArg != null)
                {
                    try
                    {
                        int slot = Convert.ToInt32(Read(peerArg, "assignedSlot"));
                        peerText = Clean(Convert.ToString(Invoke(p.mod, "DescribeRemotePhase", slot),
                            CultureInfo.InvariantCulture));
                    }
                    catch (Exception) { p.observationDrops++; }
                }
            }
            // #225: decode the appended secondary block with the product's real offsets.  A short
            // legacy layout keeps sentinel values (-1) instead of making the final columns shift.
            int secondaryFlags = 0, secondarySprite = -1, secondaryAngle = -1, secondaryPhase = -1,
                secondaryOperation = -1;
            if (packet.Length >= p.secondaryOffset + 14)
            {
                secondaryFlags = packet[p.secondaryOffset];
                secondarySprite = BitConverter.ToUInt16(packet, p.secondaryOffset + 1);
                secondaryAngle = BitConverter.ToUInt16(packet, p.secondaryOffset + 3);
                secondaryPhase = packet[p.secondaryOffset + 10];
                secondaryOperation = BitConverter.ToUInt16(packet, p.secondaryOffset + 11);
            }
            p.wire.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t"
                + (send ? "send" : "receive") + "\t" + hash
                + "\t" + BitConverter.ToUInt16(packet, p.footerOffset + 1)
                + "\t" + BitConverter.ToUInt16(packet, p.footerOffset + 3)
                + "\t" + packet[p.phaseOffset] + "\t" + BitConverter.ToUInt16(packet, p.phaseOffset + 1)
                + "\t" + packet[p.phaseOffset + 3] + "\t" + peerText
                + "\t" + secondaryFlags + "\t" + secondarySprite + "\t" + secondaryAngle
                + "\t" + secondaryPhase + "\t" + secondaryOperation);
        }
        catch (Exception) { p.observationDrops++; }
        return __exception;
    }

    public static Exception ObserveGunCall(Gun __instance, MethodBase __originalMethod, Exception __exception)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return __exception;
        try
        {
            if (__instance.CurrentOwner != p.player && __instance != p.gun) return __exception;
            string name = __originalMethod.Name;
            int count; p.nativeCalls.TryGetValue(name, out count); p.nativeCalls[name] = count + 1;
            // Continuous update calls are sampled in the frame stream, not repeated in the event stream.
            if (name != "ContinueAttack" && name != "HandleChargeIntensity")
                p.Note("native-gun", name + " gun=" + __instance.PickupObjectId + " ammo="
                    + __instance.CurrentAmmo + " clip=" + __instance.ClipShotsRemaining
                    + " exception=" + (__exception == null ? "none" : __exception.GetType().Name));
        }
        catch (Exception) { p.observationDrops++; }
        return __exception;
    }

    // A1 empty-click negative control: the native result of the action gun's Attack path.  Empty
    // is the game's out-of-ammo answer (decompiled Gun.cs:2868-2874) and the owner-side half of
    // the control; the receiver's emptyGuarded counter stays diagnostic (momus 口径).
    public static void ObserveGunAttack(Gun __instance, Gun.AttackResult __result)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null || __instance != p.gun) return;
        try { p.RecordAttackResult(__result); }
        catch (Exception) { p.observationDrops++; }
    }

    private void RecordAttackResult(Gun.AttackResult result)
    {
        string name = result.ToString();
        int count;
        attackResults.TryGetValue(name, out count);
        attackResults[name] = count + 1;
        if (result == Gun.AttackResult.Empty)
            Note("native-attack-empty", "gun=" + gun.PickupObjectId + " ammo=" + gun.CurrentAmmo
                + " clip=" + gun.ClipShotsRemaining + " emptyTotal=" + (count + 1)
                + "; owner native result; receiver counters are not judged");
    }

    // The action stage diffs one window of the same counter; read-only.
    private int AttackResultCount(Gun.AttackResult result)
    {
        int count;
        attackResults.TryGetValue(result.ToString(), out count);
        return count;
    }

    public static Exception ObservePool(VFXPool __instance, MethodBase __originalMethod,
        object[] __args, Exception __exception)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return __exception;
        try
        {
            List<string> resources = new List<string>();
            if (__instance != null && __instance.effects != null)
                foreach (VFXComplex group in __instance.effects)
                    if (group != null && group.effects != null)
                        foreach (VFXObject effect in group.effects)
                            if (effect != null && effect.effect != null) resources.Add(effect.effect.name);
            p.Note("native-vfx-pool", __originalMethod.Name + " pool=" + String.Join(",", resources.ToArray())
                + " args=" + Arguments(__args) + " exception="
                + (__exception == null ? "none" : __exception.GetType().Name));
        }
        catch (Exception) { p.observationDrops++; }
        return __exception;
    }

    public static void ObserveAudio(object[] __args, uint __result)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        try { p.Note("wwise-post", "event=" + __args[0] + " emitter=" + ObjectName(__args[1])
            + " playingId=" + __result + "; API return, listening review still required"); }
        catch (Exception) { p.observationDrops++; }
    }

    public static void ObserveSwitch(object[] __args)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        try { p.Note("wwise-switch", "group=" + __args[0] + " state=" + __args[1]
            + " emitter=" + ObjectName(__args[2])); }
        catch (Exception) { p.observationDrops++; }
    }

    private static string ObjectName(object value)
    {
        UnityEngine.Object item = value as UnityEngine.Object;
        return item != null ? item.name + "#" + item.GetInstanceID() : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static string Arguments(object[] args)
    {
        string[] values = new string[args.Length];
        for (int i = 0; i < args.Length; i++) values[i] = ObjectName(args[i]);
        return String.Join(";", values);
    }

    private void SampleObservers()
    {
        long tick = Stopwatch.GetTimestamp();
        if (frameRows >= 50000) { observationDrops++; return; }
        frames.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t"
            + F(Time.realtimeSinceStartup) + "\t" + Clean(phase) + "\t"
            + (previousFrameTick == 0 ? "NA" : F((tick - previousFrameTick) * 1000.0 / Stopwatch.Frequency))
            + "\t" + GC.CollectionCount(0));
        previousFrameTick = tick; frameRows++;
        if (!functional) return;
        if (role == request.ownerRole)
        {
            if (request.caseId == "gun-sync/enemy-gun-events") SampleNativeGun(gun, "source-enemy-gun");
            else
            {
                SampleNativeGun(player.CurrentGun, "source-primary");
                SampleNativeGun(player.CurrentSecondaryGun, "source-secondary");
            }
        }
        else SampleReceiver();
        if (Time.realtimeSinceStartup >= nextScreenshot && screenshotCount < 48)
        {
            string path = Path.Combine(output, "gun-" + (++screenshotCount).ToString("D3") + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Note("screenshot-request", Path.GetFileName(path));
            nextScreenshot = Time.realtimeSinceStartup + 1f;
        }
        nextVisualSample = Time.realtimeSinceStartup >= nextVisualSample
            ? Time.realtimeSinceStartup + 0.1f : nextVisualSample;
    }

    private void SampleNativeGun(Gun native, string side)
    {
        if (native == null) { SampleAbsent(side); return; }
        // The target gun's own sprite is the primary sample. A missing sprite here is a real
        // defect, not an uninitialized child animator, so it stays fail-closed as FIXTURE_ERROR.
        Require(native.sprite != null, "Native gun sprite unavailable for " + side + " ("
            + ObjectName(native) + "); fail-closed, no fake gun sample.");
        Transform origin = native.CurrentOwner != null ? native.CurrentOwner.transform : player.transform;
        Light light = native.light;
        Vector3 rootPosition = native.transform.position - origin.position;
        Vector3 muzzle = native.barrelOffset != null
            ? native.barrelOffset.position - origin.position : Vector3.zero;
        Vector3 lightPosition = light != null ? light.transform.position - origin.position : Vector3.zero;
        WriteVisual(side, native.PickupObjectId, native.sprite, native.CurrentAngle, rootPosition, muzzle,
            native.CurrentAmmo, native.ClipShotsRemaining, native.IsCharging, native.IsReloading, native.IsFiring,
            light, lightPosition, native.Handedness.ToString(), native.additionalHandState.ToString());
        if (Time.realtimeSinceStartup >= nextVisualSample) SampleChildren(native.gameObject, side);
    }

    private void SampleReceiver()
    {
        if (request.caseId == "gun-sync/enemy-gun-events")
        {
            if (Time.realtimeSinceStartup >= nextVisualSample)
                foreach (AIActor target in actionTargets)
                    if (target != null) SampleChildren(target.gameObject, "receiver-enemy-hierarchy");
            return;
        }
        int slot = request.ownerRole == "A" ? 0 : 1;
        IDictionary map = Read(mod, "remoteGunVisuals") as IDictionary;
        Require(map != null, "Product remoteGunVisuals observation map missing.");
        if (map.Contains(slot)) SampleReceiverVisual(slot, map[slot], "receiver-primary");
        else SampleAbsent("receiver-primary");
        // #225: the second gun of a native dual pair is its own product map and visual line.  Both
        // hands are sampled on every tick, so a pair is never judged from one side's presence and a
        // primary retirement cannot hide a stale second gun (or the reverse).
        IDictionary secondary = Read(mod, "remoteSecondaryGunVisuals") as IDictionary;
        Require(secondary != null, "Product remoteSecondaryGunVisuals observation map missing.");
        if (secondary.Contains(slot)) SampleReceiverVisual(slot, secondary[slot], "receiver-secondary");
        else SampleAbsent("receiver-secondary");
    }

    private void SampleReceiverVisual(int slot, object state, string side)
    {
        GameObject go = Read(state, "go") as GameObject;
        GameObject body = Read(state, "body") as GameObject;
        tk2dBaseSprite sprite = Read(state, "sprite") as tk2dBaseSprite;
        if (go == null || body == null) { SampleAbsent(side); return; }
        Light light = go.GetComponentInChildren<Light>();
        Vector3 lightPosition = light != null ? light.transform.position - body.transform.position : Vector3.zero;
        if (side == "receiver-primary")
        {
            // B1: the two receiver columns used to say "not-in-wire".  They now carry the footer
            // phase/opId/flags the product ingested for this slot plus its DescribeRemotePhase
            // witness (diagnostic surface, not a product gate).
            string footerPhase = "NA", footerOperation = "NA", footerFlags = "NA", operationState = "NA";
            try
            {
                object remotePeer = RemotePeerForSlot(slot);
                if (remotePeer != null)
                {
                    footerPhase = Convert.ToString(Read(remotePeer, "remotePhase"), CultureInfo.InvariantCulture);
                    footerOperation = Convert.ToString(Read(remotePeer, "remoteOperationId"), CultureInfo.InvariantCulture);
                    footerFlags = Convert.ToString(Read(remotePeer, "remoteOperationFlags"), CultureInfo.InvariantCulture);
                }
                operationState = Clean(Convert.ToString(Invoke(mod, "DescribeRemotePhase", slot),
                    CultureInfo.InvariantCulture));
            }
            catch (Exception) { observationDrops++; }
            WriteVisual("receiver-primary", Convert.ToInt32(Read(state, "gunId")), sprite,
                go.transform.eulerAngles.z, go.transform.position - body.transform.position, Vector3.zero,
                -1, -1, false, false, false, light, lightPosition,
                "footer-phase=" + footerPhase,
                "op=" + footerOperation + ":flags=" + footerFlags + ":state=" + operationState);
        }
        else
        {
            // #225: the product keeps per-hand operation bookkeeping on the secondary visual; it is
            // exposed verbatim.  The second gun's state is never inferred from the primary hand.
            string op = "NA", phaseText = "NA", flags = "NA";
            try
            {
                op = Convert.ToString(Read(state, "lastOperationId"), CultureInfo.InvariantCulture);
                phaseText = Convert.ToString(Read(state, "lastPhase"), CultureInfo.InvariantCulture);
                flags = Convert.ToString(Read(state, "stateFlags"), CultureInfo.InvariantCulture);
            }
            catch (Exception) { observationDrops++; }
            WriteVisual("receiver-secondary", Convert.ToInt32(Read(state, "gunId")), sprite,
                go.transform.eulerAngles.z, go.transform.position - body.transform.position, Vector3.zero,
                -1, -1, false, false, false, light, lightPosition,
                "not-in-wire",
                "op=" + op + ":phase=" + phaseText + ":flags=" + flags);
        }
        if (Time.realtimeSinceStartup >= nextVisualSample) SampleChildren(go, side);
    }

    // The slot record is the same record the product's DescribeRemotePhase walks.  PeerForSlot
    // answers the connection record for slot 0 on a client, so it is not usable here.
    private object RemotePeerForSlot(int slot)
    {
        IDictionary peers = Read(mod, "remotePlayers") as IDictionary;
        if (peers == null) return null;
        foreach (DictionaryEntry entry in peers)
        {
            object peer = entry.Value;
            if (peer != null && Convert.ToInt32(Read(peer, "assignedSlot")) == slot) return peer;
        }
        return null;
    }

    private void SampleAbsent(string side)
    {
        WriteVisual(side, -1, null, 0f, Vector3.zero, Vector3.zero,
            -1, -1, false, false, false, null, Vector3.zero, "NA", "NA");
    }

    private void WriteVisual(string side, int id, tk2dBaseSprite sprite, float angle, Vector3 relative,
        Vector3 muzzle, int ammo, int clip, bool charging, bool reloading, bool firing, Light light,
        Vector3 lightPosition, string handedness, string additional)
    {
        if (visualRows >= 100000) { observationDrops++; return; }
        bool source = side.StartsWith("source-", StringComparison.Ordinal);
        visuals.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t" + Clean(phase) + "\t" + side
            + "\t" + id + "\t" + Clean(sprite != null && sprite.Collection != null ? sprite.Collection.name : "NA")
            + "\t" + (sprite != null ? sprite.spriteId : -1)
            + "\t" + (sprite != null && sprite.renderer != null && sprite.renderer.enabled && sprite.gameObject.activeInHierarchy)
            + "\t" + F(angle) + "\t" + F(relative.x) + "\t" + F(relative.y)
            + "\t" + (source ? F(muzzle.x) : "NA") + "\t" + (source ? F(muzzle.y) : "NA")
            + "\t" + (source ? ammo.ToString() : "NA") + "\t" + (source ? clip.ToString() : "NA")
            + "\t" + (source ? charging.ToString() : "NA")
            + "\t" + (source ? reloading.ToString() : "NA") + "\t" + (source ? firing.ToString() : "NA")
            + "\t" + (light != null) + "\t" + (light != null && light.enabled)
            + "\t" + (light != null ? F(light.intensity) : "NA")
            + "\t" + (light != null ? F(lightPosition.x) : "NA")
            + "\t" + (light != null ? F(lightPosition.y) : "NA")
            + "\t" + Clean(handedness) + "\t" + Clean(additional));
        visualRows++;
    }

    private void SkipBrokenChild(string side, tk2dSpriteAnimator animator, Exception error)
    {
        // Only unexpected animator read failures are dropped; a null clip is not an exception.
        observationDrops++;
        string key = side + "/" + ObjectName(animator);
        if (!visualChildErrors.Add(key)) return;
        Note("visual-children-error", key + " reason=" + error.GetType().Name + ": " + error.Message
            + "; unexpected animator read failure; row skipped (observationDrops++)");
    }

    private void SampleChildren(GameObject owner, string side)
    {
        List<string> state = new List<string>();
        foreach (tk2dSpriteAnimator animator in owner.GetComponentsInChildren<tk2dSpriteAnimator>(true))
        {
            if (animator == null)
            {
                // Definite observed state, not a dropped sample: keep the row, frame unknown = -1.
                state.Add("anim:null:NA:-1:NA");
                continue;
            }
            tk2dSpriteAnimationClip clip;
            try { clip = animator.CurrentClip; }
            catch (Exception error) { SkipBrokenChild(side, animator, error); continue; }
            if (clip == null)
            {
                // A null clip is a definite state (animator exists but no frame yet): keep the row
                // with the existing NA/-1 sentinel style and do not count it as a dropped sample.
                state.Add("anim:" + animator.name + ":NA:-1:" + animator.gameObject.activeInHierarchy);
                continue;
            }
            try
            {
                state.Add("anim:" + animator.name + ":" + clip.name + ":" + animator.CurrentFrame
                    + ":" + animator.gameObject.activeInHierarchy);
            }
            catch (Exception error) { SkipBrokenChild(side, animator, error); }
        }
        foreach (ParticleSystem particles in owner.GetComponentsInChildren<ParticleSystem>(true))
            state.Add("particles:" + particles.name + ":" + particles.particleCount + ":" + particles.isPlaying);
        foreach (tk2dBaseSprite child in owner.GetComponentsInChildren<tk2dBaseSprite>(true))
            state.Add("sprite:" + child.name + ":" + child.spriteId + ":" + child.FlipY + ":"
                + (child.renderer != null && child.renderer.enabled) + ":" + child.transform.localPosition);
        string current = String.Join("|", state.ToArray()), previous;
        if (!lastChildren.TryGetValue(side, out previous) || current != previous)
        {
            Note("visual-children", side + " " + current);
            lastChildren[side] = current;
        }
    }

    private static string F(double value) { return value.ToString("F6", CultureInfo.InvariantCulture); }

    private void CloseObservers()
    {
        foreach (KeyValuePair<string, int> count in nativeCalls)
            Note("native-call-count", count.Key + "=" + count.Value);
        if (frames != null) { frames.Dispose(); frames = null; }
        if (visuals != null) { visuals.Dispose(); visuals = null; }
        if (wire != null) { wire.Dispose(); wire = null; }
    }
}
