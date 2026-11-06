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
        private struct DrillParticipant
        {
            public Guid Identity;
            public Vector2 OriginalPosition;
        }

        private PaydayDrillItem pendingRemoteDrillItem;
        private Chest pendingDrillRequestChest;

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
            RoomHandler room = chest.GetAbsoluteParentRoom();
            MethodInfo transition = AccessTools.Method(typeof(PaydayDrillItem),
                room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD
                    ? "HandleSeamlessTransitionToCombatRoom" : "HandleTransitionToFallbackCombatRoom");
            pendingRemoteDrillItem = item;
            IEnumerator routine;
            try { routine = (IEnumerator)transition.Invoke(item, new object[] { room, chest }); }
            finally { pendingRemoteDrillItem = null; }
            GameManager.Instance.Dungeon.StartCoroutine(routine);
            pendingDrillRequestChest = null;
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
            plugin.PublishDrillParticipants(operation, context);
            context.ParticipantsInTarget = !context.ParticipantsInTarget;
        }

        private void PublishDrillParticipants(DrillRoomOperation operation, DrillTransitionContext context)
        {
            foreach (KeyValuePair<int, DrillParticipant> pair in context.Participants)
            {
                if (!CoopSlotConnected(pair.Key) || ParticipantForSlot(pair.Key) != pair.Value.Identity) continue;
                Vector2 position = pair.Value.OriginalPosition;
                if (operation == DrillRoomOperation.ParticipantEnter)
                    position = context.Operation == DrillRoomOperation.Duplicate
                        ? context.Target.area.basePosition.ToVector2() + position - context.Source.area.basePosition.ToVector2()
                        : context.Target.Epicenter.ToVector2() + new Vector2(0f, -3f);
                PublishDrillRoomEvent(operation, context, (byte)pair.Key, pair.Value.Identity, position);
                ApplyDrillParticipant(new DrillRoomEvent {
                    Operation = operation, Slot = (byte)pair.Key, Participant = pair.Value.Identity,
                    PlayerX = position.x, PlayerY = position.y
                }, context);
            }
        }

        private void ApplyDrillParticipant(DrillRoomEvent value, DrillTransitionContext context)
        {
            if (value.Slot != (IsClient ? mySlot : 0) || value.Participant != participantId) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (value.Operation == DrillRoomOperation.ParticipantEnter || value.Operation == DrillRoomOperation.ParticipantReturn)
            {
                context.LocalParticipating = value.Operation == DrillRoomOperation.ParticipantEnter;
                if (IsClient) Pixelator.Instance.FadeToColor(0.25f, Color.white, true, 0.125f);
                if (value.Operation == DrillRoomOperation.ParticipantEnter && (IsClient || context.RemoteRequested))
                {
                    AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_start_01", GameManager.Instance.gameObject);
                    AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_loop_01", GameManager.Instance.gameObject);
                }
                if (value.Operation == DrillRoomOperation.ParticipantReturn && IsClient
                    && context.Operation == DrillRoomOperation.Duplicate)
                    AkSoundEngine.PostEvent("Play_OBJ_paydaydrill_end_01", GameManager.Instance.gameObject);
                player.WarpToPoint(new Vector2(value.PlayerX, value.PlayerY));
            }
            if (value.Operation == DrillRoomOperation.ParticipantFollowers)
            {
                player.WarpFollowersToPlayer();
                player.WarpCompanionsToPlayer();
            }
            if (value.Operation == DrillRoomOperation.ParticipantShrink)
            {
                context.LocalShrink = true;
                player.SetInputOverride("shrinkage");
                GameManager.Instance.MainCameraController.SetManualControl(true);
                GameManager.Instance.MainCameraController.OverridePosition = player.CenterPosition;
            }
            if (value.Operation == DrillRoomOperation.ParticipantRelease)
            {
                context.LocalShrink = false;
                player.ClearInputOverride("shrinkage");
                GameManager.Instance.MainCameraController.SetManualControl(false, false);
            }
        }

        public static float DrillParticipantsDistance(Vector2 first, Vector2 second)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context = plugin.activeDrillTransition;
            if (context == null) return Vector2.Distance(first, second);
            float maximum = 0f;
            foreach (KeyValuePair<int, DrillParticipant> pair in context.Participants)
            {
                if (!plugin.CoopSlotConnected(pair.Key) || plugin.IsCoopDown(pair.Key)
                    || plugin.ParticipantForSlot(pair.Key) != pair.Value.Identity) continue;
                Vector2 position;
                if (!plugin.TryCoopPosition(pair.Key, out position)) return float.MaxValue;
                maximum = Mathf.Max(maximum, Vector2.Distance(context.Chest.specRigidbody.UnitCenter, position));
            }
            return maximum;
        }

        public static void DrillWarpFollowers(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin.activeDrillTransition == null) player.WarpFollowersToPlayer();
            else plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantFollowers, plugin.activeDrillTransition);
        }

        public static void DrillWarpCompanions(PlayerController player)
        {
            if (Instance.activeDrillTransition == null) player.WarpCompanionsToPlayer();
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
            if (plugin.activeDrillTransition == null || plugin.activeDrillTransition.Participants.ContainsKey(0))
                pixelator.FadeToColor(duration, color, reverse, hold);
        }

        public static void DrillSetManualControl(CameraController camera, bool manual, bool lerp)
        {
            if (Instance.activeDrillTransition == null) camera.SetManualControl(manual, lerp);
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
    }
}
