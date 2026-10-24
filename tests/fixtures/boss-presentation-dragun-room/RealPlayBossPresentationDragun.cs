// Boss-specific native presentation observer (issue 92, High Dragun).
// Read-only: the shared fixture owns the native elevator, gathering, real boss door,
// the original character attack, native damage and HealthHaver lifecycle.
// This observer only records what the native High Dragun presentation actually does.
// It never spawns, warps, teleports or clears rooms, and it has no PASS branch:
// every reading stays INCOMPLETE until a human judge maps n1..n5 onto the ticket cells.
using System;
using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation DragunObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-dragun-room", issue = 92, bossGuid = "465da2bb086a4a88a803f79fe3a27677",
            targetFloor = 5, expectedRoom = "DraGunRoom01",
            observationSeconds = 180f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveDragunPresentation(room);
        },
        DragunObservation);
    }

    // ---- candidate identity: the DLL that is actually running, not an env assumption ----
    private string DragunProductIdentity()
    {
        string env = Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA");
        if (!string.IsNullOrEmpty(env) && env.Length >= 8) return env.Substring(0, 8) + "(env)";
        try
        {
            string path = typeof(RealPlayProbe).Assembly.Location;
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return "unavailable(no-assembly-path)";
            byte[] hash;
            using (SHA256 sha = SHA256.Create())
            using (System.IO.FileStream stream = System.IO.File.OpenRead(path)) hash = sha.ComputeHash(stream);
            string text = "";
            for (int i = 0; i < 8; i++) text += hash[i].ToString("x2", CultureInfo.InvariantCulture);
            return text + "(assembly " + System.IO.Path.GetFileName(path) + " " + new System.IO.FileInfo(path).Length + "B)";
        }
        catch (Exception error) { return "unavailable(" + error.GetType().Name + ")"; }
    }

    // ---- observation state (A = host, B = client) ----
    private int DrSamples;
    private string DrProduct = "unavailable";
    private string DrRoom = "unavailable";
    private string DrLastHostLine = "";
    private string DrLastClientLine = "";
    private bool DrHostBound, DrHostSeen, DrHostRetired, DrHostDead, DrHostDeathViewSeen, DrHostBridgeTerminal;
    private bool DrHostNearDeathSeen, DrHostTransitionSeen, DrHostIntroDummySeen;
    private int DrHostBodyOnFrames, DrHostBodyOffFrames, DrHostNearDeathFrames, DrHostTransitionFrames;
    private int DrHostIntroDummyId = -1, DrHostTransitionDummyId = -1, DrHostDeathDummyId = -1;
    private string DrHostIntroClip = "-", DrHostTransitionClip = "-", DrHostDeathClip = "-", DrHostBodyClip = "-";
    private float DrHostHpFirst = -1f, DrHostHpLast = -1f, DrHostHpMax = -1f;
    private float DrHostCrackMax = -1f, DrHostCharMax = -1f;
    private float DrHostZoomMin = -1f, DrHostFadeMin = -1f, DrHostFadeMinNearDeath = -1f;
    private float DrHostAmbientFirst = -1f, DrHostAmbientMin = -1f, DrHostAmbientMax = -1f, DrHostAmbientLast = -1f;
    private bool DrClientSeen, DrClientBodySeen, DrClientRetired, DrClientNearDeathSeen;
    private int DrClientBodyOnFrames, DrClientBodyOffFrames, DrClientIntroFrames, DrClientTransitionFrames;
    private int DrClientIntroDummyId = -1, DrClientTransitionDummyId = -1;
    private float DrClientCrackMax = -1f, DrClientFadeMin = 1f;
    private float DrClientAmbientFirst = -1f, DrClientAmbientMin = -1f, DrClientAmbientMax = -1f, DrClientAmbientLast = -1f;
    private IEnumerator ObserveDragunPresentation(RoomHandler room)
    {
        DrProduct = DragunProductIdentity();
        DrRoom = (room == null || room.area == null ? "no-room" : room.GetRoomName() + "@" + room.area.basePosition.ToString());
        BossFixtureLogBoth("DRAGUN-BEGIN role=" + role + " product=" + DrProduct + " room=" + DrRoom
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor
            + " observationSeconds=" + BossFixtureRegistrationIdentity.observationSeconds.ToString("0", CultureInfo.InvariantCulture));
        float limit = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float postDeathUntil = -1f;
        while (Time.realtimeSinceStartup < limit)
        {
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + 0.5f;
                SampleDragunPresentation(room, "fight");
            }
            if (DrHostDeathViewSeen && postDeathUntil < 0f) postDeathUntil = Time.realtimeSinceStartup + 20f;
            bool bothDone = role == "A" ? (DrHostRetired && DrClientRetired) : (DrClientRetired && DrHostRetired);
            if (bothDone && postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil) break;
            if (postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil + 25f) break;
            yield return null;
        }
        SampleDragunPresentation(room, "final");
        SummarizeDragunObservation();
    }

    internal void SampleDragunPresentation(RoomHandler room, string phase)
    {
        DrSamples++;
        try
        {
            if (role == "A") SampleDragunHost(room, phase);
            else SampleDragunClient(room, phase);
        }
        catch (Exception error) { BossFixtureLogBoth("DRAGUN-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    // ---- host: native intro/transition/death dummies, crackton material, fade + ambient, retirement ----
    private void SampleDragunHost(RoomHandler room, string phase)
    {
        AIActor boss = bpDrActor != null && !bpDrActor.IsGone ? bpDrActor : BossFixtureFindBoss(room);
        if (boss == null)
        {
            if (DrHostSeen) DrHostRetired = true;
            return;
        }
        DrHostSeen = true;
        if (!DrHostBound || bpDrActor == null || bpDrActor.IsGone || bpDrActor != boss)
        {
            bpDrActor = boss;
            bpDrGuid = boss.EnemyGuid;
            bpDrIntro = boss.GetComponent<GenericIntroDoer>();
            bpDrSpecific = boss.GetComponent<DraGunIntroDoer>();
            bpDrController = boss.GetComponent<DraGunController>();
            bpDrDeathController = boss.GetComponent<DraGunDeathController>();
            bpDrCrackMap = boss.GetComponent<DragunCracktonMap>();
            bpDrSpeculator = boss.GetComponent<BehaviorSpeculator>();
            bpDrHealth = boss.healthHaver;
            DrHostBound = boss.sprite != null && bpDrController != null && bpDrHealth != null && BpDrBindDummies();
            BossFixtureLogBoth("DRAGUN-BIND role=" + role + " bound=" + (DrHostBound ? "1" : "0")
                + " controller=" + (bpDrController == null ? "0" : "1")
                + " death=" + (bpDrDeathController == null ? "0" : "1")
                + " crackton=" + (bpDrCrackMap == null ? "0" : "1"));
        }
        if (bpDrHealth != null)
        {
            float hp = bpDrHealth.GetCurrentHealth();
            if (DrHostHpFirst < 0f) DrHostHpFirst = hp;
            DrHostHpLast = hp;
            DrHostHpMax = Mathf.Max(DrHostHpMax, bpDrHealth.GetMaxHealth());
            if (!bpDrHealth.IsAlive) DrHostDead = true;
        }
        bool bodyOn = BpDrBodyOn();
        if (bodyOn) DrHostBodyOnFrames++; else DrHostBodyOffFrames++;
        string bodyClip = BpDrClipName(boss.sprite == null ? null : boss.sprite.GetComponent<tk2dSpriteAnimator>());
        if (!String.IsNullOrEmpty(bodyClip) && bodyClip != "-") DrHostBodyClip = bodyClip;
        if (bpDrIntroDummy != null)
        {
            DrHostIntroDummySeen = true;
            string introClip = BpDrClipName(bpDrIntroDummy);
            if (!String.IsNullOrEmpty(introClip) && introClip != "-") DrHostIntroClip = introClip;
            int introId = BpDrAnimatorSpriteId(bpDrIntroDummy);
            if (introId >= 0) DrHostIntroDummyId = introId;
        }
        if (bpDrTransitionDummy != null)
        {
            string transitionClip = BpDrClipName(bpDrTransitionDummy);
            if (!String.IsNullOrEmpty(transitionClip) && transitionClip != "-") DrHostTransitionClip = transitionClip;
            int transitionId = BpDrAnimatorSpriteId(bpDrTransitionDummy);
            if (transitionId >= 0) DrHostTransitionDummyId = transitionId;
        }
        if (bpDrDeathDummy != null)
        {
            string deathClip = BpDrClipName(bpDrDeathDummy);
            if (!String.IsNullOrEmpty(deathClip) && deathClip != "-") DrHostDeathClip = deathClip;
            int deathId = BpDrAnimatorSpriteId(bpDrDeathDummy);
            if (deathId >= 0) DrHostDeathDummyId = deathId;
        }
        bool nearDeath = bpDrController != null && bpDrController.IsNearDeath;
        bool transitioning = bpDrController != null && bpDrController.IsTransitioning;
        if (nearDeath) { DrHostNearDeathSeen = true; DrHostNearDeathFrames++; }
        if (transitioning) { DrHostTransitionSeen = true; DrHostTransitionFrames++; }
        float fade = BpDrFade();
        if (fade >= 0f)
        {
            if (DrHostFadeMin < 0f || fade < DrHostFadeMin) DrHostFadeMin = fade;
            if (nearDeath && (DrHostFadeMinNearDeath < 0f || fade < DrHostFadeMinNearDeath)) DrHostFadeMinNearDeath = fade;
        }
        float zoom = BpDrCameraZoom();
        if (zoom > 0f && (DrHostZoomMin < 0f || zoom < DrHostZoomMin)) DrHostZoomMin = zoom;
        float ambient = BpDrAmbientLight();
        if (ambient >= 0f)
        {
            if (DrHostAmbientFirst < 0f) DrHostAmbientFirst = ambient;
            if (DrHostAmbientMin < 0f || ambient < DrHostAmbientMin) DrHostAmbientMin = ambient;
            if (ambient > DrHostAmbientMax) DrHostAmbientMax = ambient;
            DrHostAmbientLast = ambient;
        }
        float crack = BpDrMaterialFloat(BpDrSpriteMaterial(boss.sprite), "_CrackAmount");
        if (crack > DrHostCrackMax) DrHostCrackMax = crack;
        float charAmount = BpDrMaterialFloat(BpDrSpriteMaterial(boss.sprite), "_CharAmount");
        if (charAmount > DrHostCharMax) DrHostCharMax = charAmount;
        if (BpDrDeathViewPresent()) DrHostDeathViewSeen = true;
        if (BpDrBridgeTerminal()) DrHostBridgeTerminal = true;
        string line = "DRAGUN-HOST phase=" + phase + " body=" + (bodyOn ? "1" : "0") + " clip=" + DrHostBodyClip
            + " hp=" + DrHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
            + " nearDeath=" + (nearDeath ? "1" : "0") + " transition=" + (transitioning ? "1" : "0")
            + " transitionClip=" + DrHostTransitionClip + " deathClip=" + DrHostDeathClip
            + " crack=" + DrHostCrackMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " fade=" + fade.ToString("0.00", CultureInfo.InvariantCulture)
            + " ambient=" + ambient.ToString("0.00", CultureInfo.InvariantCulture)
            + " deathView=" + (DrHostDeathViewSeen ? "1" : "0");
        if (line != DrLastHostLine)
        {
            DrLastHostLine = line;
            BossFixtureLogBoth(line);
        }
    }
    // ---- client: replica actor + 0xAD child sprites + screen fade/ambient replay ----
    private void SampleDragunClient(RoomHandler room, string phase)
    {
        BpDrResolveReplica();
        AIActor replica = bpDrReplica != null && !bpDrReplica.IsGone ? bpDrReplica : BossFixtureFindReplicaBoss();
        if (replica == null)
        {
            if (DrClientSeen) DrClientRetired = true;
            return;
        }
        if (bpDrReplica == null) bpDrReplica = replica;
        DrClientSeen = true;
        bool bodyOn = BpDrBodyOn(replica);
        if (bodyOn) { DrClientBodyOnFrames++; DrClientBodySeen = true; } else DrClientBodyOffFrames++;
        int introId = BpDrClientChildSpriteId("IntroDummy");
        if (introId >= 0)
        {
            DrClientIntroFrames++;
            if (DrClientIntroDummyId < 0) DrClientIntroDummyId = introId;
        }
        int transitionId = BpDrClientChildSpriteId("TransitionDummy");
        if (transitionId >= 0)
        {
            DrClientTransitionFrames++;
            if (DrClientTransitionDummyId < 0) DrClientTransitionDummyId = transitionId;
        }
        float crack = BpDrReplicaCrack();
        if (crack > DrClientCrackMax) DrClientCrackMax = crack;
        float fade = BpDrFade();
        if (fade >= 0f && fade < DrClientFadeMin) DrClientFadeMin = fade;
        if (fade >= 0f && fade < 0.5f && replica.healthHaver != null && replica.healthHaver.IsAlive) DrClientNearDeathSeen = true;
        float ambient = BpDrAmbientLight();
        if (ambient >= 0f)
        {
            if (DrClientAmbientFirst < 0f) DrClientAmbientFirst = ambient;
            if (DrClientAmbientMin < 0f || ambient < DrClientAmbientMin) DrClientAmbientMin = ambient;
            if (ambient > DrClientAmbientMax) DrClientAmbientMax = ambient;
            DrClientAmbientLast = ambient;
        }
        string line = "DRAGUN-CLIENT phase=" + phase + " body=" + (bodyOn ? "1" : "0")
            + " introDummy=" + introId + " transitionDummy=" + transitionId
            + " crack=" + DrClientCrackMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " fade=" + fade.ToString("0.00", CultureInfo.InvariantCulture)
            + " ambient=" + ambient.ToString("0.00", CultureInfo.InvariantCulture)
            + " replicaAlive=" + (replica.healthHaver == null ? "?" : (replica.healthHaver.IsAlive ? "1" : "0"));
        if (line != DrLastClientLine)
        {
            DrLastClientLine = line;
            BossFixtureLogBoth(line);
        }
    }

    private void SummarizeDragunObservation()
    {
        int introSeen = BossFixtureIntroSeen ? 1 : 0;
        DragunObservation.N1 = "intro seen=" + introSeen + " startFrame=" + BossFixtureIntroStartFrame
            + " endFrame=" + BossFixtureIntroEndFrame
            + " hostIntroClip=" + DrHostIntroClip + " hostIntroDummyId=" + DrHostIntroDummyId
            + " hostBodyOffFrames=" + DrHostBodyOffFrames
            + " clientPhases=" + BossFixtureClientPhases.Count + " clientIntroSprites=" + BossFixtureClientIntroSprites.Count
            + " clientIntroFrames=" + DrClientIntroFrames + " clientIntroDummyId=" + DrClientIntroDummyId;
        DragunObservation.N2 = "hostBodyClip=" + DrHostBodyClip + " hostBodyOnFrames=" + DrHostBodyOnFrames
            + " crackMax=" + DrHostCrackMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " charMax=" + DrHostCharMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " shadowOn=" + (BpDrShadowOn() ? 1 : 0)
            + " clientBodyOnFrames=" + DrClientBodyOnFrames
            + " clientCrackMax=" + DrClientCrackMax.ToString("0.00", CultureInfo.InvariantCulture);
        DragunObservation.N3 = "nearDeathSeen=" + (DrHostNearDeathSeen ? 1 : 0) + " nearDeathFrames=" + DrHostNearDeathFrames
            + " transitionFrames=" + DrHostTransitionFrames
            + " transitionClip=" + DrHostTransitionClip + " transitionDummyId=" + DrHostTransitionDummyId
            + " whiteFlashMin=" + DrHostFadeMinNearDeath.ToString("0.00", CultureInfo.InvariantCulture)
            + " ambientFirst=" + DrHostAmbientFirst.ToString("0.00", CultureInfo.InvariantCulture)
            + " ambientMax=" + DrHostAmbientMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " clientTransitionFrames=" + DrClientTransitionFrames
            + " clientTransitionDummyId=" + DrClientTransitionDummyId
            + " clientWhiteFlashMin=" + DrClientFadeMin.ToString("0.00", CultureInfo.InvariantCulture)
            + " clientAmbientMin=" + DrClientAmbientMin.ToString("0.00", CultureInfo.InvariantCulture)
            + " clientAmbientMax=" + DrClientAmbientMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " clientNearDeathSeen=" + (DrClientNearDeathSeen ? 1 : 0);
        DragunObservation.N4 = "hostDead=" + (DrHostDead ? 1 : 0) + " deathClip=" + DrHostDeathClip
            + " deathDummyId=" + DrHostDeathDummyId
            + " crackMax=" + DrHostCrackMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " deathFadeMin=" + DrHostFadeMin.ToString("0.00", CultureInfo.InvariantCulture)
            + " deathView=" + (DrHostDeathViewSeen ? 1 : 0) + " bridgeTerminal=" + (DrHostBridgeTerminal ? 1 : 0)
            + " hpFirst=" + DrHostHpFirst.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpLast=" + DrHostHpLast.ToString("0.0", CultureInfo.InvariantCulture) + " clientRetired=" + (DrClientRetired ? 1 : 0);
        string hostAmbientDelta = DrHostAmbientFirst < 0f || DrHostAmbientLast < 0f ? "n/a"
            : (DrHostAmbientLast - DrHostAmbientFirst).ToString("0.000", CultureInfo.InvariantCulture);
        string clientAmbientDelta = DrClientAmbientFirst < 0f || DrClientAmbientLast < 0f ? "n/a"
            : (DrClientAmbientLast - DrClientAmbientFirst).ToString("0.000", CultureInfo.InvariantCulture);
        DragunObservation.N5 = "hostRetired=" + (DrHostRetired ? 1 : 0) + " clientRetired=" + (DrClientRetired ? 1 : 0)
            + " ambientRestoredDelta=" + hostAmbientDelta + " clientAmbientRestoredDelta=" + clientAmbientDelta
            + " fadeLast=" + BpDrFade().ToString("0.00", CultureInfo.InvariantCulture)
            + " barVisible=" + (BossFixtureBarVisible() ? 1 : 0) + " samples=" + DrSamples;
        DragunObservation.status = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        DragunObservation.notes = "product=" + DrProduct + " role=" + role + " room=" + DrRoom
            + " hpFirst=" + DrHostHpFirst.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpLast=" + DrHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpMax=" + DrHostHpMax.ToString("0.0", CultureInfo.InvariantCulture)
            + " zoomMin=" + DrHostZoomMin.ToString("0.00", CultureInfo.InvariantCulture)
            + " samples=" + DrSamples;
        BossFixtureLogBoth("DRAGUN-RESULT " + DragunObservation.notes);
        BossFixtureLogBoth("DRAGUN-N1 " + DragunObservation.N1);
        BossFixtureLogBoth("DRAGUN-N2 " + DragunObservation.N2);
        BossFixtureLogBoth("DRAGUN-N3 " + DragunObservation.N3);
        BossFixtureLogBoth("DRAGUN-N4 " + DragunObservation.N4);
        BossFixtureLogBoth("DRAGUN-N5 " + DragunObservation.N5);
    }
}
