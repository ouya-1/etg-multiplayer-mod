// #114 Gunon native Past-scene observer. Shared native attack/damage is unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation GunonObservation = new BossPresentationFixtureObservation();
    private readonly List<string> GunonNativeLog = new List<string>();
    private int GunonDeathClipFrames;
    private int GunonPostDeathClipFrames;
    private int GunonEndingObjects;
    private int GunonReplayExits;
    private int GunonEndingFailures;
    private string GunonLastClip = "-";
    private readonly List<string> GunonClipNamesSeen = new List<string>();
    private string GunonLastActor = "-";
    private string GunonSampledIdentity = "-";
    private bool GunonVisualStartSeen;
    private bool GunonDeathShowBegun;
    private bool GunonCompletionLogged;
    private string GunonGullComponentSeen = "-";
    // #332 / #114 remaining dimensions. PostEvent returning an id is not audibility; the Wwise
    // playing-id list plus a source play position that actually advances is. These counters are
    // fixture observations only; they never change product audio behaviour.
    private readonly HashSet<uint> GunonAudioPlayingIds = new HashSet<uint>();
    private readonly Dictionary<uint, int> GunonAudioLastPosition = new Dictionary<uint, int>();
    private int GunonAudioAdvancedIds;
    private int GunonAudioObservedFrames;
    private int GunonAudioPollErrors;
    private readonly HashSet<uint> GunonAudioPositionUnsupported = new HashSet<uint>();
    private int GunonAudioPositionUnsupportedCount;
    private readonly Dictionary<uint, int> GunonAudioVoiceFrames = new Dictionary<uint, int>();
    private readonly HashSet<uint> GunonAudioSustainedVoices = new HashSet<uint>();
    private int GunonAudioSustainedCount;
    private readonly List<string> GunonAudioPositionDiagnostics = new List<string>();
    private static bool GunonDeathExplosionPosted;
    private bool GunonEndingSpriteAnimated;
    private int GunonEndingSpriteTextures;
    private int GunonEndingSpriteLastId;
    private bool GunonEndingLightSeen;
    private bool GunonDeathShakeSeen;
    private bool GunonFadeSeen;
    private float GunonFadeMin = 1f;
    private float GunonFadeMax = 1f;
    private bool GunonZeroScaleSeen;
    private bool GunonEndingInputLockSeen;
    private bool GunonVignetteSeen;
    private bool GunonCreditsSeen;
    private bool GunonVictoryPageSeen;
    private bool GunonManualCameraSeen;
    private int GunonAttachedExplosions;
    private readonly HashSet<int> GunonExplosionObjects = new HashSet<int>();
    private string GunonTransitionClip = "-";
    private int GunonTransitionActor;
    private readonly List<int> GunonLibraryDumped = new List<int>();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-gunon-room", issue = 114,
            bossGuid = "39dca963ae2b4688b016089d926308ab", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_bullet", expectedRoom = "ROOM_D",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveGunonPresentation(room); },
        GunonObservation);
    }

    private IEnumerator ObserveGunonPresentation(RoomHandler room)
    {
        // R16 defect: the 120 s window outlived the fixture. The observer started at t=26 s, the
        // fight ended and the fixture tore down at t=95 s, so the coroutine was killed 50 s before its
        // own deadline and never wrote a verdict -- while three heartbeats had already recorded the
        // replay completing. Bound the window by what the fixture actually reaches.
        // R28 defect: a fixed 55 s window closed BEFORE the show it was meant to judge. With the
        // lower-damage fixture gun the kill landed at t=77 s; the observer expired at 91 s while the
        // native post-death hold (10*0.3 s + 7.3 s + 1 + 1.6 + 2 s, GunonDeathController.cs:37-80)
        // only triggers the ending at ~92 s. It then reported endingObjects=0 for an ending that
        // started seconds later. Anchor the window to the kill instead of the room entry: combat is
        // not part of this observation, the death show is.
        float until = Time.realtimeSinceStartup + 240f;
        // The window must fit inside the fixture's own post-kill hold, otherwise teardown kills the
        // observer before it can write a verdict (R36: core-complete at t=82 s, fixture done at 111 s,
        // no GUNON-OBSERVE status line and the receipt stayed at its default). 45 s hold minus a
        // margin is the largest window that is guaranteed to finalize.
        float window = Mathf.Min(BossFixtureRegistrationIdentity.observationSeconds,
            Mathf.Max(10f, BossFixturePostKillHoldSeconds - 8f));
        float untilForCombat = Time.realtimeSinceStartup + 240f;
        while (!GunonDeathShowBegun && Time.realtimeSinceStartup < untilForCombat
               && BossFixtureProblem == null)
        {
            SampleGunonPresentation(room, "combat");
            yield return null;
        }
        until = Time.realtimeSinceStartup + window;
        BossFixtureLogBoth("GUNON-OBSERVE begin window=" + window.ToString("0.0")
            + " configured=" + BossFixtureRegistrationIdentity.observationSeconds);
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            SampleGunonPresentation(room, "observer");
            // R14 defect: the exit counters were only read AFTER this loop, so the early-exit test
            // below could never be true. The observer then ran its full 120 s budget and was killed by
            // teardown before it could finalize, which is why no GUNON-OBSERVE line was ever written
            // and the receipt kept the default "unobserved" observation even on a clean run.
            GunonReplayExits = (int)(Field<long>("gunonReplayCompleted") + Field<long>("gunonReplayAborted"));
            GunonEndingFailures = (int)Field<long>("gunonReplayEndingFailures");
            // R34 lesson: breaking at the FIRST complete observation cut off the entire second half of
            // the ending (credits, victory page, final fades), so those cells could only ever report
            // UNOBSERVED. Keep sampling until the kill-anchored window ends; the verdict is taken from
            // the whole window, not from the first frame that satisfied it.
            if (GunonObservationComplete() && !GunonCompletionLogged)
            {
                GunonCompletionLogged = true;
                BossFixtureLogBoth("GUNON-OBSERVE core-complete t=" + Time.realtimeSinceStartup.ToString("0.00")
                    + " continuing for credits/victory-page evidence");
            }
            // A silent observer is indistinguishable from a dead one; report progress on the same
            // bounded schedule the fixture uses elsewhere so a missing line is decidable.
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("GUNON-OBSERVE heartbeat death=" + GunonDeathClipFrames
                    + " postdeath=" + GunonPostDeathClipFrames + " ending=" + GunonEndingObjects
                    + " exits=" + GunonReplayExits + " failures=" + GunonEndingFailures
                    + " starts=" + Field<long>("gunonReplayStarted")
                    + " clip=" + GunonLastClip + " actor=" + GunonLastActor
                    + " clips=[" + string.Join(",", GunonClipNamesSeen.ToArray()) + "]"
                    + " sampled=" + GunonSampledIdentity
                    + " actors=[" + GunonAllGunonActors() + "]");
            }
            yield return null;
        }
        SampleGunonPresentation(room, "final");
        // R28 library dump: Gunon's animation library on BOTH ends contains exactly
        // [.., die, .., death_win, death_win_glow, blank] and no "postdeath" clip at all. The native
        // PlayUntilCancelled("postdeath") call (GunonDeathController.cs:71) therefore resolves to a
        // null clip and AIAnimator.Play returns false without playing anything
        // (AIAnimator.cs:585-600) -- on the unmodified host too. Demanding a postdeath clip here
        // asked for a stage the original game never plays. The body requirement is the death family
        // only; the post-death hold is evidenced by the ending, not by a clip that does not exist.
        bool body = GunonDeathClipFrames > 0;
        // Role asymmetry is native, not a product gap: the client runs the product's replay lease, but
        // the host keeps its unmodified native death chain. There is no replay lease on the host, and
        // its ending coroutine legitimately waits at the victory Ammonomicon page until a human closes
        // it (BulletPastRoomController.cs:417). Requiring a host replay exit therefore made every host
        // verdict INCOMPLETE no matter how well the show played. Host retirement is the native body
        // being gone; the client's is its lease exiting with the ledger reclaimed exactly once.
        bool retired = GunonObservationComplete();
        bool ending = GunonVisualStartSeen && GunonEndingFailures == 0;
        GunonObservation.N1 = body ? "observed:death-clip-family" : "INCOMPLETE(gunon-death-clip-not-observed)";
        GunonObservation.N1 += GunonPostDeathClipFrames > 0
            ? "+postdeath-clip" : "(no-postdeath-clip-in-native-library)";
        GunonObservation.N2 = ending ? "observed:native-ending-start" : "INCOMPLETE(native-ending-not-observed)";
        // #114 N4 particle/attached-object cell and the death screen-effect cell now have direct
        // observations instead of a blanket UNOBSERVED. A zero count is reported as a zero count with
        // the sampling method named, not silently turned into a pass.
        GunonObservation.N3 = "attachedDeathVfx=" + GunonAttachedExplosions
            + " distinctObjects=" + GunonExplosionObjects.Count
            + (GunonAttachedExplosions > 0 ? " observed:sprite-attached-explosions"
                : " UNOBSERVED(no-vfx-named-child-sampled)");
        GunonObservation.N3 += ";screen fadeSeen=" + GunonFadeSeen
            + " fadeMin=" + GunonFadeMin.ToString("0.00") + " fadeMax=" + GunonFadeMax.ToString("0.00")
            + " shakeSeen=" + GunonDeathShakeSeen + " zeroScaleSeen=" + GunonZeroScaleSeen
            + " vignetteSeen=" + GunonVignetteSeen;
        GunonObservation.N5 = "deathExplosionPosted=" + GunonDeathExplosionPosted
            + " playingIds=" + GunonAudioPlayingIds.Count
            + " advancingPositions=" + GunonAudioAdvancedIds
            + " pollErrors=" + GunonAudioPollErrors
            + " positionUnsupported=" + GunonAudioPositionUnsupportedCount
            + " sustainedVoices=" + GunonAudioSustainedCount
            + " positionDiag=[" + string.Join(",", GunonAudioPositionDiagnostics.ToArray()) + "]"
            + " hookInstalled=" + GunonPostEventHookInstalled
            + (GunonAudioAdvancedIds > 0 ? " observed:wwise-source-position-advances"
                : GunonAudioSustainedCount > 0 ? " observed:wwise-voice-alive-across-frames"
                : " UNOBSERVED(no-live-voice-evidence)");
        GunonObservation.N5 += ";musicSwitch=" + GunonMusicSwitchSeen + " musicEnd=" + GunonMusicEndSeen
            + " last=" + GunonMusicLastName;
        GunonObservation.notes2 = "endingSpriteTextures=" + GunonEndingSpriteTextures
            + " endingSpriteAnimated=" + GunonEndingSpriteAnimated
            + " endingLight=" + GunonEndingLightSeen + " manualCamera=" + GunonManualCameraSeen
            + " endingInputLock=" + GunonEndingInputLockSeen + " creditsInputLock=" + GunonCreditsSeen
            + " victoryPage=" + GunonVictoryPageSeen
            + " agunimTeardownGuards=" + GunonAgunimTeardownGuards
            + " musicEmitter=" + GunonGullIdentityFacts
            + " gullComponentOnBoss=" + GunonGullComponentSeen
            + " events=[" + string.Join(",", GunonPostedEvents.ToArray()) + "]";
        GunonObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replay-exit-and-ledger-reclaimed")
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replay-exit-not-observed)");
        // Do not let a lingering zero-scale pause decide the verdict: the native freeze frame stops
        // Unity's scaled-wait coroutines, so a final read taken on the very last frame can miss facts
        // that were already established during the run.
        GunonObservation.status = body && ending && retired ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(gunon-native-observation)";
        GunonReplayExits = (int)(Field<long>("gunonReplayCompleted") + Field<long>("gunonReplayAborted"));
        GunonEndingFailures = (int)Field<long>("gunonReplayEndingFailures");
        GunonObservation.notes = "productStarts=" + Field<long>("gunonReplayStarted")
            + " endingHandoffs=" + Field<long>("gunonReplayEndingHandoffs")
            + " replayCompleted=" + Field<long>("gunonReplayCompleted")
            + " replayAborted=" + Field<long>("gunonReplayAborted")
            + " retiring=" + GunonRetiringFacts();;
        BossFixtureLogBoth("GUNON-OBSERVE status=" + GunonObservation.status
            + " deathFrames=" + GunonDeathClipFrames + " postdeathFrames=" + GunonPostDeathClipFrames
            + " endingObjects=" + GunonEndingObjects + " exits=" + GunonReplayExits
            + " endingFailures=" + GunonEndingFailures);
        BossFixtureObserverFinalized++;
    }


    // Death-stage attached explosion VFX, continuous shake and screen fades. Native references:
    // GunonDeathController.cs:37-56 (10 explosionVFX attached to the boss sprite), :38
    // (DoContinuousScreenShake with the controller as source), :51/:72/:74/:76/:78 (Pixelator fades).
    private void SampleGunonDeathEffects(AIActor boss)
    {
        try
        {
            if (boss != null && boss.sprite != null)
            {
                Transform root = boss.sprite.transform;
                for (int i = 0; i < root.childCount; i++)
                {
                    Transform child = root.GetChild(i);
                    if (child == null || child.name == null) continue;
                    if (child.name.IndexOf("explos", StringComparison.OrdinalIgnoreCase) < 0
                        && child.name.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (GunonExplosionObjects.Add(child.GetInstanceID())) GunonAttachedExplosions++;
                }
            }
        }
        catch (Exception) { }
        try
        {
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            // CameraController exposes the shake offset (ScreenShakeVector), not an "is shaking" flag.
            if (camera != null && camera.ScreenShakeVector.sqrMagnitude > 0.000001f) GunonDeathShakeSeen = true;
            if (camera != null && camera.ManualControl) GunonManualCameraSeen = true;
        }
        catch (Exception) { }
        try
        {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < GunonFadeMin) GunonFadeMin = fade;
                if (fade > GunonFadeMax) GunonFadeMax = fade;
                if (GunonDeathShowBegun && fade < 0.98f) GunonFadeSeen = true;
                if (Pixelator.Instance.vignettePower > 1.01f) GunonVignetteSeen = true;
            }
        }
        catch (Exception) { }
        if (Time.timeScale == 0f) GunonZeroScaleSeen = true;
    }

    // Ending objects: BulletPastRoomController.TriggerBulletmanEnding_CR creates a dynamic
    // tk2dSpriteFromTexture named "ending sprite" (:373-387), animates it by swapping textures every
    // 0.175 s (AnimateBulletmanEnding :420-437) and adds an AdditionalBraveLight (:384-387).
    // Observing the texture actually change is what separates "object exists" from "pixel ending plays".
    private void SampleGunonEndingPresentation()
    {
        try
        {
            UnityEngine.Object[] sprites = UnityEngine.Object.FindObjectsOfType(typeof(tk2dSpriteFromTexture));
            for (int i = 0; i < sprites.Length; i++)
            {
                tk2dSpriteFromTexture sprite = sprites[i] as tk2dSpriteFromTexture;
                if (sprite == null || sprite.gameObject.name != "ending sprite") continue;
                GunonEndingObjects++;
                GunonVisualStartSeen = true;
                Texture texture = sprite.texture;
                int id = texture == null ? 0 : texture.GetInstanceID();
                if (id != 0 && id != GunonEndingSpriteLastId)
                {
                    if (GunonEndingSpriteLastId != 0) GunonEndingSpriteAnimated = true;
                    GunonEndingSpriteLastId = id;
                    GunonEndingSpriteTextures++;
                }
                if (sprite.GetComponent<AdditionalBraveLight>() != null) GunonEndingLightSeen = true;
            }
        }
        catch (Exception) { }
        try
        {
            PlayerController[] players = GameManager.Instance == null ? null : GameManager.Instance.AllPlayers;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null) continue;
                    string keys = BossFixtureInputOverrideKeys();
                    if (keys.IndexOf("ending", StringComparison.Ordinal) >= 0) GunonEndingInputLockSeen = true;
                    if (keys.IndexOf("time tube", StringComparison.Ordinal) >= 0) GunonCreditsSeen = true;
                }
            }
        }
        catch (Exception) { }
        try
        {
            if (AmmonomiconController.Instance != null && AmmonomiconController.Instance.IsOpen)
                GunonVictoryPageSeen = true;
        }
        catch (Exception) { }
    }

    // Audibility evidence: enumerate the Wwise playing ids on every Gunon body and on the global
    // audio object, then require a source play position that increases for the same playing id.
    // A PostEvent call or a non-zero returned id alone proves neither a started voice nor audible output.
    private void SampleGunonAudio(AIActor boss)
    {
        try
        {
            if (boss != null) GunonPollAudioObject(boss.gameObject);
            GunonAudioObservedFrames++;
        }
        catch (Exception) { GunonAudioPollErrors++; }
    }

    private void GunonPollAudioObject(GameObject target)
    {
        if (target == null) return;
        uint count = 0;
        AKRESULT query = AkSoundEngine.GetPlayingIDsFromGameObject(target, ref count, null);
        if (query != AKRESULT.AK_Success || count == 0 || count > 64) return;
        uint[] ids = new uint[count];
        query = AkSoundEngine.GetPlayingIDsFromGameObject(target, ref count, ids);
        if (query != AKRESULT.AK_Success) return;
        for (int i = 0; i < count; i++)
        {
            uint id = ids[i];
            if (id == 0) continue;
            GunonAudioPlayingIds.Add(id);
            int position;
            AKRESULT positionResult = AkSoundEngine.GetSourcePlayPosition(id, out position, true);
            if (GunonAudioPositionDiagnostics.Count < 24)
            {
                string row = id + ":" + positionResult + "@" + position;
                if (GunonAudioPositionDiagnostics.IndexOf(row) < 0) GunonAudioPositionDiagnostics.Add(row);
            }
            // A voice that Wwise cannot give a source position for (music, streamed or virtual voices)
            // is still a live voice: its presence in the playing-id list over consecutive frames is
            // itself evidence. Count that separately instead of calling it silence.
            if (positionResult != AKRESULT.AK_Success)
            {
                if (GunonAudioPositionUnsupported.Add(id)) GunonAudioPositionUnsupportedCount++;
                int frames;
                GunonAudioVoiceFrames.TryGetValue(id, out frames);
                GunonAudioVoiceFrames[id] = frames + 1;
                if (frames + 1 >= 3 && GunonAudioSustainedVoices.Add(id)) GunonAudioSustainedCount++;
                continue;
            }
            int previous;
            if (GunonAudioLastPosition.TryGetValue(id, out previous))
            {
                if (position > previous)
                {
                    GunonAudioLastPosition[id] = position;
                    GunonAudioAdvancedIds++;
                }
            }
            else GunonAudioLastPosition[id] = position;
        }
    }


    // ------------------------------------------------------------------ #114 script-direct audio
    // GunonDeathController.OnBossDeath calls AkSoundEngine.PostEvent directly (:29), and the
    // authored-audio channel only hooks tk2d/AIAnimator animation events, not this callsite. Observe
    // the real callsite in the FIXTURE (product code is not patched by this), then require a Wwise
    // playing id whose source position advances before calling the death sound audible.
    private static readonly List<string> GunonPostedEvents = new List<string>();
    private static int GunonPostEventHookInstalled;
    private static int GunonMusicSwitchSeen;
    private static int GunonMusicEndSeen;
    private static string GunonMusicLastName = "-";

    private void InstallGunonPresentationDiagnostics(Harmony observation)
    {
        // Awake runs BEFORE RegisterBossPresentationFixture fills BossFixtureRegistrationIdentity, so
        // dereferencing it here killed the whole probe (R33 STARTUP_NO_FRAME_HEARTBEAT). Select by the
        // launch argument, the same way the other fixture diagnostics do.
        if (BossFixtureInstance != "boss-presentation-gunon-room") return;
        try
        {
            observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                    new Type[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforePostEvent"));
            GunonPostEventHookInstalled = 1;
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK post-event FAILED " + error.GetType().Name + " " + error.Message);
            GunonPostEventHookInstalled = -1;
        }
        // Fixture-only teardown guard. AgunimDeathController destroys the intro doer
        // (decompiled/AgunimDeathController.cs:38) and ClearEnemies() destroys the whole Past scene at
        // plugin OnDestroy; AgunimIntroDoer.OnDestroy then dereferences cameraPoint.gameObject after
        // the cameraPoint object is already gone (decompiled/AgunimIntroDoer.cs:135-153). That native
        // null reference made R31 (host) and R34 (client) FAIL after the Gunon observation had already
        // completed. This guard runs ONLY inside the probe, skips just the dead camera cleanup, and
        // leaves every other native destroy step alone. The product is not patched and the runner's
        // RUNTIME_EXCEPTION gate is not relaxed: an unhandled exception still fails the run.
        try
        {
            observation.Patch(AccessTools.Method(typeof(AgunimIntroDoer), "ModifyCamera",
                    new Type[] { typeof(bool) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonAgunimCameraTeardownGuard"));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK agunim-teardown-guard FAILED " + error.GetType().Name);
        }
        try
        {
            observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                    new Type[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforeSwitchToBossMusic"));
            observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforeEndBossMusic"));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK music FAILED " + error.GetType().Name + " " + error.Message);
        }
    }

    public static void GunonBeforePostEvent(string __0, GameObject __1)
    {
        if (GunonPostedEvents.Count < 256) GunonPostedEvents.Add(__0 ?? "<null>");
        if (string.Equals(__0, "Play_BOSS_lichB_explode_01", StringComparison.Ordinal)) GunonDeathExplosionPosted = true;
    }

    public static void GunonBeforeSwitchToBossMusic(string __0, GameObject __1)
    {
        GunonMusicSwitchSeen++;
        GunonMusicLastName = __0 ?? "<null>";
        GunonBeforeGullMusic(__0, __1);
    }

    public static void GunonBeforeEndBossMusic() { GunonMusicEndSeen++; }

    private static int GunonAgunimTeardownGuards;
    // Cross-boss identity diagnostic: on the Gunon run the client played Play_MUS_Boss_Theme_Gull.
    // Record whether the bit came from the host frame or from a component present on the replica,
    // instead of guessing which side is wrong.
    private static string GunonGullIdentityFacts = "-";

    public static void GunonBeforeGullMusic(string __0, GameObject __1)
    {
        if (instance == null || instance.BossFixtureInstance != "boss-presentation-gunon-room") return;
        GunonGullIdentityFacts = "event=" + __0 + " emitter=" + (__1 == null ? "null" : __1.name);
        instance.BossFixtureLogBoth("GUNON-GULL-MUSIC " + GunonGullIdentityFacts);
    }
    public static bool GunonAgunimCameraTeardownGuard(AgunimIntroDoer __instance, bool value)
    {
        if (value || __instance == null) return true;
        // Only the cleanup direction can hit the dead reference; cameraPoint == null is the exact
        // precondition of the native NullReferenceException, and skipping then is a no-op anyway.
        // R36: `cameraPoint != null` used C# null, but a destroyed Unity object is not C#-null. The
        // native code then reaches RemoveFocusPoint(cameraPoint.gameObject) on a fake-null object.
        // Compare with UnityEngine.Object so fake-null is treated as missing too. The camera itself
        // must be Unity-checked for the same reason (teardown destroys it before this component).
        if (__instance.cameraPoint != null && (UnityEngine.Object)__instance.cameraPoint != null
            && GameManager.HasInstance && GameManager.Instance.MainCameraController != null
            && (UnityEngine.Object)GameManager.Instance.MainCameraController != null) return true;
        CameraController camera = GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
            && !GameManager.IsReturningToBreach ? GameManager.Instance.MainCameraController : null;
        if (camera != null && (UnityEngine.Object)camera != null)
        {
            camera.LockToRoom = false; camera.PreventAimLook = false;
        }
        GunonAgunimTeardownGuards++;
        return false;
    }

    private bool GunonObservationComplete()
    {
        if (GunonDeathClipFrames <= 0 || !GunonVisualStartSeen) return false;
        if (role == "A") return BossFixtureFindPastBossStrict() == null;
        if (GunonReplayExits <= 0) return false;
        string ledger = GunonRetiringFacts();
        return ledger.IndexOf("disposed=1", StringComparison.Ordinal) >= 0
            && ledger.IndexOf("mismatches=0", StringComparison.Ordinal) >= 0
            && ledger.IndexOf("active=0", StringComparison.Ordinal) >= 0;
    }

    // Every Gunon-GUID body alive on this end, with the fact that decides the question: is its sprite
    // actually rendering? The product drives its replicated EtgmEnemy_<id>; the fixture samples the
    // native scene actor. If only one of them is visible, that decides whether a frozen client show is
    // a product defect (animating a hidden body) or a fixture mistake (sampling the wrong one).
    // The Gunon body this end actually draws. Prefers a rendering actor; ties fall back to the strict
    // finder so the host path is unchanged.
    private AIActor GunonVisibleActor()
    {
        try
        {
            List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
            if (havers != null)
            {
                AIActor visible = null;
                for (int i = 0; i < havers.Count; i++)
                {
                    HealthHaver health = havers[i];
                    AIActor actor = health == null || health.aiAnimator == null ? null : health.aiActor;
                    if (actor == null) continue;
                    if (!string.Equals(actor.EnemyGuid, BossFixtureBossGuid, StringComparison.OrdinalIgnoreCase)) continue;
                    tk2dBaseSprite sprite = actor.sprite;
                    if (sprite == null || sprite.renderer == null || !sprite.renderer.enabled) continue;
                    // Prefer the replica when both render: it is the body the product animates.
                    if (visible == null || actor.ParentRoom == null) visible = actor;
                }
                if (visible != null) return visible;
            }
        }
        catch (Exception) { }
        return BossFixtureFindPastBossStrict();
    }

    private string GunonAllGunonActors()
    {
        try
        {
            List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
            if (havers == null) return "none";
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < havers.Count; i++)
            {
                HealthHaver health = havers[i];
                AIActor actor = health == null ? null : health.aiAnimator == null ? null : health.aiActor;
                if (actor == null) continue;
                if (!string.Equals(actor.EnemyGuid, BossFixtureBossGuid, StringComparison.OrdinalIgnoreCase)) continue;
                tk2dSpriteAnimator animator = actor.spriteAnimator;
                bool rendererVisible = false;
                try
                {
                    tk2dBaseSprite sprite = actor.sprite;
                    if (sprite != null && sprite.renderer != null) rendererVisible = sprite.renderer.enabled;
                }
                catch (Exception) { }
                if (text.Length > 0) text.Append(';');
                text.Append(actor.gameObject.name).Append('#').Append(actor.GetInstanceID())
                    .Append(" hp=").Append(health.GetCurrentHealth().ToString("0"))
                    .Append(" room=").Append(actor.ParentRoom == null ? "null" : "set")
                    .Append(" rend=").Append(rendererVisible ? 1 : 0)
                    .Append(" playing=").Append(animator != null && animator.Playing)
                    .Append(" clip=").Append(animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "-")
                    .Append(" facing=").Append(actor.aiAnimator == null ? "-" : actor.aiAnimator.FacingDirection.ToString("0.0"));
            }
            return text.Length == 0 ? "none" : text.ToString();
        }
        catch (Exception error) { return "unreadable:" + error.GetType().Name; }
    }

    private string GunonRetiringFacts()
    {
        try
        {
            object ledger = Field<object>("retiringVisuals");
            if (ledger == null) return "MISSING(ledger)";
            Type type = ledger.GetType();
            return "disposed=" + type.GetProperty("Disposed").GetValue(ledger, null)
                + " mismatches=" + type.GetProperty("Mismatches").GetValue(ledger, null)
                + " active=" + type.GetProperty("Active").GetValue(ledger, null);
        }
        catch (Exception error) { return "UNOBSERVED(" + error.GetType().Name + ")"; }
    }

    internal void SampleGunonPresentation(RoomHandler room, string phase)
    {
        // R26 evidence: the client runs TWO Gunon bodies. The native scene actor
        // BossFinalBullet_Gunon(Clone) has rend=0 (its sprite renderer is off) while the product's own
        // replicated EtgmEnemy_<id> has rend=1 and is the one actually drawing. Sampling the native
        // actor therefore measured a body nobody can see and reported playing=False for the whole
        // client show, while the visible replica was playing (intro_pre, idle_front_no_gun, ...).
        // Sample the body that renders; fall back to the strict native lookup when neither renders
        // (host: the native actor is the visible one).
        AIActor boss = GunonVisibleActor();
        tk2dSpriteAnimator animator = boss == null ? null : boss.spriteAnimator;
        if (boss != null && boss.aiAnimator != null && boss.aiAnimator.spriteAnimator != null)
            animator = boss.aiAnimator.spriteAnimator;
        string clip = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "-";
        if (boss != null)
        {
            GunonGullComponentSeen = boss.gameObject.name
                + " gullIntro=" + (boss.GetComponent<GatlingGullIntroDoer>() != null)
                + " genericIntro=" + (boss.GetComponent<GenericIntroDoer>() != null)
                + " bossMusicEvent=" + (boss.GetComponent<GenericIntroDoer>() == null ? "-"
                    : boss.GetComponent<GenericIntroDoer>().BossMusicEvent);
        }
        if (clip.StartsWith("die", StringComparison.Ordinal)
            || clip.StartsWith("death", StringComparison.Ordinal)) GunonDeathShowBegun = true;
        GunonLastClip = clip;
        // Which actor is being sampled? The product's client Gunon replica is itself an EtgmEnemy_<id>
        // object, so the fixture and the product must be talking about the same instance for the
        // numbers to mean anything.
        GunonSampledIdentity = boss == null ? "none"
            : boss.gameObject.name + "#" + boss.GetInstanceID()
              + " room=" + (boss.ParentRoom == null ? "null" : BossFixtureName(boss.ParentRoom));
        GunonLastActor = boss == null ? "none" : ("animator=" + (animator != null)
            + " aiAnim=" + (boss.aiAnimator != null) + " spriteAnim=" + (boss.spriteAnimator != null)
            + " enabled=" + (animator != null && animator.enabled)
            + " playing=" + (animator != null && animator.Playing)
            // The replica's local time scale is what actually advances a tk2d animator
            // (decompiled/tk2dSpriteAnimator.cs:1096 -> AIActor.LocalDeltaTime), so a zero here is a
            // different fault from "no clip was ever assigned".
            + " localScale=" + (boss == null ? "-" : boss.LocalTimeScale.ToString("0.00"))
            + " lib=" + (animator != null && animator.Library != null)
            + " libDeath=" + (animator != null && animator.Library != null
                && animator.Library.GetClipByName("death_win") != null)
            // AIAnimator.Play(AnimatorState) returns false and plays nothing when the resolved clip is
            // null (decompiled/AIAnimator.cs:585-600), and PlayUntilCancelled resolves a directional
            // name through FacingDirection (decompiled/AIAnimator.cs:567-583). Report both inputs to
            // that resolution so "playing=False" has a cause instead of being re-guessed each round.
            + " facing=" + (boss == null || boss.aiAnimator == null ? "-"
                : boss.aiAnimator.FacingDirection.ToString("0.0"))
            + " hasDirDeath=" + (boss != null && boss.aiAnimator != null && boss.aiAnimator.HasDirectionalAnimation("death"))
            + " clipDeath=" + (animator == null ? "-" : "" + (animator.GetClipByName("death") != null))
            + " clipDie=" + (animator == null ? "-" : "" + (animator.GetClipByName("die") != null))
            + " isDeathPlaying=" + (boss != null && boss.aiAnimator != null && boss.aiAnimator.IsPlaying("death")));
        // R17: the host actually plays "death_win", not "death". The native call is
        // PlayUntilCancelled("death") (decompiled/GunonDeathController.cs:27) which resolves through
        // AIAnimator's directional-animation path (decompiled/AIAnimator.cs:495-501), so the clip that
        // runs carries a suffix. Match the family by prefix and keep the exact names seen, so the
        // judgement never rests on an invented literal.
        // R27: postdeathFrames=0 on BOTH ends while the host was still on death_win 11 s after the
        // kill. "postdeath" appears exactly once in the whole decompiled tree
        // (decompiled/GunonDeathController.cs:71); the clip names themselves live in the Unity
        // animation library, not in source, so a prefix I invented cannot be used to conclude the
        // native stage never ran. Dump the real library once per animator and log every clip
        // transition: that distinguishes "no such clip exists" from "played under another name"
        // from "played and finished between two samples".
        if (animator != null && animator.Library != null)
        {
            int libraryId = animator.Library.GetInstanceID();
            if (GunonLibraryDumped.IndexOf(libraryId) < 0)
            {
                GunonLibraryDumped.Add(libraryId);
                StringBuilder names = new StringBuilder();
                tk2dSpriteAnimationClip[] clips = animator.Library.clips;
                if (clips != null)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        if (clips[i] == null || clips[i].name == null) continue;
                        if (names.Length > 0) names.Append(',');
                        names.Append(clips[i].name);
                    }
                }
                BossFixtureLogBoth("GUNON-OBSERVE library actor=" + GunonSampledIdentity
                    + " clips=[" + names + "]");
            }
        }
        int transitionActor = boss == null ? 0 : boss.GetInstanceID();
        if (clip != GunonTransitionClip || transitionActor != GunonTransitionActor)
        {
            BossFixtureLogBoth("GUNON-OBSERVE clip " + GunonTransitionClip + " -> " + clip
                + " t=" + Time.realtimeSinceStartup.ToString("0.00")
                + " actor=" + GunonSampledIdentity);
            GunonTransitionClip = clip;
            GunonTransitionActor = transitionActor;
        }
        if (clip.StartsWith("death", StringComparison.Ordinal))
        {
            GunonDeathClipFrames++;
            if (GunonClipNamesSeen.IndexOf(clip) < 0) GunonClipNamesSeen.Add(clip);
        }
        if (clip.StartsWith("postdeath", StringComparison.Ordinal))
        {
            GunonPostDeathClipFrames++;
            if (GunonClipNamesSeen.IndexOf(clip) < 0) GunonClipNamesSeen.Add(clip);
        }
        // Ending objects are counted in SampleGunonEndingPresentation by type, not GameObject.Find:
        // Find only returns ACTIVE objects and missed the sprite on R28 even though the product log
        // showed the ending had started.
        SampleGunonDeathEffects(boss);
        SampleGunonEndingPresentation();
        SampleGunonAudio(boss);
        // Product-side replay facts are sampled from etgm_logs by the runner. The fixture never
        // substitutes its own animation counters for those product facts.
    }
}
