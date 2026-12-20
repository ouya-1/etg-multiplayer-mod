using System;
using System.Runtime.InteropServices;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : SellDeliveryChannel.IHost
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct SellPresentationNative32
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] public float Scale;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void CopyTo(byte[] target, int offset)
            {
                target[offset] = b0;
                target[offset + 1] = b1;
                target[offset + 2] = b2;
                target[offset + 3] = b3;
            }
        }

        private const byte MsgSellControl = SellWire.Control;
        private const byte SellBeginAck = SellWire.BeginAck, SellPitStage = SellWire.PitStage, SellPitAck = SellWire.PitAck;
        private const byte MsgSellPickup = SellWire.Pickup;
        private const byte EnvironmentSellPit = EnvironmentWire.SellPit;
        private const int SellPickupTailSize = SellWire.PickupTailSize;
        private static readonly FieldInfo SellPitExploded = AccessTools.Field(typeof(SellCellController), "m_isExploded");

        private sealed class SellPickupPresentation
        {
            public int id;
            public uint revision;
            public PickupState state;
            public Guid owner;
            public Vector2 position;
            public float scale;
            public float nextSend;
            public NetPickup entry;
            public byte[] packet;
            public byte[] firstPacket;
            public readonly HashSet<uint> recipients = new HashSet<uint>();
            public readonly HashSet<uint> acknowledged = new HashSet<uint>();
            public float nextBeginRetry;
            public bool firstSeen, beginAcknowledged;
            public int beginFrame = -1, displayFrame = -1;
            public Vector2 firstPosition, displayPosition;
            public float firstScale, displayScale;
        }

        private readonly Dictionary<int, byte[]> sellPickupRemovals = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, SellPickupPresentation> sellPickupPresentations = new Dictionary<int, SellPickupPresentation>();
        private readonly Dictionary<int, byte> sellPitApplied = new Dictionary<int, byte>();
        private readonly List<int> sellPickupRetired = new List<int>();

        // The world route and both journals belong to this plugin, not to a shared session singleton.
        private SellDeliveryChannel sellDelivery;
        private SellDeliveryChannel SellDelivery
        {
            get { return sellDelivery ?? (sellDelivery = new SellDeliveryChannel(this, SendWorldPacket)); }
        }

        Dictionary<PeerHandle, Peer>.ValueCollection SellDeliveryChannel.IHost.Peers { get { return peers.Values; } }
        PeerHandle SellDeliveryChannel.IHost.AckTarget { get { return manualPeer; } }
        byte[] SellDeliveryChannel.IHost.NewControl(int id) { return BuildPickupControl(MsgSellControl, id); }

        bool SellDeliveryChannel.IHost.TryApplyStage(int id, byte[] packet, out float phase)
        {
            HandleSellPitState(packet);
            EnvironmentState state = environmentState.environmentStates[id];
            if (!state.terminalTrigger) ApplySellPitState(state);
            phase = state.hitPoints;
            return state.terminalTrigger;
        }

        private static bool IsCompleteSellControlPacket(byte[] packet)
        {
            return SellDeliveryChannel.IsCompleteSellControlPacket(packet);
        }

        private void SendSellControlAck(byte kind, int id, uint revision)
        {
            SellDelivery.SendSellControlAck(kind, id, revision);
        }

        private void HandleSellControl(byte[] packet, PeerHandle source)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            if (IsClient)
            {
                if (packet[6] == SellPitStage) SellDelivery.ReceiveStage(id, revision, packet);
                return;
            }
            Peer peer;
            if (!hosting || !peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            if (packet[6] == SellBeginAck)
            {
                SellPickupPresentation sale;
                if (sellPickupPresentations.TryGetValue(id, out sale) && sale.recipients.Contains(peer.originBinding))
                    sale.acknowledged.Add(peer.originBinding);
            }
            else if (packet[6] == SellPitAck)
                SellDelivery.AcknowledgeStage(id, peer.originBinding, revision);
        }

        private bool DeferSellPickupRemoval(int id, byte[] packet)
        {
            if (packet[23] != 1 || BitConverter.ToUInt16(packet, 5) != myFloor) return false;
            SellPickupPresentation sale;
            if (sellPickupPresentations.TryGetValue(id, out sale) && sale.beginAcknowledged && sale.displayScale <= 0.01f)
            {
                sellPickupRemovals.Remove(id);
                if (sale.owner == participantId)
                {
                    GameObject target = GameObject.FindGameObjectWithTag("SellCellController");
                    SellCellController seller = target != null ? target.GetComponent<SellCellController>() : null;
                    if (seller != null) seller.SellPitDweller.SendPlaymakerEvent("playerSoldSomething");
                }
                return false;
            }
            sellPickupRemovals[id] = packet;
            pendingPickupSpawns.Remove(id);
            pickupSpawnRetryAt.Remove(id);
            NetPickup entry;
            if (netPickupsById.TryGetValue(id, out entry) && entry.pickup != null)
            {
                entry.pickup.IsBeingSold = true;
                DetachPickupInteraction(entry.pickup);
            }
            return true;
        }

        private void SendPickupOutcomePacket(byte[] packet, Peer peer)
        {
            int id = BitConverter.ToInt32(packet, 8);
            PickupOutcome outcome = pickupOutcomes[id];
            SellPickupPresentation sale;
            bool beneficiary = outcome.beneficiaries.Contains(peer.participantId);
            bool saleRecipient = sellPickupPresentations.TryGetValue(id, out sale) && sale.recipients.Contains(peer.originBinding);
            packet = SellDeliveryChannel.OutcomeForRecipient(packet, outcome.packet, ref outcome.removalPacket,
                beneficiary, saleRecipient, hostFloorCounter);
            SendRunPacket(packet, peer.handle);
        }

        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet)
        {
            SellDelivery.SendSellPitSnapshot(state, packet, PeerTimeout);
        }

        private void InstallSellPresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(SellCellController), "AttemptSellItem"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SellPickupStartedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SellCellController), "HandleSellPitOpening"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SellPitOpeningPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SellCellController), "OnDisable"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SellPitDisablePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SellPitDisablePostfix"));
        }

        public static void SellPickupStartedPostfix(PickupObject targetItem)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || targetItem == null || !targetItem.IsBeingSold) return;
            NetPickup entry;
            if (!plugin.netPickupsByObject.TryGetValue(targetItem.GetInstanceID(), out entry)
                || plugin.sellPickupPresentations.ContainsKey(entry.netId)) return;
            SellPickupPresentation sale = new SellPickupPresentation { id = entry.netId, entry = entry,
                state = entry.state, owner = entry.owner };
            if (!plugin.PublishSellPickup(sale)) return;
            plugin.sellPickupPresentations.Add(sale.id, sale);
            DetachPickupInteraction(targetItem);
            if (entry.hiddenDropRenderers != null)
            {
                foreach (Renderer renderer in entry.hiddenDropRenderers)
                    if (renderer != null) renderer.enabled = true;
                entry.hiddenDropRenderers = null;
            }
            (entry.debris != null ? entry.debris.gameObject : targetItem.gameObject).SetActive(true);
        }

        private bool PublishSellPickup(SellPickupPresentation sale)
        {
            Vector2 position = sale.entry.pickup.transform.position;
            byte[] definition = BuildPickupMessage(MsgSellPickup, sale.id, sale.state, position, sale.owner, 0);
            if (definition == null) return false;
            sale.position = position;
            sale.scale = sale.entry.pickup.transform.localScale.x;
            sale.revision++;
            sale.packet = new byte[definition.Length + SellPickupTailSize];
            Array.Copy(definition, sale.packet, definition.Length);
            new SellPresentationNative32 { Value = sale.revision }.CopyTo(sale.packet, definition.Length);
            new SellPresentationNative32 { Scale = sale.scale }.CopyTo(sale.packet, definition.Length + 4);
            if (sale.firstPacket == null)
            {
                sale.firstPacket = sale.packet;
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) sale.recipients.Add(peer.originBinding);
            }
            BroadcastWorldPacket(sale.packet);
            sale.nextSend = Time.unscaledTime + 0.1f;
            return true;
        }

        private static bool IsCompleteSellPickupPacket(byte[] packet)
        {
            if (packet.Length < PickupSpawnLength + SellPickupTailSize || packet[7] != ProtocolRevision
                || packet[22] != 0 || packet[23] != 0) return false;
            int length = BitConverter.ToUInt16(packet, 20);
            if (length < PickupStateMinimum || length > MaxPickupStateBytes
                || packet.Length != PickupHeaderSize + length + SellPickupTailSize
                || BitConverter.ToUInt32(packet, PickupHeaderSize + length) == 0) return false;
            float scale = BitConverter.ToSingle(packet, PickupHeaderSize + length + 4);
            return IsFinite(scale) && scale >= 0f && scale <= 1f;
        }

        private void HandleSellPickup(byte[] packet)
        {
            if (!IsClient) return;
            int id;
            Vector2 position;
            PickupState state = ReadPickupMessage(packet, out id, out position);
            if (state == null) return;
            int tail = PickupHeaderSize + BitConverter.ToUInt16(packet, 20);
            uint revision = BitConverter.ToUInt32(packet, tail);
            if (pickupOutcomes.ContainsKey(id) || completedPickupGrants.Contains(id))
            {
                if (revision == 1) SendSellControlAck(SellBeginAck, id, 1);
                return;
            }
            SellPickupPresentation sale;
            if (!sellPickupPresentations.TryGetValue(id, out sale))
            {
                sale = new SellPickupPresentation { id = id, state = state, owner = ReadParticipantId(packet, 24) };
                sellPickupPresentations.Add(id, sale);
            }
            float scale = BitConverter.ToSingle(packet, tail + 4);
            if (revision == 1)
            {
                if (!sale.firstSeen)
                {
                    sale.firstSeen = true;
                    sale.firstPosition = sale.displayPosition = position;
                    sale.firstScale = sale.displayScale = scale;
                }
                if (sale.beginAcknowledged) SendSellControlAck(SellBeginAck, id, 1);
            }
            if (unchecked((int)(revision - sale.revision)) > 0)
            {
                sale.revision = revision;
                sale.position = position;
                sale.scale = scale;
            }
            ApplySellPickup(sale);
        }

        private void ApplySellPickup(SellPickupPresentation sale)
        {
            if (!sale.firstSeen || !CanCreateEnemyDummies()) return;
            NetPickup entry;
            if (!netPickupsById.TryGetValue(sale.id, out entry))
                entry = CreateOwnedSharedPickup(sale.id, sale.state, sale.position, sale.owner);
            if (entry == null || entry.pickup == null) return;
            PickupObject pickup = entry.pickup;
            if (sale.beginFrame < 0)
            {
                sale.beginFrame = sale.displayFrame = Time.frameCount;
                pickup.IsBeingSold = true;
                DetachPickupInteraction(pickup);
                GameManager.Instance.PrimaryPlayer.RemoveBrokenInteractable(pickup as IPlayerInteractable);
                Gun gun = pickup as Gun;
                PassiveItem passive = pickup as PassiveItem;
                PlayerItem active = pickup as PlayerItem;
                if (gun != null) gun.GetRidOfMinimapIcon();
                else if (passive != null) passive.GetRidOfMinimapIcon();
                else if (active != null) active.GetRidOfMinimapIcon();
                if (entry.debris != null) entry.debris.enabled = false;
                (entry.debris != null ? entry.debris.gameObject : pickup.gameObject).SetActive(true);
            }
            if (sale.displayFrame != Time.frameCount)
            {
                sale.displayFrame = Time.frameCount;
                Vector2 targetPosition = sale.position;
                float targetScale = sale.scale;
                if (sellPickupRemovals.ContainsKey(sale.id))
                {
                    targetScale = 0.01f;
                    targetPosition = sale.firstPosition + new Vector2(pickup.sprite.GetBounds().extents.x
                        * (sale.firstScale - targetScale) / 0.99f, 0f);
                }
                if (targetScale < sale.displayScale)
                {
                    float next = Mathf.MoveTowards(sale.displayScale, targetScale, 1.98f * BraveTime.DeltaTime);
                    sale.displayPosition = Vector2.Lerp(sale.displayPosition, targetPosition,
                        (sale.displayScale - next) / (sale.displayScale - targetScale));
                    sale.displayScale = next;
                }
                if (!sale.beginAcknowledged)
                {
                    sale.beginAcknowledged = true;
                    SendSellControlAck(SellBeginAck, sale.id, 1);
                }
            }
            Vector3 position = pickup.transform.position;
            position.x = sale.displayPosition.x;
            position.y = sale.displayPosition.y;
            pickup.transform.position = position;
            pickup.transform.localScale = new Vector3(sale.displayScale, sale.displayScale, 1f);
            if (pickup.sprite != null) pickup.sprite.UpdateZDepth();
        }

        private void TickSellPresentation()
        {
            sellPickupRetired.Clear();
            foreach (SellPickupPresentation sale in sellPickupPresentations.Values)
            {
                if (IsClient && (pickupOutcomes.ContainsKey(sale.id) || completedPickupGrants.Contains(sale.id)))
                {
                    sellPickupRetired.Add(sale.id);
                    continue;
                }
                if (IsClient)
                {
                    ApplySellPickup(sale);
                    byte[] terminal;
                    if (sellPickupRemovals.TryGetValue(sale.id, out terminal)
                        && sale.beginAcknowledged && sale.displayScale <= 0.01f) HandlePickupRemove(terminal);
                }
                else
                {
                    if (!sale.entry.claimed)
                    {
                        foreach (Peer peer in peers.Values)
                            if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) sale.recipients.Add(peer.originBinding);
                        if (sale.entry.pickup == null) CommitHostPickup(sale.entry, 255);
                        else if (((Vector2)sale.entry.pickup.transform.position - sale.position).sqrMagnitude > 0f
                            || sale.entry.pickup.transform.localScale.x != sale.scale) PublishSellPickup(sale);
                        else if (Time.unscaledTime >= sale.nextSend)
                        {
                            BroadcastWorldPacket(sale.packet);
                            sale.nextSend = Time.unscaledTime + 0.1f;
                        }
                    }
                    if (Time.unscaledTime >= sale.nextBeginRetry)
                    {
                        sale.nextBeginRetry = Time.unscaledTime + PickupRetryInterval;
                        foreach (Peer peer in peers.Values)
                            if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && sale.recipients.Contains(peer.originBinding)
                                && !sale.acknowledged.Contains(peer.originBinding)) SendWorldPacket(sale.firstPacket, peer.handle);
                    }
                }
            }
            foreach (int id in sellPickupRetired) sellPickupPresentations.Remove(id);
            SellDelivery.TickSellPitDelivery(IsClient, PeerTimeout, PickupRetryInterval);
        }

        public static void SellPitOpeningPostfix(SellCellController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            IEnumerator native = __result;
            __result = new LightingEnumerator(native, delegate(bool completed) {
                if (__instance == null || !(bool)SellPitExploded.GetValue(__instance)) return;
                byte phase = __instance.CellTopSprite.CurrentSprite.name == __instance.ExplodedSellSpriteName
                    ? (byte)3 : !completed && !(native.Current is WaitForSeconds) ? (byte)2 : (byte)1;
                plugin.PublishSellPitState(__instance, phase);
            }, delegate(Exception error) { plugin.LogBoth("Sell pit observation failed: " + error.Message); });
        }

        public static bool SellPitDisablePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static void SellPitDisablePostfix(SellCellController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient
                && (bool)SellPitExploded.GetValue(__instance)
                && __instance.CellTopSprite.CurrentSprite.name == __instance.ExplodedSellSpriteName)
                plugin.PublishSellPitState(__instance, 3);
        }

        private void PublishSellPitState(SellCellController seller, byte phase)
        {
            int id = EnvironmentId(EnvironmentSellPit, seller);
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state))
            {
                if (state.hitPoints >= phase) return;
            }
            else
            {
                state = new EnvironmentState { id = id, kind = EnvironmentSellPit, position = seller.transform.position };
                environmentState.environmentStates.Add(id, state);
            }
            state.revision++;
            state.hitPoints = phase;
            state.terminalTrigger = true;
            SellDelivery.QueueSellPitStage(state, PeerTimeout);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void HandleSellPitState(byte[] packet)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            float phase = BitConverter.ToSingle(packet, 28);
            if (id <= 0 || revision == 0 || packet[24] != EnvironmentTriggered || !IsFinite(position.x) || !IsFinite(position.y)
                || (phase != 1f && phase != 2f && phase != 3f)) return;
            EnvironmentState previous;
            if (environmentState.environmentStates.TryGetValue(id, out previous) && unchecked((int)(revision - previous.revision)) <= 0) return;
            // New bindings receive a terminal snapshot, not the live opening animation.
            if (packet[4] != MsgSellControl && phase == 3f) sellPitApplied[id] = 2;
            EnvironmentState state = new EnvironmentState { id = id, kind = EnvironmentSellPit, revision = revision,
                position = position, hitPoints = phase, lastStatus = EnvironmentTriggered };
            environmentState.environmentStates[id] = state;
            ApplySellPitState(state);
        }

        private void ApplySellPitState(EnvironmentState state)
        {
            if (!EnvironmentReplayAllowed()) return;
            GameObject target = GameObject.FindGameObjectWithTag("SellCellController");
            SellCellController seller = target != null ? target.GetComponent<SellCellController>() : null;
            if (seller == null || EnvironmentId(EnvironmentSellPit, seller) != state.id) return;
            byte applied;
            sellPitApplied.TryGetValue(state.id, out applied);
            byte phase = (byte)state.hitPoints;
            SellPitExploded.SetValue(seller, true);
            seller.SellPitDweller.PreventInteraction = true;
            seller.SellPitDweller.PreventCoopInteraction = true;
            seller.SellPitDweller.playerApproachRadius = -1f;
            if (applied < 2 && (phase == 2 || (phase == 3 && state.revision == 3)))
                UnityEngine.Object.Instantiate(seller.SellExplosionVFX, seller.transform.position, Quaternion.identity);
            if (phase == 3)
            {
                seller.CellTopSprite.SetSprite(seller.ExplodedSellSpriteName);
                DungeonData data = GameManager.Instance.Dungeon.data;
                for (int horizontal = 1; horizontal < seller.GetWidth(); horizontal++)
                    for (int vertical = 0; vertical < seller.GetHeight(); vertical++)
                    {
                        IntVector2 cell = seller.transform.position.IntXY() + new IntVector2(horizontal, vertical);
                        if (data.CheckInBoundsAndValid(cell)) data[cell].fallingPrevented = false;
                    }
            }
            sellPitApplied[state.id] = phase;
            state.terminalTrigger = true;
        }

        private void ClearSellPresentation()
        {
            sellPickupPresentations.Clear();
            sellPickupRetired.Clear();
            sellPitApplied.Clear();
            sellPickupRemovals.Clear();
            if (sellDelivery != null) sellDelivery.Clear();
        }
    }
}
