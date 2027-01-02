using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Batch 3 #8: Headless/silent boss intro wake-up when a remote client enters a mini-boss
        // (or non-assembly boss) room while the host is physically elsewhere.
        private sealed class BossSilentIntroTailState
        {
            internal readonly HashSet<int> silentActivatedIntros = new HashSet<int>();
            internal readonly Dictionary<RoomHandler, List<GenericIntroDoer>> silentBossRooms =
                new Dictionary<RoomHandler, List<GenericIntroDoer>>();
            internal readonly List<tk2dSpriteAnimator> silentIntroAnimScratch = new List<tk2dSpriteAnimator>(16);
            internal RoomHandler hostAdoptedSilentBossRoom;
        }

        private readonly BossSilentIntroTailState bossSilentIntroTailState = new BossSilentIntroTailState();
        private readonly HashSet<int> hostRemoteBossBars = new HashSet<int>();
        private int headlessIntroDepth;
        private bool bossCombatViewAppliedFuseBomb;
        private bool bossCombatViewSavedFuseBomb;

        private static readonly FieldInfo GenericIntroRoomField =
            AccessTools.Field(typeof(GenericIntroDoer), "m_room");

        private void InstallBossSilentIntroHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ConfigureOnPlacement", new Type[] { typeof(RoomHandler) }),
                transpiler: new HarmonyMethod(hooks, "BossPlacementTranspiler"));
            MethodInfo triggerSeq = AccessTools.Method(typeof(GenericIntroDoer), "TriggerSequence",
                new Type[] { typeof(PlayerController) });
            if (triggerSeq != null)
            {
                HarmonyMethod silentPrefix = new HarmonyMethod(hooks, "RemoteSilentBossIntroPrefix");
                silentPrefix.priority = Priority.Low;
                harmony.Patch(triggerSeq, prefix: silentPrefix);
            }

            foreach (Type camOwner in new Type[] {
                typeof(GenericIntroDoer),
                typeof(HelicopterIntroDoer),
                typeof(MetalGearRatIntroDoer),
                typeof(DraGunController) })
            {
                MethodInfo modifyCam = AccessTools.Method(camOwner, "ModifyCamera", new Type[] { typeof(bool) });
                if (modifyCam != null)
                {
                    harmony.Patch(modifyCam,
                        prefix: new HarmonyMethod(hooks, "RemoteBossModifyCameraPrefix"));
                }
            }

            MethodInfo restrictMotion = AccessTools.Method(typeof(GenericIntroDoer), "RestrictMotion",
                new Type[] { typeof(bool) });
            if (restrictMotion != null)
            {
                harmony.Patch(restrictMotion,
                    prefix: new HarmonyMethod(hooks, "RemoteBossRestrictMotionPrefix"));
            }

            MethodInfo regBar = AccessTools.Method(typeof(GameUIBossHealthController), "RegisterBossHealthHaver",
                new Type[] { typeof(HealthHaver), typeof(string) });
            if (regBar != null)
            {
                harmony.Patch(regBar,
                    prefix: new HarmonyMethod(hooks, "HostOffRoomBossBarPrefix"));
            }
        }

        private static RoomHandler ResolveIntroRoom(GenericIntroDoer intro)
        {
            if (intro == null) return null;
            if (GenericIntroRoomField != null)
            {
                RoomHandler fieldRoom = GenericIntroRoomField.GetValue(intro) as RoomHandler;
                if (fieldRoom != null) return fieldRoom;
            }
            if (intro.aiActor != null && intro.aiActor.ParentRoom != null)
                return intro.aiActor.ParentRoom;
            if (intro.transform != null)
            {
                RoomHandler abs = intro.transform.position.GetAbsoluteRoom();
                if (abs != null) return abs;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                {
                    IntVector2 cell = intro.transform.position.IntXY(VectorConversions.Floor);
                    if (gm.Dungeon.data.CheckInBoundsAndValid(cell))
                        return gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                }
            }
            return null;
        }

        private static IEnumerable<CodeInstruction> BossPlacementTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(instructions,
                AccessTools.PropertyGetter(typeof(GameManager), "BestActivePlayer"),
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossPlacementPlayer"));
        }

        private static PlayerController BossPlacementPlayer(GameManager manager)
        {
            // Placement compares CurrentRoom after registering the boss. A null player here
            // interrupts ConvertToGold before it can destroy the previous Dragun.
            PlayerController player = manager.BestActivePlayer;
            EtgMultiplayerPlugin plugin = Instance;
            if (player == null && plugin != null && plugin.sessionStarted && plugin.hosting && plugin.localDowned)
                return manager.PrimaryPlayer;
            return player;
        }

        private bool IsHostPhysicallyInRoom(RoomHandler room)
        {
            if (room == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
            if (hostPlayer == null || hostPlayer.IsGhost || localDowned) return false;
            if (hostPlayer.CurrentRoom == room) return true;
            return ResolveFootprintRoom(SampleRoomFootprint(hostPlayer), null) == room;
        }

        private bool IsHostInAnyFrameRoom(List<BossFrame> frames)
        {
            if (frames == null || frames.Count == 0) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
            if (hostPlayer == null || hostPlayer.IsGhost || localDowned) return false;
            RoomHandler cur = hostPlayer.CurrentRoom;
            if (cur == null || cur.area == null)
                cur = ResolveFootprintRoom(SampleRoomFootprint(hostPlayer), null);
            if (cur == null || cur.area == null) return false;
            IntVector2 hostBase = cur.area.basePosition;
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i].room == hostBase) return true;
            }
            return false;
        }

        [HarmonyPriority(Priority.Low)]
        public static bool RemoteSilentBossIntroPrefix(GenericIntroDoer __instance, PlayerController enterer)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return true;
            if (__instance == null) return true;
            RoomHandler room = ResolveIntroRoom(__instance);
            if (room == null) return true;
            SpecificIntroDoer phase = __instance.GetComponent<SpecificIntroDoer>();
            if (!(phase is MetalGearRatIntroDoer || phase is AdvancedDraGunIntroDoer
                || phase is MegalichIntroDoer || phase is InfinilichIntroDoer)) phase = null;
            if (phase != null && (__instance.m_isRunning || phase.IsIntroFinished
                || (GameManager.IsBossIntro && __instance.m_camera != null))) return false;
            int introId = __instance.GetInstanceID();
            if (plugin.IsHostPhysicallyInRoom(room))
                return phase == null || !plugin.bossSilentIntroTailState.silentActivatedIntros.Contains(introId);
            if (!plugin.bossSilentIntroTailState.silentActivatedIntros.Add(introId)) return false;
            if (phase is AdvancedDraGunIntroDoer)
                __instance.StartCoroutine(plugin.FinishSilentDragunAfterSwap(__instance, room, enterer, phase));
            else
                plugin.ExecuteSilentGenericIntro(__instance, room, enterer, phase);
            return false;
        }

        private System.Collections.IEnumerator FinishSilentDragunAfterSwap(GenericIntroDoer intro, RoomHandler room,
            PlayerController enterer, SpecificIntroDoer phase)
        {
            yield return null;
            if (!BossAssemblyIntroPrefix(intro))
            {
                bossSilentIntroTailState.silentActivatedIntros.Remove(intro.GetInstanceID());
                yield break;
            }
            ExecuteSilentGenericIntro(intro, room, enterer, phase);
        }

        public static bool RemoteBossModifyCameraPrefix(MonoBehaviour __instance, bool value)
        {
            if (!value) return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return true;
            if (plugin.headlessIntroDepth > 0) return false;
            if (__instance == null) return true;
            RoomHandler room = null;
            GenericIntroDoer intro = __instance as GenericIntroDoer;
            if (intro != null) room = ResolveIntroRoom(intro);
            else
            {
                AIActor actor = __instance.GetComponent<AIActor>();
                if (actor != null) room = actor.ParentRoom;
                if (room == null && __instance.transform != null)
                    room = __instance.transform.position.GetAbsoluteRoom();
            }
            if (room != null && !plugin.IsHostPhysicallyInRoom(room))
                return false;
            return true;
        }

        public static bool RemoteBossRestrictMotionPrefix(GenericIntroDoer __instance, bool value)
        {
            if (!value) return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return true;
            if (plugin.headlessIntroDepth > 0) return false;
            RoomHandler room = ResolveIntroRoom(__instance);
            if (room != null && !plugin.IsHostPhysicallyInRoom(room))
                return false;
            return true;
        }

        public static bool HostOffRoomBossBarPrefix(HealthHaver healthHaver)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return true;
            if (healthHaver == null) return true;
            AIActor actor = healthHaver.aiActor;
            if (actor == null) return true;
            RoomHandler room = actor.ParentRoom;
            if (room == null && actor.transform != null) room = actor.transform.position.GetAbsoluteRoom();
            if (room == null) return true;
            if (plugin.headlessIntroDepth > 0 || !plugin.IsHostPhysicallyInRoom(room))
            {
                plugin.RegisterHostRemoteBossBarForActor(actor);
                return false;
            }
            return true;
        }

        private void RegisterHostRemoteBossBarForActor(AIActor actor)
        {
            if (actor == null) return;
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            {
                if (entry.Value != null && entry.Value.actor == actor)
                {
                    hostRemoteBossBars.Add(entry.Key);
                    return;
                }
            }
        }

        private void ExecuteSilentGenericIntro(GenericIntroDoer intro, RoomHandler room,
            PlayerController enterer, SpecificIntroDoer phase)
        {
            if (intro == null || room == null) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            CameraController cam = gm != null ? gm.MainCameraController : null;
            bool hadCam = cam != null;
            Vector3 savedOverridePos = hadCam ? cam.OverridePosition : Vector3.zero;
            bool savedManual = hadCam && cam.ManualControl;
            bool savedLockToRoom = hadCam && cam.LockToRoom;
            bool savedFuseBomb = hadCam && cam.PreventFuseBombAimOffset;

            headlessIntroDepth++;
            try
            {
                AIActor actor = intro.aiActor;
                int musicStartsBeforeIntro = bossMusicStarts;
                if (actor != null)
                {
                    if (phase != null)
                    {
                        List<tk2dSpriteAnimator> animators = bossSilentIntroTailState.silentIntroAnimScratch;
                        phase.PlayerWalkedIn(enterer, animators);
                        if (phase is AdvancedDraGunIntroDoer)
                            actor.GetComponent<DragunCracktonMap>().ConvertToGold();
                        else
                            phase.StartIntro(animators);
                        MegalichIntroDoer megalich = phase as MegalichIntroDoer;
                        if (megalich != null) megalich.BlockPitTiles(true);
                        phase.EndIntro();
                        phase.OnCleanup();
                        InfinilichIntroDoer infinilich = phase as InfinilichIntroDoer;
                        if (infinilich != null)
                            infinilich.m_shadowSprite.color = infinilich.m_shadowSprite.color.WithAlpha(1f);
                        if (megalich != null || infinilich != null) SuperReaperController.PreventShooting = false;
                    }
                    if (actor.State != AIActor.ActorState.Normal)
                        actor.State = AIActor.ActorState.Normal;
                    if (intro.InvisibleBeforeIntroAnim)
                        actor.ToggleRenderers(true);
                    actor.IsGone = false;
                    if (actor.specRigidbody != null)
                    {
                        actor.specRigidbody.enabled = true;
                        actor.specRigidbody.CollideWithOthers = true;
                    }
                    SpeculativeRigidbody[] introBodies = intro.GetComponentsInChildren<SpeculativeRigidbody>(true);
                    for (int bi = 0; bi < introBodies.Length; bi++)
                    {
                        if (introBodies[bi] != null) introBodies[bi].CollideWithOthers = true;
                    }
                    AIActor[] introActors = intro.GetComponentsInChildren<AIActor>(true);
                    for (int ai = 0; ai < introActors.Length; ai++)
                    {
                        if (introActors[ai] != null) introActors[ai].IsGone = false;
                    }
                    if (actor.behaviorSpeculator != null)
                        actor.behaviorSpeculator.enabled = true;
                    if (actor.healthHaver != null && !actor.healthHaver.IsDead)
                    {
                        actor.healthHaver.IsVulnerable = true;
                        if (actor.healthHaver.IsBoss && actor.healthHaver.HasHealthBar)
                            RegisterHostRemoteBossBarForActor(actor);
                    }
                    ObjectVisibilityManager vis = actor.GetComponent<ObjectVisibilityManager>();
                    if (vis != null) vis.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT);
                }

                bossSilentIntroTailState.silentIntroAnimScratch.Clear();
                intro.GetComponentsInChildren<tk2dSpriteAnimator>(true, bossSilentIntroTailState.silentIntroAnimScratch);
                for (int i = 0; i < bossSilentIntroTailState.silentIntroAnimScratch.Count; i++)
                {
                    tk2dSpriteAnimator anim = bossSilentIntroTailState.silentIntroAnimScratch[i];
                    if (anim != null) anim.alwaysUpdateOffscreen = true;
                }

                if (GenericIntroIsRunningField != null)
                    GenericIntroIsRunningField.SetValue(intro, false);

                List<GenericIntroDoer> list;
                if (!bossSilentIntroTailState.silentBossRooms.TryGetValue(room, out list))
                {
                    list = new List<GenericIntroDoer>(2);
                    bossSilentIntroTailState.silentBossRooms[room] = list;
                }
                list.Add(intro);

                if (bossMusicStarts == musicStartsBeforeIntro
                    && !(phase is AdvancedDraGunIntroDoer && bossMusicPlaying && bossMusicDragunTwo))
                    PublishHostBossMusicSilent(intro, room);

                if (intro.OnIntroFinished != null)
                {
                    try { intro.OnIntroFinished(); }
                    catch (Exception ex)
                    {
                        LogBoth("Silent boss intro OnIntroFinished error: " + ex.Message);
                    }
                }
                BindDifficultyBossOnFirstActive(actor);
                LogBoth("Silent boss intro woke " + (actor != null ? actor.name : intro.name)
                    + " without pulling host camera (room=" + room.GetRoomName() + ").");
            }
            finally
            {
                bossSilentIntroTailState.silentIntroAnimScratch.Clear();
                headlessIntroDepth--;
                if (hadCam && cam != null)
                {
                    if (cam.ManualControl != savedManual) cam.SetManualControl(savedManual, false);
                    cam.OverridePosition = savedOverridePos;
                    cam.LockToRoom = savedLockToRoom;
                    cam.PreventFuseBombAimOffset = savedFuseBomb;
                    if (!savedManual) cam.StartTrackingPlayer();
                }
            }
        }

        private void AdoptSilentBossRoomOnHostJoin(RoomHandler room)
        {
            if (!hosting || IsClient || !sessionStarted) return;
            if (bossSilentIntroTailState.hostAdoptedSilentBossRoom != null && bossSilentIntroTailState.hostAdoptedSilentBossRoom != room)
                ReleaseAdoptedSilentBossRoom();
            if (room == null) return;
            List<GenericIntroDoer> intros;
            if (!bossSilentIntroTailState.silentBossRooms.TryGetValue(room, out intros) || intros == null || intros.Count == 0) return;

            bool anyAlive = false;
            GameUIRoot uiRoot = GameUIRoot.HasInstance ? GameUIRoot.Instance : null;
            for (int i = 0; i < intros.Count; i++)
            {
                GenericIntroDoer intro = intros[i];
                if (intro == null || intro.aiActor == null) continue;
                AIActor actor = intro.aiActor;
                if (actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                anyAlive = true;
                if (uiRoot != null && actor.healthHaver.IsBoss && actor.healthHaver.HasHealthBar)
                {
                    GameUIBossHealthController bar = actor.healthHaver.bossHealthBar == HealthHaver.BossBarType.SecondaryBar
                        ? uiRoot.bossController2
                        : (actor.healthHaver.bossHealthBar == HealthHaver.BossBarType.SubbossBar
                            ? uiRoot.bossControllerSide
                            : uiRoot.bossController);
                    if (bar != null)
                        bar.RegisterBossHealthHaver(actor.healthHaver, actor.healthHaver.overrideBossName);
                }
            }
            if (!anyAlive)
            {
                bossSilentIntroTailState.silentBossRooms.Remove(room);
                return;
            }
            bossSilentIntroTailState.hostAdoptedSilentBossRoom = room;
            // Adopt boss music locally if the host isn't already playing it for this room.
            if (bossMusicPlaying && !string.IsNullOrEmpty(bossMusicTrack) && !bossLocalPlayback.Active
                && room.area != null
                && bossMusicRoomX == room.area.basePosition.x && bossMusicRoomY == room.area.basePosition.y)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.DungeonMusicController != null)
                {
                    bossLocalPlayback.BeginApply();
                    try
                    {
                        GameObject emitter = gm.gameObject;
                        EnemyState ownerState;
                        if (bossMusicOwnerId != 0 && enemyStates.TryGetValue(bossMusicOwnerId, out ownerState)
                            && ownerState != null && ownerState.actor != null)
                            emitter = ownerState.actor.gameObject;
                        gm.DungeonMusicController.SwitchToBossMusic(bossMusicTrack, emitter);
                        bossLocalPlayback.Capture(bossMusicRoomX, bossMusicRoomY, bossMusicOwnerId, bossMusicTrack);
                    }
                    catch { }
                    finally { bossLocalPlayback.EndApply(); }
                }
            }
        }

        private void ReleaseAdoptedSilentBossRoom()
        {
            if (bossSilentIntroTailState.hostAdoptedSilentBossRoom == null) return;
            bossSilentIntroTailState.hostAdoptedSilentBossRoom = null;
        }

        private void ClearSilentBossIntros()
        {
            bossSilentIntroTailState.silentActivatedIntros.Clear();
            hostRemoteBossBars.Clear();
            bossSilentIntroTailState.silentBossRooms.Clear();
            bossSilentIntroTailState.silentIntroAnimScratch.Clear();
            bossSilentIntroTailState.hostAdoptedSilentBossRoom = null;
            headlessIntroDepth = 0;
        }
    }
}
