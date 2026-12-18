using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool FullRunBossRush { get { return FullRunMode && FullRunRouteName == "BossRush"; } }
    private bool FullRunRushSkipPayment { get { return FullRunBossRush && Arg("-etgm-bossrush-skip-payment") == "true"; } }
    private readonly Dictionary<int, List<RoomHandler>> fullRunRushBosses =
        new Dictionary<int, List<RoomHandler>>();
    private readonly HashSet<string> fullRunRushClears = new HashSet<string>();
    private bool fullRunRushEntry, fullRunRushSettlement;

    private sealed class RushCaptureState
    {
        public long bucket = -1;
        public float at = -1f;
        public int phase = -1, count;
    }
    [Serializable]
    private sealed class RushCapture
    {
        public string role, room, roomBase, requestedUtc, image;
        public int world, frame, phase, enemies, sequence;
        public long tick, frequency;
    }
    private readonly Dictionary<RoomHandler, RushCaptureState> fullRunRushCaptures =
        new Dictionary<RoomHandler, RushCaptureState>();
    private bool fullRunRushCaptureError;

    private static bool FullRunRushCaptureDue(long bucket, long previousBucket, float now,
        float previousAt, int phase, int previousPhase, int count)
    {
        return count < 240 && !float.IsNaN(now) && !float.IsInfinity(now)
            && (previousAt < 0f || now - previousAt >= .25f)
            && (bucket != previousBucket || phase != previousPhase);
    }

    private void ObserveFullRunRushFrames()
    {
        if (!FullRunBossRush || trace == null || mod == null || fullRunRushCaptureError
            || !GameManager.HasInstance) return;
        GameManager gm = GameManager.Instance;
        if (gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null) return;
        RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
        if (room == null || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) return;
        try
        {
            RushCaptureState state;
            if (!fullRunRushCaptures.TryGetValue(room, out state))
                fullRunRushCaptures.Add(room, state = new RushCaptureState());
            DateTime utc = DateTime.UtcNow;
            long bucket = utc.Ticks / TimeSpan.TicksPerSecond;
            int enemies = CombatEnemies(room).Count;
            int phase = (GameManager.IsBossIntro ? 1 : 0) | (gm.PrimaryPlayer.IsInputOverridden ? 2 : 0)
                | (room.IsSealed ? 4 : 0) | (enemies << 3);
            if (!FullRunRushCaptureDue(bucket, state.bucket, Time.realtimeSinceStartup,
                state.at, phase, state.phase, state.count)) return;
            state.bucket = bucket; state.at = Time.realtimeSinceStartup; state.phase = phase; state.count++;
            int world = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
            string image = "bossrush-frame-w" + world + "-r" + gm.Dungeon.data.rooms.IndexOf(room)
                + "-" + state.count.ToString("D3") + ".png";
            RushCapture record = new RushCapture { role = role, world = world, room = room.GetRoomName(),
                roomBase = room.area.basePosition.ToString(), requestedUtc = utc.ToString("o"),
                frame = Time.frameCount, phase = phase, enemies = enemies, image = image,
                tick = System.Diagnostics.Stopwatch.GetTimestamp(), frequency = System.Diagnostics.Stopwatch.Frequency };
            CaptureProbeScreenshot(Path.Combine(output, image));
            record.sequence = captureSequence;
            File.AppendAllText(Path.Combine(output, "bossrush-frames.jsonl"), JsonUtility.ToJson(record) + "\n");
        }
        catch (Exception error)
        {
            fullRunRushCaptureError = true;
            Log("BOSSRUSH frame observation failed " + error);
        }
    }

    private static string FullRunRushRoomKey(int world, RoomHandler room)
    {
        return world.ToString(CultureInfo.InvariantCulture) + ":" + room.area.basePosition.x
            + ":" + room.area.basePosition.y + ":" + room.GetRoomName();
    }

    private static ShortcutDefinition FullRunRushChoice(ShortcutElevatorController elevator)
    {
        List<ShortcutDefinition> choices = Member<List<ShortcutDefinition>>(elevator, "availableShortcuts");
        int selected = Member<int>(elevator, "m_selectedShortcutIndex");
        if (choices == null || selected < 0 || selected >= choices.Count)
            throw new InvalidOperationException("BOSSRUSH native shortcut selection unavailable");
        return choices[selected];
    }

    private IEnumerator WalkFullRunRushFoyer(Vector2 goal, string label, float seconds = 45f)
    {
        float until = Time.realtimeSinceStartup + seconds;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        while (Vector2.Distance(combatPlayer.CenterPosition, goal) > .25f)
        {
            if (!GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel)
                throw new InvalidOperationException("BOSSRUSH foyer navigation left foyer " + label);
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("BOSSRUSH foyer walk " + label);
            if (!combatPlayer.IsInputOverridden) CombatMoveTo(goal, .2f);
            else { combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero; }
            yield return null;
        }
        combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
    }

    private static bool TryFullRunRushTriggerPoint(SpeculativeRigidbody body, PlayerController player, out Vector2 point)
    {
        point = Vector2.zero;
        foreach (PixelCollider trigger in body.PixelColliders)
        {
            if (!trigger.Enabled || !trigger.IsTrigger) continue;
            foreach (PixelCollider playerCollider in player.specRigidbody.PixelColliders)
            {
                if (!playerCollider.Enabled || !trigger.CanCollideWith(playerCollider)) continue;
                point = trigger.UnitCenter + player.CenterPosition - playerCollider.UnitCenter;
                return true;
            }
        }
        return false;
    }

    private IEnumerator EnterFullRunRushRoom(ShortcutElevatorController elevator)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler room = elevator.transform.position.GetAbsoluteRoom();
        Check(room != null, "BOSSRUSH native elevator room exists");
        if (combatPlayer.CurrentRoom == room) yield break;
        bool[,] reachable = FullRunWalkingReachable(data,
            combatPlayer.CenterPosition.ToIntVector2(VectorConversions.Floor));
        WarpPointHandler entrance = null;
        Vector2 goal = Vector2.zero;
        foreach (WarpPointHandler candidate in UnityEngine.Object.FindObjectsOfType<WarpPointHandler>())
        {
            if (!candidate.gameObject.activeInHierarchy || candidate.OnlyReceiver
                || candidate.DISABLED_TEMPORARILY || candidate.specRigidbody == null) continue;
            WarpPointHandler target = Member<WarpPointHandler>(candidate, "m_targetWarper");
            if (target == null || target.specRigidbody == null
                || data.GetAbsoluteRoomFromPosition(target.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor)) != room)
                continue;
            Vector2 triggerPoint;
            if (!TryFullRunRushTriggerPoint(candidate.specRigidbody, combatPlayer, out triggerPoint)) continue;
            IntVector2 cell = triggerPoint.ToIntVector2(VectorConversions.Floor);
            if (reachable == null || !data.CheckInBoundsAndValid(cell.x, cell.y) || !reachable[cell.x, cell.y])
                continue;
            Check(entrance == null, "BOSSRUSH unique reachable native room entrance");
            entrance = candidate;
            goal = triggerPoint;
        }
        Check(entrance != null, "BOSSRUSH paired native room entrance found");
        Log("BOSSRUSH native room entry source=" + entrance.name + " position=" + goal
            + " bodyCenter=" + entrance.specRigidbody.UnitCenter + " targetRoom=" + room.GetRoomName());
        foreach (PixelCollider collider in entrance.specRigidbody.PixelColliders)
            Log("BOSSRUSH entrance collider enabled=" + collider.Enabled + " trigger=" + collider.IsTrigger
                + " center=" + collider.UnitCenter + " dimensions=" + collider.UnitDimensions);
        float until = Time.realtimeSinceStartup + 45f;
        float reportAt = Time.realtimeSinceStartup + 5f;
        bool capturedWait = false;
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
        // Crossing the native trigger owns the fade, transfer and input override.
        while (combatPlayer.CurrentRoom != room)
        {
            if (!GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel)
                throw new InvalidOperationException("BOSSRUSH native room entry left foyer");
            if (Time.realtimeSinceStartup > until)
                throw new TimeoutException("BOSSRUSH walking through native room entrance");
            if (Time.realtimeSinceStartup >= reportAt)
            {
                reportAt = Time.realtimeSinceStartup + 5f;
                Log("BOSSRUSH entrance wait position=" + combatPlayer.CenterPosition + " goal=" + goal
                    + " overridden=" + combatPlayer.IsInputOverridden + " disabled=" + entrance.DISABLED_TEMPORARILY
                    + " nativeCooldown=" + HarmonyLib.AccessTools.Field(typeof(WarpPointHandler), "m_justWarped").GetValue(null));
                if (!capturedWait && Vector2.Distance(combatPlayer.CenterPosition, goal) < 1f)
                {
                    capturedWait = true;
                    CaptureProbeScreenshot(Path.Combine(output, "bossrush-entry-wait.png"));
                }
            }
            if (!combatPlayer.IsInputOverridden) CombatMoveTo(goal, .1f);
            else { combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero; }
            yield return null;
        }
        combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
        yield return Wait("BOSSRUSH native room entry input restored",
            delegate { return !combatPlayer.IsInputOverridden; }, 10f);
        Check(combatPlayer.CurrentRoom == room, "BOSSRUSH native room entry arrived");
    }

    private IEnumerator PulseFullRunRushInteract()
    {
        AssertFullRunBindings(combatPlayer);
        try
        {
            fullRunBindings[fullRunActions.InteractAction].value = 1f;
            yield return new WaitForSecondsRealtime(.15f);
        }
        finally { fullRunBindings[fullRunActions.InteractAction].value = 0f; }
        yield return new WaitForSecondsRealtime(.65f);
    }

    private IEnumerator ApproachFullRunRushAnnouncement(ShortcutElevatorController elevator)
    {
        SpeculativeRigidbody zone = elevator.BossRushTriggerZone;
        Check(zone != null, "BOSSRUSH native announcement trigger exists");
        Vector2 point;
        Check(TryFullRunRushTriggerPoint(zone, combatPlayer, out point),
            "BOSSRUSH announcement trigger supports player collision");
        bool entered = false;
        SpeculativeRigidbody.OnTriggerDelegate observer = delegate(SpeculativeRigidbody other,
            SpeculativeRigidbody source, CollisionData collision)
        {
            if (other == combatPlayer.specRigidbody && source == zone) entered = true;
        };
        zone.OnEnterTrigger += observer;
        try
        {
            float until = Time.realtimeSinceStartup + 30f;
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
            Log("BOSSRUSH approaching native announcement trigger position=" + combatPlayer.CenterPosition
                + " goal=" + point);
            while (!entered)
            {
                if (!GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel)
                    throw new InvalidOperationException("BOSSRUSH announcement left foyer before native payment");
                if (Time.realtimeSinceStartup > until)
                    throw new TimeoutException("BOSSRUSH native announcement trigger");
                if (!combatPlayer.IsInputOverridden) CombatMoveTo(point, .1f);
                else { combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero; }
                yield return null;
            }
            Log("BOSSRUSH native announcement trigger observed");
            CaptureProbeScreenshot(Path.Combine(output, "bossrush-announcement.png"));
        }
        finally
        {
            zone.OnEnterTrigger -= observer;
            combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
        }
    }

    private void ApplyFullRunRushPaymentBypass(ShortcutElevatorController elevator)
    {
        Check(role == "A" && FullRunRushSkipPayment, "BOSSRUSH payment bypass requires explicit host diagnostic");
        ShortcutDefinition selected = FullRunRushChoice(elevator);
        Check(selected.IsBossRush && !selected.IsSuperBossRush, "BOSSRUSH payment bypass requires native selection");
        // User-authorized fixture exception after three failed native payment attempts.
        elevator.SetBossRushPaymentValid();
        Log("BOSSRUSH DIAGNOSTIC_PAYMENT_BYPASS; native payment is not accepted by this run");
    }

    private IEnumerator EnterFullRunBossRush()
    {
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        EnsureFullRunBindings(combatPlayer, "bossrush-foyer");
        PrepareFullRunMap(0);
        combatPlayer.specRigidbody.OnCollision += ObserveCombatCollision;
        try
        {
            ShortcutElevatorController elevator = null;
            foreach (ShortcutElevatorController candidate in UnityEngine.Object.FindObjectsOfType<ShortcutElevatorController>())
                if (candidate.gameObject.activeInHierarchy && candidate.ElevatorFloor != null)
                { Check(elevator == null, "BOSSRUSH unique native foyer elevator"); elevator = candidate; }
            Check(elevator != null && elevator.RotateRightPlate != null && elevator.RotatorBase != null,
                "BOSSRUSH native foyer elevator and pressure plate exist");
            List<ShortcutDefinition> choices = Member<List<ShortcutDefinition>>(elevator, "availableShortcuts");
            bool unlocked = false;
            if (choices != null) foreach (ShortcutDefinition choice in choices)
                unlocked |= choice.IsBossRush && !choice.IsSuperBossRush;
            Log("BOSSRUSH prerequisite unlocked=" + unlocked + " choices=" + (choices == null ? -1 : choices.Count));
            Check(role != "A" || unlocked, "BOSSRUSH requires a naturally unlocked host-save shortcut");
            yield return EnterFullRunRushRoom(elevator);
            Vector2 wait = elevator.RotatorBase.Sprite.WorldBottomCenter + Vector2.down * 2f;
            yield return WalkFullRunRushFoyer(wait, "below rotator");
            yield return Barrier("bossrush-below-rotator");
            // Fresh clients board without local shortcut unlocks; only the host selects and pays.
            for (int attempt = 0; role == "A"; attempt++)
            {
                yield return Wait("BOSSRUSH native rotation idle", delegate {
                    return !Member<bool>(elevator, "m_isRotating");
                }, 15f);
                ShortcutDefinition selected = FullRunRushChoice(elevator);
                if (selected.IsBossRush && !selected.IsSuperBossRush) break;
                Check(attempt < choices.Count, "BOSSRUSH bounded native pressure-plate rotation");
                int previous = Member<int>(elevator, "m_selectedShortcutIndex");
                yield return WalkFullRunRushFoyer(elevator.RotateRightPlate.specRigidbody.UnitCenter, "rotate plate");
                yield return WalkFullRunRushFoyer(wait, "release rotate plate");
                yield return Wait("BOSSRUSH selection changed by native pressure plate", delegate {
                    return !Member<bool>(elevator, "m_isRotating")
                        && Member<int>(elevator, "m_selectedShortcutIndex") != previous;
                }, 15f);
            }
            yield return Barrier("bossrush-selected");
            if (role == "A" && FullRunRushSkipPayment) ApplyFullRunRushPaymentBypass(elevator);
            if (role == "A" && !FullRunRushSkipPayment)
            {
                TalkDoerLite sherpa = null;
                foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
                {
                    if (npc == null || npc.ParentRoom != elevator.transform.position.GetAbsoluteRoom()) continue;
                    foreach (PlayMakerFSM fsm in npc.playmakerFsms)
                        if (fsm.FsmVariables.FindFsmString("CurrentShortcutText") != null)
                        { Check(sherpa == null || sherpa == npc, "BOSSRUSH unique native Sherpa"); sherpa = npc; }
                }
                Check(sherpa != null, "BOSSRUSH native payment NPC exists");
                // The native zone starts announceBossRush; ordinary NPC interaction is a different dialogue.
                yield return ApproachFullRunRushAnnouncement(elevator);
                float until = Time.realtimeSinceStartup + 90f;
                bool capturedOptions = false;
                while (!Member<bool>(elevator, "m_bossRushValid") || sherpa.IsTalking)
                {
                    if (Time.realtimeSinceStartup > until)
                    {
                        CaptureProbeScreenshot(Path.Combine(output, "bossrush-payment-timeout.png"));
                        throw new TimeoutException("BOSSRUSH native payment conversation");
                    }
                    Log("BOSSRUSH payment talking=" + sherpa.IsTalking
                        + " options=" + Member<bool>(GameUIRoot.Instance, "m_displayingPlayerConversationOptions"));
                    foreach (PlayMakerFSM fsm in sherpa.playmakerFsms)
                        Log("BOSSRUSH payment nativeState=" + fsm.ActiveStateName);
                    // Native response zero is selected through the native directional action.
                    if (Member<bool>(GameUIRoot.Instance, "m_displayingPlayerConversationOptions"))
                    {
                        if (!capturedOptions)
                        {
                            capturedOptions = true;
                            CaptureProbeScreenshot(Path.Combine(output, "bossrush-payment-options.png"));
                        }
                        fullRunBindings[fullRunActions.SelectUp].value = 1f;
                        yield return new WaitForSecondsRealtime(.15f);
                        fullRunBindings[fullRunActions.SelectUp].value = 0f;
                    }
                    yield return PulseFullRunRushInteract();
                }
                Log("BOSSRUSH native payment observed");
            }
            yield return Barrier("bossrush-payment-observed");
            File.WriteAllText(Path.Combine(output, "bossrush-payment.txt"),
                FullRunRushSkipPayment ? "DIAGNOSTIC_BYPASS" : "NATIVE");
            SpeculativeRigidbody platform = elevator.ElevatorFloor.GetComponent<SpeculativeRigidbody>();
            Check(platform != null, "BOSSRUSH native boarding body exists");
            Vector2 goal = platform.UnitCenter;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("BOSSRUSH native party departure");
                if (!combatPlayer.IsInputOverridden) CombatMoveTo(goal, .15f);
                yield return null;
            }
            fullRunRushEntry = true;
            File.WriteAllText(Path.Combine(output, "bossrush-entry.txt"),
                FullRunRushSkipPayment
                    ? "PASS native selection, diagnostic payment bypass, party boarding; no direct loader or departure calls"
                    : "PASS native selection, host payment, party boarding; no direct loader or departure calls");
        }
        finally { ReleaseCombatInput(); }
    }

    private bool FullRunRushVictoryOwnsInput(RoomHandler room)
    {
        GameManager gm = GameManager.Instance;
        if (!FullRunBossRush || fullRunStage == null || fullRunStage.world != 5
            || fullRunStage.departure != "bossrush-victory" || gm == null || gm.IsLoadingLevel
            || !Field<bool>("sessionStarted") || Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") != 5
            || room == null || combatPlayer == null || gm.PrimaryPlayer != combatPlayer
            || combatPlayer.CurrentRoom != room
            || combatPlayer.healthHaver == null || combatPlayer.healthHaver.IsDead || Field<bool>("localDowned")
            || room.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count == 0
            || CombatEnemies(room).Count != 0) return false;
        bool victoryReceipt = Field<bool>("settlementFinalized") && Field<byte>("settlementReason") == 2;
        // Only the host runs the native ending; clients observe its accepted settlement.
        if (role == "A") return fullRunNativeVictory
            && (victoryReceipt || (!Field<bool>("settlementFinalized") && Field<bool>("settlementPending")));
        return Array.IndexOf(roles, role) > 0 && victoryReceipt;
    }

    private bool FullRunRushTerminal(RoomHandler room)
    {
        return FullRunRushVictoryOwnsInput(room) && Field<bool>("settlementFinalized")
            && Field<byte>("settlementReason") == 2 && !Field<bool>("settlementVisible")
            && Field<bool>("nativeDeathPageOwnsSettlement");
    }

    private void WriteFullRunRushBosses()
    {
        List<string> lines = new List<string> { "role\tworld\troom\troomBase\tterminal\tstatus" };
        foreach (KeyValuePair<int, List<RoomHandler>> world in fullRunRushBosses)
            foreach (RoomHandler room in world.Value)
                lines.Add(role + "\t" + world.Key + "\t" + FullRunEvidenceCell(room.GetRoomName())
                    + "\t" + FullRunEvidenceCell(room.area.basePosition.ToString()) + "\t" + (world.Key == 5) + "\t"
                    + (fullRunRushClears.Contains(FullRunRushRoomKey(world.Key, room)) ? "PASS" : "UNCOVERED"));
        File.WriteAllLines(Path.Combine(output, "bossrush-bosses.tsv"), lines.ToArray());
    }

    private IEnumerator RunFullRunBossRushFloor(int floor, int floorCount)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        List<RoomHandler> bosses = new List<RoomHandler>();
        foreach (RoomHandler room in data.rooms)
            if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) bosses.Add(room);
        Check(bosses.Count > 0, "BOSSRUSH naturally generated boss rooms exist");
        fullRunRushBosses.Add(floor, bosses);
        WriteFullRunRushBosses();
        List<RoomHandler> route = CombatRoute(combatPlayer.CurrentRoom, data.Exit);
        foreach (RoomHandler boss in bosses)
            Check(route.Contains(boss), "BOSSRUSH native exit route covers every generated boss " + boss.GetRoomName());
        if (floor == 1 && roles.Length == 2) yield return RunFullRunArrivalSharing();
        RoomHandler previousBoss = null;
        int step = 0;
        foreach (RoomHandler room in route)
        {
            if (previousBoss != null)
            {
                yield return WalkFullRunBossExitRoute(previousBoss, new List<RoomHandler> { room }, floor, step);
                previousBoss = null; step++;
            }
            else yield return WalkCombatRoom(room, floor, ++step);
            if (!bosses.Contains(room)) continue;
            Check(fullRunRushClears.Add(FullRunRushRoomKey(floor, room)), "BOSSRUSH each boss cleared once");
            WriteFullRunRushBosses();
            if (floor == floorCount)
            {
                Check(room.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count > 0,
                    "BOSSRUSH final native boss is Dragun");
                yield return Wait("BOSSRUSH native death sequence requests coop victory", delegate {
                    return FullRunRushTerminal(room);
                }, 90f);
                fullRunRushSettlement = true;
                File.WriteAllLines(Path.Combine(output, "settlement-stats.tsv"),
                    FullRunSettlementRows(Field<IDictionary>("settlementStats")));
                CaptureProbeScreenshot(Path.Combine(output, "bossrush-settlement.png"));
                yield return Barrier("bossrush-victory");
                break;
            }
            yield return RunFullRunPedestals(room, floor);
            yield return SelectFullRunTestGun();
            previousBoss = room;
        }
        combatFloors++;
        if (floor < floorCount)
        {
            ElevatorDepartureController elevator = null;
            foreach (ElevatorDepartureController candidate in UnityEngine.Object.FindObjectsOfType<ElevatorDepartureController>())
                if (candidate.spawnTransform != null && candidate.transform.position.GetAbsoluteRoom() == data.Exit)
                { Check(elevator == null, "BOSSRUSH unique native departure elevator"); elevator = candidate; }
            Check(elevator != null && previousBoss == null, "BOSSRUSH all boss egress precedes native elevator");
            yield return FullRunBoardElevator(elevator, floor);
            yield return Wait("BOSSRUSH native elevator changes world", delegate {
                return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") > floor;
            }, 90f);
            combatTransitions++;
        }
    }

    private bool FinishFullRunBossRush()
    {
        HashSet<string> expectedExits = new HashSet<string>();
        int expectedBosses = 0;
        foreach (KeyValuePair<int, List<RoomHandler>> world in fullRunRushBosses)
        {
            if (world.Key < 1 || world.Key > 5 || world.Value.Count == 0
                || (world.Key == 5 && world.Value.Count != 1)) return false;
            foreach (RoomHandler room in world.Value)
            {
                expectedBosses++;
                string key = FullRunRushRoomKey(world.Key, room);
                if (!fullRunRushClears.Contains(key)) return false;
                if (world.Key < 5) expectedExits.Add(key);
            }
        }
        HashSet<string> observedExits = new HashSet<string>();
        foreach (FullRunBossExit exit in fullRunBossExits)
            if (exit.status != "PASS" || !observedExits.Add(FullRunRushRoomKey(exit.floor, exit.source))) return false;
        WriteFullRunRushBosses();
        return fullRunRushEntry && fullRunRushSettlement && fullRunRushBosses.Count == 5
            && expectedBosses > 5 && combatBossRooms == expectedBosses
            && fullRunRushClears.Count == expectedBosses && expectedExits.SetEquals(observedExits);
    }
}
