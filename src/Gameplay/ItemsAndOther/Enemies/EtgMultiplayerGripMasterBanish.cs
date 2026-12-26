using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RemoteGripMasterBanish
        {
            internal GripMasterBanishEvent Message;
            internal GripMasterBehavior Behavior;
            internal AIActor Actor;
            internal PeerHandle Peer;
            internal RoomHandler Origin;
            internal tk2dSpriteAnimator Shadow;
            internal bool SpriteEnabled, ShadowEnabled;
            internal IEnumerator Animation;
            internal float CapturedAt, SentAt, Elapsed;
        }

        private sealed class OwnedGripMasterBanish
        {
            internal GripMasterBanishEvent Message, Reply;
            internal PlayerController Player;
            internal RoomHandler Origin, Destination;
            internal const string InputKey = "etgm-gripmaster";
            internal CameraController Camera;
            internal bool CameraManual, Started, Finished;
            internal Vector3 CameraPosition, ControlledPosition;
            internal IEnumerator Routine;
            internal float CapturedAt, SentAt;

            internal void Finish()
            {
                Finished = true;
                if (Player != null) Player.ClearInputOverride(InputKey);
                if (Camera != null && Camera.ManualControl && Camera.OverridePosition == ControlledPosition)
                {
                    Camera.SetManualControl(CameraManual, false);
                    if (CameraManual) Camera.OverridePosition = CameraPosition;
                }
            }
        }

        private static readonly FieldInfo GripMasterState = AccessTools.Field(typeof(GripMasterBehavior), "m_state");
        private static readonly FieldInfo GripMasterSentBack = AccessTools.Field(typeof(GripMasterBehavior), "m_sentPlayerBack");
        private static readonly MethodInfo GripMasterForceAnimation = AccessTools.Method(typeof(GripMasterBehavior), "ForceAnimateCR");
        private static readonly MethodInfo GripMasterPreviousRoom = AccessTools.Method(typeof(PlayerController), "GetPreviousRoom");

        private sealed class GripMasterBanishTailState
        {
            internal readonly Dictionary<uint, RemoteGripMasterBanish> remoteGripMasterBanishes =
                new Dictionary<uint, RemoteGripMasterBanish>();
            internal readonly Dictionary<byte, GripMasterBanishEvent> closedGripMasterBanishes =
                new Dictionary<byte, GripMasterBanishEvent>();
            internal readonly Dictionary<RoomHandler, bool> gripMasterRoomResets = new Dictionary<RoomHandler, bool>();
            internal OwnedGripMasterBanish ownedGripMasterBanish;
            internal uint nextGripMasterBanish;
            internal OwnedGripMasterBanish advancingGripMasterRespawn;
            internal RoomHandler resettingGripMasterRoom;
            internal bool unconditionalGripMasterRoomReset;
        }

        private readonly GripMasterBanishTailState gripMasterBanishTailState = new GripMasterBanishTailState();

        private void InstallGripMasterBanishHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(GripMasterBehavior), "AnimationEventTriggered"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterHitPrefix")));
            harmony.Patch(AccessTools.Method(typeof(GripMasterBehavior), "ContinuousUpdate"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterPendingPrefix")));
            harmony.Patch(typeof(GripMasterController).GetMethod("Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterControllerUpdatePrefix")));
            MethodInfo respawn = AccessTools.Method(typeof(PlayerController), "HandleResetAndRespawn_CR");
            harmony.Patch(respawn, postfix: new HarmonyMethod(hooks.GetMethod("GripMasterRespawnPostfix")));
            harmony.Patch(AccessTools.EnumeratorMoveNext(respawn),
                transpiler: new HarmonyMethod(hooks.GetMethod("GripMasterRespawnTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterRoomResetPrefix")),
                postfix: new HarmonyMethod(hooks.GetMethod("GripMasterRoomResetPostfix")));
            harmony.Patch(typeof(AIAnimator).GetMethod("Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterAnimationUpdatePrefix")));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
                prefix: new HarmonyMethod(hooks.GetMethod("GripMasterProjectileClearPrefix")));
        }

        public static bool GripMasterHitPrefix(GripMasterBehavior __instance,
            tk2dSpriteAnimationClip clip, int frameNo, AIActor ___m_aiActor,
            GripMasterController ___m_gripMasterController, Vector2 ___m_targetPosition,
            ref bool ___m_hasHit, ref GripMasterBehavior.State ___m_state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || !plugin.sessionStarted
                || ___m_hasHit || ___m_state != GripMasterBehavior.State.Grab
                || clip.GetFrame(frameNo).eventInfo != "hit") return true;
            foreach (KeyValuePair<int, SpeculativeRigidbody> target in plugin.remoteTargetBodies)
            {
                if (target.Value != ___m_aiActor.TargetRigidbody) continue;
                Peer owner;
                if (!plugin.remotePlayers.TryGetValue(target.Key, out owner)) return true;
                foreach (RemoteGripMasterBanish active in plugin.gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                    if (active.Message.Slot == target.Key) return true;
                int enemy = -1;
                foreach (KeyValuePair<int, EnemyState> tracked in plugin.enemyStates)
                    if (tracked.Value.actor == ___m_aiActor) { enemy = tracked.Key; break; }
                if (enemy < 0) return true;
                ___m_aiActor.sprite.HeightOffGround = 0f;
                ___m_hasHit = true;
                if (___m_gripMasterController != null) ___m_gripMasterController.OnAttack();
                __instance.ForceBlank();
                ___m_aiActor.MoveToSafeSpot(0.5f);
                RoomHandler origin = ___m_aiActor.ParentRoom;
                int room = NetworkRoomKey(origin.area.basePosition);
                GripMasterBanishEvent offer = new GripMasterBanishEvent(GripMasterBanishKind.Offer,
                    (byte)target.Key, ++plugin.gripMasterBanishTailState.nextGripMasterBanish, enemy, room, room,
                    ___m_targetPosition.x, ___m_targetPosition.y);
                tk2dSpriteAnimator shadow = ___m_aiActor.ShadowObject == null ? null
                    : ___m_aiActor.ShadowObject.GetComponent<tk2dSpriteAnimator>();
                RemoteGripMasterBanish pending = new RemoteGripMasterBanish {
                    Message = offer, Behavior = __instance, Actor = ___m_aiActor, Peer = owner.handle,
                    Origin = origin, Shadow = shadow, CapturedAt = Time.unscaledTime,
                    SentAt = Time.unscaledTime,
                    SpriteEnabled = ___m_aiActor.spriteAnimator.enabled,
                    ShadowEnabled = shadow != null && shadow.enabled
                };
                ___m_aiActor.spriteAnimator.enabled = false;
                if (shadow != null) shadow.enabled = false;
                plugin.gripMasterBanishTailState.remoteGripMasterBanishes.Add(offer.Attempt, pending);
                plugin.SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, offer), owner.handle);
                return false;
            }
            return true;
        }

        public static bool GripMasterAnimationUpdatePrefix(AIAnimator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                foreach (RemoteGripMasterBanish pending in plugin.gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                    if (pending.Actor != null && pending.Actor.aiAnimator == __instance) return false;
            return true;
        }

        public static bool GripMasterPendingPrefix(GripMasterBehavior __instance,
            ref ContinuousBehaviorResult __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                foreach (RemoteGripMasterBanish pending in plugin.gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                    if (pending.Behavior == __instance)
                    {
                        __result = ContinuousBehaviorResult.Continue;
                        return false;
                    }
            return true;
        }

        public static bool GripMasterControllerUpdatePrefix(GripMasterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                foreach (RemoteGripMasterBanish pending in plugin.gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                    if (pending.Actor == __instance.aiActor) return false;
            return true;
        }

        private void HandleGripMasterBanish(GripMasterBanishEvent message, int senderSlot)
        {
            if (IsClient)
            {
                if (senderSlot != 0 || message.Slot != mySlot) return;
                OwnedGripMasterBanish owned = gripMasterBanishTailState.ownedGripMasterBanish;
                if (message.Kind == GripMasterBanishKind.Offer)
                {
                    if (owned != null && message.Attempt <= owned.Message.Attempt)
                    {
                        if (message.Attempt == owned.Message.Attempt && owned.Reply != null)
                            SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, owned.Reply), manualPeer);
                        return;
                    }
                    PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                    RoomHandler origin = player != null ? player.CurrentRoom : null;
                    bool accepted = (owned == null || owned.Finished)
                        && player != null && origin != null && player.specRigidbody != null
                        && NetworkRoomKey(origin.area.basePosition) == message.Origin
                        && player.CanBeGrabbed && Vector2.Distance(player.specRigidbody.GetUnitCenter(ColliderType.Ground),
                            new Vector2(message.HitX, message.HitY)) < 1f;
                    GripMasterBanishEvent reply = message.WithKind(accepted
                        ? GripMasterBanishKind.Accepted : GripMasterBanishKind.Rejected);
                    if (owned == null || owned.Finished)
                    {
                        float now = Time.unscaledTime;
                        gripMasterBanishTailState.ownedGripMasterBanish = new OwnedGripMasterBanish { Message = message,
                            Reply = reply, Player = player, Origin = origin,
                            Finished = !accepted, CapturedAt = now, SentAt = now };
                        if (accepted) player.SetInputOverride(OwnedGripMasterBanish.InputKey);
                    }
                    SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, reply), manualPeer);
                    return;
                }
                if (owned == null || message.Attempt != owned.Message.Attempt) return;
                if (message.Kind == GripMasterBanishKind.Commit)
                {
                    if (owned.Finished && !owned.Started) return;
                    if (owned.Started)
                    {
                        if (owned.Reply != null)
                            SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, owned.Reply), manualPeer);
                        return;
                    }
                    RoomHandler destination = GameManager.Instance.Dungeon.data.rooms.Find(
                        room => NetworkRoomKey(room.area.basePosition) == message.Destination);
                    if (destination == null)
                    {
                        ReleaseOwnedGripMasterBanish(owned);
                        gripMasterBanishTailState.ownedGripMasterBanish = null;
                        return;
                    }
                    owned.Message = message;
                    owned.Destination = destination;
                    owned.Started = true;
                    owned.Reply = null;
                    owned.Camera = GameManager.Instance.MainCameraController;
                    owned.CameraManual = owned.Camera.ManualControl;
                    owned.CameraPosition = owned.ControlledPosition = owned.Camera.OverridePosition;
                    GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_HIT_WITH_THE_GRIPPY, 1f);
                    owned.Player.RespawnInPreviousRoom(false, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER,
                        true, destination);
                    owned.Player.specRigidbody.Velocity = Vector2.zero;
                    owned.Player.knockbackDoer.TriggerTemporaryKnockbackInvulnerability(1f);
                }
                else if (message.Kind == GripMasterBanishKind.Closed || message.Kind == GripMasterBanishKind.Cancel)
                {
                    ReleaseOwnedGripMasterBanish(owned);
                    owned.Reply = null;
                }
                return;
            }
            if (!hosting || senderSlot != message.Slot) return;
            RemoteGripMasterBanish pending;
            if (!gripMasterBanishTailState.remoteGripMasterBanishes.TryGetValue(message.Attempt, out pending))
            {
                GripMasterBanishEvent closed;
                if (gripMasterBanishTailState.closedGripMasterBanishes.TryGetValue(message.Slot, out closed)
                    && closed.Attempt == message.Attempt)
                    SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, closed), remotePlayers[senderSlot].handle);
                return;
            }
            if (pending.Message.Slot != senderSlot) return;
            if (message.Kind == GripMasterBanishKind.Rejected && pending.Message.Kind == GripMasterBanishKind.Offer)
            {
                ReleaseGripMasterBanish(pending);
                gripMasterBanishTailState.remoteGripMasterBanishes.Remove(message.Attempt);
                GripMasterBanishEvent closed = pending.Message.WithKind(GripMasterBanishKind.Closed);
                gripMasterBanishTailState.closedGripMasterBanishes[closed.Slot] = closed;
                SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, closed), pending.Peer);
            }
            else if (message.Kind == GripMasterBanishKind.Accepted && pending.Message.Kind == GripMasterBanishKind.Offer)
            {
                int roomsBack = pending.Behavior.RoomsToSendBackward;
                GripMasterController gripCtrl = pending.Actor != null
                    ? pending.Actor.GetComponent<GripMasterController>() : null;
                if (gripCtrl != null && gripCtrl.Grip_OverrideRoomsToSendBackward > 0)
                    roomsBack = gripCtrl.Grip_OverrideRoomsToSendBackward;
                if (roomsBack < 1) roomsBack = 1;
                List<RoomHandler> route = new List<RoomHandler> { pending.Origin };
                while (route.Count - 1 < roomsBack)
                {
                    RoomHandler current = route[route.Count - 1];
                    List<RoomHandler> previous = current.connectedRooms.FindAll(room => room.hasEverBeenVisited
                        && room.distanceFromEntrance < current.distanceFromEntrance && !route.Contains(room)
                        && (!room.area.IsProceduralRoom || room.area.proceduralCells == null));
                    if (previous.Count == 0) break;
                    route.Add(BraveUtility.RandomElement(previous));
                }
                RoomHandler destination = route.Count > 1 ? route[route.Count - 1]
                    : (RoomHandler)GripMasterPreviousRoom.Invoke(GameManager.Instance.PrimaryPlayer,
                        new object[] { pending.Origin });
                if (destination == null)
                {
                    ReleaseGripMasterBanish(pending);
                    gripMasterBanishTailState.remoteGripMasterBanishes.Remove(message.Attempt);
                    GripMasterBanishEvent cancel = pending.Message.WithKind(GripMasterBanishKind.Cancel);
                    gripMasterBanishTailState.closedGripMasterBanishes[cancel.Slot] = cancel;
                    SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, cancel), pending.Peer);
                    return;
                }
                if (pending.Origin != GameManager.Instance.Dungeon.data.Entrance)
                    gripMasterBanishTailState.gripMasterRoomResets[pending.Origin] = false;
                for (int index = 1; index < route.Count - 1; index++) gripMasterBanishTailState.gripMasterRoomResets[route[index]] = true;
                GripMasterBanishEvent offer = pending.Message;
                pending.Message = new GripMasterBanishEvent(GripMasterBanishKind.Commit, offer.Slot,
                    offer.Attempt, offer.Enemy, offer.Origin, NetworkRoomKey(destination.area.basePosition),
                    offer.HitX, offer.HitY);
                pending.SentAt = float.NegativeInfinity;
                pending.Animation = (IEnumerator)GripMasterForceAnimation.Invoke(pending.Behavior, new object[] { null });
            }
            else if (message.Kind == GripMasterBanishKind.Applied && pending.Message.Kind == GripMasterBanishKind.Commit)
            {
                GripMasterSentBack.SetValue(pending.Behavior, true);
                pending.Message = pending.Message.WithKind(GripMasterBanishKind.Applied);
            }
        }

        private void TickGripMasterBanish()
        {
            if (!sessionStarted) return;
            if (IsClient)
            {
                OwnedGripMasterBanish owned = gripMasterBanishTailState.ownedGripMasterBanish;
                if (owned != null)
                {
                    if (!owned.Started && !owned.Finished)
                    {
                        float offerTimeout = PeerTimeout > 6f ? PeerTimeout : 6f;
                        if (Time.unscaledTime - owned.CapturedAt >= offerTimeout)
                        {
                            ReleaseOwnedGripMasterBanish(owned);
                            gripMasterBanishTailState.ownedGripMasterBanish = null;
                            return;
                        }
                    }
                    if (owned.Reply != null && Time.unscaledTime - owned.SentAt >= 0.25f)
                    {
                        SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, owned.Reply), manualPeer);
                        owned.SentAt = Time.unscaledTime;
                    }
                }
                return;
            }
            List<RoomHandler> completedOrigins = null;
            if (gripMasterBanishTailState.remoteGripMasterBanishes.Count > 0)
                foreach (RemoteGripMasterBanish pending in new List<RemoteGripMasterBanish>(gripMasterBanishTailState.remoteGripMasterBanishes.Values))
                {
                    float commitTimeout = PeerTimeout > 12f ? PeerTimeout : 12f;
                    if (pending.Actor == null || !peers.ContainsKey(pending.Peer)
                        || (pending.Message.Kind == GripMasterBanishKind.Offer
                            && Time.unscaledTime - pending.CapturedAt >= PeerTimeout)
                        || (pending.Message.Kind == GripMasterBanishKind.Commit
                            && Time.unscaledTime - pending.CapturedAt >= commitTimeout))
                    {
                        SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision,
                            pending.Message.WithKind(GripMasterBanishKind.Cancel)), pending.Peer);
                        gripMasterBanishTailState.closedGripMasterBanishes[pending.Message.Slot] = pending.Message.WithKind(GripMasterBanishKind.Cancel);
                        ReleaseGripMasterBanish(pending);
                        gripMasterBanishTailState.remoteGripMasterBanishes.Remove(pending.Message.Attempt);
                        continue;
                    }
                    if (pending.Animation != null && (pending.Elapsed < 3.9f
                        || pending.Message.Kind == GripMasterBanishKind.Applied))
                    {
                        if (!pending.Animation.MoveNext())
                        {
                            GripMasterBanishEvent closed = pending.Message.WithKind(GripMasterBanishKind.Closed);
                            gripMasterBanishTailState.closedGripMasterBanishes[closed.Slot] = closed;
                            SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, closed), pending.Peer);
                            gripMasterBanishTailState.remoteGripMasterBanishes.Remove(closed.Attempt);
                            if (completedOrigins == null) completedOrigins = new List<RoomHandler>();
                            completedOrigins.Add(pending.Origin);
                            continue;
                        }
                        pending.Elapsed += GameManager.INVARIANT_DELTA_TIME;
                    }
                }
            if (gripMasterBanishTailState.gripMasterRoomResets.Count > 0)
                foreach (KeyValuePair<RoomHandler, bool> reset in new List<KeyValuePair<RoomHandler, bool>>(gripMasterBanishTailState.gripMasterRoomResets))
                {
                    if (!gripMasterBanishTailState.gripMasterRoomResets.ContainsKey(reset.Key)) continue;
                    gripMasterBanishTailState.gripMasterRoomResets.Remove(reset.Key);
                    if (!reset.Value && !reset.Key.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                        && reset.Key.EverHadEnemies) continue;
                    gripMasterBanishTailState.resettingGripMasterRoom = reset.Key;
                    gripMasterBanishTailState.unconditionalGripMasterRoomReset = reset.Value;
                    try { reset.Key.ResetPredefinedRoomLikeDarkSouls(); }
                    finally { gripMasterBanishTailState.resettingGripMasterRoom = null; }
                }
            // The owner runs the native respawn, but only the host clears projectiles after the reset check.
            if (completedOrigins != null)
                foreach (RoomHandler origin in completedOrigins)
                {
                    var projectiles = EscapeWorldProjectiles(origin, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER);
                    for (int i = projectiles.Count - 1; i >= 0; i--)
                        if (projectiles[i] != null) projectiles[i].DieInAir();
                }
            foreach (RemoteGripMasterBanish pending in gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                if (pending.Message.Kind != GripMasterBanishKind.Applied && Time.unscaledTime - pending.SentAt >= 0.25f)
                {
                    SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, pending.Message), pending.Peer);
                    pending.SentAt = Time.unscaledTime;
                }
        }

        private void ReleaseGripMasterBanish(RemoteGripMasterBanish pending)
        {
            if (pending.Actor == null) return;
            pending.Actor.spriteAnimator.enabled = pending.SpriteEnabled;
            if (pending.Shadow != null) pending.Shadow.enabled = pending.ShadowEnabled;
            GripMasterState.SetValue(pending.Behavior, GripMasterBehavior.State.Miss);
            pending.Actor.aiAnimator.PlayUntilFinished(pending.Behavior.MissAnim);
        }

        private void ReleaseOwnedGripMasterBanish(OwnedGripMasterBanish owned)
        {
            if (owned == null || owned.Finished) return;
            owned.Finish();
            if (owned.Routine != null)
            {
                if (owned.Player != null)
                {
                    owned.Player.StopCoroutine(owned.Routine);
                    owned.Player.ToggleGunRenderers(true, "death");
                    owned.Player.ToggleHandRenderers(true, "death");
                    owned.Player.ToggleRenderer(true, "gripmaster");
                }
                if (GameManager.HasInstance && GameManager.Instance != null)
                {
                    GameManager.Instance.ForceUnpause();
                    GameManager.Instance.PreventPausing = false;
                }
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.LerpToLetterbox(0.5f, 0f);
                    Pixelator.Instance.FadeToBlack(1f, true);
                }
            }
        }

        public static void GripMasterRespawnPostfix(PlayerController __instance,
            PlayerController.EscapeSealedRoomStyle __3, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            OwnedGripMasterBanish owned = plugin == null ? null : plugin.gripMasterBanishTailState.ownedGripMasterBanish;
            if (owned != null && owned.Started && !owned.Finished && owned.Routine == null && owned.Player == __instance
                && __3 == PlayerController.EscapeSealedRoomStyle.GRIP_MASTER)
                __result = owned.Routine = plugin.ObserveGripMasterRespawn(owned, __result);
        }

        private IEnumerator ObserveGripMasterRespawn(OwnedGripMasterBanish owned, IEnumerator native)
        {
            while (true)
            {
                if (owned.Finished) yield break;
                Vector3 previousPosition = owned.Camera.OverridePosition;
                OwnedGripMasterBanish advancing = gripMasterBanishTailState.advancingGripMasterRespawn;
                bool continued;
                gripMasterBanishTailState.advancingGripMasterRespawn = owned;
                try { continued = native.MoveNext(); }
                finally { gripMasterBanishTailState.advancingGripMasterRespawn = advancing; }
                if (owned.Camera.OverridePosition != previousPosition) owned.ControlledPosition = owned.Camera.OverridePosition;
                if (!continued) break;
                yield return native.Current;
            }
            owned.Finish();
            if (owned.Origin != null && owned.Origin != owned.Player.CurrentRoom && owned.Origin.IsSealed)
            {
                bool wasApplying = networkRoomLedger.BeginApply();
                try { owned.Origin.UnsealRoom(); }
                finally { networkRoomLedger.RestoreApply(wasApplying); }
            }
            if (gripMasterBanishTailState.ownedGripMasterBanish != owned || !sessionStarted) yield break;
            owned.Reply = owned.Message.WithKind(GripMasterBanishKind.Applied);
            owned.SentAt = Time.unscaledTime;
            SendWorldPacket(GripMasterBanishWire.Build(ProtocolRevision, owned.Reply), manualPeer);
        }

        public static IEnumerable<CodeInstruction> GripMasterRespawnTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo native = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            MethodInfo owned = typeof(EtgMultiplayerPlugin).GetMethod("GripMasterRespawnGameType");
            MethodInfo input = AccessTools.PropertySetter(typeof(PlayerController), "CurrentInputState");
            MethodInfo setInput = typeof(EtgMultiplayerPlugin).GetMethod("GripMasterRespawnInput");
            foreach (CodeInstruction instruction in instructions)
            {
                if (Equals(instruction.operand, native))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = owned;
                }
                else if (Equals(instruction.operand, input))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = setInput;
                }
                yield return instruction;
            }
        }

        public static void GripMasterRespawnInput(PlayerController player, PlayerInputState state)
        {
            OwnedGripMasterBanish owned = Instance == null ? null : Instance.gripMasterBanishTailState.advancingGripMasterRespawn;
            if (owned == null || owned.Player != player) player.CurrentInputState = state;
        }

        public static GameManager.GameType GripMasterRespawnGameType(GameManager manager)
        {
            return Instance != null && Instance.gripMasterBanishTailState.advancingGripMasterRespawn != null
                ? GameManager.GameType.SINGLE_PLAYER : manager.CurrentGameType;
        }

        internal bool IsRoomOccupiedForReset(RoomHandler room, bool includeDependencies)
        {
            if (room == null) return false;
            if (EscapeRoomOccupied(room, includeDependencies)) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom == room
                && IsLivingLocalRoomOccupant(gm.PrimaryPlayer)) return true;
            foreach (Peer player in remotePlayers.Values)
                if (ResolveRemoteRoom(player) == room) return true;
            foreach (RemoteGripMasterBanish pending in gripMasterBanishTailState.remoteGripMasterBanishes.Values)
                if (pending.Origin == room) return true;
            if (includeDependencies && room.DarkSoulsRoomResetDependencies != null)
            {
                for (int i = 0; i < room.DarkSoulsRoomResetDependencies.Count; i++)
                {
                    RoomHandler dep = room.DarkSoulsRoomResetDependencies[i];
                    if (dep != null && dep != room && IsRoomOccupiedForReset(dep, true)) return true;
                }
            }
            return false;
        }

        internal void DeferGripMasterRoomReset(RoomHandler room, bool unconditional)
        {
            if (room == null) return;
            bool existing;
            if (gripMasterBanishTailState.gripMasterRoomResets.TryGetValue(room, out existing) && existing) return;
            gripMasterBanishTailState.gripMasterRoomResets[room] = unconditional;
        }

        public static bool GripMasterRoomResetPrefix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return plugin.gripMasterBanishTailState.advancingGripMasterRespawn == null;
            if (plugin.gunSoulReset != null && plugin.gunSoulReset.running) return true;
            bool occupied = plugin.IsRoomOccupiedForReset(__instance, true);
            if (!occupied)
            {
                plugin.gripMasterBanishTailState.gripMasterRoomResets.Remove(__instance);
                return true;
            }
            bool unconditional = plugin.gripMasterBanishTailState.resettingGripMasterRoom != null
                && (__instance != plugin.gripMasterBanishTailState.resettingGripMasterRoom || plugin.gripMasterBanishTailState.unconditionalGripMasterRoomReset);
            plugin.DeferGripMasterRoomReset(__instance, unconditional);
            return false;
        }

        public static void GripMasterRoomResetPostfix(RoomHandler __instance, bool __runOriginal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || plugin == null || !plugin.hosting || plugin.IsClient
                || !plugin.sessionStarted || __instance == null) return;
            plugin.admittedCombatRooms.Remove(__instance);
            plugin.SetRemoteEntryDoorSealed(__instance, false);
            plugin.PublishNetworkRoom(__instance);
        }

        public static bool GripMasterProjectileClearPrefix(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gripMasterBanishTailState.advancingGripMasterRespawn == null) return true;
            RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                __instance.transform.position.XY().ToIntVector2(VectorConversions.Floor));
            return room == plugin.gripMasterBanishTailState.advancingGripMasterRespawn.Origin || room == plugin.gripMasterBanishTailState.advancingGripMasterRespawn.Destination;
        }

        private void ClearGripMasterBanish()
        {
            foreach (RemoteGripMasterBanish pending in gripMasterBanishTailState.remoteGripMasterBanishes.Values) ReleaseGripMasterBanish(pending);
            gripMasterBanishTailState.remoteGripMasterBanishes.Clear();
            gripMasterBanishTailState.closedGripMasterBanishes.Clear();
            gripMasterBanishTailState.gripMasterRoomResets.Clear();
            OwnedGripMasterBanish owned = gripMasterBanishTailState.ownedGripMasterBanish;
            gripMasterBanishTailState.ownedGripMasterBanish = null;
            if (owned != null)
            {
                try { ReleaseOwnedGripMasterBanish(owned); }
                catch (Exception e) { LogBoth("GripMaster clear failed: " + e.Message); }
            }
            gripMasterBanishTailState.nextGripMasterBanish = 0;
        }
    }
}
