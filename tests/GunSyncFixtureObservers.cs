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
    // H6 (#227): native ParticleSystem.Emit totals by instance id and the last total reported
    // per sampled instance.  The delta is the per-sample Emit count of the Planet controller's
    // target system; observation only (never read by the product).
    private readonly Dictionary<int, int> particleEmits = new Dictionary<int, int>();
    private readonly Dictionary<int, int> particleEmitSeen = new Dictionary<int, int>();
    // A1: the native Gun.Attack result the action gun answered (owner-side empty-click negative
    // control).  Counted by result name so the action stage can diff one window; observation only.
    private readonly Dictionary<string, int> attackResults = new Dictionary<string, int>();
    private bool functional;
    private int footerOffset, phaseOffset, secondaryOffset, wireRows;
    // #226 hover: native hover instances (owner side) and the product's owned presentation
    // proxies (receiver side).  Rows never replace gun-visuals rows; the two are separate files.
    private StreamWriter hover;
    private int hoverRows;
    private readonly Dictionary<string, int> hoverEventCounts = new Dictionary<string, int>();
    private bool hoverRegistryNoted;
    // #232 T2b: bounded Predator hook counters; reported once at CloseObservers and never used
    // for pass/fail.  Rows written, spawns filtered out by the prefab-name gate, hook failures.
    private int predatorHandoffRows, predatorLockVfxRows, predatorLockVfxFiltered, predatorHookDrops;
    // #230: bounded reload-suck observation.  The Harmony postfix records the native creation event
    // (wrapper + child sprite + target guid + hand/muzzle); the 0.1s sampler walks only the tracked
    // wrappers until Unity destroys them.  The receiver side walks the product's own proxies under
    // the drawn remote gun.  Read-only, never changes the observed call.
    private sealed class SuckNativeEvent
    {
        public Transform wrapper;
        public tk2dBaseSprite sprite;
        public Gun gun;
        public string enemyGuid;
        public int gunId;
        public float createdAt;
        public Vector3 startRelative;
        public Vector3 handRelative;
        public Vector3 muzzleRelative;
        public bool destroyed;
        public int samples;
        public Vector3 lastRelative;
    }
    private readonly List<SuckNativeEvent> suckNativeEvents = new List<SuckNativeEvent>();
    private readonly Dictionary<int, float> suckProxyFirstSeen = new Dictionary<int, float>();
    private int suckHookRows, suckProxyRows, suckObserverDrops;
    private float nextSuckSample;
    // #233 C: talking-gun observation (add-only).  The owner side samples the native TextBox
    // truth (TalkingGunModifier.DoAmbientTalk / TextBoxManager.ShowTextBox/ClearTextBox plus the
    // talkPoint anchor); the receiver side probes the drawn remote gun for any text consumer.
    // Every row goes through the existing Note(kind, detail) into gun-events.tsv (no new TSV,
    // no analyzer/runner change) and the Harmony postfixes only read the observed call.
    // momus plan-review F2: ClearTextBox removes the extantTextBoxMap entry inside the native
    // method (:299-307), so that hook records the post-state, not a map hit.
    private TalkingGunModifier talkingController;
    private Gun talkingGun;
    private Transform talkingTalkPoint;
    private float nextTalkingSample;
    private bool talkingPrimed, talkingInHand, talkingDropped;
    private bool talkingSwitchOpen, talkingDropOpen;
    private float talkingSwitchUntil, talkingDropUntil;
    private string talkingSwitchEdge = "";
    private int talkingWindowChildrenMax;
    private bool talkingWindowAnyBox;
    private string lastTalkingReceiver = "";
    private int talkingOwnerTalk, talkingOwnerShows, talkingOwnerClears, talkingOwnerStates;
    private int talkingAfterSwitch, talkingAfterDrop;
    private int talkingReceiverStates, talkingReceiverAbsent, talkingReceiverShowTextCalls;
    private int talkingRows, talkingDrops;
    private static readonly string[] GunObservedMethods = {
        "Attack", "ContinueAttack", "CeaseAttack", "Reload", "HandleShootAnimation",
        "ShootSingleProjectile", "BeginFiringBeam", "SpawnShellCasingAtPosition",
        "SpawnClipAtPosition", "HandleSlash", "HandleChargeIntensity", "DoScreenShake",
        "GainAmmo"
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
        // #231: the Base/Override projectile choice for the Boxing Glove is decided
        // inside the native prefire modifier; observe the returned Projectile after
        // the fact (read-only postfix, no behaviour change).
        if (request.caseId == "gun-sync/punchout-stars")
        {
            MethodInfo punchoutPrefire = AccessTools.Method(typeof(PunchoutGunController),
                "HandlePrefireModifier",
                new Type[] { typeof(Gun), typeof(Projectile), typeof(ProjectileModule) });
            Require(punchoutPrefire != null, "Native Boxing Glove prefire entry missing.");
            harmony.Patch(punchoutPrefire,
                postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObservePunchoutPrefire"));
        }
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
        // H6 (#227): count the requested particle count of the native ParticleSystem.Emit
        // overloads so the Planet 597 controller's per-fire / per-reload burst can be compared
        // with the receiver's rebuilt particle system.  Observation only.
        int particleEmitHooks = 0;
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(ParticleSystem)))
        {
            if (method.Name != "Emit" || method.IsStatic) continue;
            ParameterInfo[] emitArgs = method.GetParameters();
            bool countArg = false;
            for (int i = 0; i < emitArgs.Length; i++)
                if (emitArgs[i].ParameterType == typeof(int)) countArg = true;
            if (!countArg) continue;
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveParticleEmit"));
            particleEmitHooks++;
        }
        Require(particleEmitHooks > 0, "Native particle Emit observation entry missing: ParticleSystem.Emit");
        Note("hook", "ParticleSystem.Emit overloads=" + particleEmitHooks);
        // #226 hover: a separate gun-hover.tsv carries native hover instances (owner) and the
        // product's owned presentation proxies (receiver).  Hooks are fixture-side only: the receiver
        // process must never run native hover creation/Fire/OnDestroy, which is the A1 asymmetry.
        hover = new StreamWriter(Path.Combine(output, "gun-hover.tsv"));
        // 25 gun-visuals columns + slot/key/ageMs/orbitalIndex.  ammo/clip/charging/reloading/firing/
        // light stay NA for both sides (hover has no inventory); root is relative to the player root
        // (owner: player.transform.position; receiver: the peer ghost, same netPos base).
        hover.WriteLine("utcTicks\tframe\tphase\tside\tgunId\tcollection\tspriteId\tvisible\tangle"
            + "\trootX\trootY\tmuzzleX\tmuzzleY\tammo\tclip\tcharging\treloading\tfiring"
            + "\tlightPresent\tlightEnabled\tlightIntensity\tlightX\tlightY\thandedness\tadditionalHands"
            + "\tslot\tkey\tageMs\torbitalIndex");
        int hoverEnableHooks = 0, hoverItemHooks = 0, hoverFireHooks = 0, hoverRetireHooks = 0;
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(HoveringGunSynergyProcessor)))
            if (method.Name == "Enable" && !method.IsStatic)
            {
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveHoverEnable"));
                hoverEnableHooks++;
            }
        Require(hoverEnableHooks > 0, "Native hover creation entry missing: HoveringGunSynergyProcessor.Enable");
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(OnActiveItemUsedSynergyProcessor)))
            if (method.Name == "EnableHoveringGun" && !method.IsStatic)
            {
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveHoverItemEnable"));
                hoverItemHooks++;
            }
        Require(hoverItemHooks > 0,
            "Native hover item creation entry missing: OnActiveItemUsedSynergyProcessor.EnableHoveringGun");
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(HoveringGunController)))
        {
            if (method.IsStatic) continue;
            if (method.Name == "Fire")
            {
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveHoverFire"));
                hoverFireHooks++;
            }
            else if (method.Name == "OnDestroy")
            {
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveHoverRetire"));
                hoverRetireHooks++;
            }
        }
        Require(hoverFireHooks > 0 && hoverRetireHooks > 0, "Native hover fire/retire entry missing.");
        // #232 T2a: Predator hooks are installed only for this case in Functional mode, so every
        // other case pays nothing.  Both postfixes are read-only and never change the observed call.
        if (request.caseId == "gun-sync/predator-lock" && functional)
        {
            MethodInfo handoff = AccessTools.Method(typeof(LockOnHomingModifier), "AssignTargetManually",
                new Type[] { typeof(AIActor) });
            Require(handoff != null, "Native Predator handoff entry missing: LockOnHomingModifier.AssignTargetManually");
            harmony.Patch(handoff, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObservePredatorHandoff"));
            MethodInfo lockVfx = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(bool) });
            Require(lockVfx != null, "Native Predator lock VFX entry missing: SpawnManager.SpawnVFX(GameObject,bool)");
            harmony.Patch(lockVfx, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObservePredatorLockVfx"));
            Note("hook", "predator handoff/vfx postfixes=2; observation only");
        }
        // #230 R1: the native suck copy is created by a private coroutine helper and its wrapper is
        // re-parented to a scene-root object, so a VFX-root scan would not see it.  The postfix is
        // installed only for this case in Functional mode and never changes the observed call.
        if (request.caseId == "gun-sync/big-shotgun-reload" && functional)
        {
            MethodInfo suck = AccessTools.Method(typeof(BigShotgunController), "CreateEmptySprite",
                new Type[] { typeof(AIActor) });
            Require(suck != null,
                "Native Big Shotgun suck entry missing: BigShotgunController.CreateEmptySprite");
            harmony.Patch(suck, postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveBigshotgunSuck"));
            Note("hook", "big-shotgun CreateEmptySprite postfix=1; observation only");
        }
        // #233 C: owner-side talking-gun observation.  Three read-only postfixes, installed only
        // for this case in Functional mode (the #230/#232 case gate).  The receiver role installs
        // them too: a native talk on the wrong end would then be visible as a row, not inferred.
        if (request.caseId == "gun-sync/mask-dialog" && functional)
        {
            MethodInfo talkingTalk = AccessTools.Method(typeof(TalkingGunModifier), "DoAmbientTalk",
                new Type[] { typeof(Transform), typeof(Vector3), typeof(string), typeof(float), typeof(int) });
            Require(talkingTalk != null,
                "Native talking-gun entry missing: TalkingGunModifier.DoAmbientTalk");
            harmony.Patch(talkingTalk,
                postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveTalkingTalk"));
            MethodInfo textShow = AccessTools.Method(typeof(TextBoxManager), "ShowTextBox");
            Require(textShow != null, "Native TextBox entry missing: TextBoxManager.ShowTextBox");
            harmony.Patch(textShow,
                postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveTalkingShow"));
            MethodInfo textClear = AccessTools.Method(typeof(TextBoxManager), "ClearTextBox",
                new Type[] { typeof(Transform) });
            Require(textClear != null, "Native TextBox clear entry missing: TextBoxManager.ClearTextBox");
            harmony.Patch(textClear,
                postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveTalkingClear"));
            Note("hook", "mask-dialog DoAmbientTalk/ShowTextBox/ClearTextBox postfixes=3; observation only");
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
            // #230 R2: the suck's +1 is the native GainAmmo(int) (decompiled/Gun.cs:2728); the
            // GainAmmo(Gun) overload (:2766) is a different call and is never counted as ammo
            // evidence.  Every other observed method keeps its existing note format byte for byte.
            if (name == "GainAmmo")
            {
                ParameterInfo[] ammoParameters = __originalMethod.GetParameters();
                if (ammoParameters.Length != 1 || ammoParameters[0].ParameterType != typeof(int))
                    return __exception;
            }
            int count; p.nativeCalls.TryGetValue(name, out count); p.nativeCalls[name] = count + 1;
            // Continuous update calls are sampled in the frame stream, not repeated in the event stream.
            if (name != "ContinueAttack" && name != "HandleChargeIntensity")
                p.Note("native-gun", name + (name == "GainAmmo" ? " sig=int" : string.Empty)
                    + " gun=" + __instance.PickupObjectId + " ammo="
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
        try
        {
            string eventName = __args[0] as string;
            string emitterName = ObjectName(__args[1]);
            p.Note("wwise-post", "event=" + eventName + " emitter=" + emitterName
                + " playingId=" + __result + "; API return, listening review still required");
            // #250 只读诊断：仅在 impact 形状事件或产品回放 emitter 上附加一条探针行；
            // 不改产品、不改变既有 wwise-post 行，不参与 pass/fail。
            if (eventName != null && (eventName.EndsWith("_impact_01", StringComparison.Ordinal)
                || emitterName.StartsWith("EtgmImpactAudio_", StringComparison.Ordinal)))
                p.Note("impact-audio-probe", ImpactAudioProbe(eventName, __args[1] as GameObject));
        }
        catch (Exception) { p.observationDrops++; }
    }

    private static string ImpactAudioProbe(string eventName, GameObject emitter)
    {
        List<string> parts = new List<string>();
        parts.Add("event=" + eventName);
        parts.Add("emitter=" + ObjectName(emitter));
        if (emitter != null)
        {
            Component[] components = emitter.GetComponents(typeof(Component)) as Component[];
            List<string> names = new List<string>();
            if (components != null)
                for (int i = 0; i < components.Length && i < 8; i++)
                    if (components[i] != null) names.Add(components[i].GetType().Name);
            parts.Add("components=" + (names.Count == 0 ? "none" : String.Join(",", names.ToArray())));
            Projectile projectile = emitter.GetComponent<Projectile>();
            parts.Add("projectile=" + (projectile == null ? "null" : "present"));
            object owner = projectile == null ? null : projectile.Owner;
            object primary = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            parts.Add("ownerType=" + (owner == null ? "null" : owner.GetType().Name)
                + " primary=" + (primary == null ? "null" : "present")
                + " ownerIsPrimary=" + (owner != null && primary != null && object.ReferenceEquals(owner, primary)));
        }
        try
        {
            MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            Patches patches = post == null ? null : Harmony.GetPatchInfo(post);
            if (patches == null) parts.Add("patch=none");
            else
            {
                parts.Add("patchOwners=" + (patches.Owners == null || patches.Owners.Count == 0
                    ? "none" : String.Join(",", new List<string>(patches.Owners).ToArray())));
                List<string> prefixNames = new List<string>();
                if (patches.Prefixes != null)
                    foreach (Patch patch in patches.Prefixes)
                        if (patch != null && patch.PatchMethod != null)
                            prefixNames.Add(patch.owner + ":" + patch.PatchMethod.DeclaringType.Name + "." + patch.PatchMethod.Name);
                parts.Add("patchPrefixes=" + (prefixNames.Count == 0 ? "none" : String.Join(",", prefixNames.ToArray())));
            }
        }
        catch (Exception e) { parts.Add("patchProbeError=" + e.GetType().Name); }
        Type product = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (product == null) parts.Add("product=missing");
        else
        {
            FieldInfo instanceField = product.GetField("Instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            object plugin = instanceField == null ? null : instanceField.GetValue(null);
            parts.Add("plugin=" + (plugin == null ? "null" : "present"));
            parts.Add("hooksReady=" + ReadProbeValue(product, plugin, "playerImpactHooksReady")
                + " captureReady=" + ReadProbeValue(product, plugin, "playerImpactCaptureReady"));
            parts.Add("captured=" + ReadProbeValue(product, plugin, "playerImpactCaptured")
                + " sent=" + ReadProbeValue(product, plugin, "playerImpactSent")
                + " recv=" + ReadProbeValue(product, plugin, "playerImpactRecv")
                + " played=" + ReadProbeValue(product, plugin, "playerImpactPlayed")
                + " sendTicks=" + ReadProbeValue(product, plugin, "playerImpactSendTicks")
                + " captureTicks=" + ReadProbeValue(product, plugin, "playerImpactCaptureTicks")
                + " sendFailures=" + ReadProbeValue(product, plugin, "playerImpactSendFailed")
                + " nameRejected=" + ReadProbeValue(product, plugin, "playerImpactNameRejected")
                + " ownerRejected=" + ReadProbeValue(product, plugin, "playerImpactOwnerRejected")
                + " captureFailures=" + ReadProbeValue(product, plugin, "playerImpactCaptureFailures"));
        }
        return String.Join(" ", parts.ToArray());
    }

    private static string ReadProbeValue(Type product, object plugin, string name)
    {
        try
        {
            FieldInfo field = product.GetField(name,
                BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return "missing";
            object value = field.GetValue(field.IsStatic ? null : plugin);
            return value == null ? "null" : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        catch (Exception e) { return "error:" + e.GetType().Name; }
    }

    public static void ObserveSwitch(object[] __args)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        try { p.Note("wwise-switch", "group=" + __args[0] + " state=" + __args[1]
            + " emitter=" + ObjectName(__args[2])); }
        catch (Exception) { p.observationDrops++; }
    }

    // #226: hover hooks are fixture-side observation only.  They read native fields and count calls;
    // they never touch Trigger/Fire/Aim/product APIs and never create or destroy an instance.
    public static void ObserveHoverEnable(HoveringGunSynergyProcessor __instance, int __0)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try { p.RecordHoverEvent("native-hover-init", HoverAtIndex(__instance, "m_hovers", __0),
            "gun", __0); }
        catch (Exception) { p.observationDrops++; }
    }

    public static void ObserveHoverItemEnable(OnActiveItemUsedSynergyProcessor __instance, int __0)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try { p.RecordHoverEvent("native-hover-init", HoverAtIndex(__instance, "m_hovers", __0),
            "item", __0); }
        catch (Exception) { p.observationDrops++; }
    }

    public static void ObserveHoverFire(HoveringGunController __instance)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try { p.RecordHoverEvent("native-hover-fire", __instance, "fire", -1); }
        catch (Exception) { p.observationDrops++; }
    }

    public static void ObserveHoverRetire(HoveringGunController __instance)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try { p.RecordHoverEvent("native-hover-retire", __instance, "retire", -1); }
        catch (Exception) { p.observationDrops++; }
    }

    public static void ObservePunchoutPrefire(PunchoutGunController __instance, Projectile __result)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try
        {
            Gun gun = __instance.GetComponent<Gun>();
            if (gun == null) { p.observationDrops++; return; }
            string entry = object.ReferenceEquals(__result, __instance.OverrideProjectile) ? "override"
                : object.ReferenceEquals(__result, __instance.BaseProjectile) ? "base" : "other";
            IList stars = Read(__instance, "m_extantStars") as IList;
            int starCount = stars != null ? stars.Count : -1;
            p.Note("punchout-prefire", "gun=" + gun.PickupObjectId + " entry=" + entry
                + " stars=" + starCount + " chargeAnimation=" + gun.chargeAnimation
                + " shootAnimation=" + gun.shootAnimation
                + " overrideAnimations=" + gun.OverrideAnimations);
        }
        catch (Exception) { p.observationDrops++; }
    }

    private static object HoverAtIndex(object processor, string field, int index)
    {
        if (processor == null || index < 0) return null;
        IList hovers = Read(processor, field) as IList;
        return hovers != null && index < hovers.Count ? hovers[index] : null;
    }

    private void RecordHoverEvent(string kind, object controller, string creatorKind, int creatorIndex)
    {
        int targetGunId = -1;
        try
        {
            object targetGun = controller != null ? Read(controller, "m_targetGun") : null;
            if (targetGun != null) targetGunId = Convert.ToInt32(Read(targetGun, "PickupObjectId"));
        }
        catch (Exception) { }
        int count;
        hoverEventCounts.TryGetValue(kind, out count);
        hoverEventCounts[kind] = count + 1;
        Note(kind, "controller=" + ObjectName(controller) + " targetGunId=" + targetGunId
            + " creator=" + creatorKind + " creatorIndex=" + creatorIndex
            + " total=" + (count + 1) + "; fixture-side native observation, no product API");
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

    private sealed class HoverInstance
    {
        public object controller;
        public string creatorKind;
        public int creatorId;
        public int creatorIndex;
        public int controllerIndex;
    }

    // Dispatch hover sampling only for the two hover cases: every other functional case keeps its
    // existing file/column surface and pays no extra enumeration cost.
    private void SampleHoverEntities()
    {
        if (request.caseId != "gun-sync/hover-constant" && request.caseId != "gun-sync/hover-lifetime")
            return;
        if (Time.realtimeSinceStartup < nextVisualSample) return;
        if (role == request.ownerRole) SampleOwnerHovers();
        else SampleReceiverHovers();
    }

    // Owner side: enumerate every live hover instance through the real creation-entry lists
    // (m_hovers of the gun/item processors), not by scanning arbitrary scene objects.  The
    // product's own key/spawn time is joined by instance id so a row can be paired by key.
    private void SampleOwnerHovers()
    {
        List<HoverInstance> instances = new List<HoverInstance>();
        HashSet<int> seen = new HashSet<int>();
        try
        {
            if (player != null)
            {
                GunInventory inventory = player.inventory;
                if (inventory != null && inventory.AllGuns != null)
                    foreach (Gun held in inventory.AllGuns)
                        if (held != null) CollectHovers(held.gameObject, "gun", held.PickupObjectId, instances, seen);
                if (player.activeItems != null)
                    foreach (PlayerItem item in player.activeItems)
                        if (item != null) CollectHovers(item.gameObject, "item", item.PickupObjectId, instances, seen);
                if (player.passiveItems != null)
                    foreach (PassiveItem item in player.passiveItems)
                        if (item != null) CollectHovers(item.gameObject, "item", item.PickupObjectId, instances, seen);
            }
        }
        catch (Exception) { observationDrops++; }
        instances.Sort(delegate(HoverInstance a, HoverInstance b)
        {
            int kind = String.CompareOrdinal(a.creatorKind, b.creatorKind);
            if (kind != 0) return kind;
            if (a.creatorId != b.creatorId) return a.creatorId.CompareTo(b.creatorId);
            if (a.creatorIndex != b.creatorIndex) return a.creatorIndex.CompareTo(b.creatorIndex);
            return HoverInstanceId(a.controller).CompareTo(HoverInstanceId(b.controller));
        });
        Dictionary<int, long> keys = HoverKeys();
        Dictionary<int, float> spawned = HoverSpawnTimes();
        int slot = request.ownerRole == "A" ? 0 : 1;
        int weaponOrdinal = 0, itemOrdinal = 0;
        for (int i = 0; i < instances.Count; i++)
        {
            HoverInstance hoverInstance = instances[i];
            string side = hoverInstance.creatorKind == "gun"
                ? "owner-hover-" + (weaponOrdinal++) : "owner-hover-item-" + (itemOrdinal++);
            WriteOwnerHover(side, slot, hoverInstance, keys, spawned);
        }
        if (instances.Count == 0) WriteHoverAbsent("owner-hover-0", slot);
    }

    private void CollectHovers(GameObject owner, string creatorKind, int creatorId,
        List<HoverInstance> instances, HashSet<int> seen)
    {
        if (owner == null) return;
        HoveringGunSynergyProcessor[] weaponProcessors = owner.GetComponents<HoveringGunSynergyProcessor>();
        for (int p = 0; p < weaponProcessors.Length; p++)
            CollectHovers(weaponProcessors[p], "m_hovers", "gun", creatorId, p, instances, seen);
        OnActiveItemUsedSynergyProcessor[] itemProcessors = owner.GetComponents<OnActiveItemUsedSynergyProcessor>();
        for (int p = 0; p < itemProcessors.Length; p++)
            CollectHovers(itemProcessors[p], "m_hovers", "item", creatorId, p, instances, seen);
    }

    private void CollectHovers(object processor, string field, string creatorKind, int creatorId,
        int controllerIndex, List<HoverInstance> instances, HashSet<int> seen)
    {
        if (processor == null) return;
        IList hovers;
        try { hovers = Read(processor, field) as IList; }
        catch (Exception) { observationDrops++; return; }
        if (hovers == null) return;
        for (int i = 0; i < hovers.Count; i++)
        {
            UnityEngine.Object controller = hovers[i] as UnityEngine.Object;
            if (controller == null) continue;
            int id = controller.GetInstanceID();
            if (!seen.Add(id)) continue;
            HoverInstance instance = new HoverInstance();
            instance.controller = controller;
            instance.creatorKind = creatorKind;
            instance.creatorId = creatorId;
            instance.creatorIndex = i;
            instance.controllerIndex = controllerIndex;
            instances.Add(instance);
        }
    }

    private void WriteOwnerHover(string side, int slot, HoverInstance instance,
        Dictionary<int, long> keys, Dictionary<int, float> spawned)
    {
        HoveringGunController controller = instance.controller as HoveringGunController;
        if (controller == null) { WriteHoverAbsent(side, slot); return; }
        tk2dBaseSprite sprite = controller.sprite;
        int gunId = HoverTargetGunId(controller);
        bool visible = sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy;
        float angle = sprite != null ? sprite.transform.eulerAngles.z : 0f;
        Vector3 root = Vector3.zero;
        if (sprite != null && player != null) root = sprite.transform.position - player.transform.position;
        Transform muzzleTransform = null;
        float heightOffGround = -1f;
        bool initialized = false;
        int orbitalIndex = -1;
        try
        {
            muzzleTransform = Read(controller, "m_shootPointTransform") as Transform;
            initialized = Convert.ToBoolean(Read(controller, "m_initialized"));
            if (sprite != null) heightOffGround = sprite.HeightOffGround;
            if (controller.Position == HoveringGunController.HoverPosition.CIRCULATE
                && player != null && player.orbitals != null)
                orbitalIndex = player.orbitals.IndexOf(controller);
        }
        catch (Exception) { observationDrops++; }
        Vector3 muzzle = muzzleTransform != null && player != null
            ? muzzleTransform.position - player.transform.position : Vector3.zero;
        int instanceId = controller.GetInstanceID();
        long key = -1;
        if (keys.ContainsKey(instanceId)) key = keys[instanceId];
        float ageMs = -1f;
        if (spawned.ContainsKey(instanceId)) ageMs = (Time.unscaledTime - spawned[instanceId]) * 1000f;
        string handedness = "creator=" + instance.creatorKind + ":" + instance.creatorId
            + ":creatorIndex=" + instance.creatorIndex + ":controllerIndex=" + instance.controllerIndex;
        string additional = "position=" + controller.Position
            + ":trigger=" + controller.Trigger + ":aimType=" + controller.Aim
            + ":initialized=" + initialized
            + ":flipX=" + (sprite != null && sprite.FlipX)
            + ":flipY=" + (sprite != null && sprite.FlipY)
            + ":heightOffGround=" + F(heightOffGround);
        WriteHoverRow(side, slot, key, ageMs, orbitalIndex, gunId, sprite, visible, angle, root, muzzle,
            true, handedness, additional);
    }

    // Receiver side: read the product's own companionProxies registry (kind=4 only); no scene scan
    // and no fallback that could see some other object.  Missing registry is an explicit uncovered.
    private void SampleReceiverHovers()
    {
        int slot = request.ownerRole == "A" ? 0 : 1;
        IDictionary proxies = null;
        try { proxies = Read(mod, "companionProxies") as IDictionary; }
        catch (Exception) { observationDrops++; }
        if (proxies == null)
        {
            if (!hoverRegistryNoted)
            { hoverRegistryNoted = true; Note("uncovered", "owned-hover-registry-missing"); }
            WriteHoverAbsent("receiver-hover-0", slot);
            return;
        }
        IDictionary map = null;
        if (proxies.Contains(slot)) map = proxies[slot] as IDictionary;
        List<object> found = new List<object>();
        if (map != null)
            foreach (DictionaryEntry entry in map)
            {
                object proxy = entry.Value;
                if (proxy == null) continue;
                try { if (Convert.ToInt32(Read(proxy, "kind")) != 4) continue; }
                catch (Exception) { observationDrops++; continue; }
                found.Add(proxy);
            }
        found.Sort(delegate(object a, object b) {
            return Convert.ToUInt32(Read(a, "key")).CompareTo(Convert.ToUInt32(Read(b, "key")));
        });
        if (found.Count == 0) { WriteHoverAbsent("receiver-hover-0", slot); return; }
        GameObject ghost = null;
        try
        {
            IDictionary ghosts = Read(mod, "ghosts") as IDictionary;
            if (ghosts != null && ghosts.Contains(slot)) ghost = ghosts[slot] as GameObject;
        }
        catch (Exception) { observationDrops++; }
        for (int i = 0; i < found.Count; i++)
        {
            object proxy = found[i];
            GameObject go = Read(proxy, "go") as GameObject;
            tk2dBaseSprite sprite = Read(proxy, "sprite") as tk2dBaseSprite;
            bool anchorValid = go != null && ghost != null;
            bool visible = Convert.ToBoolean(Read(proxy, "visible"))
                && sprite != null && sprite.renderer != null && sprite.renderer.enabled
                && (go == null || go.activeInHierarchy);
            float angle = go != null ? go.transform.eulerAngles.z
                : (sprite != null ? sprite.transform.eulerAngles.z : 0f);
            Vector3 root = anchorValid
                ? go.transform.position - ghost.transform.position
                : new Vector3(-999999f, -999999f, 0f);
            int gunId = Convert.ToInt32(Read(proxy, "hoverGunId"));
            int wantedSprite = Convert.ToInt32(Read(proxy, "hoverSpriteId"));
            bool spriteValid = sprite != null && sprite.Collection != null
                && sprite.spriteId >= 0 && sprite.spriteId < sprite.Collection.spriteDefinitions.Length;
            string handedness = "creatorKind=" + Convert.ToInt32(Read(proxy, "hoverCreatorKind"))
                + ":creatorIndex=" + Convert.ToInt32(Read(proxy, "hoverCreatorIndex"));
            string additional = "spriteValid=" + spriteValid + ":wantedSprite=" + wantedSprite
                + ":go=" + (go != null) + ":ghost=" + (ghost != null)
                + ":flipY=" + Convert.ToBoolean(Read(proxy, "hoverFlipY"))
                + ":lastStateAgeMs="
                + ((Time.unscaledTime - Convert.ToSingle(Read(proxy, "lastStateAt"))) * 1000f).ToString(
                    "F3", CultureInfo.InvariantCulture);
            WriteHoverRow("receiver-hover-" + i, slot, Convert.ToInt64(Read(proxy, "key")), -1f, -1,
                gunId, sprite, visible, angle, root, Vector3.zero, false, handedness, additional);
        }
    }

    private static int HoverTargetGunId(HoveringGunController controller)
    {
        try
        {
            object targetGun = Read(controller, "m_targetGun");
            return targetGun != null ? Convert.ToInt32(Read(targetGun, "PickupObjectId")) : -1;
        }
        catch (Exception) { return -1; }
    }

    private static int HoverInstanceId(object controller)
    {
        UnityEngine.Object unity = controller as UnityEngine.Object;
        return unity != null ? unity.GetInstanceID() : 0;
    }

    private Dictionary<int, long> HoverKeys()
    {
        Dictionary<int, long> keys = new Dictionary<int, long>();
        try
        {
            IEnumerable live = Read(mod, "companionLocalLive") as IEnumerable;
            if (live == null) return keys;
            foreach (object entry in live)
            {
                if (entry == null) continue;
                if (Convert.ToInt32(Read(entry, "kind")) != 4) continue;
                UnityEngine.Object target = Read(entry, "target") as UnityEngine.Object;
                if (target == null) continue;
                keys[target.GetInstanceID()] = Convert.ToInt64(Read(entry, "key"));
            }
        }
        catch (Exception) { observationDrops++; }
        return keys;
    }

    private Dictionary<int, float> HoverSpawnTimes()
    {
        Dictionary<int, float> spawned = new Dictionary<int, float>();
        try
        {
            IEnumerable live = Read(mod, "companionLocalLive") as IEnumerable;
            if (live == null) return spawned;
            foreach (object entry in live)
            {
                if (entry == null) continue;
                if (Convert.ToInt32(Read(entry, "kind")) != 4) continue;
                UnityEngine.Object target = Read(entry, "target") as UnityEngine.Object;
                if (target == null) continue;
                spawned[target.GetInstanceID()] = Convert.ToSingle(Read(entry, "spawnedAt"));
            }
        }
        catch (Exception) { observationDrops++; }
        return spawned;
    }

    private void WriteHoverAbsent(string side, int slot)
    {
        WriteHoverRow(side, slot, -1, -1f, -1, -1, null, false, 0f, Vector3.zero, Vector3.zero,
            false, "NA", "NA");
    }

    private void WriteHoverRow(string side, int slot, long key, float ageMs, int orbitalIndex,
        int gunId, tk2dBaseSprite sprite, bool visible, float angle, Vector3 root, Vector3 muzzle,
        bool source, string handedness, string additional)
    {
        if (hover == null) return;
        if (hoverRows >= 30000) { observationDrops++; return; }
        hover.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t" + Clean(phase)
            + "\t" + side + "\t" + gunId + "\t"
            + Clean(sprite != null && sprite.Collection != null ? sprite.Collection.name : "NA")
            + "\t" + (sprite != null ? sprite.spriteId : -1)
            + "\t" + visible + "\t" + F(angle)
            + "\t" + F(root.x) + "\t" + F(root.y)
            + "\t" + (source ? F(muzzle.x) : "NA") + "\t" + (source ? F(muzzle.y) : "NA")
            + "\tNA\tNA\tNA\tNA\tNA\tNA\tNA\tNA\tNA\tNA"
            + "\t" + Clean(handedness) + "\t" + Clean(additional)
            + "\t" + slot + "\t" + key + "\t" + F(ageMs) + "\t" + orbitalIndex);
        hoverRows++;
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
        SampleHoverEntities();
        SampleSuckImages();
        SampleTalking();
        if (Time.realtimeSinceStartup >= nextScreenshot && screenshotCount < 48)
        {
            string path = Path.Combine(output, "gun-" + (++screenshotCount).ToString("D3") + ".png");
            RecordGunSyncCameraCapture(Path.GetFileName(path));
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
        {
            int id = particles.GetInstanceID();
            int total, seen;
            particleEmits.TryGetValue(id, out total);
            particleEmitSeen.TryGetValue(id, out seen);
            particleEmitSeen[id] = total;
            // H6 (#227): emits=<delta since the previous sample>/<total>, then the particle
            // transform position (the native controller mirrors only its Y sign on flip).
            state.Add("particles:" + particles.name + ":" + particles.particleCount + ":" + particles.isPlaying
                + ":emits" + (total - seen) + "/" + total + ":" + particles.transform.localPosition);
        }
        if (particleEmitSeen.Count > 4096) particleEmitSeen.Clear();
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

    // H6 (#227): postfix for the native ParticleSystem.Emit overloads.  Counts the requested
    // particle count per instance so SampleChildren can expose the per-sample delta.
    public static void ObserveParticleEmit(ParticleSystem __instance, object[] __args)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try
        {
            int count = 0;
            if (__args != null)
                for (int i = 0; i < __args.Length; i++)
                    if (__args[i] is int) { count = (int)__args[i]; break; }
            if (count <= 0) count = 1;
            int id = __instance.GetInstanceID();
            int total;
            p.particleEmits.TryGetValue(id, out total);
            p.particleEmits[id] = total + count;
            if (p.particleEmits.Count > 4096) p.particleEmits.Clear();
        }
        catch (Exception) { p.observationDrops++; }
    }

    private static string F(double value) { return value.ToString("F6", CultureInfo.InvariantCulture); }

    // #232 T2b: read-only Predator observations.  The handoff postfix records the pre-fire target
    // the native PostProcessProjectile just assigned; the SpawnVFX postfix records the lock VFX
    // spawn that VFXPool observation cannot see.  Both are scoped to the predicate case window.
    public static void ObservePredatorHandoff(LockOnHomingModifier __instance, AIActor __0)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        try
        {
            Projectile projectile = __instance == null ? null : __instance.GetComponent<Projectile>();
            string target = __0 == null ? "null"
                : __0.GetInstanceID() + "/" + __0.EnemyGuid
                    + "/replica=" + (LooksLikeProductReplica(__0) ? "1" : "0")
                    + "/quarantine=" + PredatorComponentFlag(__0, "NativeEnemyQuarantine");
            string lockOnTargetAfter = "-";
            if (__instance != null)
            {
                AIActor after = __instance.lockOnTarget;
                lockOnTargetAfter = after == null ? "null"
                    : after.GetInstanceID() + "/" + after.EnemyGuid;
            }
            p.Note("native-predator-handoff", "modifier=" + (__instance == null ? -1 : __instance.GetInstanceID())
                + "/projectile=" + (projectile == null ? -1 : projectile.GetInstanceID())
                + "/target=" + target + "/lockOnTargetAfter=" + lockOnTargetAfter);
            p.predatorHandoffRows++;
        }
        catch (Exception) { p.predatorHookDrops++; p.observationDrops++; }
    }

    public static void ObservePredatorLockVfx(GameObject __0, GameObject __result)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        try
        {
            if (__0 == null || __0.name == null
                || __0.name.IndexOf("VFX_LockOn_Predator", StringComparison.Ordinal) < 0)
            {
                p.predatorLockVfxFiltered++;
                return;
            }
            string parentName = "-", parentInstance = "-", active = "-";
            if (__result != null)
            {
                active = __result.activeInHierarchy ? "1" : "0";
                Transform parent = __result.transform.parent;
                if (parent != null)
                {
                    parentName = parent.name;
                    parentInstance = parent.GetInstanceID().ToString(CultureInfo.InvariantCulture);
                }
            }
            p.Note("native-predator-lock-vfx", "role=" + p.role + "/prefabName=" + __0.name
                + "/instance=" + (__result == null ? -1 : __result.GetInstanceID())
                + "/activeInHierarchy=" + active
                + "/parentName=" + parentName + "/parentInstance=" + parentInstance);
            p.predatorLockVfxRows++;
        }
        catch (Exception) { p.predatorHookDrops++; p.observationDrops++; }
    }

    // #230: the native suck copy is created by BigShotgunController.HandleEnemySuck; the creation
    // event carries everything the cross-end comparison needs (target guid, sprite resource, start
    // and hand/muzzle anchors).  The sampler keeps walking the tracked wrapper (native animated
    // object: world position is the copy's trajectory and its last value converges on the hand)
    // and the child tk2dSprite (visual/resource identity and the world transform an observer sees).
    public static void ObserveBigshotgunSuck(BigShotgunController __instance, AIActor __0, Transform __result)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional) return;
        if (__result == null) return;
        try
        {
            if (p.suckHookRows >= 16) { p.suckObserverDrops++; return; }
            Gun gun = __instance != null ? __instance.GetComponent<Gun>() : null;
            tk2dBaseSprite child = __result.GetComponentInChildren<tk2dBaseSprite>(true);
            Vector3 root = p.player != null ? p.player.transform.position : Vector3.zero;
            SuckNativeEvent e = new SuckNativeEvent();
            e.wrapper = __result;
            e.sprite = child;
            e.gun = gun;
            e.enemyGuid = __0 != null ? __0.EnemyGuid : "NA";
            e.gunId = gun != null ? gun.PickupObjectId : -1;
            e.createdAt = Time.realtimeSinceStartup;
            e.startRelative = __result.position - root;
            e.handRelative = gun != null && gun.PrimaryHandAttachPoint != null
                ? gun.PrimaryHandAttachPoint.position - root : Vector3.zero;
            e.muzzleRelative = gun != null && gun.barrelOffset != null
                ? gun.barrelOffset.position - root : Vector3.zero;
            p.suckHookRows++;
            p.suckNativeEvents.Add(e);
            p.Note("native-suck-create", "role=" + p.role + "/guid=" + e.enemyGuid + "/gun=" + e.gunId
                + "/startX=" + F(e.startRelative.x) + "/startY=" + F(e.startRelative.y)
                + "/handX=" + F(e.handRelative.x) + "/handY=" + F(e.handRelative.y)
                + "/muzzleX=" + F(e.muzzleRelative.x) + "/muzzleY=" + F(e.muzzleRelative.y)
                + "/collection=" + Clean(child != null && child.Collection != null ? child.Collection.name : "NA")
                + "/spriteId=" + (child != null ? child.spriteId : -1)
                + "/childName=" + Clean(child != null ? child.name : "NA")
                + "/wrapperName=" + Clean(__result.name));
        }
        catch (Exception) { p.suckObserverDrops++; p.observationDrops++; }
    }

    // #233 C: DoAmbientTalk is the owner's native selection point (string key + sequential index
    // + duration + talkPoint, decompiled/TalkingGunModifier.cs:181-184).  Read-only postfix.
    public static void ObserveTalkingTalk(TalkingGunModifier __instance, Transform __0,
        string __2, float __3, int __4)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __instance == null) return;
        try
        {
            if (p.talkingController == null) p.BindTalkingController(__instance);
            if (p.talkingController == null || __instance != p.talkingController) return;
            p.talkingOwnerTalk++;
            p.TalkingNote("talking-native-talk", "role=" + p.role
                + "/key=" + Clean(__2) + "/index=" + __4 + "/duration=" + F(__3)
                + "/talkPoint=" + Clean(__0 != null ? __0.name : "NA")
                + "/gun=" + (p.talkingGun != null ? p.talkingGun.PickupObjectId : -1));
        }
        catch (Exception) { p.talkingDrops++; p.observationDrops++; }
    }

    // #233 C: ShowTextBox is the native world-space box creation (parent == talkPoint while a
    // talking-gun line is visible, decompiled/TextBoxManager.cs:136-139).  The postfix reads the
    // call arguments; it never creates, moves or retires a box.  On the receiver role a hit is a
    // fact row only (no native talking-gun host there, so it should stay at zero).
    public static void ObserveTalkingShow(object[] __args)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __args == null) return;
        try
        {
            Vector3 world = Vector3.zero;
            Transform parent = null;
            float duration = 0f;
            string text = "";
            string audioTag = "";
            bool instant = true;
            if (__args.Length > 0 && __args[0] is Vector3) world = (Vector3)__args[0];
            if (__args.Length > 1) parent = __args[1] as Transform;
            if (__args.Length > 2 && __args[2] is float) duration = (float)__args[2];
            if (__args.Length > 3 && __args[3] is string) text = (string)__args[3];
            if (__args.Length > 4 && __args[4] is string) audioTag = (string)__args[4];
            if (__args.Length > 5 && __args[5] is bool) instant = (bool)__args[5];
            if (p.role != p.request.ownerRole)
            {
                p.talkingReceiverShowTextCalls++;
                p.TalkingNote("talking-receiver-probe", "role=" + p.role
                    + "/showTextCall=" + p.talkingReceiverShowTextCalls
                    + "/parent=" + Clean(parent != null ? parent.name : "NA")
                    + "/worldX=" + F(world.x) + "/worldY=" + F(world.y)
                    + "/text=" + TalkingText(text));
                return;
            }
            if (parent != p.talkingTalkPoint) return;
            p.talkingOwnerShows++;
            p.TalkingNote("talking-native-show", "role=" + p.role
                + "/parent=" + Clean(parent != null ? parent.name : "NA")
                + "/parentInstance=" + (parent != null ? parent.GetInstanceID() : -1)
                + "/worldX=" + F(world.x) + "/worldY=" + F(world.y) + "/worldZ=" + F(world.z)
                + "/duration=" + F(duration) + "/instant=" + instant
                + "/audioTag=" + Clean(audioTag) + "/text=" + TalkingText(text));
        }
        catch (Exception) { p.talkingDrops++; p.observationDrops++; }
    }

    // #233 C: ClearTextBox is the native clear (TalkingGunModifier.OnDisable calls
    // ClearTextBoxForReal -> ClearTextBox, decompiled/TalkingGunModifier.cs:95-110, :176-179).
    // momus plan-review F2: the native method removes the extantTextBoxMap entry before it
    // returns (:299-307), so a postfix cannot report the removed map hit.  This postfix records
    // the post-state instead: HasTextBox stays false, the box object may still exist during its
    // 0.06s scale-down, and talkPoint.childCount is read as it is (ClearTextBoxForReal destroys
    // the children after ClearTextBox returns).
    public static void ObserveTalkingClear(object[] __args)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.active || !p.functional || __args == null) return;
        if (p.role != p.request.ownerRole) return;
        try
        {
            Transform parent = __args.Length > 0 ? __args[0] as Transform : null;
            if (parent == null || parent != p.talkingTalkPoint) return;
            bool stillPresent = parent.GetComponentInChildren<TextBoxManager>(true) != null;
            p.talkingOwnerClears++;
            p.TalkingNote("talking-native-clear", "role=" + p.role
                + "/parent=" + Clean(parent.name) + "/parentInstance=" + parent.GetInstanceID()
                + "/hasTextBoxAfter=" + TextBoxManager.HasTextBox(parent)
                + "/boxObjectPresent=" + stillPresent
                + "/childCount=" + parent.childCount);
        }
        catch (Exception) { p.talkingDrops++; p.observationDrops++; }
    }

    // #233 C: 0.1s talking-gun sampler.  Owner rows carry the native text/anchor truth; receiver
    // rows carry the absence facts.  Every row is observation only (no PASS assertion) and is
    // bounded by TalkingNote (20000 rows; over-cap is a dropped sample like the other row caps).
    private void SampleTalking()
    {
        if (!functional || request.caseId != "gun-sync/mask-dialog") return;
        float now = Time.realtimeSinceStartup;
        if (now < nextTalkingSample) return;
        nextTalkingSample = now + 0.1f;
        try
        {
            if (role == request.ownerRole) SampleTalkingOwner(now);
            else SampleTalkingReceiver();
        }
        catch (Exception) { talkingDrops++; observationDrops++; }
    }

    private bool BindTalkingController(TalkingGunModifier source)
    {
        if (talkingController != null && talkingTalkPoint != null) return true;
        TalkingGunModifier controller = source;
        if (controller == null && player != null && player.CurrentGun != null)
            controller = player.CurrentGun.GetComponent<TalkingGunModifier>();
        if (controller == null || controller.talkPoint == null) return false;
        talkingController = controller;
        talkingTalkPoint = controller.talkPoint;
        talkingGun = controller.GetComponent<Gun>();
        TalkingNote("talking-native-bind", "role=" + role
            + "/gun=" + (talkingGun != null ? talkingGun.PickupObjectId : -1)
            + "/controller=" + controller.GetInstanceID()
            + "/talkPoint=" + Clean(controller.talkPoint.name)
            + "/talkPointInstance=" + controller.talkPoint.GetInstanceID()
            + "/roomsToRankUp=" + controller.roomsToRankUp
            + "/chance=" + F(controller.ChanceToGainFriendship));
        return true;
    }

    private void SampleTalkingOwner(float now)
    {
        if (talkingController == null && !BindTalkingController(null)) return;
        if (talkingController == null || player == null || talkingGun == null) return;
        bool inHand = player.CurrentGun == talkingGun;
        if (!talkingPrimed) { talkingPrimed = true; talkingInHand = inHand; }
        else if (inHand != talkingInHand)
        {
            // 切走/回切：切走触发原生 OnDisable（ClearTextBoxForReal）；回切不应重开旧框。
            // momus 计划审裁定：away/back 各开一个 >=0.5s 窗口，用 edge 区分。
            talkingInHand = inHand;
            talkingSwitchOpen = true;
            talkingSwitchUntil = now + 0.5f;
            talkingSwitchEdge = inHand ? "back" : "away";
            talkingWindowChildrenMax = 0;
            talkingWindowAnyBox = false;
        }
        bool stillInInventory = talkingGun != null && player.inventory != null
            && player.inventory.AllGuns != null && player.inventory.AllGuns.Contains(talkingGun);
        if (!talkingDropped && !stillInInventory)
        {
            // 丢枪：ForceDropGun 先 RemoveGunFromInventory/DropGun（decompiled/PlayerController.cs:2936-2955）；
            // 切枪只 SetActive(false)、不清 owner 也不移出 AllGuns（decompiled/GunInventory.cs:286-338）。
            // 窗口只用于记录清零事实，不是 PASS。
            talkingDropped = true;
            talkingDropOpen = true;
            talkingDropUntil = now + 0.5f;
            talkingWindowChildrenMax = 0;
            talkingWindowAnyBox = false;
        }
        bool hasBox = TextBoxManager.HasTextBox(talkingTalkPoint);
        int children = talkingTalkPoint.childCount;
        if (talkingSwitchOpen)
        {
            if (hasBox) talkingWindowAnyBox = true;
            if (children > talkingWindowChildrenMax) talkingWindowChildrenMax = children;
            if (now >= talkingSwitchUntil)
            {
                talkingSwitchOpen = false;
                talkingAfterSwitch++;
                TalkingNote("talking-native-after-switch", "role=" + role
                    + "/edge=" + talkingSwitchEdge
                    + "/gunActive=" + (talkingGun != null && talkingGun.gameObject != null
                        && talkingGun.gameObject.activeInHierarchy)
                    + "/hasTextBox=" + hasBox + "/childCount=" + children
                    + "/windowMaxChildCount=" + talkingWindowChildrenMax
                    + "/windowAnyTextBox=" + talkingWindowAnyBox);
            }
        }
        if (talkingDropOpen)
        {
            if (hasBox) talkingWindowAnyBox = true;
            if (children > talkingWindowChildrenMax) talkingWindowChildrenMax = children;
            if (now >= talkingDropUntil)
            {
                talkingDropOpen = false;
                talkingAfterDrop++;
                TalkingNote("talking-native-after-drop", "role=" + role
                    + "/ownerNull=" + (talkingGun != null && talkingGun.CurrentOwner == null)
                    + "/hasTextBox=" + hasBox + "/childCount=" + children
                    + "/windowMaxChildCount=" + talkingWindowChildrenMax
                    + "/windowAnyTextBox=" + talkingWindowAnyBox);
            }
        }
        if (!inHand) return;
        talkingOwnerStates++;
        TalkingNote("talking-native-state", "role=" + role
            + "/gun=" + talkingGun.PickupObjectId
            + "/hasTextBox=" + hasBox + "/childCount=" + children
            + "/childNames=" + TalkingChildNames(talkingTalkPoint)
            + "/text=" + TalkingBoxText(talkingTalkPoint)
            + "/localX=" + F(talkingTalkPoint.localPosition.x)
            + "/localY=" + F(talkingTalkPoint.localPosition.y)
            + "/localZ=" + F(talkingTalkPoint.localPosition.z)
            + "/relX=" + F(talkingTalkPoint.position.x - talkingGun.transform.position.x)
            + "/relY=" + F(talkingTalkPoint.position.y - talkingGun.transform.position.y)
            + "/flip=" + (talkingGun.sprite != null && talkingGun.sprite.FlipY)
            + "/rotationAngle=" + F(Quaternion.Angle(talkingTalkPoint.rotation, Quaternion.identity)));
    }

    private void SampleTalkingReceiver()
    {
        int slot = request.ownerRole == "A" ? 0 : 1;
        IDictionary map = Read(mod, "remoteGunVisuals") as IDictionary;
        if (map == null || !map.Contains(slot)) return;
        object state = map[slot];
        GameObject go = Read(state, "go") as GameObject;
        if (go == null) return;
        int gunId = Convert.ToInt32(Read(state, "gunId"), CultureInfo.InvariantCulture);
        if (gunId != 338) return;
        int textBoxComponents = go.GetComponentsInChildren<TextBoxManager>(true).Length;
        int textBoxChildren = 0;
        int hasTextBoxUnderVisual = 0;
        Transform[] transforms = go.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform item = transforms[i];
            if (item == null) continue;
            if (item.name.IndexOf("TextBox", StringComparison.Ordinal) >= 0) textBoxChildren++;
            if (TextBoxManager.HasTextBox(item)) hasTextBoxUnderVisual++;
        }
        string stateKey = textBoxComponents + "/" + textBoxChildren + "/" + hasTextBoxUnderVisual;
        talkingReceiverStates++;
        TalkingNote("talking-receiver-state", "role=" + role
            + "/visual=" + go.GetInstanceID() + "/gun=" + gunId
            + "/textBoxComponents=" + textBoxComponents
            + "/textBoxChildren=" + textBoxChildren
            + "/hasTextBoxUnderVisual=" + hasTextBoxUnderVisual);
        if (stateKey != lastTalkingReceiver)
        {
            lastTalkingReceiver = stateKey;
            talkingReceiverAbsent++;
            TalkingNote("talking-receiver-absent", "role=" + role
                + "/visual=" + go.GetInstanceID() + "/gun=" + gunId
                + "/textBoxComponents=" + textBoxComponents
                + "/textBoxChildren=" + textBoxChildren
                + "/hasTextBoxUnderVisual=" + hasTextBoxUnderVisual
                + "; 0 consumer observed, fact row not pass");
        }
    }

    private static string TalkingChildNames(Transform parent)
    {
        if (parent == null) return "NA";
        List<string> names = new List<string>();
        int count = parent.childCount;
        for (int i = 0; i < count && i < 4; i++)
        {
            Transform child = parent.GetChild(i);
            names.Add(child != null ? child.name : "null");
        }
        if (count > 4) names.Add("+" + (count - 4));
        return names.Count == 0 ? "-" : Clean(String.Join(",", names.ToArray()));
    }

    private static string TalkingBoxText(Transform parent)
    {
        if (parent == null) return "-";
        TextBoxManager box = parent.GetComponentInChildren<TextBoxManager>(true);
        if (box == null) return "-";
        object mesh = null;
        try { mesh = Read(box, "textMesh"); } catch (Exception) { mesh = null; }
        tk2dTextMesh textMesh = mesh as tk2dTextMesh;
        if (textMesh == null) return "NA";
        return TalkingText(textMesh.text);
    }

    private static string TalkingText(string text)
    {
        if (string.IsNullOrEmpty(text)) return "-";
        string flat = text.Replace("\r", " ").Replace("\n", " ").Trim();
        if (flat.Length > 240) flat = flat.Substring(0, 240) + "...";
        return Clean(flat);
    }

    private bool TalkingNote(string kind, string detail)
    {
        if (talkingRows >= 20000) { talkingDrops++; observationDrops++; return false; }
        talkingRows++;
        Note(kind, detail);
        return true;
    }

    private void SampleSuckImages()
    {
        if (request.caseId != "gun-sync/big-shotgun-reload" || !functional) return;
        if (Time.realtimeSinceStartup < nextSuckSample) return;
        nextSuckSample = Time.realtimeSinceStartup + 0.1f;
        if (role == request.ownerRole) SampleNativeSuckImages();
        else SampleRemoteSuckProxies();
    }

    private void SampleNativeSuckImages()
    {
        Vector3 root = player != null ? player.transform.position : Vector3.zero;
        for (int i = 0; i < suckNativeEvents.Count; i++)
        {
            SuckNativeEvent e = suckNativeEvents[i];
            if (e == null) continue;
            if (e.wrapper != null)
            {
                Vector3 wrapperRelative = e.wrapper.position - root;
                Vector3 spriteRelative = e.sprite != null
                    ? e.sprite.transform.position - root : wrapperRelative;
                e.samples++;
                e.lastRelative = spriteRelative;
                Note("native-suck-sample", "role=" + role + "/guid=" + e.enemyGuid + "/gun=" + e.gunId
                    + "/wrapperX=" + F(wrapperRelative.x) + "/wrapperY=" + F(wrapperRelative.y)
                    + "/spriteX=" + F(spriteRelative.x) + "/spriteY=" + F(spriteRelative.y)
                    + "/rotZ=" + F(e.sprite != null ? e.sprite.transform.eulerAngles.z : 0f)
                    + "/sx=" + F(e.sprite != null ? e.sprite.transform.lossyScale.x : 1f)
                    + "/sy=" + F(e.sprite != null ? e.sprite.transform.lossyScale.y : 1f)
                    + "/collection=" + Clean(e.sprite != null && e.sprite.Collection != null
                        ? e.sprite.Collection.name : "NA")
                    + "/spriteId=" + (e.sprite != null ? e.sprite.spriteId : -1)
                    + "/age=" + F(Time.realtimeSinceStartup - e.createdAt));
                continue;
            }
            if (e.destroyed) continue;
            e.destroyed = true;
            Vector3 handAtDestroy = e.handRelative;
            Vector3 muzzleAtDestroy = e.muzzleRelative;
            if (e.gun != null)
            {
                if (e.gun.PrimaryHandAttachPoint != null)
                    handAtDestroy = e.gun.PrimaryHandAttachPoint.position - root;
                if (e.gun.barrelOffset != null)
                    muzzleAtDestroy = e.gun.barrelOffset.position - root;
            }
            Note("native-suck-destroy", "role=" + role + "/guid=" + e.enemyGuid + "/gun=" + e.gunId
                + "/duration=" + F(Time.realtimeSinceStartup - e.createdAt) + "/samples=" + e.samples
                + "/lastX=" + F(e.lastRelative.x) + "/lastY=" + F(e.lastRelative.y)
                + "/handX=" + F(handAtDestroy.x) + "/handY=" + F(handAtDestroy.y)
                + "/muzzleX=" + F(muzzleAtDestroy.x) + "/muzzleY=" + F(muzzleAtDestroy.y)
                + "/startX=" + F(e.startRelative.x) + "/startY=" + F(e.startRelative.y));
        }
        while (suckNativeEvents.Count > 16) suckNativeEvents.RemoveAt(0);
    }

    private void SampleRemoteSuckProxies()
    {
        int slot = request.ownerRole == "A" ? 0 : 1;
        IDictionary map = Read(mod, "remoteBigShotgunCopies") as IDictionary;
        if (map == null) return;
        IDictionary guns = Read(mod, "remoteGunVisuals") as IDictionary;
        GameObject body = null;
        if (guns != null && guns.Contains(slot))
        {
            object gunState = guns[slot];
            if (gunState != null) body = Read(gunState, "body") as GameObject;
        }
        Vector3 root = body != null ? body.transform.position : Vector3.zero;
        HashSet<int> seen = new HashSet<int>();
        foreach (DictionaryEntry entry in map)
        {
            object visual = entry.Value;
            if (visual == null || Convert.ToBoolean(Read(visual, "End"))) continue;
            GameObject copy = Read(visual, "Root") as GameObject;
            tk2dBaseSprite sprite = Read(visual, "Sprite") as tk2dBaseSprite;
            if (copy == null || sprite == null) continue;
            int id = copy.GetInstanceID();
            seen.Add(id);
            if (!suckProxyFirstSeen.ContainsKey(id)) suckProxyFirstSeen[id] = Time.realtimeSinceStartup;
            Vector3 relative = sprite.transform.position - root;
            Note("remote-suck-sample", "role=" + role + "/id=" + id + "/name=" + Clean(copy.name)
                + "/slot=" + slot
                + "/x=" + F(relative.x) + "/y=" + F(relative.y) + "/z=" + F(relative.z)
                + "/rotZ=" + F(copy.transform.eulerAngles.z)
                + "/sx=" + F(copy.transform.lossyScale.x)
                + "/sy=" + F(copy.transform.lossyScale.y)
                + "/collection=" + Clean(sprite.Collection != null ? sprite.Collection.name : "NA")
                + "/spriteId=" + sprite.spriteId
                + "/offsetX=" + F(sprite.transform.localPosition.x)
                + "/offsetY=" + F(sprite.transform.localPosition.y)
                + "/age=" + F(Time.realtimeSinceStartup - suckProxyFirstSeen[id]));
            suckProxyRows++;
        }
        List<int> retired = null;
        foreach (KeyValuePair<int, float> kv in suckProxyFirstSeen)
            if (!seen.Contains(kv.Key))
            {
                if (retired == null) retired = new List<int>();
                retired.Add(kv.Key);
            }
        if (retired == null) return;
        for (int i = 0; i < retired.Count; i++)
        {
            int id = retired[i];
            Note("remote-suck-destroy", "role=" + role + "/id=" + id
                + "/age=" + F(Time.realtimeSinceStartup - suckProxyFirstSeen[id]));
            suckProxyFirstSeen.Remove(id);
        }
    }

    private void CloseObservers()
    {
        // #232: one bounded summary line.  A zero row count is recorded as a missing sample
        // (UNCOVERED), never as a zero measurement or a pass; the receiver legitimately has no
        // lock-vfx rows because it never owns a native Predator controller (N6).
        if (functional && request.caseId == "gun-sync/predator-lock")
        {
            Note("native-predator-hook-count", "handoffRows=" + predatorHandoffRows
                + "/lockVfxRows=" + predatorLockVfxRows
                + "/lockVfxFiltered=" + predatorLockVfxFiltered
                + "/drops=" + predatorHookDrops);
            if (predatorHandoffRows == 0)
                Note("native-predator-handoff-missing",
                    "no AssignTargetManually call observed in this window; UNCOVERED, not zero");
            if (predatorLockVfxRows == 0)
                Note("native-predator-lock-vfx-absent",
                    "no VFX_LockOn_Predator spawn observed on this end; record only, not zero/pass");
        }
        // #233 C: one bounded summary line.  Zero talking rows is a missing sample (UNCOVERED),
        // never a zero measurement or a pass; the receiver legitimately has no native talking-gun
        // host, so its rows record the absence facts instead.
        if (functional && request.caseId == "gun-sync/mask-dialog")
        {
            Note("native-talking-count", "ownerTalk=" + talkingOwnerTalk
                + "/ownerShows=" + talkingOwnerShows + "/ownerClears=" + talkingOwnerClears
                + "/ownerStates=" + talkingOwnerStates
                + "/afterSwitch=" + talkingAfterSwitch + "/afterDrop=" + talkingAfterDrop
                + "/receiverStates=" + talkingReceiverStates
                + "/receiverAbsent=" + talkingReceiverAbsent
                + "/receiverShowTextCalls=" + talkingReceiverShowTextCalls
                + "/rows=" + talkingRows + "/drops=" + talkingDrops);
            if (talkingRows == 0)
                Uncovered("talking-observations: 0 rows in this window; C sampler has no evidence, not zero");
        }
        foreach (KeyValuePair<string, int> count in nativeCalls)
            Note("native-call-count", count.Key + "=" + count.Value);
        foreach (KeyValuePair<string, int> count in hoverEventCounts)
            Note("native-hover-count-total", count.Key + "=" + count.Value);
        if (frames != null) { frames.Dispose(); frames = null; }
        if (visuals != null) { visuals.Dispose(); visuals = null; }
        if (wire != null) { wire.Dispose(); wire = null; }
        if (hover != null) { hover.Dispose(); hover = null; }
    }
}
