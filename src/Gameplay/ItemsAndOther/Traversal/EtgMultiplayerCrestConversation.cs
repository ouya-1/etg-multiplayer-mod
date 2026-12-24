using System;
using System.Collections;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Escape-world entry points retain their declaring type for existing callers and emitted IL.
        public static void EscapeWorldReset(Dungeonator.RoomHandler room, PlayerController.EscapeSealedRoomStyle style)
        {
            EtgMultiplayer.EtgMultiplayerEscapeWorldHelper.Reset(room, style);
        }

        public static System.Collections.ObjectModel.ReadOnlyCollection<Projectile> EscapeWorldProjectiles(
            Dungeonator.RoomHandler room, PlayerController.EscapeSealedRoomStyle style)
        {
            return EtgMultiplayer.EtgMultiplayerEscapeWorldHelper.Projectiles(room, style);
        }

        private bool EscapeRoomOccupied(Dungeonator.RoomHandler room, bool includeDependencies)
        {
            return EtgMultiplayer.EtgMultiplayerEscapeWorldHelper.Occupied(this, room, includeDependencies);
        }

        internal bool EscapeWorldSessionStarted { get { return sessionStarted; } }
        internal bool EscapeWorldIsClient { get { return IsClient; } }
        internal bool EscapeWorldIsCoopDown(int slot) { return IsCoopDown(slot); }
        internal bool EscapeWorldTryCoopPosition(int slot, out UnityEngine.Vector2 position)
        {
            return TryCoopPosition(slot, out position);
        }

        private static readonly FieldInfo CrestTextBoxes = AccessTools.Field(typeof(TextBoxManager), "extantTextBoxMap");
        private static readonly FieldInfo CrestOptionsVisible = AccessTools.Field(typeof(GameUIRoot), "m_displayingPlayerConversationOptions");
        private static readonly FieldInfo CrestOptionSelected = AccessTools.Field(typeof(GameUIRoot), "hasSelectedOption");
        private static readonly FieldInfo CrestSelectedResponse = AccessTools.Field(typeof(GameUIRoot), "selectedResponse");
        private static readonly FieldInfo CrestIsOpen = AccessTools.Field(typeof(CrestDoorController), "m_isOpen");
        private static readonly FieldInfo CrestCryo = AccessTools.Field(typeof(CrestDoorController), "m_cryoBool");
        private static readonly PropertyInfo CrestCryoValue = CrestCryo != null
            ? CrestCryo.FieldType.GetProperty("Value") : null;
        private static readonly FieldInfo CrestTransitionTime = AccessTools.Field(typeof(CrestDoorController), "m_transitionTime");
        private static readonly FieldInfo CrestPreviousTransitionTime = AccessTools.Field(typeof(CrestDoorController), "m_previousTransitionTime");
        private static readonly MethodInfo CrestOpen = AccessTools.Method(typeof(CrestDoorController), "Open");
        private CrestConversation crestConversation;
        private long crestConversationId, conversationBarGeneration;
        private int crestConversationErrors;
        private bool crestConversationHooksReady;

        private sealed class CrestConversation
        {
            public CrestDoorController door;
            public PlayerController player;
            public Dungeon dungeon;
            public GameUIRoot ui;
            public Transform talkPoint;
            public object textBox;
            public IEnumerator optionsRoutine;
            public uint epoch;
            public int floor;
            public long barGeneration;
            public string inputKey;
            public bool inputHeld, openingOptions, closed;
        }

        private sealed class CrestOptionsEnumerator : IEnumerator
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly CrestConversation scope;
            private readonly IEnumerator native;
            public CrestOptionsEnumerator(EtgMultiplayerPlugin plugin, CrestConversation scope, IEnumerator native)
            { this.plugin = plugin; this.scope = scope; this.native = native; }
            public object Current { get { return native.Current; } }
            public void Reset() { throw new NotSupportedException(); }
            public bool MoveNext()
            {
                if (scope.closed) return false;
                try { return native.MoveNext(); }
                catch { plugin.CloseCrestConversation(scope); throw; }
            }
        }

        private void InstallCrestConversationHooks(Harmony harmony)
        {
            MethodInfo conversation = AccessTools.Method(typeof(CrestDoorController), "HandleShrineConversation");
            MethodInfo display = AccessTools.Method(typeof(GameUIRoot), "DisplayPlayerConversationOptions",
                new Type[] { typeof(PlayerController), typeof(string[]) });
            MethodInfo response = AccessTools.Method(typeof(GameUIRoot), "HandlePlayerConversationResponse");
            MethodInfo transition = AccessTools.Method(typeof(CrestDoorController), "HandleGoToCathedral",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (conversation == null || display == null || response == null || CrestTextBoxes == null
                || CrestOptionsVisible == null || CrestOptionSelected == null || CrestSelectedResponse == null
                || CrestIsOpen == null || CrestCryo == null || CrestOpen == null || transition == null
                || CrestTransitionTime == null || CrestPreviousTransitionTime == null
                || CrestCryoValue == null || CrestCryoValue.PropertyType != typeof(bool) || !CrestCryoValue.CanRead)
                throw new MissingMemberException("Crest conversation ownership hooks");
            harmony.Patch(transition, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestTransitionPrefix"));
            harmony.Patch(display, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestOptionsOpeningPrefix"));
            harmony.Patch(response, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestOptionsRoutinePostfix"));
            harmony.Patch(conversation, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestConversationPrefix"));
            crestConversationHooksReady = true;
        }

        public static bool CrestTransitionPrefix(CrestDoorController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // Reject client floor selection before native fade/input/save side effects.
            // Cryo is save-and-exit, not floor selection; it retains native session-leave semantics.
            if (!plugin.IsClient)
            {
                PlayerController hostPlayer = __0 != null ? __0.GetComponent<PlayerController>() : null;
                if (hostPlayer != null && hostPlayer.IsGhost)
                {
                    try
                    {
                        if (__instance != null)
                        {
                            CrestTransitionTime.SetValue(__instance, 0f);
                            CrestPreviousTransitionTime.SetValue(__instance, 0f);
                        }
                    }
                    catch (Exception e) { plugin.ReportNpcInteractionError(e); }
                    return false;
                }
                return true;
            }
            try
            {
                object cryo = __instance != null ? CrestCryo.GetValue(__instance) : null;
                if (cryo != null && (bool)CrestCryoValue.GetValue(cryo, null)) return true;
                if (__instance != null)
                {
                    CrestTransitionTime.SetValue(__instance, 0f);
                    CrestPreviousTransitionTime.SetValue(__instance, 0f);
                }
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
            return false;
        }

        public static bool CrestConversationPrefix(CrestDoorController __instance, PlayerController interactor,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.crestConversationHooksReady) return true;
            __result = plugin.RunCrestConversation(__instance, interactor);
            return false;
        }

        // Generation advances before native UI work, including a partially failed display.
        // Another successful display on the same root must never be cleaned up by an old lease.
        public static void CrestOptionsOpeningPrefix(GameUIRoot __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance.DisplayingConversationBar) return;
            long generation = ++plugin.conversationBarGeneration;
            CrestConversation scope = plugin.crestConversation;
            if (scope != null && scope.openingOptions && scope.ui == __instance)
                scope.barGeneration = generation;
            plugin.ObserveNpcResponseBarOpening(__instance, generation);
            plugin.ObserveNpcCoopBarOpening(__instance, generation);
        }

        public static void CrestOptionsRoutinePostfix(GameUIRoot __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            CrestConversation scope = plugin != null ? plugin.crestConversation : null;
            if (scope != null && scope.openingOptions && scope.ui == __instance
                && scope.barGeneration == plugin.conversationBarGeneration)
            {
                __result = new CrestOptionsEnumerator(plugin, scope, __result);
                scope.optionsRoutine = __result;
            }
            if (plugin != null)
            {
                plugin.ObserveNpcResponseRoutine(__instance, ref __result);
                plugin.ObserveNpcCoopBarRoutine(__instance, ref __result);
            }
        }

        partial void ObserveNpcResponseBarOpening(GameUIRoot ui, long generation);
        partial void ObserveNpcResponseRoutine(GameUIRoot ui, ref IEnumerator routine);
        partial void ObserveNpcCoopBarOpening(GameUIRoot ui, long generation);
        partial void ObserveNpcCoopBarRoutine(GameUIRoot ui, ref IEnumerator routine);

        private bool CrestConversationValid(CrestConversation scope)
        {
            if (scope.closed || crestConversation != scope || !sessionStarted || scope.epoch != sessionEpoch
                || scope.floor != (IsClient ? myFloor : hostFloorCounter) || !GameManager.HasInstance
                || scope.dungeon == null
                || scope.door == null || !scope.door.isActiveAndEnabled || scope.player == null
                || scope.talkPoint == null || scope.ui == null || !GameUIRoot.HasInstance
                || GameUIRoot.Instance != scope.ui || localDowned || settlementPending || settlementFinalized
                || ClientRecoveryBlocked || CheckpointLocalBlocked) return false;
            GameManager gm = GameManager.Instance;
            return gm.Dungeon == scope.dungeon && !gm.IsLoadingLevel && gm.PrimaryPlayer == scope.player
                && scope.player.healthHaver != null && !scope.player.healthHaver.IsDead && !scope.player.IsGhost;
        }

        private static object CrestTextBoxAt(Transform point)
        {
            IDictionary boxes = CrestTextBoxes.GetValue(null) as IDictionary;
            return boxes != null && boxes.Contains(point) ? boxes[point] : null;
        }

        private static bool CrestConversationOfferingCurrent(PlayerController player, CathedralCrestItem item)
        {
            return player != null && item != null && GameManager.HasInstance
                && GameManager.Instance.PrimaryPlayer == player && player.healthHaver != null
                && player.healthHaver.HasCrest && player.passiveItems != null
                && ReferenceEquals(player.passiveItems.Find(candidate =>
                    candidate != null && candidate.PickupObjectId == item.PickupObjectId), item);
        }

        private IEnumerator RunCrestConversation(CrestDoorController door, PlayerController player)
        {
            // Unity may stop a dungeon coroutine without disposing it. The plugin tick
            // and session teardown also close this same idempotent lease.
            if (crestConversation != null || !GameManager.HasInstance || !GameUIRoot.HasInstance
                || door == null || player == null || door.talkPoint == null) yield break;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui.DisplayingConversationBar || TextBoxManager.HasTextBox(door.talkPoint)) yield break;
            CrestConversation scope = new CrestConversation {
                door = door, player = player, dungeon = GameManager.Instance.Dungeon, ui = ui,
                talkPoint = door.talkPoint, epoch = sessionEpoch,
                floor = IsClient ? myFloor : hostFloorCounter,
                inputKey = "etgm-crest-conversation-" + (++crestConversationId)
            };
            crestConversation = scope;
            bool accepted = false;
            CathedralCrestItem offering = null;
            try
            {
                if (!CrestConversationValid(scope) || (bool)CrestIsOpen.GetValue(door)) yield break;
                try
                {
                    TextBoxManager.ShowStoneTablet(scope.talkPoint.position, scope.talkPoint, -1f,
                        StringTableManager.GetString(door.displayTextKey));
                }
                finally { scope.textBox = CrestTextBoxAt(scope.talkPoint); }
                scope.inputHeld = true;
                player.SetInputOverride(scope.inputKey);
                yield return null;
                if (!CrestConversationValid(scope)) yield break;
                offering = player.passiveItems == null ? null
                    : player.passiveItems.Find(item => item is CathedralCrestItem) as CathedralCrestItem;
                bool canUse = CrestConversationOfferingCurrent(player, offering);
                bool displayed;
                scope.openingOptions = true;
                try
                {
                    displayed = ui.DisplayPlayerConversationOptions(player, null,
                        StringTableManager.GetString(canUse ? door.acceptOptionKey : door.declineOptionKey),
                        canUse ? StringTableManager.GetString(door.declineOptionKey) : string.Empty);
                }
                finally { scope.openingOptions = false; }
                if (!displayed || scope.barGeneration == 0) yield break;
                int response;
                while (CrestConversationValid(scope) && scope.barGeneration == conversationBarGeneration)
                {
                    if (ui.GetPlayerConversationResponse(out response))
                    {
                        // Eligibility can change while the player is considering a response.
                        accepted = canUse && response == 0 && CrestConversationOfferingCurrent(player, offering)
                            && !(bool)CrestIsOpen.GetValue(door);
                        break;
                    }
                    yield return null;
                }
            }
            finally { CloseCrestConversation(scope); }
            if (accepted && CanUseLocalNpc(player) && sessionEpoch == scope.epoch
                && scope.floor == (IsClient ? myFloor : hostFloorCounter)
                && GameManager.Instance.Dungeon == scope.dungeon && door != null && door.isActiveAndEnabled
                && CrestConversationOfferingCurrent(player, offering) && !(bool)CrestIsOpen.GetValue(door))
                ScheduleCrestDoorOffering(door, player, offering);
        }

        private void CrestCleanup(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (crestConversationErrors++ < 8)
                    try { LogBoth("CREST conversation cleanup failed: " + e); } catch { }
            }
        }

        private void CloseCrestConversation(CrestConversation scope)
        {
            if (scope == null || scope.closed) return;
            scope.closed = true;
            if (crestConversation == scope) crestConversation = null;
            if (scope.inputHeld)
                CrestCleanup(delegate { if (scope.player != null) scope.player.ClearInputOverride(scope.inputKey); });
            CrestCleanup(delegate {
                if (scope.talkPoint != null && scope.textBox != null
                    && object.ReferenceEquals(CrestTextBoxAt(scope.talkPoint), scope.textBox))
                    TextBoxManager.ClearTextBox(scope.talkPoint);
            });
            CloseOwnedConversationBar(scope.ui, scope.barGeneration, scope.optionsRoutine);
        }

        private void CloseOwnedConversationBar(GameUIRoot ui, long generation, IEnumerator routine)
        {
            if (ui == null || generation == 0 || generation != conversationBarGeneration) return;
            // Stop only the native coroutine obtained by this display. Restoring the
            // native bar's own override leaves boss/loading/recovery overrides intact.
            if (routine != null)
                CrestBarCleanup(ui, generation, delegate { ui.StopCoroutine(routine); });
            CrestBarCleanup(ui, generation, delegate { CrestSelectedResponse.SetValue(ui, -1); });
            CrestBarCleanup(ui, generation, delegate { CrestOptionSelected.SetValue(ui, true); });
            CrestBarCleanup(ui, generation, delegate { ui.ConversationBar.HideBar(); });
            if (ui.itemControllers != null)
                foreach (GameUIItemController item in ui.itemControllers)
                    CrestBarCleanup(ui, generation, delegate { if (item != null) item.UndimItemSprite(); });
            if (ui.ammoControllers != null)
                foreach (GameUIAmmoController ammo in ui.ammoControllers)
                    CrestBarCleanup(ui, generation, delegate { if (ammo != null) ammo.UndimGunSprite(); });
            CrestBarCleanup(ui, generation, delegate { ui.ToggleLowerPanels(true, false, "conversationBar"); });
            CrestBarCleanup(ui, generation, delegate { CrestOptionsVisible.SetValue(ui, false); });
        }

        private void CrestBarCleanup(GameUIRoot ui, long generation, Action action)
        {
            CrestCleanup(delegate {
                if (ui != null && generation == conversationBarGeneration) action();
            });
        }

        private void TickCrestConversation()
        {
            CrestConversation scope = crestConversation;
            if (scope != null && (!CrestConversationValid(scope)
                || (scope.barGeneration != 0 && scope.barGeneration != conversationBarGeneration)))
                CloseCrestConversation(scope);
        }

        private sealed class CrestOfferingTransaction : CrestOfferingCoordinator.Transaction
        {
            public CrestDoorBinding binding;
        }

        private readonly System.Collections.Generic.Dictionary<Guid, CrestOfferingTransaction> crestOfferings =
            new System.Collections.Generic.Dictionary<Guid, CrestOfferingTransaction>();
        private readonly EtgMultiplayerCrestBindingCore crestBindings = new EtgMultiplayerCrestBindingCore();

        private Guid CrestItemToken(PassiveItem item)
        {
            return crestBindings.GetOrCreateToken(item);
        }

        private Guid CurrentCrestToken()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            CathedralCrestItem item = player == null || player.passiveItems == null ? null
                : player.passiveItems.Find(delegate(PassiveItem value) { return value is CathedralCrestItem; }) as CathedralCrestItem;
            return CrestConversationOfferingCurrent(player, item) ? CrestItemToken(item) : Guid.Empty;
        }

        private bool RequestCrestOffering(CrestDoorBinding binding, PlayerController player, CathedralCrestItem item)
        {
            if (!recoveryRuntimeEnabled || currentFloorDescriptor == null) return false;
            if (IsClient && (!TransportReady || !HasManualPeer)) return false;
            uint request = ResolveEnvironmentTransaction();
            Vector3 position = binding.door.transform.position;
            var frame = new CrestOfferingFrame {
                command = CrestOfferingCommand.Request, operation = Guid.NewGuid(), requester = participantId,
                token = CrestItemToken(item), epoch = sessionEpoch, floor = IsClient ? myFloor : hostFloorCounter,
                door = EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door), request = request,
                x = position.x, y = position.y, slot = (byte)(IsClient ? mySlot : 0) };
            var transaction = new CrestOfferingTransaction {
                frame = frame, binding = binding, pendingRequest = IsClient,
                expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout };
            crestBindings.SetEpoch(sessionEpoch);
            crestOfferings.Add(frame.operation, transaction);
            binding.requestPending = true;
            binding.requestOperation = frame.operation;
            if (IsClient)
            {
                if (!PersistNpcContributionState())
                {
                    RejectCrestOffering(transaction);
                    return false;
                }
                SendRunPacket(CrestOfferingWire.Build(frame), manualPeer);
            }
            else BeginCrestOffering(transaction, 0);
            return !transaction.cancelled;
        }

        private void HandleCrestOfferingPacket(byte[] packet, PeerHandle source)
        {
            QueueRecoveryReceive(packet, source);
        }

        private void ProcessReceivedCrestOffering(byte[] packet, PeerHandle source)
        {
            CrestOfferingFrame frame;
            if (!sessionStarted || !CrestOfferingWire.TryRead(packet, out frame) || frame.epoch != sessionEpoch) return;
            CrestOfferingTransaction transaction;
            if (IsClient)
            {
                if (!source.Equals(manualPeer)) return;
                crestOfferings.TryGetValue(frame.operation, out transaction);
                switch (CrestOfferingCoordinator.ClientCommand(frame, transaction, participantId, myFloor))
                {
                    case CrestOfferingCoordinator.ClientStep.Drop: return;
                    case CrestOfferingCoordinator.ClientStep.Prepare:
                        if (transaction == null)
                        {
                            transaction = new CrestOfferingTransaction { frame = frame,
                                expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout };
                            crestOfferings.Add(frame.operation, transaction);
                        }
                        PrepareLocalCrestOffering(transaction);
                        break;
                    case CrestOfferingCoordinator.ClientStep.Apply:
                        if (transaction == null)
                        {
                            transaction = new CrestOfferingTransaction { frame = frame };
                            crestOfferings.Add(frame.operation, transaction);
                        }
                        CrestOfferingCoordinator.AcceptCommit(transaction, frame);
                        ReleaseCrestRequest(transaction);
                        ApplyCrestOffering(transaction);
                        break;
                    case CrestOfferingCoordinator.ClientStep.Reject:
                        RejectCrestOffering(transaction);
                        break;
                }
                crestBindings.SetEpoch(sessionEpoch);
                return;
            }
            Peer connection;
            if (!hosting || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0
                || frame.slot != connection.assignedSlot || connection.participantId == Guid.Empty) return;
            if (!EnsureNpcHostTransactions()) return;
            crestOfferings.TryGetValue(frame.operation, out transaction);
            switch (CrestOfferingCoordinator.HostCommand(frame, transaction, connection.participantId))
            {
                case CrestOfferingCoordinator.HostStep.Enqueue:
                    transaction = new CrestOfferingTransaction { frame = frame,
                        expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout, queued = true };
                    crestOfferings.Add(frame.operation, transaction);
                    crestBindings.SetEpoch(sessionEpoch);
                    if (frame.floor != hostFloorCounter || environmentState.pendingHostEnvironmentCount >= PendingHostRequestCapacity
                        || connection.environmentInFlight >= PendingHostRequestPerConnection)
                    {
                        RejectCrestOffering(transaction);
                        return;
                    }
                    var request = new PendingEnvironmentRequest {
                        crestOffering = frame, slot = connection.assignedSlot,
                        floor = hostFloorCounter, epoch = sessionEpoch,
                        connectionGeneration = connection.connectionGeneration, receivedAt = Time.unscaledTime };
                    HostEnvironmentQueueFor(connection).requests.Enqueue(request);
                    connection.environmentInFlight++;
                    environmentState.replayQueue.HostRequestQueued();
                    break;
                case CrestOfferingCoordinator.HostStep.ReplyCommit:
                    SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Commit);
                    break;
                case CrestOfferingCoordinator.HostStep.ReplyReject:
                    SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Reject);
                    break;
                case CrestOfferingCoordinator.HostStep.RejectQuery:
                    SendRunPacket(CrestOfferingWire.Build(CrestOfferingWire.Copy(frame, CrestOfferingCommand.Reject)), source);
                    break;
                case CrestOfferingCoordinator.HostStep.TryCommit:
                    TryCommitCrestOffering(transaction);
                    break;
                case CrestOfferingCoordinator.HostStep.Reject:
                    RejectCrestOffering(transaction);
                    break;
            }
        }

        partial void TryWakeCrestDoorRoom(CrestOfferingFrame frame, ref CrestDoorBinding binding);
        partial void CheckCrestOfferingRange(CrestDoorBinding binding, CrestOfferingFrame frame, Vector2 remotePos, ref bool rejected);

        private void BeginCrestOffering(CrestOfferingTransaction transaction, int slot)
        {
            CrestOfferingFrame frame = transaction.frame;
            transaction.queued = false;
            if (!EnsureNpcHostTransactions()) { RejectCrestOffering(transaction); return; }
            if (!CrestOfferingCoordinator.CanBegin(transaction, frame, crestOfferings, Time.unscaledTime, hostFloorCounter))
            { RejectCrestOffering(transaction); return; }
            CrestDoorBinding binding = FindCrestDoor(new CrestDoorEvent { Id = frame.door, X = frame.x, Y = frame.y });
            TryWakeCrestDoorRoom(frame, ref binding);
            if (binding == null || binding.started || binding.failed || binding.queued)
            { RejectCrestOffering(transaction); return; }
            if (slot != 0)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos || remote.floor != hostFloorCounter)
                { RejectCrestOffering(transaction); return; }
                bool rangeRejected = ((Vector2)remote.netPos - new Vector2(frame.x, frame.y)).sqrMagnitude > 16f;
                CheckCrestOfferingRange(binding, frame, (Vector2)remote.netPos, ref rangeRejected);
                if (rangeRejected)
                { RejectCrestOffering(transaction); return; }
            }
            binding.queued = true;
            binding.requestOperation = frame.operation;
            transaction.binding = binding;
            transaction.members.Add(participantId, 0);
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && peer.participantId != Guid.Empty)
                    transaction.members[peer.participantId] = peer.assignedSlot;
            if (!transaction.members.ContainsKey(frame.requester)) { RejectCrestOffering(transaction); return; }
            PrepareLocalCrestOffering(transaction);
            foreach (Guid owner in transaction.members.Keys)
                if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Prepare);
            TryCommitCrestOffering(transaction);
        }

        private void PrepareLocalCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.prepared)
            {
                if (IsClient) SendLocalCrestOffer(transaction);
                return;
            }
            if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null || applyingRecovery || clientJournalRestoreActive
                || !FloorAlreadyStandsHere(currentFloorDescriptor)) return;
            if (transaction.pendingRequest && Time.unscaledTime >= transaction.expiresAt) return;
            Guid token;
            if (!transaction.frame.offerings.TryGetValue(participantId, out token))
            {
                token = CurrentCrestToken();
                if (transaction.frame.requester == participantId && token != transaction.frame.token) token = Guid.Empty;
                transaction.frame.offerings.Add(participantId, token);
            }
            if (!PersistNpcContributionState()) return;
            transaction.prepared = true;
            if (IsClient) SendLocalCrestOffer(transaction);
        }

        private void SendLocalCrestOffer(CrestOfferingTransaction transaction)
        {
            var reply = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Offer);
            reply.slot = mySlot;
            reply.token = transaction.frame.offerings[participantId];
            reply.offerings.Clear();
            SendRunPacket(CrestOfferingWire.Build(reply), manualPeer);
        }

        private void TryCommitCrestOffering(CrestOfferingTransaction transaction)
        {
            var step = CrestOfferingCoordinator.BeginCommit(transaction, Time.unscaledTime, hostFloorCounter);
            if (step == CrestOfferingCoordinator.CommitStep.Wait) return;
            if (step == CrestOfferingCoordinator.CommitStep.Reject) { RejectCrestOffering(transaction); return; }
            if (!PersistNpcContributionState()) { transaction.committed = false; return; }
            transaction.pendingRequest = false;
            ReleaseCrestRequest(transaction);
            ApplyCrestOffering(transaction);
            StartCommittedCrestDoor(transaction);
            foreach (Guid owner in transaction.frame.offerings.Keys)
                if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);
        }

        private bool ApplyCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.localPersisted)
            {
                AcknowledgeCrestOffering(transaction);
                return true;
            }
            if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null
                || applyingRecovery || clientJournalRestoreActive) return false;
            if (!transaction.localApplied)
            {
                if (!PersistNpcContributionState()) return false;
                Guid token;
                PassiveItem item;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (transaction.frame.offerings.TryGetValue(participantId, out token) && token != Guid.Empty
                    && crestBindings.TryGetItem(token, out item) && item != null && player.passiveItems.Contains(item))
                {
                    var offering = new CrestDoorOffering { player = player, item = item, pickupId = item.PickupObjectId };
                    System.Collections.Generic.List<CrestDoorOffering> previous = crestDoorOfferingScope;
                    crestDoorOfferingScope = new System.Collections.Generic.List<CrestDoorOffering> { offering };
                    try { player.RemovePassiveItem(item.PickupObjectId); }
                    finally { crestDoorOfferingScope = previous; }
                }
                transaction.localApplied = true;
            }
            transaction.localPersisted = PersistNpcContributionState();
            if (transaction.localPersisted) AcknowledgeCrestOffering(transaction);
            return transaction.localPersisted;
        }

        private void AcknowledgeCrestOffering(CrestOfferingTransaction transaction)
        {
            if (IsClient)
            {
                var ack = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Ack);
                ack.slot = mySlot;
                ack.offerings.Clear();
                SendRunPacket(CrestOfferingWire.Build(ack), manualPeer);
            }
        }

        private void StartCommittedCrestDoor(CrestOfferingTransaction transaction)
        {
            if (IsClient || transaction.frame.floor != hostFloorCounter) return;
            CrestDoorBinding binding = FindCrestDoor(new CrestDoorEvent {
                Id = transaction.frame.door, X = transaction.frame.x, Y = transaction.frame.y }, true);
            if (binding == null || binding.started || binding.failed) return;
            binding.queued = true;
            binding.offering = new System.Collections.Generic.List<CrestDoorOffering>();
            binding.dungeon.StartCoroutine((IEnumerator)CrestOpen.Invoke(binding.door, null));
        }

        private void SendCrestOffering(CrestOfferingTransaction transaction, Guid owner, CrestOfferingCommand command)
        {
            foreach (Peer peer in peers.Values)
                if (peer.participantId == owner && peer.assignedSlot > 0)
                {
                    SendRunPacket(CrestOfferingWire.Build(CrestOfferingWire.Copy(transaction.frame, command)), peer.handle);
                    return;
                }
        }

        private void ReleaseCrestRequest(CrestOfferingTransaction transaction)
        {
            foreach (CrestDoorBinding binding in crestDoorBindings)
                if (binding.requestOperation == transaction.frame.operation)
                    binding.requestPending = false;
        }

        private void RejectCrestOffering(CrestOfferingTransaction transaction)
        {
            if (!CrestOfferingCoordinator.Reject(transaction)) return;
            ReleaseCrestRequest(transaction);
            if (transaction.binding != null && transaction.binding.requestOperation == transaction.frame.operation
                && !transaction.binding.started) transaction.binding.queued = false;
            if (!IsClient)
            {
                SendCrestOffering(transaction, transaction.frame.requester, CrestOfferingCommand.Reject);
                foreach (Guid owner in transaction.members.Keys)
                    if (owner != participantId && owner != transaction.frame.requester)
                        SendCrestOffering(transaction, owner, CrestOfferingCommand.Reject);
            }
        }

        private void TickCrestOfferings(float dt)
        {
            if (clientJournalRestoreActive) return;
            if (!sessionStarted || crestBindings.HasEpochChanged(sessionEpoch))
            {
                crestOfferings.Clear();
                crestBindings.ClearItems();
                foreach (CrestDoorBinding binding in crestDoorBindings)
                {
                    binding.requestPending = false;
                    if (!binding.started && binding.requestOperation != Guid.Empty) binding.queued = false;
                    binding.requestOperation = Guid.Empty;
                }
                crestBindings.SetEpoch(sessionEpoch);
                return;
            }
            if (!IsClient && !EnvironmentSceneReady() && !generationAssemblyOpen && !IsHostOrClientLoading()
                && FloorAlreadyStandsHere(currentFloorDescriptor))
                TickHostEnvironmentRequests(true);
            if (crestOfferings.Count == 0) return;
            foreach (var transaction in new System.Collections.Generic.List<CrestOfferingTransaction>(crestOfferings.Values))
            {
                if (transaction.cancelled) continue;
                if (!transaction.committed && Time.unscaledTime >= transaction.expiresAt)
                {
                    if (IsClient && transaction.pendingRequest)
                    {
                        var cancel = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Cancel);
                        cancel.slot = mySlot;
                        SendRunPacket(CrestOfferingWire.Build(cancel), manualPeer);
                    }
                    if (!IsClient || transaction.pendingRequest) RejectCrestOffering(transaction);
                }
                if (transaction.cancelled || Time.unscaledTime < transaction.retryAt) continue;
                transaction.retryAt = Time.unscaledTime + 0.35f;
                if (transaction.committed)
                {
                    if (!transaction.localPersisted) ApplyCrestOffering(transaction);
                    StartCommittedCrestDoor(transaction);
                }
                if (IsClient)
                {
                    if (transaction.committed) continue;
                    if (transaction.frame.offerings.ContainsKey(participantId))
                    {
                        PrepareLocalCrestOffering(transaction);
                        var query = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Query);
                        query.slot = mySlot;
                        SendRunPacket(CrestOfferingWire.Build(query), manualPeer);
                    }
                    else if (transaction.pendingRequest)
                        SendRunPacket(CrestOfferingWire.Build(transaction.frame), manualPeer);
                }
                else if (transaction.committed)
                {
                    foreach (Guid owner in transaction.frame.offerings.Keys)
                        if (owner != participantId && !transaction.acknowledged.Contains(owner))
                            SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);
                }
                else if (!transaction.queued)
                {
                    PrepareLocalCrestOffering(transaction);
                    foreach (Guid owner in transaction.members.Keys)
                        if (owner != participantId && !transaction.frame.offerings.ContainsKey(owner))
                            SendCrestOffering(transaction, owner, CrestOfferingCommand.Prepare);
                    TryCommitCrestOffering(transaction);
                }
            }
        }

        private sealed class CrestRecoverySnapshot : CrestOfferingCoordinator.RecoverySnapshot { }

        private RecoveryInventory CaptureCrestRecoveryInventory(PlayerController player, out CrestRecoverySnapshot snapshot)
        {
            snapshot = CaptureCrestRecovery(player);
            var passives = new System.Collections.Generic.List<PassiveItem>(player.passiveItems);
            RecoveryInventory inventory = CaptureRecoveryInventory(player);
            foreach (var item in snapshot.items)
                RequireRecovery(item.Value < player.passiveItems.Count
                    && ReferenceEquals(passives[item.Value], player.passiveItems[item.Value]),
                    "Crest inventory changed during snapshot capture.");
            return inventory;
        }

        private CrestRecoverySnapshot CaptureCrestRecovery(PlayerController player)
        {
            var snapshot = new CrestRecoverySnapshot();
            for (int index = 0; index < player.passiveItems.Count; index++)
            {
                PassiveItem item = player.passiveItems[index];
                if (item is CathedralCrestItem) snapshot.items.Add(CrestItemToken(item), index);
            }
            CrestOfferingCoordinator.CaptureTransactions(snapshot, crestOfferings, participantId);
            return snapshot;
        }

        private static void ValidateCrestRecovery(CrestRecoverySnapshot snapshot, RecoveryInventory inventory,
            Guid owner, uint epoch, int floor)
        {
            if (snapshot == null) return;
            snapshot.Validate(inventory == null ? null : inventory.passives,
                delegate(RecoveryEquipment item) { return item.state.pickupId; }, owner, epoch, floor);
        }

        private static void WriteCrestRecovery(System.IO.BinaryWriter writer, CrestRecoverySnapshot snapshot)
        {
            writer.Write(snapshot != null);
            if (snapshot != null) CrestRecoveryJournal.WriteEntries(writer, snapshot.items, snapshot.transactions);
        }

        private static CrestRecoverySnapshot ReadCrestRecovery(System.IO.BinaryReader reader)
        {
            if (!CrestRecoveryJournal.ReadPresence(reader)) return null;
            var snapshot = new CrestRecoverySnapshot();
            CrestRecoveryJournal.ReadEntries(reader, snapshot.items, snapshot.transactions);
            return snapshot;
        }

        private void RestoreCrestTransactions(CrestRecoverySnapshot snapshot)
        {
            if (snapshot == null) return;
            if (crestBindings.HasEpochChanged(sessionEpoch)) crestOfferings.Clear();
            crestBindings.SetEpoch(sessionEpoch);
            CrestOfferingCoordinator.RestoreTransactions(snapshot, crestOfferings, sessionEpoch, participantId, IsClient);
        }

        private void RestoreCrestRecovery(CrestRecoverySnapshot snapshot, PlayerController player)
        {
            var bindings = new System.Collections.Generic.Dictionary<Guid, PassiveItem>();
            if (snapshot != null)
                foreach (var item in snapshot.items)
                {
                    if (item.Value >= player.passiveItems.Count || !(player.passiveItems[item.Value] is CathedralCrestItem))
                        throw new System.IO.InvalidDataException("Crest token does not belong to the restored inventory.");
                    bindings.Add(item.Key, player.passiveItems[item.Value]);
                }
            if (crestBindings.HasEpochChanged(sessionEpoch)) crestOfferings.Clear();
            crestBindings.SetEpoch(sessionEpoch);
            crestBindings.ReplaceItems(bindings);
            RestoreCrestTransactions(snapshot);
            foreach (var transaction in crestOfferings.Values)
            {
                transaction.localApplied = false;
                transaction.localPersisted = false;
                transaction.retryAt = 0f;
            }
        }

        private void RetainMountedCrestBindings(PlayerController player)
        {
            crestBindings.RetainMounted(player);
        }
    }
}
