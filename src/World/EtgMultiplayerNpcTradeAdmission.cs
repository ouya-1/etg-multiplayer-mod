using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dungeonator;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcTradeAction : INpcTradeResumeIdentity
        {
            public NpcGunAction action;
            object INpcTradeResumeIdentity.ResumeIdentity { get { return action.action; } }
            public Component service;
            public TalkDoerLite talk;
            public Gun gun;
            public GunInventory inventory;
            public object ui;
            public Guid operation, payment;
            public bool nativeStarted, nativeDebitEntered, rejected, awaitingPriorAuthority;
            public float deadline;
        }
        private readonly Dictionary<NpcGunAction, NpcTradeAction> npcTradeActions = new Dictionary<NpcGunAction, NpcTradeAction>();

        private Guid NpcServiceIdentity(Component service, out byte kind, out bool reusable)
        {
            kind = 0; reusable = false;
            GunberMuncherController muncher = service as GunberMuncherController;
            WitchCauldronController witch = service as WitchCauldronController;
            if (muncher != null) { kind = (byte)(muncher.RequiredNumberOfGuns == 2 ? 1 : 2); reusable = muncher.CanBeReused; }
            else if (witch != null) { kind = 3; reusable = true; }
            if (kind == 0 || !service.gameObject.activeInHierarchy || !GameManager.HasInstance
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null) return Guid.Empty;
            Vector2 point = service.transform.position;
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            DungeonData data = GameManager.Instance.Dungeon.data;
            if (!data.CheckInBoundsAndValid(cell)) return Guid.Empty;
            RoomHandler room = data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) return Guid.Empty;
            // Position only locates a candidate. The native component, containing room, prefab
            // hierarchy and a unique lookup on BOTH ends are part of the service identity.
            StringBuilder path = new StringBuilder();
            Transform node = service.transform;
            for (int depth = 0; node != null && depth < 24; depth++, node = node.parent)
                path.Append(node.name).Append('/');
            string key = string.Format(CultureInfo.InvariantCulture, "etgm-npc-service-v1|{0}|{1},{2}|{3},{4}|{5}|{6}|{7}|{8}",
                IsClient ? myFloor : hostFloorCounter, room.area.basePosition.x, room.area.basePosition.y,
                room.area.dimensions.x, room.area.dimensions.y, room.GetRoomName(), service.GetType().FullName,
                Mathf.RoundToInt(point.x * 16f) + "," + Mathf.RoundToInt(point.y * 16f), path.ToString());
            return DeriveGuid(key);
        }

        private Component ResolveNpcService(NpcTrade trade)
        {
            Component found = null;
            Type type = trade.kind == 3 ? typeof(WitchCauldronController) : typeof(GunberMuncherController);
            foreach (UnityEngine.Object value in UnityEngine.Object.FindObjectsOfType(type))
            {
                Component component = value as Component;
                byte kind; bool reusable;
                if (component == null || NpcServiceIdentity(component, out kind, out reusable) != trade.service) continue;
                if (kind != trade.kind || reusable != trade.reusable || found != null) return null;
                Vector2 position = component.transform.position;
                if (Mathf.Abs(position.x - trade.x) > 0.0625f || Mathf.Abs(position.y - trade.y) > 0.0625f) return null;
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
            return pending.gun != null && ReferenceEquals(action.player.CurrentGun, pending.gun)
                && NpcHasExactGun(pending.inventory, pending.gun);
        }

        partial void AdmitAuthorizedNpcAction(NpcGunAction entry, ref bool run)
        {
            run = false;
            NpcTradeAction pending = new NpcTradeAction { action = entry, rejected = true,
                deadline = Time.unscaledTime + 12f, ui = GameUIRoot.Instance };
            npcTradeActions[entry] = pending;
            try
            {
                TalkDoerLite talk = entry.action.Owner == null ? null : entry.action.Owner.GetComponent<TalkDoerLite>();
                Component service = null;
                if (talk != null)
                    service = entry.action is MunchCurrentGun ? (Component)talk.GetComponent<GunberMuncherController>()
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
                NpcTrade request = null;
                foreach (NpcTrade known in npcTradeJournal)
                    if (known.participant == participantId && known.service == key && known.branch == NpcAuthorityBranch()
                        && known.epoch == sessionEpoch && known.floor == entry.floor && known.result == null
                        && NpcTradeCodec.HoldsService(known))
                    {
                        if (request != null) return;
                        if (!NpcTradeCodec.CanAppendPayment(known))
                        {
                            if (!NpcTradeCodec.CanAwaitPaymentAuthority(known)) return;
                            pending.operation = known.id; pending.awaitingPriorAuthority = true; pending.rejected = false;
                            return;
                        }
                        request = NpcTradeCodec.Copy(known);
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
            pending.rejected = true;
            int expectedGeneration = npcTradeGeneration;
            byte[] equipment = EncodeNpcTradeEquipment(CaptureRecoveryEquipment(pending.gun));
            // Reserve and cancellation both carry the whole recipe. Do not append a ticket
            // to a journal if either the new gun or an earlier payment cannot travel.
            if (TryMapNpcTradeEquipment(equipment, true) == null) return;
            foreach (NpcTradePayment prior in request.payments)
                if (TryMapNpcTradeEquipment(prior.equipment, true) == null) return;
            NpcTradePayment ticket = new NpcTradePayment { id = Guid.NewGuid(),
                inventoryIndex = pending.inventory.AllGuns.IndexOf(pending.gun), equipment = equipment,
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting };
            request.payments.Add(ticket);
            NpcTradeCodec.Validate(new List<NpcTrade> { request });
            if (!NpcTradeActionCurrent(pending, true) || ResolveNpcService(request) != pending.service) return;
            pending.operation = request.id; pending.payment = ticket.id; pending.rejected = false;
            if (IsClient)
            {
                List<NpcTrade> next = npcTradeJournal.Snapshot();
                next.RemoveAll(delegate(NpcTrade value) { return value.id == request.id; }); next.Add(request);
                // Reject local capacity exhaustion before publishing a malformed RAM journal.
                NpcTradeCodec.Validate(next);
                if (!npcTradeJournal.TryPublish(expectedGeneration, next)) { pending.rejected = true; return; }
                // A lost reply is queryable because the requester writes the ID before sending.
                if (PersistLocalNpcTrades()) QueueNpcTradeRequest(request, NpcTradeCommand.Reserve, ticket.id);
            }
            else
            {
                NpcTrade accepted = ProcessNpcTradeCommand(request, NpcTradeCommand.Reserve, ticket.id, participantId, 0);
                if (accepted == null) pending.rejected = true;
                else SetNpcTradeAdmission(pending, accepted);
            }
        }

        private void SetNpcTradeAdmission(NpcTradeAction pending, NpcTrade authority)
        {
            NpcTrade local = npcTradeJournal.Find(authority.id);
            NpcTradePayment ticket = local == null ? null : local.Payment(pending.payment);
            NpcTradePayment confirmed = authority.Payment(pending.payment);
            if (ticket == null || confirmed == null || !confirmed.authorized
                || ticket.stage != NpcTradePaymentStage.Reserved) { pending.rejected = true; return; }
            ticket.authorized = true;
            if (ticket.local == NpcTradeLocalPayment.Waiting)
            { ticket.local = NpcTradeLocalPayment.Prepared; npcTradeJournal.RecordChange(); }
        }

        partial void ResumeAuthorizedNpcAction(FsmStateAction action, ref bool resuming, ref bool allowed)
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
                if (!pending.rejected && (!NpcTradeActionCurrent(pending, true) || Time.unscaledTime >= pending.deadline))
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
