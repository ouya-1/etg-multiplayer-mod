using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private AIActor BossFixturePastBoss;
    private BulletPastRoomController BossFixturePastController;
    private string BossFixturePastRoomDScan = "-";

    private AIActor BossFixtureFindPastBossStrict()
    {
        List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
        if (havers == null) return null;
        AIActor match = null;
        for (int i = 0; i < havers.Count; i++)
        {
            HealthHaver health = havers[i];
            AIActor actor = health == null ? null : health.aiActor;
            if (actor == null || !string.Equals(actor.EnemyGuid, BossFixtureBossGuid, StringComparison.OrdinalIgnoreCase)) continue;
            // R13 evidence: the second hit was name=EtgmEnemy_3, room=null, root=EtgmEnemy_3 -- the
            // product's own client enemy replica (src/EtgMultiplayerEnemyHealth.cs:31: enemyStates keys
            // are the wire ids behind those EtgmEnemy_<id> names), standing outside any room. It is a
            // legitimate replica, not a second Gunon, and counting it made the fixture reject a
            // perfectly good Past room. The boss is identified by its real native identity: parent
            // room present (the Past controller's room D) and not a replicated ghost.
            if (BossFixtureIsEnemyReplica(actor)) continue;
            if (match != null && match != actor)
            {
                // R12: the client reported two hits. Before calling that "two Gunons", say what the
                // second one is: a distinct actor, a replica/ghost, a child HealthHaver of the same
                // actor that lost its aiActor link, or the same actor exposed twice.
                BossFixtureFail("INVALID(fixture:past-boss-not-unique)",
                    "more than one exact Gunon GUID actor: " + BossFixtureDescribeActor(match)
                    + " || " + BossFixtureDescribeActor(actor));
                return null;
            }
            match = actor;
        }
        return match;
    }

    // R3 defect: this used to take a locally computed generation (before+1) and require an exact match.
    // That is a fixture arithmetic guess, not product state: A and B read their "before" value at
    // different moments, so a run where B first samples after the host already advanced can only hang.
    // The strict part must be the *identity*, not a guessed number: the product's own descriptor must
    // name the exact Past scene, the product's own floor counters must agree with each other, and the
    // player must be really settled inside a dungeon room. Nothing here reads a screenshot or a timer.
    private bool BossFixturePastSceneReady()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            // R6: IsInputOverridden is NOT a Past readiness condition. The vanilla Past opening runs a
            // conversation and TriggerBulletmanEnding_CR itself locks input (decompiled
            // BulletPastRoomController.cs:392, SetInputOverride("ending")), so a client sitting in
            // Bullet_End_Room_01 legitimately reads inputOverride=True for as long as that native beat
            // lasts. Requiring it false made the fixture wait 180 s on a perfectly loaded Past.
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null
                || gm.Dungeon == null || gm.Dungeon.data == null || gm.PrimaryPlayer.CurrentRoom == null
                || gm.PrimaryPlayer.IsFalling) return false;
            if (!Field<bool>("sessionStarted")) return false;
            object descriptor = Field<object>("currentFloorDescriptor");
            if (descriptor == null) return false;
            string scene = Convert.ToString(descriptor.GetType().GetField("scene").GetValue(descriptor));
            if (scene != BossFixtureRegistrationIdentity.scene) return false;
            int floor = role == "A" ? Field<int>("hostFloorCounter") : Field<int>("myFloor");
            int followed = role == "A" ? Field<int>("hostGenAuthorityFloor") : Field<int>("lastFollowedFloor");
            return floor >= 1 && floor == followed
                && gm.Dungeon.data.rooms.Contains(gm.PrimaryPlayer.CurrentRoom);
        }
        catch (Exception) { return false; }
    }

    // R3 defect: dropping the "native floor 1 before Past" warm-up made A call LoadCustomLevel straight
    // from the foyer. Unity did load fs_bullet (player.log shows Ending_Scenario_Bullet_Flow), but the
    // product never accepted a world (its own log has zero World/PAST-ENTER/FLOOR-FINGERPRINT lines and
    // hostFloorCounter stayed 0), so the fixture waited 180 s on a transition that never started. R2
    // entered the Past correctly because it waited for floor 1 first. Restored, with a role-appropriate
    // predicate: A must reach a compound-ready floor 1; B only needs the shared run to have begun, since
    // it is *following* and the host may already be past floor 1 by the time B samples.
    private bool BossFixtureSessionBegun()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null
                || gm.Dungeon == null || gm.Dungeon.data == null || gm.PrimaryPlayer.CurrentRoom == null) return false;
            if (!Field<bool>("sessionStarted")) return false;
            int floor = role == "A" ? Field<int>("hostFloorCounter") : Field<int>("myFloor");
            return floor >= 1;
        }
        catch (Exception) { return false; }
    }

    // R4/R5 both failed to find an active ROOM_D. BulletPastRoomController.Start (decompiled) waits out
    // Dungeon.IsGenerating and only then resolves its siblings from ROOM_A, so an inactive root is a real
    // possibility that FindObjectsOfType hides. Search the loaded scene including inactive objects before
    // concluding the controller is absent, and record what was actually seen.
    // A replicated client ghost: the product names replicas EtgmEnemy_<wireId> and parents them under
    // their own root, so they have no native room. Anything else is a native actor.
    private static bool BossFixtureIsEnemyReplica(AIActor actor)
    {
        if (actor == null || actor.gameObject == null) return false;
        if (actor.ParentRoom == null) return true;
        string name = actor.gameObject.name;
        return name != null && name.StartsWith("EtgmEnemy_", StringComparison.Ordinal);
    }

    private string BossFixtureDescribeActor(AIActor actor)
    {
        if (actor == null) return "<null>";
        try
        {
            return "name=" + actor.gameObject.name
                + "#" + actor.GetInstanceID()
                + " pos=" + actor.CenterPosition
                + " active=" + actor.gameObject.activeInHierarchy
                + " enabled=" + actor.enabled
                + " room=" + (actor.ParentRoom == null ? "null" : BossFixtureName(actor.ParentRoom))
                + " health=" + (actor.healthHaver == null ? "null"
                    : actor.healthHaver.GetInstanceID() + "/" + actor.healthHaver.GetCurrentHealth())
                + " dead=" + (actor.healthHaver != null && actor.healthHaver.IsDead)
                + " ai=" + (actor.aiAnimator == null ? "null" : "set")
                + " root=" + actor.transform.root.name;
        }
        catch (Exception error) { return "describe-failed:" + error.GetType().Name; }
    }

    // Center of Gunon's parent room in world units, from the room's own bounds. Falls back to the
    // boss centre only if the bounds are unreadable, and says so rather than silently guessing.
    private Vector2 BossFixturePastRoomCenter()
    {
        try
        {
            RoomHandler room = BossFixturePastBoss == null ? null : BossFixturePastBoss.ParentRoom;
            if (room != null && room.area != null)
            {
                IntVector2 basePosition = room.area.basePosition;
                IntVector2 dimensions = room.area.dimensions;
                if (dimensions.x > 0 && dimensions.y > 0)
                    return new Vector2(basePosition.x + dimensions.x * 0.5f,
                        basePosition.y + dimensions.y * 0.5f);
            }
        }
        catch (Exception) { }
        BossFixtureLogBoth("past room bounds unreadable; warping to boss centre instead");
        return BossFixturePastBoss == null ? Vector2.zero : BossFixturePastBoss.CenterPosition;
    }

    private bool BossFixtureHasPastRoomD()
    {
        BulletPastRoomController[] pastRooms = UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>();
        if (BossFixturePastController == null)
        {
            for (int i = 0; i < pastRooms.Length; i++)
            {
                if (pastRooms[i] != null && pastRooms[i].RoomIdentifier == BulletPastRoomController.BulletRoomCategory.ROOM_D)
                {
                    BossFixturePastController = pastRooms[i];
                    BossFixturePastRoomDScan = "active";
                    break;
                }
            }
        }
        if (BossFixturePastController != null) return true;
        BulletPastRoomController[] everything = Resources.FindObjectsOfTypeAll<BulletPastRoomController>();
        for (int i = 0; i < everything.Length; i++)
        {
            BulletPastRoomController candidate = everything[i];
            if (candidate == null || candidate.gameObject == null) continue;
            UnityEngine.SceneManagement.Scene owner = candidate.gameObject.scene;
            if (!owner.IsValid() || !owner.isLoaded) continue;   // skips the prefab asset itself
            if (candidate.RoomIdentifier != BulletPastRoomController.BulletRoomCategory.ROOM_D) continue;
            BossFixturePastController = candidate;
            BossFixturePastRoomDScan = "inactive-or-prefab:" + candidate.gameObject.name
                + " activeInHierarchy=" + candidate.gameObject.activeInHierarchy;
            return true;
        }
        BossFixturePastRoomDScan = "absent active=" + pastRooms.Length + " all=" + everything.Length;
        return false;
    }

    // #110: Past scenes are a family. Gunon (fs_bullet) resolves its room through
    // BulletPastRoomController.RoomIdentifier == ROOM_D; the other Past scenes (fs_guide, fs_pilot,
    // fs_convict, fs_soldier, fs_robot, fs_coop) have no BulletPastRoomController at all and own a
    // <Character>PastController instead. Demanding ROOM_D there made every other Past boss ticket
    // fail at this hinge with "past-room-d-missing".
    private bool BossFixturePastIsGunon()
    {
        return BossFixtureRegistrationIdentity != null
            && BossFixtureRegistrationIdentity.scene == "fs_bullet";
    }

    private MonoBehaviour BossFixturePastSceneController;

    private bool BossFixtureHasPastSceneController()
    {
        if (BossFixturePastIsGunon()) return BossFixtureHasPastRoomD();
        if (BossFixturePastSceneController != null) return true;
        // The scene's own controller is the authority anchor: it exists exactly where the boss's
        // death/ending chain expects it (GuidePastController for fs_guide, and so on).
        string wanted = BossFixtureRegistrationIdentity.scene == "fs_guide" ? "GuidePastController"
            : BossFixtureRegistrationIdentity.scene == "fs_pilot" ? "PilotPastController"
            : BossFixtureRegistrationIdentity.scene == "fs_convict" ? "ConvictPastController"
            : BossFixtureRegistrationIdentity.scene == "fs_soldier" ? "PastLabMarineController"
            : BossFixtureRegistrationIdentity.scene == "fs_robot" ? "RobotPastController"
            : BossFixtureRegistrationIdentity.scene == "fs_coop" ? "CoopPastController" : null;
        if (wanted == null)
        {
            BossFixturePastRoomDScan = "unsupported-scene:" + BossFixtureRegistrationIdentity.scene;
            return false;
        }
        UnityEngine.Object[] everything = Resources.FindObjectsOfTypeAll(typeof(MonoBehaviour));
        for (int i = 0; i < everything.Length; i++)
        {
            MonoBehaviour candidate = everything[i] as MonoBehaviour;
            if (candidate == null || candidate.gameObject == null) continue;
            if (candidate.GetType().Name != wanted) continue;
            UnityEngine.SceneManagement.Scene owner = candidate.gameObject.scene;
            if (!owner.IsValid() || !owner.isLoaded) continue;   // skips the prefab asset itself
            BossFixturePastSceneController = candidate;
            BossFixturePastRoomDScan = "scene-controller:" + wanted + " activeInHierarchy="
                + candidate.gameObject.activeInHierarchy;
            return true;
        }
        BossFixturePastRoomDScan = "scene-controller-absent:" + wanted + " all=" + everything.Length;
        return false;
    }

    private float BossFixturePastWaitProbeAt;

    // Wraps the predicate with a bounded once-per-5-s dump of every hinge. R5 showed "not ready" for
    // 60 s on an end whose product log already said PAST-ENTER enter=1, and the fixture only printed
    // floorCounter/currentFloor -- neither of which was the failing field. The diagnosis has to come
    // from the fixture's own evidence, not another blind predicate rewrite.
    private bool BossFixturePastSceneReadyProbed()
    {
        bool ok = BossFixturePastSceneReady();
        if (ok || Time.realtimeSinceStartup < BossFixturePastWaitProbeAt) return ok;
        BossFixturePastWaitProbeAt = Time.realtimeSinceStartup + 5f;
        BossFixtureLogBoth("past-ready hinge " + BossFixturePastSceneReadyDetail());
        return false;
    }

    private string BossFixturePastSceneReadyDetail()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return "gm=null";
            object descriptor = Field<object>("currentFloorDescriptor");
            string scene = descriptor == null ? "<null>"
                : Convert.ToString(descriptor.GetType().GetField("scene").GetValue(descriptor));
            string room = gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom == null
                ? "<null>" : BossFixtureName(gm.PrimaryPlayer.CurrentRoom) ?? "<noname>";
            bool inRooms = gm.Dungeon != null && gm.Dungeon.data != null && gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.CurrentRoom != null
                && gm.Dungeon.data.rooms.Contains(gm.PrimaryPlayer.CurrentRoom);
            return "session=" + Field<bool>("sessionStarted")
                + " foyer=" + gm.IsFoyer + " loading=" + gm.IsLoadingLevel
                + " player=" + (gm.PrimaryPlayer != null)
                + " inputOverride=" + (gm.PrimaryPlayer != null && gm.PrimaryPlayer.IsInputOverridden)
                + " falling=" + (gm.PrimaryPlayer != null && gm.PrimaryPlayer.IsFalling)
                + " descriptor=" + (descriptor == null ? "<null>" : "set")
                + " scene=" + scene + " want=" + BossFixtureRegistrationIdentity.scene
                + " floor=" + (role == "A" ? Field<int>("hostFloorCounter") : Field<int>("myFloor"))
                + " followed=" + (role == "A" ? Field<int>("hostGenAuthorityFloor") : Field<int>("lastFollowedFloor"))
                + " room=" + room + " inRooms=" + inRooms;
        }
        catch (Exception error) { return "detail-exception:" + error.GetType().Name; }
    }

    // Reads the native override key list behind PlayerController.IsInputOverridden. Reflection only;
    // a shape change degrades to an explicit "unreadable" instead of a silent empty list.
    // Host-side proof that every seated client received the lobby begin: the product's own ack
    // bitmap. Reflection only, and a shape change reads as "not yet" rather than "yes".
    private bool BossFixtureLobbyBeginAcknowledged()
    {
        try
        {
            if (!Field<bool>("lobbyGameplayBegun")) return false;
            int members = Field<byte>("lobbyLoadMembers");
            int acks = Field<byte>("lobbyLoadAcks");
            if (members == 0) return false;
            return (acks & members) == members;
        }
        catch (Exception) { return false; }
    }

    private float BossFixtureInputProbeAt;

    private bool BossFixtureInputReleasedProbed()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        bool released = player != null && !player.IsInputOverridden;
        if (released || Time.realtimeSinceStartup < BossFixtureInputProbeAt) return released;
        BossFixtureInputProbeAt = Time.realtimeSinceStartup + 5f;
        BossFixtureLogBoth("past-input hinge role=" + role + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
        return false;
    }

    private string BossFixtureInputOverrideKeys()
    {
        try
        {
            PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            if (player == null) return "unreadable:no-player";
            FieldInfo field = typeof(PlayerController).GetField("m_disableInput",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return "unreadable:m_disableInput";
            object holder = field.GetValue(player);
            if (holder == null) return "unreadable:null-holder";
            FieldInfo list = holder.GetType().GetField("m_overrides",
                BindingFlags.Instance | BindingFlags.NonPublic);
            System.Collections.IList overrides = list == null ? null : list.GetValue(holder) as System.Collections.IList;
            if (overrides == null) return "unreadable:m_overrides";
            StringBuilder keys = new StringBuilder();
            for (int i = 0; i < overrides.Count; i++)
            {
                object entry = overrides[i];
                FieldInfo key = entry == null ? null : entry.GetType().GetField("key",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (keys.Length > 0) keys.Append(',');
                keys.Append(key == null ? "?" : Convert.ToString(key.GetValue(entry)));
            }
            return keys.Length == 0 ? "none" : keys.ToString();
        }
        catch (Exception error) { return "unreadable:" + error.GetType().Name; }
    }

    // A Past driver can ask for the players to be placed again while the window is running - the
    // Convict drive-out needs them at the car, which is in a different, walled-off part of the scene.
    // Read every frame; a null answer means "not now". The placement itself stays in this shared file
    // so a driver never contains a direct placement.
    private void ApplyPastPlacementTick()
    {
        if (BossFixturePastPlacementTick == null) return;
        Vector2? point = BossFixturePastPlacementTick(this);
        if (!point.HasValue) return;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null) return;
        player.WarpToPoint(point.Value, false, true);
        for (int i = 0; i < gm.AllPlayers.Length; i++)
        {
            PlayerController other = gm.AllPlayers[i];
            if (other == null || other == player) continue;
            other.WarpToPoint(point.Value + new Vector2(0.4f, 0f), false, true);
        }
        if (Time.realtimeSinceStartup >= pastPlacementLogAt)
        {
            pastPlacementLogAt = Time.realtimeSinceStartup + 5f;
            BossFixtureLogBoth("past placement tick role=" + role + " at=" + point.Value
                + " player=" + player.CenterPosition);
        }
    }

    private float pastPlacementLogAt;

    private IEnumerator BossFixtureObserverGuarded(RoomHandler room)
    {
        IEnumerator inner = null;
        try { inner = BossFixtureObserver(this, room); }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-OBSERVE-START-FAILED " + error.GetType().Name + ": " + error.Message);
            yield break;
        }
        BossFixtureLogBoth("past observer armed");
        while (true)
        {
            ApplyPastPlacementTick();
            bool moved;
            try { moved = inner.MoveNext(); }
            catch (Exception error)
            {
                BossFixtureLogBoth("GUNON-OBSERVE-THREW " + error.GetType().Name + ": " + error.Message);
                yield break;
            }
            if (!moved) yield break;
            yield return inner.Current;
        }
    }

    private IEnumerator BossFixturePastFlow()
    {
        string forbidden = BossFixtureForbiddenTransport();
        if (forbidden != "none" || BossFixturePinBossRoom)
        {
            BossFixtureFail("INVALID(fixture:past-transport-forbidden)", "Past scene cannot use progression or room pinning");
            yield break;
        }
        BossFixtureStage = "past-precondition";
        if (role == "A")
        {
            yield return BossFixtureWait("native floor 1 before Past scene",
                delegate { return BossFixtureFloorReady(1); }, 180f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:past-precondition-floor1)", BossFixtureWaitLabel);
                yield break;
            }
            // R9 evidence: leaving floor 1 in the same tick the lobby begin is decided loses the begin
            // on the client forever. Host logged LOBBY GAMEPLAY_BEGIN at 19:52:58.467, broadcast the
            // gen-2 Past descriptor 12 ms later, and the client accepted gen 2 at 19:52:58.501. On the
            // client AcceptLobbyGameplayBegin() requires generation==1 && myFloor==1
            // (src/EtgMultiplayerFloors.cs:1012-1015), so every later begin replay was dropped, and
            // TickLobbyLoadBarrier() returns early once the descriptor is gen 2 (:908-910), so
            // ReleaseLobbyLoadInput() was unreachable: the client kept "etgm-lobby-load" and the
            // fixture measured heldBy=[etgm-lobby-load]. Real play never jumps off floor 1 instantly
            // (the Past is entered from the Forge), so the fixture must play the same order instead of
            // inventing an instant jump: let the party actually begin gameplay first.
            // R10 defect: lobbyGameplayBegun is the HOST's own local flag. It was already true 0.0 s
            // after floor 1, so the precondition passed instantly and the host still left floor 1
            // 13 ms after deciding begin -- while the client had not yet received that begin. The
            // cross-end condition is the host's own ack bitmap: (lobbyLoadAcks & lobbyLoadMembers)
            // == lobbyLoadMembers means every seated client reported it saw Begin
            // (src/EtgMultiplayerFloors.cs:999-1005 replays it until that is true).
            yield return BossFixtureWait("every seated client acknowledged lobby begin",
                delegate { return BossFixtureFloorReady(1) && BossFixtureLobbyBeginAcknowledged(); }, 180f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:past-precondition-lobby-begin)", BossFixtureWaitLabel);
                yield break;
            }
            BossFixtureLogBoth("past native load scene=" + BossFixtureRegistrationIdentity.scene
                + " seed=" + BossFixtureSeed + " (scene is not a seeded mainline boss table)");
            BossFixtureStage = "past-scene-entry";
            GameManager.Instance.LoadCustomLevel(BossFixtureRegistrationIdentity.scene);
        }
        else
        {
            yield return BossFixtureWait("shared run begun before Past scene",
                delegate { return BossFixtureSessionBegun(); }, 180f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:past-precondition-session)", BossFixtureWaitLabel);
                yield break;
            }
            // The client's own begin gate has the same precondition. Waiting here is what real play
            // does implicitly (the party is playing on the floor before anyone leaves it), and it is
            // also the only way this end can observe that the product released its lobby input lock.
            yield return BossFixtureWait("client lobby gameplay begun before Past scene",
                delegate { return Field<bool>("lobbyGameplayBegun"); }, 180f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:past-precondition-client-begin)", BossFixtureWaitLabel);
                yield break;
            }
            BossFixtureStage = "past-scene-entry";
            BossFixtureLogBoth("past client follows product floor descriptor scene=" + BossFixtureRegistrationIdentity.scene);
        }
        int before = BossFixtureFloorCounter();
        BossFixturePastWaitProbeAt = Time.realtimeSinceStartup + 5f;
        yield return BossFixtureWait("native Past scene ready",
            delegate { return BossFixturePastSceneReadyProbed(); }, 180f);
        if (!BossFixtureWaitOk)
        {
            BossFixtureFail("UNOBSERVED(stage-timeout:past-scene-load)", BossFixtureWaitLabel);
            yield break;
        }
        float until = Time.realtimeSinceStartup + 60f;
        while (BossFixturePastBoss == null && Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            BossFixturePastBoss = BossFixtureFindPastBossStrict();
            if (BossFixturePastBoss == null) yield return null;
        }
        if (BossFixtureProblem != null) yield break;
        if (BossFixturePastBoss == null || BossFixturePastBoss.ParentRoom == null)
        {
            BossFixtureFail("INVALID(fixture:past-boss-not-found)",
                "exact GUID " + BossFixtureBossGuid + " not present; Agunim fallback is forbidden");
            yield break;
        }
        BossFixtureRoom = BossFixturePastBoss.ParentRoom;
        BossFixtureRoomNameState = BossFixtureName(BossFixtureRoom) ?? "-";
        BossFixtureBossGuidSeen = BossFixturePastBoss.EnemyGuid;
        BossFixtureBossPlacedCount = 1;
        BossFixtureRoomBossActors = 1;
        BossFixtureBossGuidMatches = 1;
        BossFixtureDungeonShaState = BossFixtureDungeonSha();
        BossFixtureFloorBefore = before;
        BossFixtureFloorAfter = BossFixtureFloorCounter();
        BossFixtureTransport = "native-past-scene:" + BossFixtureRegistrationIdentity.scene;
        if (!BossFixtureRoomNameAccepted(BossFixtureRoomNameState))
        {
            BossFixtureLogBoth("past room display label differs; native ROOM_D identity is authoritative expected="
                + BossFixtureRoomName + " actual=" + BossFixtureRoomNameState);
        }
        // R4 defect: this was a one-shot FindObjectsOfType in the same frame the floor descriptor turned
        // ready. R4 reached the Past in 1.4 s (the R3 precondition fix worked) and then failed here,
        // because the room controller objects had not been activated yet. Wait for the exact ROOM_D with
        // a bound; no fallback to another room category and no fallback to a boss GUID substitute.
        BossFixtureStage = "past-room-d";
        yield return BossFixtureWait("Past native scene controller",
            delegate { return BossFixtureHasPastSceneController(); }, 60f);
        if (!BossFixtureWaitOk)
        {
            BossFixtureFail("INVALID(fixture:past-scene-controller-missing)",
                "Past scene has no authoritative scene controller (" + BossFixturePastRoomDScan + ")");
            yield break;
        }
        BossFixtureLogBoth("past scene controller resolved " + BossFixturePastRoomDScan
            + " name=" + (BossFixturePastIsGunon() ? BossFixturePastController.gameObject.name
                : BossFixturePastSceneController.gameObject.name)
            + " inputOverride=" + (GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.IsInputOverridden));
        BossRoutePlan.MarkFirst(role, "past-scene", BossFixtureFloorCounter(), "PAST",
            BossFixtureRoomNameState, BossFixtureBossGuidSeen, BossFixtureDungeonShaState, 0, false);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null)
        {
            BossFixtureFail("INVALID(fixture:past-player-missing)", "local player required");
            yield break;
        }
        // R7 defect: the two ends warped at different native beats. A reached Past 1.4 s after the load
        // and warped while its opening conversation had not yet taken input (inputOverride=False);
        // B was still inside that conversation (inputOverride=True), so WarpToPoint produced no
        // CurrentRoom change for 20 s and the fixture failed on the *client* for a timing reason.
        // The Past opening is a native beat on both ends: wait for it to hand input back on each end
        // before teleporting, then require the real CurrentRoom membership as before.
        BossFixtureStage = "past-intro-input";
        BossFixtureInputProbeAt = Time.realtimeSinceStartup + 5f;
        if (BossFixturePastIntroDone != null && BossFixturePastIntroTick != null)
        {
            // This scene keeps the native "past" lock for its whole opening and walks the player in
            // itself; the driver pumps that authored entry and reports when it finished.
            yield return BossFixtureWait("Past native opening reaches its own boss start",
                delegate
                {
                    BossFixturePastIntroTick(this);
                    return BossFixturePastIntroDone(this);
                }, 240f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("UNOBSERVED(stage-timeout:past-native-intro)",
                    "native Past opening never started its boss sequence on role " + role
                    + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
                yield break;
            }
        }
        else
        {
            yield return BossFixtureWait("Past native opening hands input back",
                delegate { return BossFixtureInputReleasedProbed(); }, 120f);
            if (!BossFixtureWaitOk)
            {
                // Name the owner instead of reporting a bare boolean. OverridableBool keeps a key per
                // override (decompiled/OverridableBool.cs:8), so the fixture can say which system held the
                // player, and a reviewer can tell a native Past beat from a product lock left behind.
                BossFixtureFail("OBSERVED(stage:past-intro-input-held)",
                    "native Past opening never released input on role " + role
                    + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
                yield break;
            }
        }
        player.ClearInputOverride("etgm-boss-past-gather");
        // R11 defect: warping to "next to the boss" (boss center +-5,-6) produced no CurrentRoom
        // membership for 40 s on the client. WarpToPoint only moves the transform and pokes the
        // rigidbody (decompiled/PlayerController.cs:3268-3290); room ownership is recomputed by the
        // room's own triggers, so the landing point has to be one the room actually covers on both
        // ends. Use the room's own bounds instead of a hand-picked offset from the boss.
        Vector2 center = BossFixturePastRoomCenter();
        GuidePastController guide = BossFixturePastSceneController as GuidePastController;
        bool nativeEntryAlreadyRan = BossFixturePastIntroDone != null;
        if (nativeEntryAlreadyRan)
        {
            // The scene ran its own opening. Its walk-in gate is a position test, and this scene is
            // walled off from the corridor the player lands in, so place the players at the point the
            // driver names (the same WarpToPoint this file already uses for Gunon's room) and then let
            // the scene's own HandleBossStart run. No boss event is fired from here.
            Vector2? arenaPoint = BossFixturePastArenaPoint == null ? null : BossFixturePastArenaPoint(this);
            if (arenaPoint.HasValue)
            {
                player.WarpToPoint(arenaPoint.Value, false, true);
                for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
                {
                    PlayerController other = GameManager.Instance.AllPlayers[i];
                    if (other == null || other == player) continue;
                    other.WarpToPoint(arenaPoint.Value + new Vector2(1.5f, 0f), false, true);
                }
                BossFixtureLogBoth("past arena placement role=" + role + " at=" + arenaPoint.Value
                    + " player=" + player.CenterPosition);
            }
            if (BossFixtureObserver != null) StartCoroutine(BossFixtureObserverGuarded(BossFixtureRoom));
        }
        else if (guide != null && guide.TargetInteractable != null)
        {
            if (BossFixtureObserver != null) StartCoroutine(BossFixtureObserverGuarded(BossFixtureRoom));
            // Guide's arena is entered through the scene's own comment interactable, not by dropping
            // the player into the arena centre. Its BossCutscene_CR owns Dr. Wolf's path/dialogue,
            // dog/trap presentation and the eventual TriggerBoss call. Advance only real dialogue
            // through the normal native input path; never invoke PlayerWalkedIn or buff methods.
            player.WarpToPoint(guide.TargetInteractable.specRigidbody.UnitCenter, false, true);
            yield return null;
            guide.TargetInteractable.Interact(player);
            float nextGuideDiagnostic = 0f;
            yield return BossFixtureWait("Guide native Dr. Wolf pre-boss cutscene",
                delegate {
                    GenericIntroDoer intro = BossFixturePastBoss.GetComponent<GenericIntroDoer>();
                    FieldInfo running = typeof(GenericIntroDoer).GetField("m_isRunning",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    // The completion the cutscene itself produces is m_hasTriggeredBoss, set by the
                    // scene's own TriggerBoss right after the last Dr. Wolf line. m_isRunning is a
                    // host-only witness: BossAssemblyIntroPrefix returns false for every client, so
                    // the client never runs the local GenericIntroDoer and that field stays false
                    // forever even though TriggerBoss ran (GuidePastController.cs:224-261).
                    FieldInfo triggeredField = typeof(GuidePastController).GetField("m_hasTriggeredBoss",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    bool triggered = triggeredField != null && (bool)triggeredField.GetValue(guide);
                    bool introRunning = intro != null && running != null && (bool)running.GetValue(intro);
                    if (Time.realtimeSinceStartup >= nextGuideDiagnostic)
                    {
                        nextGuideDiagnostic = Time.realtimeSinceStartup + 5f;
                        BossFixtureLogBoth("guide pre-cutscene role=" + role
                            + " triggered=" + triggered
                            + " introRunning=" + introRunning
                            + " drTalkActive=" + (guide.DrWolfTalkDoer != null && guide.DrWolfTalkDoer.gameObject.activeInHierarchy)
                            + " drTalking=" + (guide.DrWolfTalkDoer != null && guide.DrWolfTalkDoer.IsTalking)
                            + " drSpoken=" + (guide.DrWolfTalkDoer == null ? -1 : guide.DrWolfTalkDoer.NumTimesSpokenTo)
                            + " drPlayerIdx=" + (guide.DrWolfTalkDoer == null || guide.DrWolfTalkDoer.TalkingPlayer == null
                                ? -1 : guide.DrWolfTalkDoer.TalkingPlayer.PlayerIDX)
                            + " textAdvance=" + (guide.DrWolfTalkDoer != null && TextBoxManager.TextBoxCanBeAdvanced(guide.DrWolfTalkDoer.speakPoint))
                            + " drPath=" + (guide.DrWolfTalkDoer != null && guide.DrWolfTalkDoer.CurrentPath != null)
                            + " drPos=" + (guide.DrWolfTalkDoer == null ? "none" : guide.DrWolfTalkDoer.transform.position.ToString())
                            + " player=" + player.CenterPosition + " input=" + player.CurrentInputState
                            + " overrides=[" + BossFixtureInputOverrideKeys() + "]"
                            + " cameraManual=" + GameManager.Instance.MainCameraController.ManualControl);
                    }
                    return triggered || introRunning;
                }, 90f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("UNOBSERVED(stage:guide-native-precutscene)",
                    "Guide TargetInteractable never reached native TriggerBoss");
                yield break;
            }
            BossFixtureLogBoth("guide native pre-boss cutscene reached TriggerBoss");
        }
        else player.WarpToPoint(center, false, true);
        yield return BossFixtureWait("Past native room membership after warp",
            delegate { return player != null && player.CurrentRoom == BossFixtureRoom; }, 40f);
        if (!BossFixtureWaitOk)
        {
            BossFixtureFail("UNOBSERVED(stage-timeout:past-room-membership)",
                "WarpToPoint did not produce native CurrentRoom membership for Gunon"
                + " player=" + (player == null ? "null" : player.CenterPosition.ToString())
                + " current=" + (player == null || player.CurrentRoom == null ? "null"
                    : BossFixtureName(player.CurrentRoom) + "@" + player.CurrentRoom.area.basePosition)
                + " target=" + (BossFixtureRoom == null ? "null"
                    : BossFixtureName(BossFixtureRoom) + "@" + BossFixtureRoom.area.basePosition
                      + " dim=" + BossFixtureRoom.area.dimensions)
                + " same=" + (player != null && player.CurrentRoom == BossFixtureRoom));
            yield break;
        }
        int present = 0;
        for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
        {
            PlayerController candidate = GameManager.Instance.AllPlayers[i];
            if (candidate != null && candidate.CurrentRoom == BossFixtureRoom) present++;
        }
        if (present != GameManager.Instance.AllPlayers.Length)
        {
            BossFixtureFail("UNOBSERVED(stage-timeout:past-gather)",
                "not every local co-op player is in Gunon's room: " + present + "/" + GameManager.Instance.AllPlayers.Length);
            yield break;
        }
        BossFixtureGather = new BossRoomGatherResult { gathered = true, meetingSatisfied = true,
            phase2 = true, present = present, required = GameManager.Instance.AllPlayers.Length, boarded = true };
        BossFixtureGatherFailure = "-";
        BossFixtureLogBoth("past gather exact-guid=" + BossFixtureBossGuidSeen + " room=" + BossFixtureRoomNameState);
        BossRoutePlan.MarkBossDoor(role, BossFixtureFloorCounter(), "PAST", BossFixtureRoomNameState,
            BossFixtureBossGuidSeen, BossFixtureDungeonShaState, 0, true);
        // R10 defect: the observer ran but produced no GUNON-OBSERVE line at all while every
        // surrounding fixture line was present. A coroutine that throws on its first MoveNext is
        // silently dropped by Unity, which reads exactly like "the observer never started" -- and the
        // fixture then reported the generic default status instead of naming the failure. Wrap it so
        // the exception becomes evidence.
        BossFixtureLogBoth("past observer start observer=" + (BossFixtureObserver == null ? "null" : "bound")
            + " room=" + (BossFixtureRoom == null ? "null" : BossFixtureName(BossFixtureRoom)));
        if (BossFixtureObserver != null && guide == null) StartCoroutine(BossFixtureObserverGuarded(BossFixtureRoom));
        combatPlayer = player;
        StartCoroutine(BossFixtureShotPump(BossFixtureRoom));
        yield return BossFixtureIntroCardBar();
        if (BossFixtureProblem != null) yield break;
        // #619 最小通道夹具：observer 自己就写完了判据，不打 boss。
        // 等它发布读数后直接收尾；没有这一步，40 秒击杀预算必然落成 `stage-timeout:kill`，
        // 而那会把「夹具不需要击杀」记成产品缺陷。
        if (!BossFixtureRegistrationIdentity.killRequired)
        {
            float observerUntil = Time.realtimeSinceStartup + 180f;
            while (BossFixtureObserverFinalized <= 0 && BossFixtureProblem == null
                && Time.realtimeSinceStartup < observerUntil) yield return null;
            if (BossFixtureProblem != null) yield break;
            if (BossFixtureObserverFinalized <= 0)
            {
                BossFixtureFail("UNOBSERVED(stage-timeout:observer-finalize)",
                    "the observer never published its readings");
                yield break;
            }
            BossFixtureSamplePhase("done");
            yield break;
        }
        if (role == "A") yield return BossFixtureKillBoss();
        else yield return BossFixtureObserveClientFight();
        // #619/#621：observer（`ObserveRobotPresentation` / `ObservePilotPresentation`）是**另一条**
        // 协程，它的判据（`PILOT-OBSERVE status=`）在循环结束后的 `RobotWriteVerdict()` 里才发布。
        // 主流程此前跑完 `BossFixtureObserveClientFight()` 就立刻收尾，observer 的循环
        // （前置最长 420 秒等 boss + `observationSeconds`）通常比主流程长，于是被判据收尾抢跑：
        // 客机只留下心跳、永远不打印 `status=`，`RealPlayBossPresentationFixture.cs:42` 的
        // 默认值 `INCOMPLETE(native-presentation-not-implemented)` 就那样留在读数里。
        // w12/w13 客机 `PILOT-OBSERVE` 只有心跳、`grep -c 'PILOT-OBSERVE status'` = 0 即此。
        // 给 observer 一个有限窗口把判据写完；它自己也会超时退出，这里只是不再抢在它前面收尾。
        float observerDoneUntil = Time.realtimeSinceStartup + 120f;
        while (BossFixtureObserverFinalized <= 0 && BossFixtureProblem == null
            && Time.realtimeSinceStartup < observerDoneUntil) yield return null;
        BossFixtureSamplePhase("done");
    }
}
