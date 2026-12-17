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
        private static readonly FieldInfo DoorLordBossDoor =
            AccessTools.Field(typeof(BossDoorMimicIntroDoer), "m_bossDoor");
        private static readonly MethodInfo DoorLordInstantiateInternal =
            AccessTools.Method(typeof(DungeonPlaceable), "InstantiateInternal",
                new Type[] { typeof(DungeonPlaceableVariant), typeof(RoomHandler), typeof(IntVector2),
                    typeof(bool) });

        private sealed class DoorLordScene
        {
            public int enemy;
            public AIActor actor;
            public BossDoorMimicIntroDoer intro;
            public DungeonDoorController door;
            public DungeonDoorSubsidiaryBlocker blocker;
            public GameObject blockerInstance;
            public ushort ordinal;
            public uint lastSequence;
            public uint appliedSequence;
            public bool hasFrame;
            public bool hasBlockerFrame;
            public bool blockerUnsealed;
            public bool introRunning;
            public float nextSampleAt;
            public float nextDoorLookupAt;
            public int roomX;
            public int roomY;
            public int blockerVariant = -1;
            public DoorLordSceneWire.Frame frame;
        }

        private sealed class DoorLordSceneState
        {
            internal readonly Dictionary<int, DoorLordScene> doorLordScenes =
                new Dictionary<int, DoorLordScene>();
            internal uint doorLordSequence;
            // #617：主机侧「到底发过哪几种 kind」。客机读的是 scene.frame，同帧内多条包会互相
            // 覆盖（EndIntro 里 Seal 先发 kind=3，紧接着 EndIntroPostfix 发 kind=2，客机只留后者），
            // 所以「客机没见到 kind 3」不能当作「主机没发」。这个掩码只在发布点累加。
            internal int doorLordPublishKindMask;
            // w4 的 5 秒点采样看不见 1 秒级的 clip。改成在发布点做全量普查：每发一帧就按位或一次
            // flags，并单独记「eyeClip >= 0 的帧数」，这样一次窗口就能回答「主机有没有过 Eye Fire 状态」。
            internal int doorLordPublishFlagMask;
            internal long doorLordPublished;
            internal long doorLordPublishedEyeValid;
            internal float doorLordTxLogAt;
            internal int doorLordHostFloor;
            internal bool doorLordHooksInstalled;
        }

        private readonly DoorLordSceneState doorLordState = new DoorLordSceneState();

        private void InstallDoorLordSceneHooks(Harmony harmony)
        {
            if (doorLordState.doorLordHooksInstalled) return;
            MethodInfo walked = AccessTools.Method(typeof(BossDoorMimicIntroDoer), "PlayerWalkedIn",
                new Type[] { typeof(PlayerController), typeof(List<tk2dSpriteAnimator>) });
            MethodInfo start = AccessTools.Method(typeof(BossDoorMimicIntroDoer), "StartIntro",
                new Type[] { typeof(List<tk2dSpriteAnimator>) });
            MethodInfo end = AccessTools.Method(typeof(BossDoorMimicIntroDoer), "EndIntro", Type.EmptyTypes);
            MethodInfo blockerSeal = AccessTools.Method(typeof(DungeonDoorSubsidiaryBlocker), "Seal",
                Type.EmptyTypes);
            MethodInfo blockerUnseal = AccessTools.Method(typeof(DungeonDoorSubsidiaryBlocker), "Unseal",
                Type.EmptyTypes);
            MethodInfo instantiate = AccessTools.Method(typeof(DungeonPlaceable), "InstantiateInternal",
                new Type[] { typeof(DungeonPlaceableVariant), typeof(RoomHandler), typeof(IntVector2),
                    typeof(bool) });
            if (walked == null || start == null || end == null || blockerSeal == null
                || blockerUnseal == null || instantiate == null || DoorLordBossDoor == null)
                throw new MissingMemberException("Door Lord scene lifecycle");
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(walked, postfix: new HarmonyMethod(hooks.GetMethod("DoorLordWalkedInPostfix")));
            harmony.Patch(start, postfix: new HarmonyMethod(hooks.GetMethod("DoorLordStartIntroPostfix")));
            harmony.Patch(end, postfix: new HarmonyMethod(hooks.GetMethod("DoorLordEndIntroPostfix")));
            harmony.Patch(blockerSeal,
                postfix: new HarmonyMethod(hooks.GetMethod("DoorLordBlockerSealedPostfix")));
            harmony.Patch(blockerUnseal,
                postfix: new HarmonyMethod(hooks.GetMethod("DoorLordBlockerUnsealedPostfix")));
            harmony.Patch(instantiate,
                postfix: new HarmonyMethod(hooks.GetMethod("DoorLordInstantiatePostfix")));
            doorLordState.doorLordHooksInstalled = true;
        }

        public static void DoorLordWalkedInPostfix(BossDoorMimicIntroDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null) return;
            plugin.TrackDoorLordScene(__instance);
        }

        public static void DoorLordStartIntroPostfix(BossDoorMimicIntroDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null) return;
            DoorLordScene scene = plugin.TrackDoorLordScene(__instance);
            if (scene == null) return;
            scene.introRunning = true;
            scene.nextSampleAt = Time.unscaledTime + 0.1f;
            plugin.PublishDoorLordScene(scene, DoorLordSceneWire.KindIntro);
        }

        public static void DoorLordEndIntroPostfix(BossDoorMimicIntroDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null) return;
            DoorLordScene scene = plugin.TrackDoorLordScene(__instance);
            if (scene == null) return;
            scene.introRunning = false;
            scene.blocker = __instance.PhantomDoorBlocker;
            scene.blockerInstance = scene.blocker == null ? null : scene.blocker.gameObject;
            plugin.PublishDoorLordScene(scene, DoorLordSceneWire.KindFinished);
        }

        public static void DoorLordBlockerSealedPostfix(DungeonDoorSubsidiaryBlocker __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null) return;
            DoorLordScene scene = plugin.FindDoorLordBlockerScene(__instance);
            if (scene == null) return;
            scene.blocker = __instance;
            scene.blockerInstance = __instance.gameObject;
            scene.blockerUnsealed = false;
            if (scene.blockerVariant < 0) return;
            plugin.PublishDoorLordScene(scene, DoorLordSceneWire.KindBlockerSealed);
        }

        public static void DoorLordBlockerUnsealedPostfix(DungeonDoorSubsidiaryBlocker __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null) return;
            DoorLordScene scene = plugin.FindDoorLordBlockerScene(__instance);
            if (scene == null) return;
            scene.blocker = __instance;
            scene.blockerInstance = __instance.gameObject;
            scene.blockerUnsealed = true;
            if (scene.blockerVariant < 0) return;
            plugin.PublishDoorLordScene(scene, DoorLordSceneWire.KindBlockerUnsealed);
        }

        public static void DoorLordInstantiatePostfix(DungeonPlaceable __instance,
            DungeonPlaceableVariant __0, RoomHandler __1, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __instance == null || __0 == null || __1 == null || __result == null) return;
            DungeonPlaceable blockerPlaceable = GameManager.HasInstance
                && GameManager.Instance.Dungeon != null
                ? GameManager.Instance.Dungeon.phantomBlockerDoorObjects : null;
            if (blockerPlaceable != __instance || __instance.variantTiers == null) return;
            int variant = __instance.variantTiers.IndexOf(__0);
            if (variant < 0) return;
            foreach (DoorLordScene scene in plugin.doorLordState.doorLordScenes.Values)
            {
                if (scene.actor == null || scene.actor.ParentRoom != __1) continue;
                scene.blockerVariant = variant;
                scene.blocker = __result.GetComponent<DungeonDoorSubsidiaryBlocker>();
                scene.blockerInstance = __result;
                return;
            }
        }

        private DoorLordScene FindDoorLordBlockerScene(DungeonDoorSubsidiaryBlocker blocker)
        {
            foreach (DoorLordScene scene in doorLordState.doorLordScenes.Values)
                if (scene.blocker == blocker || scene.blockerInstance == blocker.gameObject
                    || scene.intro != null && scene.intro.PhantomDoorBlocker == blocker)
                    return scene;
            return null;
        }

        private DoorLordScene TrackDoorLordScene(BossDoorMimicIntroDoer intro)
        {
            AIActor actor = intro.GetComponent<AIActor>();
            int enemy = EnemyIdForActor(actor);
            if (actor == null || enemy < 0 || enemy > ushort.MaxValue) return null;
            RoomHandler room = actor.ParentRoom;
            DoorLordScene scene;
            if (!doorLordState.doorLordScenes.TryGetValue(enemy, out scene) || scene.actor != actor)
            {
                if (doorLordState.doorLordHostFloor == 0) doorLordState.doorLordHostFloor = hostFloorCounter;
                scene = new DoorLordScene { enemy = enemy, actor = actor };
                doorLordState.doorLordScenes[enemy] = scene;
            }
            scene.intro = intro;
            if (scene.door == null)
                scene.door = (DungeonDoorController)DoorLordBossDoor.GetValue(intro);
            if (room != null)
            {
                scene.roomX = room.area.basePosition.x;
                scene.roomY = room.area.basePosition.y;
            }
            if (scene.blocker == null && intro.PhantomDoorBlocker != null)
            {
                scene.blocker = intro.PhantomDoorBlocker;
                scene.blockerInstance = scene.blocker.gameObject;
            }
            return scene;
        }

        private void PublishDoorLordScene(DoorLordScene scene, byte kind)
        {
            if (scene == null || scene.door == null) return;
            DungeonDoorController door = scene.door;
            tk2dBaseSprite doorSprite = door.sealAnimators != null && door.sealAnimators.Length != 0
                ? door.sealAnimators[0].Sprite : null;
            tk2dSpriteAnimator eye = FindDoorLordEye(door);
            Vector3 doorPosition = doorSprite == null
                ? door.transform.position : doorSprite.transform.position;
            Vector3 blockerPosition = scene.blockerInstance == null
                ? Vector3.zero : scene.blockerInstance.transform.position;
            DoorLordSceneWire.Frame frame = new DoorLordSceneWire.Frame {
                kind = kind,
                enemy = scene.enemy,
                ordinal = ++scene.ordinal,
                sequence = ++doorLordState.doorLordSequence,
                doorX = doorPosition.x,
                doorY = doorPosition.y,
                doorZ = doorPosition.z,
                blockerX = blockerPosition.x,
                blockerY = blockerPosition.y,
                blockerZ = blockerPosition.z,
                eyeTime = eye == null ? 0f : eye.clipTime,
                eyeClip = EyeClipId(eye),
                blockerVariant = scene.blockerVariant,
                roomX = scene.roomX,
                roomY = scene.roomY
            };
            if (scene.actor != null && scene.actor.ParentRoom != null)
                frame.flags |= DoorLordSceneWire.FlagRoomValid;
            if (scene.blockerInstance != null) frame.flags |= DoorLordSceneWire.FlagHasBlocker;
            if (DoorRenderersVisible(doorSprite)) frame.flags |= DoorLordSceneWire.FlagDoorVisible;
            if (eye != null && eye.CurrentClip != null && frame.eyeClip >= 0)
                frame.flags |= DoorLordSceneWire.FlagEyeValid;
            if (eye != null && eye.Sprite != null && eye.Sprite.renderer != null
                && eye.Sprite.renderer.enabled)
                frame.flags |= DoorLordSceneWire.FlagEyeVisible;
            if (eye != null && eye.Playing) frame.flags |= DoorLordSceneWire.FlagEyePlaying;
            if (eye != null && eye.Paused) frame.flags |= DoorLordSceneWire.FlagEyePaused;
            doorLordState.doorLordPublishKindMask |= 1 << kind;
            doorLordState.doorLordPublished++;
            doorLordState.doorLordPublishFlagMask |= frame.flags;
            if ((frame.flags & DoorLordSceneWire.FlagEyeValid) != 0) doorLordState.doorLordPublishedEyeValid++;
            BroadcastWorldPacket(DoorLordSceneWire.Build(ProtocolRevision, frame));
        }

        private static tk2dSpriteAnimator FindDoorLordEye(DungeonDoorController door)
        {
            if (door == null) return null;
            tk2dSpriteAnimator[] animators = door.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int index = 0; index < animators.Length; index++)
                if (animators[index] != null && animators[index].name == "Eye Fire")
                    return animators[index];
            return null;
        }

        private static int EyeClipId(tk2dSpriteAnimator eye)
        {
            if (eye == null || eye.CurrentClip == null || eye.Library == null) return -1;
            return eye.Library.GetClipIdByName(eye.CurrentClip);
        }

        private static bool DoorRenderersVisible(tk2dBaseSprite sprite)
        {
            if (sprite == null) return false;
            Renderer[] renderers = sprite.GetComponentsInChildren<Renderer>();
            for (int index = 0; index < renderers.Length; index++)
                if (renderers[index] != null && renderers[index].enabled) return true;
            return false;
        }

        private void HandleDoorLordScene(byte[] data)
        {
            if (!IsClient || !sessionStarted) return;
            DoorLordSceneWire.Frame frame;
            if (!DoorLordSceneWire.TryRead(data, ProtocolRevision, out frame)) return;
            if (doorLordState.doorLordHostFloor == 0) doorLordState.doorLordHostFloor = myFloor;
            DoorLordScene scene;
            if (!doorLordState.doorLordScenes.TryGetValue(frame.enemy, out scene)) scene = null;
            if (frame.kind == DoorLordSceneWire.KindClear)
            {
                if (scene != null) RemoveDoorLordScene(scene);
                return;
            }
            if (scene == null)
            {
                scene = new DoorLordScene { enemy = frame.enemy };
                doorLordState.doorLordScenes[frame.enemy] = scene;
            }
            if (scene.lastSequence != 0 && unchecked((int)(frame.sequence - scene.lastSequence)) <= 0)
                return;
            scene.lastSequence = frame.sequence;
            scene.frame = frame;
            scene.hasFrame = true;
            if ((frame.flags & DoorLordSceneWire.FlagRoomValid) != 0)
            {
                scene.roomX = frame.roomX;
                scene.roomY = frame.roomY;
            }
            if (scene.door == null) scene.door = FindDoorLordDoor(scene, frame);
            if (scene.door != null && scene.appliedSequence != frame.sequence)
            {
                scene.appliedSequence = frame.sequence;
                ApplyDoorLordDoor(scene, frame);
            }
            if ((frame.flags & DoorLordSceneWire.FlagHasBlocker) == 0 || frame.blockerVariant < 0) return;
            scene.hasBlockerFrame = true;
            if (frame.kind == DoorLordSceneWire.KindBlockerUnsealed) scene.blockerUnsealed = true;
            EnsureDoorLordBlocker(scene, frame);
            if (frame.kind == DoorLordSceneWire.KindBlockerUnsealed && scene.blocker != null)
                scene.blocker.Unseal();
        }

        private static DungeonDoorController FindDoorLordDoor(DoorLordScene scene, DoorLordSceneWire.Frame frame)
        {
            float now = Time.unscaledTime;
            if (now < scene.nextDoorLookupAt) return null;
            DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();
            DungeonDoorController selected = null;
            float best = float.MaxValue;
            Vector3 target = new Vector3(frame.doorX, frame.doorY, frame.doorZ);
            for (int index = 0; index < doors.Length; index++)
            {
                DungeonDoorController door = doors[index];
                if (door == null || door.name == null || !door.name.StartsWith("GungeonBossDoor"))
                    continue;
                float distance = (door.transform.position - target).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                selected = door;
            }
            scene.nextDoorLookupAt = selected == null ? now + 0.5f : 0f;
            return selected;
        }

        private static void ApplyDoorLordDoor(DoorLordScene scene, DoorLordSceneWire.Frame frame)
        {
            if (scene.door == null || scene.door.sealAnimators == null
                || scene.door.sealAnimators.Length == 0) return;
            tk2dBaseSprite sprite = scene.door.sealAnimators[0].Sprite;
            if (sprite == null) return;
            bool visible = (frame.flags & DoorLordSceneWire.FlagDoorVisible) != 0;
            Renderer[] renderers = sprite.GetComponentsInChildren<Renderer>();
            for (int index = 0; index < renderers.Length; index++)
                if (renderers[index] != null) renderers[index].enabled = visible;
            if ((frame.flags & DoorLordSceneWire.FlagEyeValid) == 0) return;
            tk2dSpriteAnimator eye = FindDoorLordEye(scene.door);
            if (eye == null || eye.Library == null) return;
            tk2dSpriteAnimationClip clip = eye.Library.GetClipById(frame.eyeClip);
            if (clip == null || clip.frames == null || clip.frames.Length == 0) return;
            eye.MuteAudio = true;
            eye.alwaysUpdateOffscreen = true;
            eye.OnPlayAnimationCalled = null;
            eye.AnimationCompleted = null;
            eye.AnimationEventTriggered = null;
            eye.Play(clip, 0f, 0f, true);
            eye.clipTime = frame.eyeTime;
            eye.SetFrame(Mathf.Clamp((int)frame.eyeTime, 0, clip.frames.Length - 1), false);
            if ((frame.flags & DoorLordSceneWire.FlagEyePaused) != 0) eye.Pause();
            else if ((frame.flags & DoorLordSceneWire.FlagEyePlaying) != 0) eye.Resume();
            else eye.Pause();
            if (eye.Sprite != null && eye.Sprite.renderer != null)
                eye.Sprite.renderer.enabled = (frame.flags & DoorLordSceneWire.FlagEyeVisible) != 0;
        }

        private void EnsureDoorLordBlocker(DoorLordScene scene, DoorLordSceneWire.Frame frame)
        {
            if (scene.blocker != null) return;
            Dungeonator.Dungeon dungeon = GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.phantomBlockerDoorObjects == null
                || frame.blockerVariant < 0
                || (frame.flags & DoorLordSceneWire.FlagRoomValid) == 0
                || frame.blockerVariant >= dungeon.phantomBlockerDoorObjects.variantTiers.Count)
                return;
            RoomHandler room = FindDoorLordRoom(dungeon, frame.roomX, frame.roomY);
            if (room == null) return;
            GameObject instance = (GameObject)DoorLordInstantiateInternal.Invoke(
                dungeon.phantomBlockerDoorObjects,
                new object[] {
                    dungeon.phantomBlockerDoorObjects.variantTiers[frame.blockerVariant],
                    room, new IntVector2(22, -5), false
                });
            if (instance == null) return;
            DungeonDoorSubsidiaryBlocker blocker =
                instance.GetComponent<DungeonDoorSubsidiaryBlocker>();
            if (blocker == null)
            {
                UnityEngine.Object.Destroy(instance);
                return;
            }
            scene.blocker = blocker;
            scene.blockerInstance = instance;
            instance.transform.position =
                new Vector3(frame.blockerX, frame.blockerY, frame.blockerZ);
            blocker.Seal();
            if (scene.blockerUnsealed) blocker.Unseal();
        }

        private static RoomHandler FindDoorLordRoom(Dungeonator.Dungeon dungeon, int roomX, int roomY)
        {
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return null;
            for (int index = 0; index < dungeon.data.rooms.Count; index++)
            {
                RoomHandler room = dungeon.data.rooms[index];
                if (room == null || room.area == null) continue;
                if (room.area.basePosition.x == roomX && room.area.basePosition.y == roomY)
                    return room;
            }
            return null;
        }

        private void TickDoorLordScene()
        {
            if (!sessionStarted)
            {
                if (doorLordState.doorLordScenes.Count != 0) ClearDoorLordScene();
                return;
            }
            if (IsClient)
            {
                if (doorLordState.doorLordHostFloor != 0 && doorLordState.doorLordHostFloor != myFloor)
                {
                    ClearDoorLordScene();
                    return;
                }
                foreach (DoorLordScene scene in doorLordState.doorLordScenes.Values)
                {
                    if (!scene.hasFrame) continue;
                    if (scene.door == null) scene.door = FindDoorLordDoor(scene, scene.frame);
                    if (scene.door != null && scene.appliedSequence != scene.lastSequence)
                    {
                        scene.appliedSequence = scene.lastSequence;
                        ApplyDoorLordDoor(scene, scene.frame);
                    }
                    if (scene.hasBlockerFrame && scene.blocker == null)
                        EnsureDoorLordBlocker(scene, scene.frame);
                }
                return;
            }
            if (!hosting)
            {
                if (doorLordState.doorLordScenes.Count != 0) ClearDoorLordScene();
                return;
            }
            if (doorLordState.doorLordHostFloor != 0 && doorLordState.doorLordHostFloor != hostFloorCounter)
            {
                ClearDoorLordScene();
                return;
            }
            List<int> remove = null;
            foreach (KeyValuePair<int, DoorLordScene> pair in doorLordState.doorLordScenes)
            {
                DoorLordScene scene = pair.Value;
                if (scene.actor == null)
                {
                    DoorLordSceneWire.Frame frame = new DoorLordSceneWire.Frame {
                        kind = DoorLordSceneWire.KindClear,
                        enemy = scene.enemy,
                        ordinal = ++scene.ordinal,
                        sequence = ++doorLordState.doorLordSequence
                    };
                    BroadcastWorldPacket(DoorLordSceneWire.Build(ProtocolRevision, frame));
                    if (remove == null) remove = new List<int>();
                    remove.Add(pair.Key);
                    continue;
                }
                if (scene.introRunning && Time.unscaledTime >= scene.nextSampleAt)
                {
                    scene.nextSampleAt = Time.unscaledTime + 0.1f;
                    PublishDoorLordScene(scene, DoorLordSceneWire.KindIntro);
                }
            }
            if (remove != null)
                for (int index = 0; index < remove.Count; index++) doorLordState.doorLordScenes.Remove(remove[index]);
            // #617：主机只打一行「发过哪些 kind」，用来区分「客机没收到」与「同帧被覆盖后没采到」。
            // w3 证伪了 KindBlockerSealed 缺口，但暴露新问题：主机从未发出 eyeClip>=0 的帧，
            // 而 bundle 里 Eye Fire 的 animator 是 playAutomatically=1 / defaultClipId=1。
            // 所以这一行同时报主机自己看到的 eye 状态，回答「是没找到动画器，还是找到但没在播」。
            if (verboseLogs && Time.unscaledTime >= doorLordState.doorLordTxLogAt)
            {
                doorLordState.doorLordTxLogAt = Time.unscaledTime + 5f;
                string eyeState = "no-door";
                foreach (DoorLordScene scene in doorLordState.doorLordScenes.Values)
                {
                    if (scene.door == null) continue;
                    tk2dSpriteAnimator eye = FindDoorLordEye(scene.door);
                    eyeState = eye == null ? "anim-not-found"
                        : "found clip=" + (eye.CurrentClip == null ? "null" : eye.CurrentClip.name)
                        + " id=" + EyeClipId(eye)
                        + " playing=" + (eye.Playing ? 1 : 0)
                        + " animEnabled=" + (eye.enabled ? 1 : 0)
                        + " renderer=" + (eye.Sprite != null && eye.Sprite.renderer != null
                            && eye.Sprite.renderer.enabled ? 1 : 0);
                    break;
                }
                LogBoth("DOORLORD-TX seq=" + doorLordState.doorLordSequence + " scenes=" + doorLordState.doorLordScenes.Count
                    + " publishKindMask=" + doorLordState.doorLordPublishKindMask
                    + " published=" + doorLordState.doorLordPublished
                    + " publishFlagMask=" + doorLordState.doorLordPublishFlagMask
                    + " publishedEyeValid=" + doorLordState.doorLordPublishedEyeValid
                    + " eye=" + eyeState);
            }
        }

        private void ClearDoorLordScene()
        {
            List<DoorLordScene> scenes = new List<DoorLordScene>(doorLordState.doorLordScenes.Values);
            for (int index = 0; index < scenes.Count; index++) RemoveDoorLordScene(scenes[index]);
            doorLordState.doorLordScenes.Clear();
            doorLordState.doorLordSequence = 0;
            doorLordState.doorLordPublishKindMask = 0;
            doorLordState.doorLordPublishFlagMask = 0;
            doorLordState.doorLordPublished = 0;
            doorLordState.doorLordPublishedEyeValid = 0;
            doorLordState.doorLordHostFloor = 0;
        }

        private void RemoveDoorLordScene(DoorLordScene scene)
        {
            if (IsClient)
            {
                if (scene.blockerInstance != null) UnityEngine.Object.Destroy(scene.blockerInstance);
                RestoreDoorLordDoor(scene.door);
            }
            scene.blocker = null;
            scene.blockerInstance = null;
            DoorLordScene current;
            if (doorLordState.doorLordScenes.TryGetValue(scene.enemy, out current) && current == scene)
                doorLordState.doorLordScenes.Remove(scene.enemy);
        }

        private static void RestoreDoorLordDoor(DungeonDoorController door)
        {
            if (door == null || door.sealAnimators == null || door.sealAnimators.Length == 0) return;
            tk2dBaseSprite sprite = door.sealAnimators[0].Sprite;
            if (sprite == null) return;
            Renderer[] renderers = sprite.GetComponentsInChildren<Renderer>();
            for (int index = 0; index < renderers.Length; index++)
                if (renderers[index] != null) renderers[index].enabled = true;
        }
    }
}
