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
            observationSeconds = 420f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveDragunPresentation(room);
        },
        DragunObservation,
        delegate(RealPlayProbe probe) { probe.FinalizeDragunObservation(); });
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
    // Teardown may stop and close the meter; DrSummarized makes the close idempotent so the
    // loop's own exit and the teardown hook can never publish two verdicts.
    private bool DrStarted;
    private bool DrStopRequested;
    private bool DrSummarized;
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
    // The peer's death channel is replica removal: it never runs DraGunDeathController. Kept
    // separate from DrClientRetired so a receipt can show death before retirement is observed.
    private bool DrClientDeathSeen;
    private int DrClientDeathFrame = -1;
    // Evidence that the object this meter reads really is the product's boss replica. Without it a
    // body=0 is unfalsifiable: the product can report bodyOn=1 for its own bound actor while this
    // meter reads a different object (issue 92, t4).
    private int DrClientReplicaId = -1;
    private string DrClientReplicaBinding = "unbound";
    private string DrClientReplicaEvidence = "unbound";
    private string DrClientBodyDetail = "-";
    private string DrProductActorDetail = "-";
    private bool DrClientReplicaLogged;
    private int DrClientBodyOnFrames, DrClientBodyOffFrames, DrClientIntroFrames, DrClientTransitionFrames;
    private int DrClientIntroDummyId = -1, DrClientTransitionDummyId = -1;
    private float DrClientCrackMax = -1f, DrClientFadeMin = 1f;
    private float DrClientAmbientFirst = -1f, DrClientAmbientMin = -1f, DrClientAmbientMax = -1f, DrClientAmbientLast = -1f;
    private IEnumerator ObserveDragunPresentation(RoomHandler room)
    {
        DrStarted = true;
        DrProduct = DragunProductIdentity();
        DrRoom = (room == null || room.area == null ? "no-room" : room.GetRoomName() + "@" + room.area.basePosition.ToString());
        BossFixtureLogBoth("DRAGUN-BEGIN role=" + role + " product=" + DrProduct + " room=" + DrRoom
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor
            + " observationSeconds=" + BossFixtureRegistrationIdentity.observationSeconds.ToString("0", CultureInfo.InvariantCulture));
        float limit = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float postDeathUntil = -1f;
        while (!DrStopRequested && Time.realtimeSinceStartup < limit)
        {
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + 0.5f;
                SampleDragunPresentation(room, "fight");
            }
            // Role-scoped: the client never runs the authority sampler, so DrHostDeathViewSeen and
            // DrHostRetired stay false on the peer and the old condition could only ever be met on
            // the host. The peer's death edge is its own replica removal, and it holds on that.
            // The authority never sets a boss death *view*: `src/EtgMultiplayerBossDeathView.cs:78`
            // returns immediately unless IsClient, so the client-side death-view stream that
            // DrHostDeathViewSeen reads is structurally null on the host. Using it as the authority's
            // death edge left postDeathUntil at -1 forever, so the loop never took its post-death
            // exit and the observer was killed by the runner before summarizing (issue 92 t5: host
            // reached hp=0.0 and published the death bridge, but no DRAGUN-RESULT was ever printed).
            // The authority's own death edge is its health reaching zero / the death dummy running.
            bool deathEdge = role == "A"
                ? (DrHostDead || DrHostDeathViewSeen)
                : DrClientDeathSeen;
            bool retired = role == "A" ? DrHostRetired : DrClientRetired;
            if (deathEdge && postDeathUntil < 0f) postDeathUntil = Time.realtimeSinceStartup + 20f;
            // Retirement is the last phase the receipt can carry; do not exit before a retirement
            // sample exists, or N5 in the receipt would be a reading the window never took.
            if (retired && postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil) break;
            if (postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil + 25f) break;
            yield return null;
        }
        if (DrSummarized) yield break;
        SampleDragunPresentation(room, "final");
        SummarizeDragunObservation();
    }

    // Called from the fixture teardown so a complete window is never discarded just because the
    // fixture returned before the meter's own deadline elapsed.
    internal void FinalizeDragunObservation()
    {
        // A window that never entered the boss room has nothing to summarize. Teardown calls this
        // on every exit path, including the ones that fail before the meter was ever started.
        if (!DrStarted) return;
        DrStopRequested = true;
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
        // Same-instance cross-check against the actor the product itself samples. Without it a
        // body=0 cannot be attributed: the product can read bodyOn=1 through `state.actor` for this
        // id while this meter reads a different AIActor that merely shares the guid and the room
        // (issue 92 t10: identical instant, same wire id, opposite answers).
        DrProductActorDetail = BpDrProductActorDetail();
        if (replica == null)
        {
            if (DrClientSeen)
            {
                if (!DrClientDeathSeen)
                {
                    DrClientDeathSeen = true;
                    DrClientDeathFrame = Time.frameCount;
                    BossFixtureLogBoth("DRAGUN-CLIENT-DEATH role=" + role + " frame=" + DrClientDeathFrame);
                }
                DrClientRetired = true;
            }
            return;
        }
        // A replica whose health reached zero is dead even while its object still exists; the
        // peer keeps drawing the corpse until the product removes it.
        if (replica.healthHaver != null && replica.healthHaver.IsDead && !DrClientDeathSeen)
        {
            DrClientDeathSeen = true;
            DrClientDeathFrame = Time.frameCount;
            BossFixtureLogBoth("DRAGUN-CLIENT-DEATH role=" + role + " frame=" + DrClientDeathFrame
                + " via=healthHaver");
        }
        if (bpDrReplica == null) bpDrReplica = replica;
        DrClientSeen = true;
        // Refresh every sample, not once at first sight: the replica resolves before the product has
        // published any boss frame, so a one-shot identity would record wireId=-1 for the whole window
        // and could never be matched to a BOSS-ANIM line (issue 92 t8).
        DrClientReplicaId = replica.GetInstanceID();
        DrClientReplicaEvidence = BpDrReplicaEvidence(replica);
        string binding = "wireId=" + bpDrReplicaKey + " instanceId=" + DrClientReplicaId;
        if (binding != DrClientReplicaBinding)
        {
            DrClientReplicaBinding = binding;
            BossFixtureLogBoth("DRAGUN-REPLICA " + DrClientReplicaBinding
                + " guid=" + (replica.EnemyGuid == null ? "-" : replica.EnemyGuid)
                + " evidence=" + DrClientReplicaEvidence
                + " alive=" + (replica.healthHaver == null ? "?" : (replica.healthHaver.IsAlive ? "1" : "0")));
        }
        // On the peer the body may be drawn by the 0xAD child mirror rather than by the replica
        // actor's own renderer (see BpDrBodyDrawn); read the same question both ways.
        bool bodyOn = BpDrBodyDrawn(replica);
        // Record every condition behind the body reading so a false can be attributed instead of
        // being reported as "the client did not draw the boss".
        if (!DrClientReplicaLogged || bodyOn)
        {
            DrClientBodyDetail = BpDrBodyDetail(replica);
            if (bodyOn) DrClientReplicaLogged = true;
        }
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
            + " replicaAlive=" + (replica.healthHaver == null ? "?" : (replica.healthHaver.IsAlive ? "1" : "0"))
            + " replicaId=" + DrClientReplicaId + " replicaBinding=" + DrClientReplicaBinding
            + " bodyDetail=" + DrClientBodyDetail
            + " productActor=" + DrProductActorDetail;
        if (line != DrLastClientLine)
        {
            DrLastClientLine = line;
            BossFixtureLogBoth(line);
        }
    }
    private static float DrOrNaN(float value) { return value < 0f ? float.NaN : value; }

    private void SummarizeDragunObservation()
    {
        if (DrSummarized) return;
        DrSummarized = true;
        DragunObservationSummary.Host host = new DragunObservationSummary.Host();
        host.Role = role;
        host.HpFirst = DrOrNaN(DrHostHpFirst);
        host.HpLast = DrOrNaN(DrHostHpLast);
        host.HpMax = DrOrNaN(DrHostHpMax);
        host.CrackMax = DrOrNaN(DrHostCrackMax);
        host.CharMax = DrOrNaN(DrHostCharMax);
        host.ZoomMin = DrOrNaN(DrHostZoomMin);
        host.FadeMin = DrOrNaN(DrHostFadeMin);
        host.FadeMinNearDeath = DrOrNaN(DrHostFadeMinNearDeath);
        host.AmbientFirst = DrOrNaN(DrHostAmbientFirst);
        host.AmbientMax = DrOrNaN(DrHostAmbientMax);
        host.AmbientLast = DrOrNaN(DrHostAmbientLast);
        host.BodyOn = DrHostBodyOnFrames;
        host.BodyOff = DrHostBodyOffFrames;
        host.NearDeathFrames = DrHostNearDeathFrames;
        host.TransitionFrames = DrHostTransitionFrames;
        host.Samples = DrSamples;
        host.NearDeathSeen = DrHostNearDeathSeen;
        host.TransitionSeen = DrHostTransitionSeen;
        host.Dead = DrHostDead;
        host.DeathView = DrHostDeathViewSeen;
        host.BridgeTerminal = DrHostBridgeTerminal;
        host.Retired = DrHostRetired;
        host.Bound = DrHostBound;
        host.IntroClip = DrHostIntroClip;
        host.TransitionClip = DrHostTransitionClip;
        host.DeathClip = DrHostDeathClip;
        host.BodyClip = DrHostBodyClip;
        host.IntroDummyId = DrHostIntroDummyId;
        host.TransitionDummyId = DrHostTransitionDummyId;
        host.DeathDummyId = DrHostDeathDummyId;
        DragunObservationSummary.Client client = new DragunObservationSummary.Client();
        client.BodyOn = DrClientBodyOnFrames;
        client.BodyOff = DrClientBodyOffFrames;
        client.IntroFrames = DrClientIntroFrames;
        client.TransitionFrames = DrClientTransitionFrames;
        client.Samples = DrSamples;
        client.CrackMax = DrOrNaN(DrClientCrackMax);
        client.FadeMin = DrOrNaN(DrClientFadeMin);
        client.AmbientFirst = DrOrNaN(DrClientAmbientFirst);
        client.AmbientMax = DrOrNaN(DrClientAmbientMax);
        client.AmbientLast = DrOrNaN(DrClientAmbientLast);
        client.NearDeathSeen = DrClientNearDeathSeen;
        client.DeathSeen = DrClientDeathSeen;
        client.Retired = DrClientRetired;
        client.Seen = DrClientSeen;
        client.IntroDummyId = DrClientIntroDummyId;
        client.TransitionDummyId = DrClientTransitionDummyId;
        DragunObservationSummary.Inputs inputs = new DragunObservationSummary.Inputs();
        inputs.IntroSeen = BossFixtureIntroSeen;
        inputs.IntroStart = BossFixtureIntroStartFrame;
        inputs.IntroEnd = BossFixtureIntroEndFrame;
        inputs.ClientPhases = BossFixtureClientPhases.Count;
        inputs.ClientIntroSprites = BossFixtureClientIntroSprites.Count;
        DragunObservationSummary.Result result = DragunObservationSummary.Build(host, client, inputs);
        DragunObservation.N1 = result.N[0];
        DragunObservation.N2 = result.N[1];
        DragunObservation.N3 = result.N[2];
        DragunObservation.N4 = result.N[3];
        DragunObservation.N5 = result.N[4];
        DragunObservation.status = result.Status;
        DragunObservation.notes = result.Notes + " product=" + DrProduct + " room=" + DrRoom;
        // The wrapper must not re-derive the verdict in PowerShell: notes2 carries the one
        // role-scoped WindowVerdict line so the receipt proves what was judged and against
        // which inventory. tests/test_dragun_observation_summary.ps1 pins that verdict.
        DragunObservation.notes2 = DragunObservationSummary.WindowVerdict(result);
        BossFixtureLogBoth("DRAGUN-RESULT " + DragunObservation.notes);
        BossFixtureLogBoth("DRAGUN-N1 " + DragunObservation.N1);
        BossFixtureLogBoth("DRAGUN-N2 " + DragunObservation.N2);
        BossFixtureLogBoth("DRAGUN-N3 " + DragunObservation.N3);
        BossFixtureLogBoth("DRAGUN-N4 " + DragunObservation.N4);
        BossFixtureLogBoth("DRAGUN-N5 " + DragunObservation.N5);
        BossFixtureLogBoth("DRAGUN-WINDOW-PHASES " + DragunObservationSummary.WindowVerdict(result));
        BossFixtureLogBoth("DRAGUN-PHASE-ABSENT intro=" + (result.PhaseAbsent[0] ? 1 : 0)
            + " body=" + (result.PhaseAbsent[1] ? 1 : 0)
            + " nearDeath=" + (result.PhaseAbsent[2] ? 1 : 0)
            + " death=" + (result.PhaseAbsent[3] ? 1 : 0)
            + " retire=" + (result.PhaseAbsent[4] ? 1 : 0));
    }
}
