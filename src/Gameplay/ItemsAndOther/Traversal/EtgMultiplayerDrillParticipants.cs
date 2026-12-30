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
        private sealed class DrillParticipant
        {
            public Guid Identity;
            public Vector2 OriginalPosition;
            public Vector2 Position;
            public DrillParticipantState State;
            public bool ReturnPending;
        }

        private readonly DrillRequestCore drillRequest = new DrillRequestCore();

        public static bool DrillChestInteractPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            foreach (PendingActiveItemRequest pending in plugin.activeEffectsState.activeItemPending)
                if (pending.profile == ActiveProfileDrill && pending.point == (Vector2)__instance.transform.position)
                    return false;
            foreach (DrillTransitionContext context in plugin.drillClientRooms.Values)
                if (context.Chest == __instance && !context.Completed) return false;
            return true;
        }

        public static void DrillCanBeUsedPostfix(PlayerController user, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result || plugin == null || !plugin.sessionStarted) return;
            Chest target = user.CurrentRoom.GetNearestInteractable(user.CenterPosition, 1f, user) as Chest;
            if (target == null || target.IsMimic) return;
            IEnumerable<DrillTransitionContext> contexts = plugin.IsClient
                ? (IEnumerable<DrillTransitionContext>)plugin.drillClientRooms.Values : plugin.drillHostRooms.Values;
            foreach (DrillTransitionContext context in contexts)
                if (context.Source == user.CurrentRoom && !context.Completed) { __result = false; return; }
        }

        public static bool DrillDoEffectPrefix(PaydayDrillItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            Chest chest = user.CurrentRoom.GetNearestInteractable(user.CenterPosition, 1f, user) as Chest;
            if (chest == null || chest.IsMimic) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileDrill, chest.transform.position);
            return false;
        }

        private void StartRequestedDrill(PaydayDrillItem template, Chest chest)
        {
            PaydayDrillItem item = UnityEngine.Object.Instantiate(template);
            item.enabled = false;
            if (item.specRigidbody != null) item.specRigidbody.enabled = false;
            foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            item.gameObject.SetActive(true);
            chest.ForceKillFuse();
            chest.PreventFuse = true;
            AccessTools.Field(typeof(PaydayDrillItem), "m_inEffect").SetValue(item, true);
            RoomHandler room = chest.transform.position.GetAbsoluteRoom();
            MethodInfo transition = AccessTools.Method(typeof(PaydayDrillItem),
                room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD
                    ? "HandleSeamlessTransitionToCombatRoom" : "HandleTransitionToFallbackCombatRoom");
            drillRequest.BeginRemoteInvoke(item);
            IEnumerator routine;
            try { routine = (IEnumerator)transition.Invoke(item, new object[] { room, chest }); }
            finally { drillRequest.EndRemoteInvoke(); }
            GameManager.Instance.Dungeon.StartCoroutine(routine);
            drillRequest.ClearRequestChest();
        }

        public static IEnumerable<CodeInstruction> DrillParticipantTranspiler(IEnumerable<CodeInstruction> original)
        {
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodInfo method = copy.operand as MethodInfo;
                string replacement = null;
                if (method != null)
                {
                    if (method.DeclaringType == typeof(GameManager))
                    {
                        if (method.Name == "get_AllPlayers") replacement = "DrillRepresentativePlayers";
                        if (method.Name == "get_BestActivePlayer") replacement = "DrillRepresentativePlayer";
                        if (method.Name == "get_CurrentGameType") replacement = "DrillTransitionGameType";
                    }
                    if (method.DeclaringType == typeof(PlayerController))
                    {
                        if (method.Name == "WarpToPoint") replacement = "DrillWarpParticipants";
                        if (method.Name == "WarpFollowersToPlayer") replacement = "DrillWarpFollowers";
                        if (method.Name == "WarpCompanionsToPlayer") replacement = "DrillWarpCompanions";
                        if (method.Name == "SetInputOverride") replacement = "DrillSetInputOverride";
                        if (method.Name == "ClearInputOverride") replacement = "DrillClearInputOverride";
                    }
                    if (method.DeclaringType == typeof(Vector2) && method.Name == "Distance") replacement = "DrillParticipantsDistance";
                    if (method.DeclaringType == typeof(Pixelator) && method.Name == "FadeToColor") replacement = "DrillFadeToColor";
                    if (method.DeclaringType == typeof(CameraController) && method.Name == "SetManualControl") replacement = "DrillSetManualControl";
                    if (method.DeclaringType == typeof(AkSoundEngine) && method.Name == "PostEvent"
                        && method.GetParameters().Length == 2) replacement = "DrillPostAudio";
                    if (method.DeclaringType == typeof(MonoBehaviour) && method.Name == "StartCoroutine"
                        && method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType == typeof(IEnumerator))
                        replacement = "DrillStartCoroutine";
                }
                FieldInfo field = copy.operand as FieldInfo;
                if (copy.opcode == OpCodes.Stfld && field != null && field.DeclaringType == typeof(CameraController)
                    && field.Name == "OverridePosition") replacement = "DrillSetCameraPosition";
                if (replacement != null)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return copy;
            }
        }

        public static PlayerController DrillRepresentativePlayer(GameManager manager)
        {
            return Instance.activeDrillTransition == null ? manager.BestActivePlayer : manager.PrimaryPlayer;
        }

        public static PlayerController[] DrillRepresentativePlayers(GameManager manager)
        {
            return Instance.activeDrillTransition == null ? manager.AllPlayers : new PlayerController[] { manager.PrimaryPlayer };
        }

        public static GameManager.GameType DrillTransitionGameType(GameManager manager)
        {
            return Instance.activeDrillTransition == null ? manager.CurrentGameType : GameManager.GameType.SINGLE_PLAYER;
        }

        public static void DrillWarpParticipants(PlayerController player, Vector2 position, bool poof, bool followers)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context = plugin.activeDrillTransition;
            if (context == null) { player.WarpToPoint(position, poof, followers); return; }
            DrillRoomOperation operation = context.ParticipantsInTarget
                ? DrillRoomOperation.ParticipantReturn : DrillRoomOperation.ParticipantEnter;
            plugin.PublishDrillRoomEvent(DrillRoomOperation.ChestState, context);
            plugin.PublishDrillParticipants(operation, context);
            context.ParticipantsInTarget = !context.ParticipantsInTarget;
        }

        private void PublishDrillParticipants(DrillRoomOperation operation, DrillTransitionContext context)
        {
            foreach (KeyValuePair<int, DrillParticipant> pair in context.Participants)
            {
                DrillParticipant member = pair.Value;
                bool connected = CoopSlotConnected(pair.Key) && ParticipantForSlot(pair.Key) == member.Identity;
                if (operation == DrillRoomOperation.ParticipantEnter)
                {
                    if (!connected || IsCoopDown(pair.Key)) continue;
                }
                else if (operation == DrillRoomOperation.ParticipantFade && !context.ParticipantsInTarget)
                {
                    if (!connected || IsCoopDown(pair.Key)) continue;
                }
                else if ((member.State & DrillParticipantState.Entered) == 0)
                {
                    continue;
                }
                Vector2 position = member.Position;
                if (operation == DrillRoomOperation.ParticipantEnter)
                {
                    position = context.Operation == DrillRoomOperation.Duplicate
                        ? context.Target.area.basePosition.ToVector2() + member.OriginalPosition - context.Source.area.basePosition.ToVector2()
                        : context.Target.Epicenter.ToVector2() + new Vector2(0f, -3f);
                    member.State |= DrillParticipantState.InTarget | DrillParticipantState.Entered;
                }
                if (operation == DrillRoomOperation.ParticipantReturn)
                {
                    position = member.OriginalPosition;
                    member.State &= ~DrillParticipantState.InTarget;
                    member.ReturnPending = !connected;
                }
                if (operation == DrillRoomOperation.ParticipantShrink) member.State |= DrillParticipantState.Shrink;
                if (operation == DrillRoomOperation.ParticipantRelease) member.State &= ~DrillParticipantState.Shrink;
                if (operation == DrillRoomOperation.ParticipantCameraHold) member.State |= DrillParticipantState.CameraHeld;
                if (operation == DrillRoomOperation.ParticipantCameraRelease) member.State &= ~DrillParticipantState.CameraHeld;
                member.Position = position;
                if (!connected) continue;
                PublishDrillRoomEvent(operation, context, (byte)pair.Key, member.Identity, position);
                ApplyDrillParticipant(new DrillRoomEvent {
                    Operation = operation, Slot = (byte)pair.Key, Participant = member.Identity,
                    PlayerX = position.x, PlayerY = position.y
                }, context);
            }
        }

        private void CaptureDrillParticipantPosition(Peer peer)
        {
            Peer remote;
            if (!remotePlayers.TryGetValue(peer.assignedSlot, out remote) || !remote.hasPos) return;
            Vector3 position = remote.netPos;
            RoomHandler room = position.GetAbsoluteRoom();
            foreach (DrillTransitionContext context in drillRoomStates)
            {
                DrillParticipant member;
                if (!context.Participants.TryGetValue(peer.assignedSlot, out member) || member.Identity != peer.participantId
                    || (member.State & DrillParticipantState.Entered) == 0) continue;
                if ((member.State & DrillParticipantState.InTarget) != 0)
                {
                    if (room == context.Target) member.Position = remote.netPos;
                }
                else member.ReturnPending = room == context.Target;
            }
        }

        private void ApplyDrillParticipant(DrillRoomEvent value, DrillTransitionContext context)
        {
            if (value.Slot != (IsClient ? mySlot : 0) || value.Participant != participantId) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            CameraController camera = gm != null ? gm.MainCameraController : null;
            bool restoring = value.Operation == DrillRoomOperation.ParticipantRestore;
            bool entering = value.Operation == DrillRoomOperation.ParticipantEnter;
            bool returning = value.Operation == DrillRoomOperation.ParticipantReturn;
            if (entering || returning || restoring)
            {
                if (entering && localDowned) return;
                bool participating = entering || restoring && (value.ParticipantState & DrillParticipantState.InTarget) != 0;
                // Host-local events omit chest flags; the native transition owns its stop.
                bool drilling = IsClient ? participating && (value.ChestFlags & DrillChestFlags.Locked) != 0
                    : entering && context.RemoteRequested;
                if (!drilling) StopClientDrillLoop(context, gm);
                else if (!context.ClientLoopPlaying && gm != null && gm.gameObject != null)
                {
                    GameObject emitter = gm.gameObject;
                    if (entering) AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_start_01", emitter);
                    uint playingId = AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_loop_01", emitter);
                    if (IsClient && playingId != 0)
                    {
                        context.ClientLoopPlayingId = playingId;
                        context.ClientLoopEmitter = emitter;
                        context.ClientLoopPlaying = true;
                    }
                }
                if (returning && IsClient && context.Operation == DrillRoomOperation.Duplicate && gm != null)
                    AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_end_01", gm.gameObject);
                if (player != null)
                {
                    player.WarpToPoint(new Vector2(value.PlayerX, value.PlayerY));
                    if (restoring)
                    {
                        player.WarpFollowersToPlayer();
                        player.WarpCompanionsToPlayer();
                    }
                }
                context.LocalParticipating = participating;
                if (!returning) context.LocalEntered = true;
            }
            if (value.Operation == DrillRoomOperation.ParticipantFollowers && player != null)
            {
                player.WarpFollowersToPlayer();
                player.WarpCompanionsToPlayer();
            }
            if (value.Operation == DrillRoomOperation.ParticipantShrink
                || restoring && (value.ParticipantState & DrillParticipantState.Shrink) != 0)
            {
                context.LocalShrink = true;
                if (player != null) player.SetInputOverride("shrinkage");
            }
            if (value.Operation == DrillRoomOperation.ParticipantRelease
                || restoring && (value.ParticipantState & DrillParticipantState.Shrink) == 0 && context.LocalShrink)
            {
                context.LocalShrink = false;
                if (player != null) player.ClearInputOverride("shrinkage");
            }
            if (value.Operation == DrillRoomOperation.ParticipantCameraHold
                || restoring && (value.ParticipantState & DrillParticipantState.CameraHeld) != 0)
            {
                context.LocalCameraHeld = true;
                if (camera != null)
                {
                    camera.SetManualControl(true);
                    if (player != null) camera.OverridePosition = player.CenterPosition;
                }
            }
            if (value.Operation == DrillRoomOperation.ParticipantCameraRelease
                || restoring && (value.ParticipantState & DrillParticipantState.CameraHeld) == 0 && context.LocalCameraHeld)
            {
                context.LocalCameraHeld = false;
                if (camera != null) camera.SetManualControl(false, false);
            }
            if (value.Operation == DrillRoomOperation.ParticipantFade
                && Pixelator.HasInstance && Pixelator.Instance != null)
                Pixelator.Instance.FadeToColor(0.25f, Color.white, true, 0.125f);
        }

        public static float DrillParticipantsDistance(Vector2 first, Vector2 second)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context = plugin.activeDrillTransition;
            if (context == null) return Vector2.Distance(first, second);
            if (context.Chest == null || context.Chest.specRigidbody == null) return 0f;
            float maximum = 0f;
            foreach (KeyValuePair<int, DrillParticipant> pair in context.Participants)
            {
                if (!plugin.CoopSlotConnected(pair.Key) || plugin.IsCoopDown(pair.Key)
                    || plugin.ParticipantForSlot(pair.Key) != pair.Value.Identity) continue;
                if (context.ParticipantsInTarget)
                {
                    if ((pair.Value.State & DrillParticipantState.InTarget) == 0) continue;
                    Peer remote;
                    if (pair.Key != 0 && context.Target != null && plugin.remotePlayers.TryGetValue(pair.Key, out remote))
                    {
                        RoomHandler liveRoom = plugin.ResolveRemoteRoom(remote);
                        if (liveRoom != null && liveRoom != context.Target) continue;
                    }
                }
                Vector2 position;
                if (!plugin.TryCoopPosition(pair.Key, out position)) return float.MaxValue;
                maximum = Mathf.Max(maximum, Vector2.Distance(context.Chest.specRigidbody.UnitCenter, position));
            }
            return maximum;
        }

        public static void DrillWarpFollowers(PlayerController player, bool excludeCompanions)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) player.WarpFollowersToPlayer(excludeCompanions);
            else plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantFollowers, plugin.activeDrillTransition);
        }

        public static void DrillWarpCompanions(PlayerController player, bool roomSealWarp)
        {
            if (Instance.activeDrillTransition == null) player.WarpCompanionsToPlayer(roomSealWarp);
        }

        public static void DrillSetInputOverride(PlayerController player, string reason)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) player.SetInputOverride(reason);
            else plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantShrink, plugin.activeDrillTransition);
        }

        public static void DrillClearInputOverride(PlayerController player, string reason)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) player.ClearInputOverride(reason);
            else plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantRelease, plugin.activeDrillTransition);
        }

        public static void DrillFadeToColor(Pixelator pixelator, float duration, Color color, bool reverse, float hold)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) pixelator.FadeToColor(duration, color, reverse, hold);
            else plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantFade, plugin.activeDrillTransition);
        }

        public static void DrillSetManualControl(CameraController camera, bool manual, bool lerp)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) camera.SetManualControl(manual, lerp);
            else plugin.PublishDrillParticipants(manual ? DrillRoomOperation.ParticipantCameraHold
                : DrillRoomOperation.ParticipantCameraRelease, plugin.activeDrillTransition);
        }

        public static void DrillSetCameraPosition(CameraController camera, Vector3 position)
        {
            if (Instance.activeDrillTransition == null) camera.OverridePosition = position;
        }

        public static uint DrillPostAudio(string name, GameObject target)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin.activeDrillTransition == null || plugin.activeDrillTransition.Participants.ContainsKey(0)
                ? AkSoundEngine.PostEvent(name, target) : 0u;
        }

        public static Coroutine DrillStartCoroutine(MonoBehaviour owner, IEnumerator routine)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context = plugin.activeDrillTransition;
            if (context == null) return owner.StartCoroutine(routine);
            MonoBehaviour host = owner is PaydayDrillItem && context.Dungeon != null
                ? (MonoBehaviour)context.Dungeon : owner;
            Coroutine child = host.StartCoroutine(new DrillTransitionIterator(plugin, context, routine, false));
            context.ChildCoroutines.Add(new KeyValuePair<MonoBehaviour, Coroutine>(host, child));
            return child;
        }
    }
}
