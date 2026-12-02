using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("FAIL " + name);
            Console.WriteLine("PASS " + name);
        }

        private static EtgMultiplayerPlugin Fixture(bool client, string scene)
        {
            Time.unscaledTime = 0f;
            Time.timeScale = 1f;
            GameManager.Instance = new GameManager();
            GameStatsManager.Instance = new GameStatsManager();
            TimeTubeCreditsController.IsTimeTubing = false;
            AmmonomiconController.ForceInstance = new AmmonomiconController();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client,
                currentFloorDescriptor = new FloorDescriptor { scene = scene } };
            Instance = plugin;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                plugin.runStats[slot] = new PlayerRunStats { participantId = Guid.NewGuid(), slot = slot,
                    damageDealt = 10d + slot, kills = slot, participation = 5f };
                plugin.playerVitals[slot] = new PlayerVitals { sequence = 1 };
            }
            Peer peer = new Peer { assignedSlot = 1, participantId = plugin.runStats[1].participantId,
                handle = new PeerHandle { id = 2 } };
            plugin.peers[peer.handle] = peer;
            plugin.participantId = plugin.runStats[client ? 1 : 0].participantId;
            return plugin;
        }

        private static void OpenNative(bool death, bool victory)
        {
            AmmonomiconController.ForceInstance.OpenAmmonomicon(death, victory);
        }

        private static void Authority()
        {
            foreach (bool active in new bool[] { false, true })
            {
                EtgMultiplayerPlugin host = Fixture(false, "fs_pilot");
                host.pastSceneActive = active;
                OpenNative(false, false);
                OpenNative(true, false);
                Check(host.hostVictoryOutcomePackets == null && !host.settlementPending,
                    "ordinary book and game over do not authorize victory");
                OpenNative(true, true);
                Check(host.hostVictoryOutcomePackets != null, "host true/true ignores visual active=" + active);
                uint sequence = host.pastSceneSequence;
                OpenNative(true, true);
                Check(host.pastSceneSequence == sequence && host.pastSceneControls.Count == 1,
                    "host true/true publishes one Outcome");
            }
            EtgMultiplayerPlugin client = Fixture(true, "fs_guide");
            client.pastSceneApplyingControl = true;
            OpenNative(true, true);
            Check(AmmonomiconController.ForceInstance.opens == 0 && !client.hostVictoryReceived
                && !client.victorySettlementRequested, "client local victory denied during unrelated control");
            client.sessionStarted = false;
            OpenNative(true, true);
            Check(AmmonomiconController.ForceInstance.opens == 1, "single player entry remains native");
            foreach (GameManager.GameMode mode in new GameManager.GameMode[] {
                GameManager.GameMode.NORMAL, GameManager.GameMode.SUPERBOSSRUSH, GameManager.GameMode.BOSSRUSH })
            {
                foreach (bool advanced in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin host = Fixture(false, "tt_dragun");
                    GameManager.Instance.CurrentGameMode = mode;
                    if (advanced) TerminalNativeProjection.AdvancedDraGunDeathController();
                    else TerminalNativeProjection.DraGunDeathController();
                    Check((host.hostVictoryOutcomePackets != null) == (mode == GameManager.GameMode.BOSSRUSH),
                        "native dragon terminal condition advanced=" + advanced + " mode=" + mode);
                }
            }
            foreach (bool relay in new bool[] { true, false })
            {
                EtgMultiplayerPlugin host = Fixture(false, "tt_bullethell");
                GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
                GameManager.Instance.PrimaryPlayer.characterIdentity = relay ? PlayableCharacters.Eevee : PlayableCharacters.Guide;
                IEnumerator routine = TerminalNativeProjection.Infinilich();
                while (routine.MoveNext()) { }
                Check((host.hostVictoryOutcomePackets != null) == !relay && GameManager.Instance.restarts == (relay ? 1 : 0),
                    "native Paradox relay precedes Super terminal relay=" + relay);
            }
            foreach (bool continuing in new bool[] { true, false })
            {
                EtgMultiplayerPlugin host = Fixture(false, "tt_hell");
                TerminalNativeProjection.ArkDecision(continuing);
                Check((host.hostVictoryOutcomePackets != null) == !continuing, "native Ark continue is not terminal continue=" + continuing);
            }
        }

        private static void ReceiveOutcome(EtgMultiplayerPlugin client, uint sequence)
        {
            PastSceneWire.Frame frame = new PastSceneWire.Frame { Kind = PastSceneWire.Outcome, Id = 4,
                Floor = (ushort)client.myFloor, Sequence = sequence, Values = new float[] { 0f, 1f, 1f, 0f, 0f, 0f } };
            foreach (byte[] packet in PastSceneWire.Encode(frame, ProtocolRevision))
            {
                Check(PastSceneWire.ValidPacket(packet, ProtocolRevision), "Outcome passes real codec packet validation");
                client.HandlePastScene(packet);
            }
        }

        private static IEnumerator EndpointThenYield()
        {
            OpenNative(true, true);
            yield return null;
        }

        private static IEnumerator EmptyRoutine()
        {
            yield break;
        }

        private static IEnumerator BrokenRoutine()
        {
            yield return null;
            throw new InvalidOperationException("fixture native routine failure");
        }

        private static IEnumerator ParkedRoutine()
        {
            while (true) yield return null;
        }

        private static void InstallLease(EtgMultiplayerPlugin client, bool guide, IEnumerator routine,
            Func<bool> sourceAlive, float stall, float maximum)
        {
            GameManager.Instance.PrimaryPlayer.SetInputOverride("past");
            GameManager.Instance.PrimaryPlayer.SetInputOverride("time tube");
            if (guide)
            {
                GuideEndingReplayLease lease = new GuideEndingReplayLease { Controller = new GuidePastController() };
                lease.Driver = new BossNativePresentationDriver(routine, sourceAlive, () => Time.unscaledTime,
                    () => Time.timeScale, instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction),
                    stall, maximum, instruction => instruction is Coroutine);
                client.guideEndingReplay = lease;
            }
            else
            {
                ConvictEndingReplayLease lease = new ConvictEndingReplayLease { Controller = new ConvictPastController(),
                    Anchor = new Transform() };
                lease.Driver = new BossNativePresentationDriver(routine, sourceAlive, () => Time.unscaledTime,
                    () => Time.timeScale, instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction),
                    stall, maximum, instruction => instruction is Coroutine);
                client.convictEndingReplay = lease;
            }
        }

        private static BossNativePresentationDriver Driver(EtgMultiplayerPlugin client, bool guide)
        {
            return guide ? client.guideEndingReplay.Driver : client.convictEndingReplay.Driver;
        }

        private static bool Advance(EtgMultiplayerPlugin client, bool guide)
        {
            if (guide)
            {
                client.guideEndingReplay.ResumedInstruction = client.guideEndingReplay.Driver.Current;
                client.guideEndingReplay.UnityResumed = true;
                return client.AdvanceGuideEnding(client.guideEndingReplay);
            }
            client.convictEndingReplay.ResumedInstruction = client.convictEndingReplay.Driver.Current;
            client.convictEndingReplay.UnityResumed = true;
            return client.AdvanceConvictEnding(client.convictEndingReplay);
        }

        private static void Finish(EtgMultiplayerPlugin client, bool guide)
        {
            if (guide) client.FinishGuideEndingReplay(client.guideEndingReplay, client.guideEndingReplay.Driver.Result);
            else client.FinishConvictEndingReplay(client.convictEndingReplay, client.convictEndingReplay.Driver.Result);
        }

        private static void CompleteTail(EtgMultiplayerPlugin client, bool guide)
        {
            BossNativePresentationDriver driver = Driver(client, guide);
            Check(Advance(client, guide) && driver.Current is Coroutine, "native ending yields credits child " + guide);
            Coroutine child = (Coroutine)driver.Current;
            Check(!child.Completed, "credits child is not drained by parent " + guide);
            child.Complete();
            Check(!Advance(client, guide) && driver.Result == BossNativePresentationDriver.Exit.Completed,
                "native tail reaches endpoint and actual MoveNext false " + guide);
            Finish(client, guide);
        }

        private static void Replay()
        {
            foreach (bool guide in new bool[] { true, false })
            {
                string name = guide ? "Guide" : "Convict";
                string scene = guide ? "fs_guide" : "fs_convict";
                EtgMultiplayerPlugin client = Fixture(true, scene);
                ReceiveOutcome(client, 1);
                Check(AmmonomiconController.ForceInstance.opens == 0 && client.ClientEndingReplayRequired
                    && !client.ClientEndingReplayReady, name + " host before lease waits by floor");
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                Check(Advance(client, guide), name + " starts credits child");
                BossNativePresentationDriver driver = Driver(client, guide);
                int steps = driver.Steps;
                Time.unscaledTime = 3f;
                client.TickGuideReplays();
                client.TickConvictReplays();
                client.TickTerminalCoordination();
                Check(driver.Result == BossNativePresentationDriver.Exit.Running && driver.Steps == steps
                    && AmmonomiconController.ForceInstance.opens == 0 && GameManager.Instance.pauses == 0
                    && client.CanUseLocalNpc(GameManager.Instance.PrimaryPlayer) && !client.pastSceneActive,
                    name + " host-first keeps child coroutine running");
                IEnumerator credits = null;
                Check(PastSceneCreditsPrefix(ref credits), name + " Outcome does not suppress local credits");
                ((Coroutine)driver.Current).Complete();
                Check(!Advance(client, guide) && AmmonomiconController.ForceInstance.opens == 0,
                    name + " no result open inside native MoveNext stack");
                Finish(client, guide);
                Check(AmmonomiconController.ForceInstance.opens == 1 && client.victorySettlementRequested,
                    name + " host-first opens after real Completed");

                client = Fixture(true, scene);
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                CompleteTail(client, guide);
                Check(GameManager.Instance.PrimaryPlayer.inputs.Contains("past")
                    && GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube") && GameManager.Instance.pauses == 0,
                    name + " local-first retains original input locks");
                driver = Driver(client, guide);
                steps = driver.Steps;
                Time.unscaledTime = 150f;
                client.TickGuideReplays();
                client.TickConvictReplays();
                Finish(client, guide);
                Check(driver.Result == BossNativePresentationDriver.Exit.Completed && driver.Steps == steps,
                    name + " Finished waiter is not reticked or timed out");
                ReceiveOutcome(client, 1);
                Check(client.victorySettlementRequested && AmmonomiconController.ForceInstance.opens == 1,
                    name + " first late Outcome opens the completed local replay");
                ReceiveOutcome(client, 2);
                client.TickTerminalCoordination();
                Check(AmmonomiconController.ForceInstance.opens == 1 && driver.Result == BossNativePresentationDriver.Exit.Completed,
                    name + " duplicate Outcome does not reopen or revive Driver");

                client = Fixture(true, scene);
                InstallLease(client, guide, EmptyRoutine(), () => true, 2f, 100f);
                Check(!Advance(client, guide), name + " empty driver actually Completed");
                if (guide) client.guideEndingReplay.Finished = true;
                else client.convictEndingReplay.Finished = true;
                Check(!client.ClientEndingReplayReady, name + " Completed without native endpoint is not Ready");

                client = Fixture(true, scene);
                InstallLease(client, guide, EndpointThenYield(), () => true, 2f, 100f);
                Check(Advance(client, guide), name + " endpoint routine yields before completion");
                if (guide) client.guideEndingReplay.Finished = true;
                else client.convictEndingReplay.Finished = true;
                Check(!client.ClientEndingReplayReady, name + " endpoint before MoveNext false is not Ready");
                client = Fixture(true, scene);
                InstallLease(client, guide, EmptyRoutine(), () => true, 2f, 100f);
                OpenNative(true, true);
                Check(!(guide ? client.guideEndingReplay.NativeVictoryReached : client.convictEndingReplay.NativeVictoryReached),
                    name + " local call outside replay cannot mark native endpoint");

                client = Fixture(true, scene);
                InstallLease(client, guide, EndpointThenYield(), () => true, 2f, 100f);
                ReceiveOutcome(client, 1);
                Check(Advance(client, guide) && AmmonomiconController.ForceInstance.opens == 0
                    && !client.ClientEndingReplayReady && GameManager.Instance.pauses == 0,
                    name + " native endpoint alone cannot open while driver still Running");
                Check(!Advance(client, guide), name + " yielded endpoint completes only on next MoveNext");
                Finish(client, guide);
                Check(AmmonomiconController.ForceInstance.opens == 1, name + " endpoint plus host waits for driver completion");

                client = Fixture(true, scene);
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                IEnumerator owner = guide ? client.RunGuideEndingReplay(client.guideEndingReplay)
                    : client.RunConvictEndingReplay(client.convictEndingReplay);
                Check(owner.MoveNext() && owner.Current is Coroutine, name + " real replay wrapper yields native child untouched");
                driver = Driver(client, guide);
                ReceiveOutcome(client, 1);
                Time.unscaledTime = 3f;
                client.TickGuideReplays();
                client.TickConvictReplays();
                Check(!driver.Finished && GameManager.Instance.pauses == 0,
                    name + " real wrapper child wait survives host Outcome");
                ((Coroutine)owner.Current).Complete();
                Check(!owner.MoveNext() && driver.Result == BossNativePresentationDriver.Exit.Completed
                    && AmmonomiconController.ForceInstance.opens == 1,
                    name + " real wrapper finally hands off after native MoveNext false");

                FailedReplayFinishes(guide);
                client = Fixture(true, scene);
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                CompleteTail(client, guide);
                driver = Driver(client, guide);
                client.ClearTerminalReplayState();
                client.TickTerminalCoordination();
                Check(!client.hostVictoryReceived && client.guideEndingReplay == null && client.convictEndingReplay == null
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("past") && !GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube")
                    && driver.Result == BossNativePresentationDriver.Exit.Completed && AmmonomiconController.ForceInstance.opens == 0,
                    name + " retired Finished waiter releases locks without revival");
            }
        }

        // #1634 lets a host Outcome open after abort; older sources still wait for a native endpoint.
        private static void CheckAbortedReplayOutcome(EtgMultiplayerPlugin client, bool guide, bool hostFirst, string scenario)
        {
#if REPLAY_ABORT_RELEASES_WAIT
            Check(client.clientEndingReplayAborted && !client.ClientEndingReplayRequired && !client.ClientEndingReplayReady
                && client.hostVictoryReceived == hostFirst && client.victorySettlementRequested == hostFirst
                && AmmonomiconController.ForceInstance.opens == (hostFirst ? 1 : 0),
                scenario + " abort is not Ready and needs host authority to open");
            if (!hostFirst)
            {
                ReceiveOutcome(client, 1);
                Check(client.hostVictoryReceived && client.victorySettlementRequested && AmmonomiconController.ForceInstance.opens == 1,
                    scenario + " first late Outcome opens after abort");
            }
            ReceiveOutcome(client, 2);
            client.TickTerminalCoordination();
            Check(client.victorySettlementRequested && AmmonomiconController.ForceInstance.opens == 1,
                scenario + " duplicate Outcome does not reopen after abort");
#else
            if (!hostFirst) ReceiveOutcome(client, 1);
            Check(client.hostVictoryReceived && client.ClientEndingReplayRequired && !client.victorySettlementRequested
                && AmmonomiconController.ForceInstance.opens == 0, scenario + " host Outcome cannot bypass the historical replay wait");
#endif
            Check(!client.ClientEndingReplayReady && (guide ? client.guideEndingCompleted : client.convictEndingCompleted) == 0,
                scenario + " abort never records a successful native replay");
        }

        private static void FailedReplayFinishes(bool guide)
        {
            string name = guide ? "Guide" : "Convict";
            foreach (bool hostFirst in new bool[] { false, true })
            foreach (BossNativePresentationDriver.Exit exit in new BossNativePresentationDriver.Exit[] {
                BossNativePresentationDriver.Exit.Stalled, BossNativePresentationDriver.Exit.TimedOut,
                BossNativePresentationDriver.Exit.SourceDestroyed, BossNativePresentationDriver.Exit.Failed,
                BossNativePresentationDriver.Exit.Aborted })
            {
                EtgMultiplayerPlugin client = Fixture(true, guide ? "fs_guide" : "fs_convict");
                IEnumerator routine = exit == BossNativePresentationDriver.Exit.Failed ? BrokenRoutine() : ParkedRoutine();
                InstallLease(client, guide, routine, () => exit != BossNativePresentationDriver.Exit.SourceDestroyed,
                    2f, exit == BossNativePresentationDriver.Exit.TimedOut ? 2f : 100f);
                if (hostFirst) ReceiveOutcome(client, 1);
                Advance(client, guide);
                BossNativePresentationDriver driver = Driver(client, guide);
                ConvictEndingReplayLease convictLease = client.convictEndingReplay;
                if (exit == BossNativePresentationDriver.Exit.Aborted) driver.Abort();
                else if (exit == BossNativePresentationDriver.Exit.Failed) Advance(client, guide);
                else if (exit != BossNativePresentationDriver.Exit.SourceDestroyed) { Time.unscaledTime = 3f; driver.Tick(false); }
                string scenario = name + " exit=" + exit + " hostFirst=" + hostFirst;
                Check(driver.Result == exit && !client.ClientEndingReplayReady && client.ClientEndingReplayRequired
                    && !client.victorySettlementRequested && AmmonomiconController.ForceInstance.opens == 0,
                    scenario + " driver failure alone does not release the replay wait");
                Finish(client, guide);
                client.TickTerminalCoordination();
                Check(driver.Result == exit && client.guideEndingReplay == null && client.convictEndingReplay == null
                    && (guide ? client.guideEndingAborted : client.convictEndingAborted) == 1
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("past")
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube")
                    && (guide || convictLease.Anchor == null),
                    scenario + " failed Finish retires lease and restores original locks");
                CheckAbortedReplayOutcome(client, guide, hostFirst, scenario);
                Check(driver.Result == exit, scenario + " host Outcome leaves the failed driver retired");
            }
        }

        private static void Review()
        {
            EtgMultiplayerPlugin victoryHost = FinalHost(2);
            byte[] victoryLife = victoryHost.BuildCoopLifePacket();
            EtgMultiplayerPlugin deathHost = FinalHost(1);
            byte[] deathLife = deathHost.BuildCoopLifePacket();
            foreach (bool guide in new bool[] { true, false })
            {
                string name = guide ? "Guide" : "Convict";
                string scene = guide ? "fs_guide" : "fs_convict";
                foreach (bool hostFirst in new bool[] { false, true })
                {
                    string scenario = name + " EmptyRoutine hostFirst=" + hostFirst;
                    EtgMultiplayerPlugin empty = Fixture(true, scene);
                    InstallLease(empty, guide, EmptyRoutine(), () => true, 2f, 100f);
                    if (hostFirst) ReceiveOutcome(empty, 1);
                    BossNativePresentationDriver emptyDriver = Driver(empty, guide);
                    Check(!Advance(empty, guide) && emptyDriver.Result == BossNativePresentationDriver.Exit.Completed
                        && !empty.ClientEndingReplayReady && !empty.victorySettlementRequested && AmmonomiconController.ForceInstance.opens == 0,
                        scenario + " driver completes without endpoint or victory");
                    Finish(empty, guide);
                    empty.TickTerminalCoordination();
                    Check(empty.guideEndingReplay == null && empty.convictEndingReplay == null
                        && (guide ? empty.guideEndingAborted : empty.convictEndingAborted) == 1
                        && !GameManager.Instance.PrimaryPlayer.inputs.Contains("past")
                        && !GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube"),
                        scenario + " Finish retires the empty lease and restores inputs");
                    CheckAbortedReplayOutcome(empty, guide, hostFirst, scenario);
                }
                FailedReplayFinishes(guide);

                EtgMultiplayerPlugin client = Fixture(true, scene);
                InstallLease(client, guide, ParkedRoutine(), () => true, 2f, 100f);
                Advance(client, guide);
                BossNativePresentationDriver driver = Driver(client, guide);
                client.HandleCoopLife(victoryLife);
                victoryHost.DeliverSettlement(client);
                Check(client.finalSettlementPacket != null && client.hostVictoryReceived
                    && client.terminalSettlementPhase == 2 && !client.ClientEndingReplayReady
                    && !client.settlementPending && !client.settlementFinalized,
                    name + " unfinished replay holds validated final phase and host authorization");
                client.ClearTerminalReplayState();
                Check(client.finalSettlementPacket == null && !client.hostVictoryReceived
                    && !client.clientVictoryPageOpening && client.hostVictoryOutcomePackets == null
                    && client.terminalSettlementPhase == 0 && !client.settlementPending && !client.settlementFinalized,
                    name + " reset clears cached final and terminal authorization");
                client.TickTerminalCoordination();
                Check(client.guideEndingReplay == null && client.convictEndingReplay == null
                    && driver.Result == BossNativePresentationDriver.Exit.Aborted
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("past")
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube")
                    && AmmonomiconController.ForceInstance.opens == 0,
                    name + " Reset first clears running lease locks without consuming old final");

                client = Fixture(true, scene);
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                CompleteTail(client, guide);
                driver = Driver(client, guide);
                client.HandleCoopLife(deathLife);
                deathHost.DeliverSettlement(client);
                Check(client.settlementFinalized && client.finalSettlementPacket != null
                    && (guide ? client.guideEndingReplay != null : client.convictEndingReplay != null),
                    name + " Finished waiter receives genuine death final before teardown");
                client.ClearTerminalReplayState();
                client.TickTerminalCoordination();
                Check(client.finalSettlementPacket == null && !client.settlementPending && !client.settlementFinalized
                    && !client.hostVictoryReceived && client.terminalSettlementPhase == 0
                    && client.guideEndingReplay == null && client.convictEndingReplay == null
                    && driver.Result == BossNativePresentationDriver.Exit.Completed
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("past")
                    && !GameManager.Instance.PrimaryPlayer.inputs.Contains("time tube")
                    && AmmonomiconController.ForceInstance.opens == 0,
                    name + " Reset before Finished clear permits real Restore despite old death display");
            }
            LateDeathView();
        }

        private static void LateDeathView()
        {
            EtgMultiplayerPlugin client = Fixture(true, "tt_dragun");
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            AIActor actor = new AIActor { ParentRoom = player.CurrentRoom };
            byte[] frame = new byte[BossDeathViewWire.Size];
            Array.Copy(BitConverter.GetBytes(Magic), 0, frame, 0, 4);
            frame[4] = BossDeathViewWire.MsgBossDeathView;
            frame[5] = BossDeathViewWire.Active | BossDeathViewWire.Locked;
            frame[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(1u), 0, frame, 8, 4);
            Array.Copy(BitConverter.GetBytes((ushort)1), 0, frame, 12, 2);
            Array.Copy(BitConverter.GetBytes(2f), 0, frame, 24, 4);
            Array.Copy(BitConverter.GetBytes(3f), 0, frame, 28, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, frame, 32, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, frame, 36, 4);
            Check(BossDeathViewWire.Valid(frame, ProtocolRevision), "late view fixture is a valid actual view packet");
            client.BeginBossDeathView(1, actor);
            client.HandleBossDeathView(frame);
            client.TickBossDeathView();
            Check(client.bossDeathView != null && client.bossDeathCamera == GameManager.Instance.MainCameraController
                && GameManager.Instance.MainCameraController.ManualControl && player.inputs.Contains(BossDeathViewReason),
                "real Begin Handle Tick acquires valid pre-result death view");
            ReceiveOutcome(client, 1);
            CameraController camera = GameManager.Instance.MainCameraController;
            Vector3 resultPosition = camera.OverridePosition;
            float resultZoom = camera.CurrentZoomScale;
            int pauses = GameManager.Instance.pauses;
            client.BeginBossDeathView(1, actor);
            Check(client.victorySettlementRequested && client.bossDeathView == null,
                "real late Begin refuses death view after victory request");
            Array.Copy(BitConverter.GetBytes(2u), 0, frame, 8, 4);
            client.HandleBossDeathView(frame);
            client.TickBossDeathView();
            Check(client.bossDeathView == null && client.bossDeathCamera == null && !camera.ManualControl
                && camera.OverridePosition == resultPosition && camera.CurrentZoomScale == resultZoom
                && !player.inputs.Contains(BossDeathViewReason) && GameManager.Instance.IsPaused
                && GameManager.Instance.pauses == pauses && AmmonomiconController.ForceInstance.opens == 1,
                "real late Handle Tick cannot acquire camera or overwrite result ownership");
        }

        private static EtgMultiplayerPlugin FinalHost(byte reason)
        {
            EtgMultiplayerPlugin host = Fixture(false, "tt_dragun");
            host.runStats[0].cardItems.Add(1000);
#if SETTLEMENT_EQUIPMENT_PAGES
            // The last pickup is on a second equipment page, outside the fixed table's item slots.
            for (int id = 1001; id <= 1049; id++) host.runStats[0].cardItems.Add(id);
#endif
            if (reason == 2) OpenNative(true, true);
            else host.BeginSettlement(reason);
            Time.unscaledTime = 7f;
            host.TickSettlement(7f);
            Check(host.settlementFinalized && host.finalSettlementPacket != null, "real Begin and deadline Freeze produce final reason=" + reason);
            return host;
        }

        // Replay a captured broadcast/resend in its original order, without generating replacement pages.
        private void ReceiveSettlementBatch(List<byte[]> batch)
        {
            foreach (byte[] packet in batch)
            {
                if (packet[4] == MsgSettlement) HandleSettlement(packet);
#if SETTLEMENT_EQUIPMENT_PAGES
                else if (packet[4] == MsgRunStats) HandleStatsEquipment(packet);
#endif
            }
        }

        private static void Final()
        {
            foreach (bool guide in new bool[] { true, false })
            {
                string name = guide ? "Guide" : "Convict";
                EtgMultiplayerPlugin host = FinalHost(2);
                byte[] firstTable = host.finalSettlementPacket;
                Check(TerminalPacketComplete(firstTable), "host final passes actual packet shape gate");
                EtgMultiplayerPlugin client = Fixture(true, guide ? "fs_guide" : "fs_convict");
#if SETTLEMENT_EQUIPMENT_PAGES
                client.HandleSettlement(firstTable);
                Check(client.finalSettlementPacket == null && !client.hostVictoryReceived && client.sentRun.Count == 0,
                    name + " final without equipment pages cannot authorize or ACK");
#endif
                client.ReceiveSettlementBatch(host.sentRun);
                Check(client.hostVictoryReceived && client.finalSettlementPacket != null && client.sentRun.Count == 1
                    && !client.settlementPending && !client.settlementFinalized && !client.settlementVisible
                    && AmmonomiconController.ForceInstance.opens == 0 && GameManager.Instance.pauses == 0
                    && client.CanUseLocalNpc(GameManager.Instance.PrimaryPlayer), name + " final-only caches and ACKs without display");
#if SETTLEMENT_EQUIPMENT_PAGES
                Check(client.settlementStats[0].cardItems.Contains(1049), name + " applies the last pickup from paged equipment");
#else
                Check(client.settlementStats[0].cardItems.Contains(1000), name + " applies inline equipment from the final table");
#endif
                byte[] ack = client.sentRun[0];
                Check(ack[4] == MsgSettlementAck && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(firstTable, 8)
                    && BitConverter.ToUInt32(ack, 12) == SettlementChecksum(firstTable)
                    && ReadParticipantId(ack, SettlementAckIdOffset) == ReadParticipantId(firstTable, SettlementIdOffset)
                    && ReadParticipantId(ack, SettlementAckBranchOffset) == ReadParticipantId(firstTable, SettlementBranchOffset)
                    && BitConverter.ToInt64(ack, SettlementAckCutOffset) == BitConverter.ToInt64(firstTable, SettlementCommitCutOffset),
                    name + " actual ACK preserves revision table coordinates");
                host.DeliverSettlement(client);
                Check(client.sentRun.Count == 2 && !client.settlementFinalized, "duplicate final ACKs while waiting");
                host.runStats[0].damageDealt = 42d;
#if SETTLEMENT_EQUIPMENT_PAGES
                List<int> items = host.runStats[0].cardItems;
                items[items.Count - 1] = 1050;
                host.RefreshCardData(); // Republish reads the host's equipment text, not just the pickup list.
#endif
                host.RepublishSettlement();
                host.DeliverSettlement(client);
                Check(client.sentRun.Count == 3 && client.settlementCorrectionsApplied == 1 && client.settlementStats[0].damageDealt == 42d
                    && !client.settlementFinalized, "correction final ACKs while waiting");
#if SETTLEMENT_EQUIPMENT_PAGES
                Check(client.settlementStats[0].cardItems.Contains(1050) && !client.settlementStats[0].cardItems.Contains(1049),
                    name + " correction replaces the last equipment page pickup");
#endif
                client.ReceiveSettlementBatch(host.sentRun); // Replay the captured first freeze, not a regenerated batch.
                Check(client.sentRun.Count == 3 && client.settlementStats[0].damageDealt == 42d
                    && client.settlementRevision == host.settlementRevision, "stale final cannot replace correction");
#if SETTLEMENT_EQUIPMENT_PAGES
                Check(client.settlementEquipment[0].revision == host.settlementRevision
                    && client.settlementEquipment[0].text == host.runStats[0].cardItemsText
                    && client.settlementStats[0].cardItems.Contains(1050) && !client.settlementStats[0].cardItems.Contains(1049),
                    name + " stale batch cannot roll back the corrected last equipment page");
#endif
                InstallLease(client, guide, guide ? TerminalNativeProjection.GuideTail() : TerminalNativeProjection.ConvictTail(), () => true, 2f, 100f);
                CompleteTail(client, guide);
                Check(client.settlementFinalized && AmmonomiconController.ForceInstance.opens == 1,
                    name + " final-only authorizes after local completion");
                client.TickSettlement(0.2f);
                Check(client.settlementView != null && client.settlementView.inputs.Equals(client.SettlementViewInputs()),
                    name + " real view cache builds from received final coordinates");
                long viewBuilds = client.settlementViewModelBuilds;
                int deathWrites = GameStatsManager.Instance.deathStatWrites;
                var oldInputs = client.settlementView.inputs;
                host.runStats[0].damageDealt = 55d;
                host.RepublishSettlement();
                host.DeliverSettlement(client);
                client.TickSettlement(0.2f);
                SettlementViewRow first = client.settlementView.rows.Find(row => row.slot == 0);
                Check(client.settlementViewModelBuilds == viewBuilds + 1 && !client.settlementView.inputs.Equals(oldInputs)
                    && client.settlementView.inputs.Equals(client.SettlementViewInputs()) && first.damageValue == 55d
                    && client.settlementFinalized && GameStatsManager.Instance.deathStatWrites == deathWrites
                    && AmmonomiconController.ForceInstance.opens == 1,
                    name + " displayed correction updates real revision checksum cache without reapplying death");
                host.DeliverSettlement(client);
                client.TickTerminalCoordination();
                Check(client.sentRun.Count == 5 && AmmonomiconController.ForceInstance.opens == 1,
                    name + " displayed duplicate ACKs without reopening");
#if PAST_ENDING_START_DEADLINE
                EtgMultiplayerPlugin missing = Fixture(true, guide ? "fs_guide" : "fs_convict");
                GameManager manager = GameManager.Instance;
                PlayerController player = manager.PrimaryPlayer;
                player.SetInputOverride("past");
                player.SetInputOverride("time tube");
                player.SetInputOverride("unrelated");
                manager.MainCameraController.SetManualControl(true, false);
                Time.unscaledTime = 20f;
                missing.TickSettlement(0.2f);
                Check(!missing.victorySettlementRequested, name + " missing replay does not authorize itself");
                host.DeliverSettlement(missing);
                Time.unscaledTime = 24.9f;
                host.RepublishSettlement();
                host.DeliverSettlement(missing);
                missing.TickSettlement(0.2f);
                Check(!missing.victorySettlementRequested && !missing.settlementFinalized && manager.MainCameraController.ManualControl,
                    name + " accepted final and correction still wait before the first deadline");
                Time.unscaledTime = 25f;
                missing.TickSettlement(0.2f);
                Check(missing.settlementFinalized && AmmonomiconController.ForceInstance.opens == 1
                    && !manager.MainCameraController.ManualControl && player.inputs.Contains("unrelated")
                    && !player.inputs.Contains("past") && !player.inputs.Contains("time tube"),
                    name + " missing replay opens the real final at the first deadline and releases Past controls");
                host.DeliverSettlement(missing);
                missing.TickSettlement(0.2f);
                Check(AmmonomiconController.ForceInstance.opens == 1, name + " duplicate final cannot reopen fallback");
#endif
            }
            EtgMultiplayerPlugin ackHost = FinalHost(2);
            byte[] packet = ackHost.finalSettlementPacket;
            foreach (string invalid in new string[] { "reason", "mask", "protocol", "checksum", "duration", "revision", "duplicate-slot", "bad-record", "missing-slot" })
            {
                EtgMultiplayerPlugin sender = invalid == "revision" ? FinalHost(2) : ackHost;
                EtgMultiplayerPlugin client = Fixture(true, "fs_guide");
                byte[] broken = (byte[])sender.finalSettlementPacket.Clone();
                if (invalid == "reason") broken[7] = 0;
                else if (invalid == "mask") broken[12] = 16;
                else if (invalid == "protocol") broken[SettlementProtocolOffset]--;
                else if (invalid == "checksum") broken[SettlementHeaderSize + 8] ^= 1;
                else if (invalid == "duration") Array.Copy(BitConverter.GetBytes(float.NaN), 0, broken, SettlementDurationOffset, 4);
                else if (invalid == "revision")
                {
                    // Fault the sender coordinate too: a zero-revision table must not fail merely for missing matching pages.
                    sender.settlementRevision = 0;
                    broken = sender.BuildSettlementPacket();
                }
                else if (invalid == "duplicate-slot") broken[SettlementHeaderSize + SettlementRecordSize] = 0;
                else if (invalid == "bad-record") Array.Copy(BitConverter.GetBytes(-1d), 0, broken, SettlementHeaderSize + 8, 8);
                else broken[6] = 3;
                if (invalid != "checksum") Array.Copy(BitConverter.GetBytes(SettlementChecksum(broken)), 0, broken, SettlementChecksumOffset, 4);
                sender.DeliverSettlement(client, broken);
                Check(!client.hostVictoryReceived && client.finalSettlementPacket == null && client.sentRun.Count == 0
                    && AmmonomiconController.ForceInstance.opens == 0, "invalid final never authorizes or ACKs kind=" + invalid);
            }
            EtgMultiplayerPlugin lifeHost = Fixture(false, "fs_guide");
            lifeHost.BeginSettlement(2);
            byte[] life = lifeHost.BuildCoopLifePacket();
            Check(TerminalPacketComplete(life), "actual life builder produces complete phase1 packet");
            EtgMultiplayerPlugin waiting = Fixture(true, "fs_guide");
            waiting.HandleCoopLife(life);
            waiting.TickSettlement(0.2f);
            Check(waiting.terminalSettlementPhase == 1 && !waiting.hostVictoryReceived && !waiting.settlementPending
                && !waiting.settlementFinalized && GameManager.Instance.pauses == 0
                && waiting.CanUseLocalNpc(GameManager.Instance.PrimaryPlayer) && waiting.sentRun.Count == 1
                && waiting.sentRun[0][4] == MsgFinalStatsReady, "life facts allow final-ready ACK flow without interrupting local NPC");
            Array.Copy(BitConverter.GetBytes(BitConverter.ToUInt32(life, 8) + 1), 0, life, 8, 4);
            life[7] = 2;
            waiting.HandleCoopLife(life);
            waiting.TickSettlement(0.2f);
            Check(waiting.terminalSettlementPhase == 2 && !waiting.hostVictoryReceived && !waiting.settlementFinalized
                && !waiting.settlementPending && waiting.CanUseLocalNpc(GameManager.Instance.PrimaryPlayer),
                "phase2 life cannot stand in for actual host final or interrupt local ending");
            life[7] = 1;
            EtgMultiplayerPlugin ordinaryLife = Fixture(true, "fs_pilot");
            ordinaryLife.HandleCoopLife(life);
            Check(ordinaryLife.settlementPending && !ordinaryLife.hostVictoryReceived,
                "phase1 on stopped local director preserves ordinary settlement pending");
            lifeHost = Fixture(false, "fs_guide");
            lifeHost.BeginSettlement(1);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                CoopLife down = lifeHost.GetCoopLife(slot);
                down.deaths = 1;
                SetLifePhase(down, LifePhaseDowned, LifeReasonLethal);
            }
            byte[] deadLife = lifeHost.BuildCoopLifePacket();
            EtgMultiplayerPlugin deadWaiting = Fixture(true, "fs_guide");
            deadWaiting.HandleCoopLife(deadLife);
            Check(deadWaiting.RosterAllDead() && deadWaiting.settlementPending && !deadWaiting.hostVictoryReceived,
                "phase1 all-dead roster does not defer genuine death settlement");
            EtgMultiplayerPlugin duelHost = FinalHost(3);
            EtgMultiplayerPlugin duelClient = Fixture(true, "fs_guide");
            duelHost.DeliverSettlement(duelClient);
            Check(duelClient.settlementFinalized && !duelClient.hostVictoryReceived && AmmonomiconController.ForceInstance.opens == 0,
                "Coop duel custom final does not grant native victory");
            EtgMultiplayerPlugin deathHost = FinalHost(1);
            EtgMultiplayerPlugin deathClient = Fixture(true, "fs_guide");
            deathClient.participantId = ReadParticipantId(deathHost.finalSettlementPacket,
                SettlementHeaderSize + deathClient.mySlot * SettlementRecordSize + SettlementIdentityOffset);
            deathHost.DeliverSettlement(deathClient);
            Check(deathClient.settlementFinalized && deathClient.gameOverRequests == 1 && !deathClient.hostVictoryReceived
                && GameStatsManager.Instance.deathStatWrites == 1 && AmmonomiconController.ForceInstance.opens == 0,
                "death final without phase1 still uses real multiplayer death consumer");
            deathHost.DeliverSettlement(deathClient);
            Check(GameStatsManager.Instance.deathStatWrites == 1 && deathClient.gameOverRequests == 1,
                "duplicate death final does not repeat native death registration");

            EtgMultiplayerPlugin ackClient = Fixture(true, "fs_guide");
            ackHost.DeliverSettlement(ackClient);
            byte[] validAck = ackClient.sentRun[0];
            Check(TerminalPacketComplete(validAck), "actual settlement ACK passes source packet shape gate");
            foreach (int offset in new int[] { 8, 12, SettlementAckIdOffset, SettlementAckBranchOffset, SettlementAckCutOffset })
            {
                byte[] wrongAck = (byte[])validAck.Clone();
                wrongAck[offset] ^= 1;
                ackHost.HandleSettlementAck(wrongAck, new PeerHandle { id = 2 });
                Check(ackHost.settlementAcknowledged.Count == 0, "actual host ACK rejects mismatched coordinate offset=" + offset);
            }
            ackHost.HandleSettlementAck(validAck, new PeerHandle { id = 2 });
            Check(ackHost.settlementAcknowledged.Count == 1, "actual host accepts validated final ACK");
            foreach (byte[] malformed in new byte[][] { new byte[0], new byte[8], new byte[packet.Length - 1] })
                Check(!TerminalPacketComplete(malformed), "actual final gate rejects truncated packet length=" + malformed.Length);
            byte[] truncated = new byte[packet.Length - 1];
            Array.Copy(packet, truncated, truncated.Length);
            Check(!TerminalPacketComplete(truncated), "actual final gate rejects valid header with truncated records");
        }

        private static void Delivery()
        {
            foreach (byte opcode in new byte[] { MsgSettlement, MsgSettlementAck, PastSceneWire.MsgPastSceneControl })
            {
                TransportOpcodePolicy policy;
                Check(EtgMultiplayerTransportPolicy.TryGet(opcode, out policy) && policy.Delivery == DeliveryKind.ReliableNoNagle,
                    "real Steam terminal transport policy remains reliable opcode=" + opcode);
            }
            foreach (string scene in new string[] { "tt_dragun", "fs_pilot", "fs_soldier", "fs_robot", "fs_bullet" })
            {
                EtgMultiplayerPlugin client = Fixture(true, scene);
                ReceiveOutcome(client, 1);
                Check(!client.ClientEndingReplayRequired && AmmonomiconController.ForceInstance.opens == 1,
                    "stopped local director never waits for nonexistent endpoint scene=" + scene);
            }
            EtgMultiplayerPlugin bossRush = Fixture(true, "tt_dragun");
            bossRush.bossDeathManager = GameManager.Instance;
            bossRush.bossDeathPlayer = GameManager.Instance.PrimaryPlayer;
            bossRush.bossDeathUi = new GameUIRoot();
            bossRush.bossDeathViewLocked = true;
            bossRush.bossDeathPlayer.SetInputOverride(BossDeathViewReason);
            GameManager.Instance.PreventPausing = true;
            ReceiveOutcome(bossRush, 1);
            Check(GameManager.Instance.pauseSawDeathViewLock == false && bossRush.bossDeathManager == null
                && !GameManager.Instance.PrimaryPlayer.inputs.Contains(BossDeathViewReason), "BossRush returns death view before Pause");
            Check(GameManager.Instance.events.Count >= 3 && GameManager.Instance.events[0] == "ClearPastScene"
                && GameManager.Instance.events[1] == "Pause" && GameManager.Instance.events[2] == "Open",
                "clear Past then release death view then native pause/open ordering");
            bossRush.ClearBossDeathView();
            Check(GameManager.Instance.IsPaused && !GameManager.Instance.PreventPausing,
                "late death view cleanup cannot reclaim result input ownership");

            foreach (bool ended in new bool[] { false, true })
            {
                bossRush = Fixture(true, "tt_dragun");
                bossRush.bossDeathView = new BossDeathViewStream(1, 0, 0, 0f, 0f);
                byte[] view = new byte[BossDeathViewWire.Size];
                Array.Copy(BitConverter.GetBytes(Magic), 0, view, 0, 4);
                view[4] = BossDeathViewWire.MsgBossDeathView;
                view[5] = ended ? (byte)0 : (byte)(BossDeathViewWire.Active | BossDeathViewWire.Locked);
                view[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes(1u), 0, view, 8, 4);
                Array.Copy(BitConverter.GetBytes((ushort)1), 0, view, 12, 2);
                Array.Copy(BitConverter.GetBytes(1f), 0, view, 32, 4);
                Array.Copy(BitConverter.GetBytes(1f), 0, view, 36, 4);
                Check(bossRush.bossDeathView.Accept(view, ProtocolRevision, 0f, 0f),
                    "actual BossRush death view stream accepts terminal state ended=" + ended);
                bossRush.bossDeathCamera = GameManager.Instance.MainCameraController;
                bossRush.bossDeathCamera.ManualControl = true;
                bossRush.bossDeathAppliedPosition = new Vector3(2f, 3f, 0f);
                bossRush.bossDeathCamera.OverridePosition = bossRush.bossDeathAppliedPosition;
                bossRush.bossDeathSavedPosition = new Vector3(1f, 1f, 0f);
                bossRush.bossDeathManager = GameManager.Instance;
                bossRush.bossDeathPlayer = GameManager.Instance.PrimaryPlayer;
                bossRush.bossDeathViewLocked = true;
                bossRush.bossDeathPlayer.SetInputOverride(BossDeathViewReason);
                ReceiveOutcome(bossRush, 1);
                Check(bossRush.bossDeathView == null && !GameManager.Instance.MainCameraController.ManualControl
                    && GameManager.Instance.MainCameraController.OverridePosition == new Vector3(1f, 1f, 0f)
                    && !GameManager.Instance.pauseSawDeathViewLock && AmmonomiconController.ForceInstance.opens == 1,
                    "real death view camera release precedes result ownership ended=" + ended);
            }
            bossRush = Fixture(true, "tt_dragun");
            BossDeathViewStream expiredView = new BossDeathViewStream(1, 0, 0, 0f, 0f);
            Check(expiredView.Finished(4f, 4f), "actual display lifetime can end through stale timeout");
            bossRush.TickTerminalCoordination();
            Check(!bossRush.hostVictoryReceived && AmmonomiconController.ForceInstance.opens == 0,
                "death view timeout is not authoritative victory");

            EtgMultiplayerPlugin host = Fixture(false, "tt_dragun");
            OpenNative(true, true);
            host.sentWorld.Clear();
            Time.unscaledTime = 7f;
            host.TickSettlement(7f);
            host.sentRun.Clear(); // Lose the first final batch as well; consume only the tick's retransmission.
            host.TickSettlement(0.4f);
            Check(host.sentWorld.Count > 0, "dropped first Outcome is retransmitted by real settlement tick");
            byte[] resent = host.sentWorld[0];
            EtgMultiplayerPlugin clientAfterLoss = Fixture(true, "tt_dragun");
            clientAfterLoss.HandlePastScene(resent);
            clientAfterLoss.ReceiveSettlementBatch(host.sentRun);
            Check(AmmonomiconController.ForceInstance.opens == 1 && clientAfterLoss.settlementFinalized,
                "Outcome retransmit and actual final receive do not lose or duplicate result");
            EtgMultiplayerPlugin finalOnly = Fixture(true, "tt_dragun");
            finalOnly.ReceiveSettlementBatch(host.sentRun);
            Check(finalOnly.hostVictoryReceived && finalOnly.settlementFinalized && AmmonomiconController.ForceInstance.opens == 1,
                "UDP all Outcome loss still recovers through valid reason2 final");
        }

        public static int Main(string[] arguments)
        {
            Harmony harmony = new Harmony("etgm.tests.terminal-settlement.1361");
            try
            {
                harmony.Patch(typeof(AmmonomiconController).GetMethod("OpenAmmonomicon"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CoopVictoryPagePrefix")) { priority = Priority.First });
                string suite = arguments.Length == 0 ? "all" : arguments[0];
                if (suite == "all" || suite == "authority") Authority();
                if (suite == "all" || suite == "replay") Replay();
                if (suite == "all" || suite == "final") Final();
                if (suite == "all" || suite == "delivery") Delivery();
                if (suite == "all" || suite == "review") Review();
                if (checks == 0) throw new ArgumentException("No terminal settlement checks ran for suite: " + suite);
                Console.WriteLine("TERMINAL_SETTLEMENT checks=" + checks + " failures=0 native=false window=NOT_USED");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return error.Message.StartsWith("FAIL ", StringComparison.Ordinal) ? 1 : 2;
            }
            finally { harmony.UnpatchSelf(); }
        }
    }
}
