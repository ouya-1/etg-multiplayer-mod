using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcTalkAdmission
        {
            public EtgMultiplayerPlugin plugin;
            public TalkDoerLite npc;
            public PlayerController player;
            public object dungeon;
            public uint epoch;
            public int floor;
            public bool wasAssociated, associated, setting, invalidated, dispatched;
        }

        [ThreadStatic] private static NpcTalkAdmission npcTalkAdmission;
        [ThreadStatic] private static bool releasingPreviousTalkPartner;
        private bool npcTalkAdmissionReady;

        partial void LogNpcTalkAdmissionRejection(TalkDoerLite npc, PlayerController player, string reason);
        partial void LogNpcTalkAdmissionRecovery(TalkDoerLite target, TalkDoerLite stalePartner, string reason);

        partial void InstallNpcTalkAdmissionHooks(Harmony harmony)
        {
            MethodInfo interact = AccessTools.DeclaredMethod(typeof(TalkDoerLite), "Interact",
                new Type[] { typeof(PlayerController) });
            if (interact == null) throw new MissingMemberException("TalkDoerLite.Interact");
            MethodInfo onDisable = AccessTools.DeclaredMethod(typeof(TalkDoerLite), "OnDisable");
            if (onDisable == null) throw new MissingMemberException("TalkDoerLite.OnDisable");
            harmony.Patch(interact,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionFinalizer"));
            harmony.Patch(onDisable,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkOnDisablePostfix"));
            harmony.Patch(AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAssociationPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "SendPlaymakerEvent", new Type[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkEventPrefix"));
            npcTalkAdmissionReady = true;
        }

        public static void NpcTalkOnDisablePostfix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __instance.HasPlayerLocked) return;
            try
            {
                PlayerController talking = __instance.TalkingPlayer;
                if (talking == null) return;
                if (ReferenceEquals(talking.TalkPartner, __instance))
                {
                    __instance.TalkingPlayer = null;
                    plugin.LogNpcTalkAdmissionRecovery(null, __instance, "on-disable-unlocked");
                }
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        private static void ReleaseStaleTalkPartner(EtgMultiplayerPlugin plugin, TalkDoerLite target, PlayerController player)
        {
            if (player == null) return;
            TalkDoerLite partner = player.TalkPartner;
            if (object.ReferenceEquals(partner, null))
            {
                if (player.IsTalking)
                {
                    player.IsTalking = false;
                    plugin.LogNpcTalkAdmissionRecovery(target, null, "orphan-talking-flag");
                }
                return;
            }
            if (!(bool)partner)
            {
                player.TalkPartner = null;
                player.IsTalking = false;
                plugin.LogNpcTalkAdmissionRecovery(target, partner, "destroyed-partner");
                return;
            }
            if (ReferenceEquals(partner, target) || partner.HasPlayerLocked) return;
            bool inactive = partner.gameObject == null || !partner.gameObject.activeInHierarchy;
            bool samePlayerUnlocked = ReferenceEquals(partner.TalkingPlayer, player);
            bool nonConversation = samePlayerUnlocked && partner.State != TalkDoerLite.TalkingState.Conversation;
            if (!inactive && !nonConversation) return;
            string reason = inactive ? "inactive-partner"
                : partner.State == TalkDoerLite.TalkingState.Passive ? "passive-partner" : "idle-partner";
            if (ReferenceEquals(partner.TalkingPlayer, player)) partner.TalkingPlayer = null;
            if (ReferenceEquals(player.TalkPartner, partner))
            {
                player.TalkPartner = null;
                player.IsTalking = false;
            }
            plugin.LogNpcTalkAdmissionRecovery(target, partner, reason);
        }

        public static bool NpcTalkAdmissionPrefix(TalkDoerLite __instance, PlayerController __0, out object __state)
        {
            __state = null;
            if (npcTalkAdmission != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            try
            {
                if (!plugin.npcTalkAdmissionReady)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "hooks-not-ready");
                    return false;
                }
                if (!plugin.CanUseLocalNpc(__0) || __instance == null)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0,
                        __instance == null ? "null-npc" : "local-npc-denied");
                    return false;
                }
                ReleaseStaleTalkPartner(plugin, __instance, __0);
                if (__instance.TalkingPlayer != null && !ReferenceEquals(__instance.TalkingPlayer, __0))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "npc-busy-other-player");
                    return false;
                }
                if (__0.TalkPartner != null && !ReferenceEquals(__0.TalkPartner, __instance))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "player-has-active-partner");
                    return false;
                }
                if (__0.IsTalking && __0.TalkPartner == null)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "player-talking-no-partner");
                    return false;
                }
                NpcTalkAdmission entry = new NpcTalkAdmission { plugin = plugin, npc = __instance, player = __0,
                    dungeon = GameManager.Instance.Dungeon, epoch = plugin.sessionEpoch,
                    floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                    wasAssociated = ReferenceEquals(__instance.TalkingPlayer, __0) };
                if (!NpcTalkAdmissionCurrent(entry))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "admission-not-current");
                    return false;
                }
                npcTalkAdmission = entry;
                __state = entry;
                return true;
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); return false; }
        }

        private static bool NpcTalkAdmissionCurrent(NpcTalkAdmission entry)
        {
            return !entry.invalidated && ReferenceEquals(Instance, entry.plugin) && entry.plugin.CanUseLocalNpc(entry.player)
                && entry.epoch == entry.plugin.sessionEpoch
                && entry.floor == (entry.plugin.IsClient ? entry.plugin.myFloor : entry.plugin.hostFloorCounter)
                && ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)
                && entry.npc != null && entry.npc.gameObject.activeInHierarchy
                && entry.npc.IsInteractable && !entry.npc.ForceNonInteractable && !entry.npc.PreventInteraction;
        }

        public static IEnumerable<CodeInstruction> NpcTalkAdmissionTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator, MethodBase __originalMethod)
        {
            if (__originalMethod.GetMethodBody().ExceptionHandlingClauses.Count != 0)
                throw new InvalidOperationException("NPC talk admission requires an unprotected native entry.");
            MethodInfo send = AccessTools.Method(typeof(TalkDoerLite), "SendPlaymakerEvent", new Type[] { typeof(string) });
            MethodInfo setter = AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer");
            if (send == null) throw new MissingMemberException("TalkDoerLite.SendPlaymakerEvent");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0, assignments = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodBase target = copy.operand as MethodBase;
                bool isCall = copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt;
                bool isSetter = isCall && target != null && target.Module == setter.Module
                    && target.MetadataToken == setter.MetadataToken;
                if (isCall && target != null && target.Module == send.Module && target.MetadataToken == send.MetadataToken)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkAdmittedEvent");
                    calls++;
                }
                else if (isSetter)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkAssociate");
                    assignments++;
                }
                body.Add(copy);
                if (isSetter)
                {
                    Label proceed = generator.DefineLabel();
                    body.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    body.Add(new CodeInstruction(OpCodes.Ldarg_1));
                    body.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkCanContinue")));
                    body.Add(new CodeInstruction(OpCodes.Brtrue, proceed));
                    body.Add(new CodeInstruction(OpCodes.Ret));
                    CodeInstruction next = new CodeInstruction(OpCodes.Nop);
                    next.labels.Add(proceed);
                    body.Add(next);
                }
            }
            if (calls != 1 || assignments != 1)
                throw new InvalidOperationException("NPC talk admission requires one native association and event call: "
                    + assignments + "/" + calls + ".");
            return body;
        }

        public static bool NpcTalkCanContinue(TalkDoerLite npc, PlayerController player)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null) return Instance == null || !Instance.sessionStarted;
            return ReferenceEquals(entry.npc, npc) && ReferenceEquals(entry.player, player)
                && NpcTalkAdmissionCurrent(entry) && ReferenceEquals(npc.TalkingPlayer, player)
                && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking;
        }

        public static void NpcTalkAssociate(TalkDoerLite npc, PlayerController player)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null) { npc.TalkingPlayer = player; return; }
            if (!ReferenceEquals(entry.npc, npc) || !ReferenceEquals(entry.player, player)
                || !NpcTalkAdmissionCurrent(entry)) return;
            entry.setting = true;
            entry.associated = true;
            try { npc.TalkingPlayer = player; }
            finally { entry.setting = false; }
        }

        public static void NpcTalkAssociationPrefix(TalkDoerLite __instance, PlayerController __0)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null && !releasingPreviousTalkPartner && __0 != null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                TalkDoerLite previous = __0.TalkPartner;
                if (plugin != null && plugin.sessionStarted && !object.ReferenceEquals(previous, null)
                    && (bool)previous && !ReferenceEquals(previous, __instance)
                    && !previous.HasPlayerLocked && ReferenceEquals(previous.TalkingPlayer, __0))
                {
                    releasingPreviousTalkPartner = true;
                    try
                    {
                        previous.TalkingPlayer = null;
                        plugin.LogNpcTalkAdmissionRecovery(__instance, previous, "direct-reassociate-previous");
                    }
                    finally { releasingPreviousTalkPartner = false; }
                }
            }
            if (entry == null || entry.setting) return;
            if (ReferenceEquals(entry.npc, __instance) || ReferenceEquals(entry.player, __0))
            {
                entry.invalidated = true;
                entry.associated = false;
            }
        }

        public static void NpcTalkEventPrefix(BraveBehaviour __instance)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry != null && ReferenceEquals(entry.npc, __instance)) entry.dispatched = true;
        }

        public static void NpcTalkAdmittedEvent(TalkDoerLite npc, string eventName)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null)
            {
                if (Instance == null || !Instance.sessionStarted) npc.SendPlaymakerEvent(eventName);
                return;
            }
            if (entry.dispatched || !ReferenceEquals(entry.npc, npc) || eventName != "playerInteract"
                || !NpcTalkAdmissionCurrent(entry) || !ReferenceEquals(npc.TalkingPlayer, entry.player)
                || !ReferenceEquals(entry.player.TalkPartner, npc) || !entry.player.IsTalking) return;
            // The event may synchronously enter native payment/input code before it throws.
            entry.dispatched = true;
            npc.SendPlaymakerEvent(eventName);
        }

        public static Exception NpcTalkAdmissionFinalizer(object __state, Exception __exception)
        {
            NpcTalkAdmission entry = __state as NpcTalkAdmission;
            if (entry == null) return __exception;
            try
            {
                // Only undo the new association before ANY FSM event. Never force-end a later conversation.
                if (!entry.dispatched && entry.associated && !entry.wasAssociated && entry.npc != null && entry.player != null
                    && ReferenceEquals(entry.npc.TalkingPlayer, entry.player)
                    && ReferenceEquals(entry.player.TalkPartner, entry.npc))
                    entry.npc.TalkingPlayer = null;
            }
            catch (Exception e) { entry.plugin.ReportNpcInteractionError(e); }
            finally { if (ReferenceEquals(npcTalkAdmission, entry)) npcTalkAdmission = null; }
            return __exception;
        }

        private sealed class NpcTradeAction : INpcTradeResumeIdentity
        {
            public NpcGunAction action;
            object INpcTradeResumeIdentity.ResumeIdentity { get { return action.action; } }
            public UnityEngine.Component service;
            public TalkDoerLite talk;
            public Gun gun;
            public GunInventory inventory;
            public object ui;
            public Guid operation, payment;
            public bool nativeStarted, nativeDebitEntered, rejected, awaitingPriorAuthority;
            public float deadline;
            public bool submitted;
        }
        private readonly Dictionary<NpcGunAction, NpcTradeAction> npcTradeActions = new Dictionary<NpcGunAction, NpcTradeAction>();

        private Guid NpcServiceIdentity(UnityEngine.Component service, out byte kind, out bool reusable)
        {
            kind = 0; reusable = false;
            GunberMuncherController muncher = service as GunberMuncherController;
            WitchCauldronController witch = service as WitchCauldronController;
            if (muncher != null) { kind = NpcTradeAdmissionPolicy.MuncherKind(muncher.RequiredNumberOfGuns); reusable = muncher.CanBeReused; }
            else if (witch != null) { kind = 3; reusable = true; }
            if (kind == 0 || !service.gameObject.activeInHierarchy || !GameManager.HasInstance
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null) return Guid.Empty;
            UnityEngine.Vector2 point = service.transform.position;
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
            if (!data.CheckInBoundsAndValid(cell)) return Guid.Empty;
            Dungeonator.RoomHandler room = data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) return Guid.Empty;
            // Position only locates a candidate. The native component, containing room, prefab
            // hierarchy and a unique lookup on BOTH ends are part of the service identity.
            System.Text.StringBuilder path = new System.Text.StringBuilder();
            UnityEngine.Transform node = service.transform;
            for (int depth = 0; node != null && depth < 24; depth++, node = node.parent)
                path.Append(node.name).Append('/');
            string key = string.Format(System.Globalization.CultureInfo.InvariantCulture, "etgm-npc-service-v1|{0}|{1},{2}|{3},{4}|{5}|{6}|{7}|{8}",
                IsClient ? myFloor : hostFloorCounter, room.area.basePosition.x, room.area.basePosition.y,
                room.area.dimensions.x, room.area.dimensions.y, room.GetRoomName(), service.GetType().FullName,
                UnityEngine.Mathf.RoundToInt(point.x * 16f) + "," + UnityEngine.Mathf.RoundToInt(point.y * 16f), path.ToString());
            return DeriveGuid(key);
        }

        private UnityEngine.Component ResolveNpcService(NpcTrade trade)
        {
            UnityEngine.Component found = null;
            Type type = trade.kind == 3 ? typeof(WitchCauldronController) : typeof(GunberMuncherController);
            foreach (UnityEngine.Object value in UnityEngine.Object.FindObjectsOfType(type))
            {
                UnityEngine.Component component = value as UnityEngine.Component;
                byte kind; bool reusable;
                if (component == null || NpcServiceIdentity(component, out kind, out reusable) != trade.service) continue;
                if (!NpcTradeAdmissionPolicy.UniqueCandidate(trade, kind, reusable, found != null)) return null;
                UnityEngine.Vector2 position = component.transform.position;
                if (!NpcTradeAdmissionPolicy.InRange(trade, position.x, position.y)) return null;
                found = component;
            }
            return found;
        }

        private bool NpcTradeActionCurrent(NpcTradeAction pending, bool requireGun)
        {
            NpcGunAction action = pending.action;
            if (!NpcGunActionCurrent(action) || pending.service == null || pending.talk == null
                || action.player == null || !CanUseLocalNpc(action.player)
                || !ReferenceEquals(pending.talk.TalkingPlayer, action.player)
                || !ReferenceEquals(pending.talk.gameObject, action.action.Owner)
                || !ReferenceEquals(pending.ui, GameUIRoot.Instance)
                || !ReferenceEquals(action.owner, pending.service) || !ReferenceEquals(pending.inventory, action.player.inventory)) return false;
            if (!requireGun) return true;
            return pending.gun != null && NpcTradeAdmissionPolicy.SameGun(action.player.CurrentGun, pending.gun)
                && NpcHasExactGun(pending.inventory, pending.gun);
        }

        partial void AdmitAuthorizedNpcAction(NpcGunAction entry, ref bool run)
        {
            run = false;
            if (npcTradeActions.ContainsKey(entry)) return;
            NpcTradeAction pending = new NpcTradeAction { action = entry, rejected = true,
                deadline = UnityEngine.Time.unscaledTime + 12f, ui = GameUIRoot.Instance };
            npcTradeActions[entry] = pending;
            try
            {
                TalkDoerLite talk = entry.action.Owner == null ? null : entry.action.Owner.GetComponent<TalkDoerLite>();
                UnityEngine.Component service = null;
                if (talk != null)
                    service = entry.action is HutongGames.PlayMaker.Actions.MunchCurrentGun ? (UnityEngine.Component)talk.GetComponent<GunberMuncherController>()
                        : talk.transform.parent == null ? null : talk.transform.parent.GetComponent<WitchCauldronController>();
                pending.talk = talk; pending.service = service;
                entry.owner = service; entry.player = talk == null ? null : talk.TalkingPlayer;
                if (entry.player != null) { pending.gun = entry.player.CurrentGun; pending.inventory = entry.player.inventory; }
                if (!NpcTradeStorageReady() || !NpcTradeActionCurrent(pending, true)
                    || (!IsClient && (!EnsureNpcHostTransactions() || npcTradeHostInventoryMismatch))) return;
                if (!pending.gun.CanActuallyBeDropped(entry.player)
                    || (service is WitchCauldronController && pending.gun.InfiniteAmmo)
                    || !NpcTradeActionCurrent(pending, true)) return;
                byte kind; bool reusable;
                Guid key = NpcServiceIdentity(service, out kind, out reusable);
                if (key == Guid.Empty) return;
                NpcTrade request; Guid awaitOperation;
                if (!NpcTradeAdmissionPolicy.SelectRequest(npcTradeJournal, participantId, key, NpcAuthorityBranch,
                    sessionEpoch, entry.floor, out request, out awaitOperation)) return;
                if (awaitOperation != Guid.Empty)
                {
                    pending.operation = awaitOperation; pending.awaitingPriorAuthority = true; pending.rejected = false;
                    return;
                }
                if (request == null)
                    request = new NpcTrade { id = Guid.NewGuid(), host = IsClient ? ParticipantForSlot(0) : participantId,
                        branch = NpcAuthorityBranch(), participant = participantId, service = key, epoch = sessionEpoch,
                        floor = entry.floor, kind = kind, reusable = reusable,
                        x = service.transform.position.x, y = service.transform.position.y };
                SubmitNpcTradeAction(pending, request);
            }
            catch (Exception error) { pending.rejected = true; ReportNpcInteractionError(error); }
        }

        private void SubmitNpcTradeAction(NpcTradeAction pending, NpcTrade request)
        {
            if (!NpcTradeAdmissionPolicy.BeginSubmission(ref pending.submitted)) return;
            pending.rejected = true;
            NpcTradeAdmissionPolicy.Submit(npcTradeJournal, request, IsClient,
                delegate { return EncodeNpcTradeEquipment(CaptureRecoveryEquipment(pending.gun)); },
                delegate(byte[] equipment) { return TryMapNpcTradeEquipment(equipment, true) != null; },
                delegate { return pending.inventory.AllGuns.IndexOf(pending.gun); },
                delegate { return NpcTradeActionCurrent(pending, true) && ResolveNpcService(request) == pending.service; },
                delegate(Guid payment) { pending.operation = request.id; pending.payment = payment; pending.rejected = false; },
                PersistLocalNpcTrades,
                delegate(Guid payment) { QueueNpcTradeRequest(request, NpcTradeCommand.Reserve, payment); },
                delegate(Guid payment) {
                    NpcTrade accepted = ProcessNpcTradeCommand(request, NpcTradeCommand.Reserve, payment, participantId, 0);
                    if (accepted == null) pending.rejected = true;
                    else SetNpcTradeAdmission(pending, accepted);
                });
        }

        private void SetNpcTradeAdmission(NpcTradeAction pending, NpcTrade authority)
        {
            if (!NpcTradeAdmissionPolicy.Prepare(npcTradeJournal, authority, pending.payment)) pending.rejected = true;
        }

        partial void ResumeAuthorizedNpcAction(HutongGames.PlayMaker.FsmStateAction action, ref bool resuming, ref bool allowed)
        {
            // Consume BEFORE any native property/callback. Reentrant OnEnter cannot borrow it.
            NpcTradeAction pending = (NpcTradeAction)npcTradeJournal.ConsumeResume(action);
            if (pending == null) return;
            resuming = true;
            allowed = NpcTradeActionCurrent(pending, !pending.rejected);
        }

        partial void WaitForNpcActionAuthority(NpcGunAction entry, ref bool waiting)
        {
            NpcTradeAction pending;
            if (npcTradeActions.TryGetValue(entry, out pending)) waiting = !pending.nativeStarted;
        }

        partial void AuthorizeNpcActionDebit(NpcGunAction entry, ref bool authorized)
        {
            NpcTradeAction pending;
            authorized = npcTradeActions.TryGetValue(entry, out pending) && !pending.rejected
                && pending.nativeStarted && NpcTradeActionCurrent(pending, true);
            if (!authorized) return;
            NpcTrade trade = npcTradeJournal.Find(pending.operation);
            NpcTradePayment ticket = trade == null ? null : trade.Payment(pending.payment);
            authorized = ticket != null && ticket.authorized && ticket.stage == NpcTradePaymentStage.Reserved
                && ticket.local == NpcTradeLocalPayment.Prepared && trade.branch == NpcAuthorityBranch()
                && NpcTradeCodec.Same(ticket.equipment, EncodeNpcTradeEquipment(CaptureRecoveryEquipment(pending.gun)))
                && NpcTradeActionCurrent(pending, true);
            if (!authorized || trade.kind != 1) return;
            GunberMuncherController muncher = pending.service as GunberMuncherController;
            foreach (NpcTradePayment prior in trade.payments)
            {
                if (prior.id == ticket.id || prior.stage == NpcTradePaymentStage.Cancelled) continue;
                NpcContribution contribution = npcContributions.Find(record => record.id == prior.id);
                authorized = prior.stage == NpcTradePaymentStage.Paid && prior.local == NpcTradeLocalPayment.Paid
                    && contribution != null && contribution.debit == NpcDebitEvidence.Removed
                    && contribution.participant == participantId && contribution.epoch == sessionEpoch
                    && contribution.floor == trade.floor && contribution.operation == Guid.Empty
                    && contribution.rewardEvidence == NpcRewardEvidence.None
                    && NpcTradeCodec.Same(prior.equipment, EncodeNpcTradeEquipment(contribution.equipment));
                if (!authorized) return;
                NpcGunPayment previous = contribution.payment;
                if (previous != null && NpcGunPaymentCurrent(previous)
                    && ReferenceEquals(previous.owner, muncher)) continue;
                Gun first = PickupObjectDatabase.GetById(contribution.equipment.state.pickupId) as Gun;
                authorized = muncher != null && first != null && !muncher.IsProcessing
                    && !muncher.ShouldGiveReward && NpcMuncherSecond.GetValue(muncher) == null
                    && (NpcMuncherFirst.GetValue(muncher) == null
                        || ReferenceEquals(NpcMuncherFirst.GetValue(muncher), first));
                if (!authorized) return;
                NpcMuncherFirst.SetValue(muncher, first);
                contribution.payment = new NpcGunPayment { plugin = this, owner = muncher,
                    player = pending.action.player, inventory = pending.inventory, dungeon = pending.action.dungeon,
                    epoch = pending.action.epoch, floor = pending.action.floor, removed = true };
            }
        }

        partial void RequireNpcPaymentAuthority(NpcGunPayment payment, ref bool admitted)
        {
            NpcTradeAction pending;
            admitted = npcGunActionCall != null && npcTradeActions.TryGetValue(npcGunActionCall, out pending)
                && !pending.rejected && ReferenceEquals(pending.service, payment.owner)
                && ReferenceEquals(pending.gun, payment.gun) && NpcTradeActionCurrent(pending, true);
        }

        partial void BindAuthorizedNpcContribution(NpcGunPayment payment, NpcContribution record, ref bool authorized)
        {
            NpcTradeAction pending;
            authorized = npcGunActionCall != null && npcTradeActions.TryGetValue(npcGunActionCall, out pending);
            if (!authorized) return;
            pending = npcTradeActions[npcGunActionCall];
            NpcTrade trade = npcTradeJournal.Find(pending.operation);
            NpcTradePayment ticket = trade == null ? null : trade.Payment(pending.payment);
            authorized = ticket != null && ticket.authorized && ticket.local == NpcTradeLocalPayment.Prepared
                && ticket.stage == NpcTradePaymentStage.Reserved && ticket.inventoryIndex == record.inventoryIndex
                && NpcTradeCodec.Same(ticket.equipment, EncodeNpcTradeEquipment(record.equipment));
            if (!authorized) return;
            record.id = ticket.id; ticket.local = NpcTradeLocalPayment.Executing; npcTradeJournal.RecordChange();
        }

        partial void EnterNpcPaymentNativeScope(NpcGunPayment payment)
        {
            NpcTradeAction pending;
            RequireRecovery(npcGunActionCall != null && npcTradeActions.TryGetValue(npcGunActionCall, out pending),
                "NPC native debit lost its admission.");
            pending = npcTradeActions[npcGunActionCall];
            pending.nativeDebitEntered = true;
            RequireRecovery(npcTradeNativePayments.Add(payment), "NPC native debit reentered.");
        }

        partial void CompleteNpcPaymentNativeScope(NpcGunPayment payment, bool uncertain)
        {
            npcTradeNativePayments.Remove(payment);
            NpcTradeAction pending;
            if (npcGunActionCall == null || !npcTradeActions.TryGetValue(npcGunActionCall, out pending)) return;
            NpcTrade trade = npcTradeJournal.Find(pending.operation);
            NpcTradePayment ticket = trade == null ? null : trade.Payment(pending.payment);
            if (ticket == null) return;
            ticket.local = uncertain ? NpcTradeLocalPayment.Uncertain : NpcTradeLocalPayment.Paid;
            if (!IsClient) NpcTradeCodec.MarkPayment(trade, ticket.id,
                uncertain ? NpcTradePaymentStage.Uncertain : NpcTradePaymentStage.Paid);
            npcTradeJournal.RecordChange();
        }

        partial void BindAuthorizedNpcOperation(NpcContributionBinding binding, ref bool authorized)
        {
            Guid operation = Guid.Empty;
            foreach (NpcContribution record in binding.records)
            {
                NpcTrade trade = npcTradeJournal.FindPayment(record.id);
                if (trade == null || (operation != Guid.Empty && operation != trade.id)
                    || trade.participant != participantId || trade.epoch != sessionEpoch
                    || trade.branch != NpcAuthorityBranch()) { authorized = false; return; }
                operation = trade.id;
            }
            authorized = operation != Guid.Empty;
            if (authorized) binding.operation = operation;
        }

        private void CancelNpcTradeAction(NpcTradeAction pending)
        {
            pending.rejected = true;
            if (pending.nativeDebitEntered || pending.operation == Guid.Empty) return;
            NpcTrade trade = npcTradeJournal.Find(pending.operation);
            NpcTradePayment ticket = trade == null ? null : trade.Payment(pending.payment);
            if (ticket == null || ticket.local == NpcTradeLocalPayment.Paid || ticket.local == NpcTradeLocalPayment.Uncertain) return;
            ticket.local = NpcTradeLocalPayment.Cancelled;
            if (!IsClient && ticket.stage == NpcTradePaymentStage.Reserved)
                NpcTradeCodec.MarkPayment(trade, ticket.id, NpcTradePaymentStage.Cancelled);
            foreach (NpcContribution record in npcContributions)
                if (record.id == ticket.id && record.debit == NpcDebitEvidence.Prepared) record.debit = NpcDebitEvidence.Uncertain;
            npcTradeJournal.RecordChange();
        }

        partial void AbandonAuthorizedNpcAction(NpcGunAction entry)
        {
            NpcTradeAction pending;
            if (npcTradeActions.TryGetValue(entry, out pending)) CancelNpcTradeAction(pending);
        }

        private void TickNpcTradeActions()
        {
            if (npcTradeActions.Count == 0) return;
            foreach (NpcTradeAction pending in new List<NpcTradeAction>(npcTradeActions.Values))
            {
                if (pending.nativeStarted)
                {
                    if (!NpcGunActionCurrent(pending.action)) npcTradeActions.Remove(pending.action);
                    continue;
                }
                if (!NpcTradeActionCurrent(pending, false))
                { CancelNpcTradeAction(pending); npcTradeActions.Remove(pending.action); continue; }
                if (!pending.rejected && (!NpcTradeActionCurrent(pending, true) || UnityEngine.Time.unscaledTime >= pending.deadline))
                    CancelNpcTradeAction(pending);
                NpcTrade trade = npcTradeJournal.Find(pending.operation);
                if (pending.awaitingPriorAuthority && !pending.rejected)
                {
                    if (trade == null) CancelNpcTradeAction(pending);
                    else if (!NpcTradeCodec.CanAppendPayment(trade))
                    {
                        if (NpcTradeCodec.CanAwaitPaymentAuthority(trade)) continue;
                        CancelNpcTradeAction(pending);
                    }
                    else
                    {
                        pending.awaitingPriorAuthority = false;
                        try { SubmitNpcTradeAction(pending, NpcTradeCodec.Copy(trade)); }
                        catch (Exception error) { pending.rejected = true; ReportNpcInteractionError(error); }
                    }
                    trade = npcTradeJournal.Find(pending.operation);
                }
                NpcTradePayment ticket = trade == null ? null : trade.Payment(pending.payment);
                if (!pending.rejected && (ticket == null || ticket.local != NpcTradeLocalPayment.Prepared
                    || !PersistLocalNpcTrades())) continue;
                // The original OnEnter has NEVER executed for this activation. Resume it once;
                // a refusal follows its own native no-payment branch (including native Finish).
                pending.nativeStarted = true;
                npcTradeJournal.ArmResume(pending);
                try { pending.action.action.OnEnter(); }
                catch (Exception error) { ReportNpcInteractionError(error); }
                finally
                {
                    npcTradeJournal.CancelResume(pending);
                    if (!pending.nativeDebitEntered) CancelNpcTradeAction(pending);
                }
            }
        }
    }
}
