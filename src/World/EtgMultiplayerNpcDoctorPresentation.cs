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
    public sealed class NpcDoctorSprite : tk2dSprite
    {
        public override void UpdateCollider() { }
        public override void CreateCollider() { }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class DoctorTent
        {
            internal SmashTentController Source;
            internal Vector2 Position;
            internal tk2dBaseSprite[] Templates;
            internal List<Renderer> Renderers;
            internal List<bool> Enabled;
            internal bool Masked;
            internal bool LocalUsed;
            internal NpcDoctorFrame LocalFrame;
            internal int DisplaySlot = -1;
        }

        private sealed class DoctorLocalShow
        {
            internal DoctorTent Tent;
            internal PlayerController Player;
            internal tk2dBaseSprite Bottle, Fairy;
            internal bool Ended, Completed;
            internal float SendAt;
        }

        private sealed class DoctorRemoteShow
        {
            internal NpcDoctorFrame Frame;
            internal DoctorTent Tent;
            internal tk2dSprite[] Sprites;
            internal bool Validated, BottleObserved, BottleSoundPending;
            internal tk2dSpriteAnimator[] IdleAnimators;
            internal uint Sequence;
        }

        private sealed class NpcDoctorPresentationTailState
        {
            internal readonly List<DoctorTent> doctorTents = new List<DoctorTent>();
            internal readonly List<DoctorRemoteShow> doctorRemoteShows = new List<DoctorRemoteShow>();
            internal DoctorLocalShow doctorLocalShow;
            internal Dungeon doctorDungeon;
            internal uint doctorSequence;
        }

        private readonly NpcDoctorPresentationTailState npcDoctorPresentationTail = new NpcDoctorPresentationTailState();

        partial void InstallNpcDoctorPresentationHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(SmashTentController), "HandleSmash"),
                postfix: new HarmonyMethod(hooks, "NpcDoctorSmashPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SmashTentController), "HandleSmashEvent"),
                transpiler: new HarmonyMethod(hooks, "NpcDoctorEffectsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "Interact", new[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcDoctorInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "UpdateOutlines"),
                postfix: new HarmonyMethod(hooks, "NpcDoctorOutlinesPostfix"));
        }

        private void BindDoctorTents()
        {
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (npcDoctorPresentationTail.doctorDungeon == dungeon) return;
            npcDoctorPresentationTail.doctorDungeon = dungeon;
            FloorScenes scenes = RecoveryScenes.Current();
            foreach (SmashTentController source in Resources.FindObjectsOfTypeAll<SmashTentController>())
            {
                if (!scenes.Contains(source.gameObject)) continue;
                tk2dBaseSprite fairy = (ResourceCache.Acquire("Global VFX/VFX_Fairy_Fly") as GameObject).GetComponent<tk2dBaseSprite>();
                List<Renderer> renderers = new List<Renderer>();
                renderers.AddRange(source.DrGreet.GetComponentsInChildren<Renderer>(true));
                renderers.AddRange(source.DrSmash.GetComponentsInChildren<Renderer>(true));
                renderers.AddRange(source.TableBottleSprite.GetComponentsInChildren<Renderer>(true));
                npcDoctorPresentationTail.doctorTents.Add(new DoctorTent { Source = source, Position = source.PlayerStandPoint.position,
                    Templates = new[] { source.DrGreet.sprite, source.DrSmash.sprite, source.TableBottleSprite,
                        source.BottleSmashVFX.GetComponent<tk2dBaseSprite>(), fairy },
                    Renderers = renderers, Enabled = new List<bool>(new bool[renderers.Count]) });
            }
        }

        public static void NpcDoctorSmashPostfix(SmashTentController __instance, PlayerController targetPlayer, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || targetPlayer != GameManager.Instance.PrimaryPlayer) return;
            plugin.BindDoctorTents();
            foreach (DoctorTent tent in plugin.npcDoctorPresentationTail.doctorTents)
            {
                if (tent.Source != __instance) continue;
                ReleaseDoctorMask(tent);
                tent.LocalUsed = true;
                DoctorLocalShow show = new DoctorLocalShow { Tent = tent, Player = targetPlayer };
                plugin.npcDoctorPresentationTail.doctorLocalShow = show;
                plugin.PublishDoctorShow(true);
                __result = ObserveDoctorSmash(__result, show);
                break;
            }
        }

        private static IEnumerator ObserveDoctorSmash(IEnumerator native, DoctorLocalShow show)
        {
            try
            {
                while (native.MoveNext()) yield return native.Current;
                show.Completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                show.Ended = true;
            }
        }

        public static IEnumerable<CodeInstruction> NpcDoctorEffectsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                MethodInfo method = instruction.operand as MethodInfo;
                string replacement = method != null && method.DeclaringType == typeof(UnityEngine.Object)
                    && method.Name == "Instantiate" ? "NpcDoctorBottleSpawn"
                    : method != null && method.DeclaringType == typeof(GameActor)
                    && method.Name == "PlayFairyEffectOnActor" ? "NpcDoctorFairySpawn" : null;
                if (replacement != null)
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return load;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static GameObject NpcDoctorBottleSpawn(GameObject prefab, Vector3 position, Quaternion rotation, SmashTentController source)
        {
            GameObject spawned = UnityEngine.Object.Instantiate(prefab, position, rotation);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.npcDoctorPresentationTail.doctorLocalShow != null && plugin.npcDoctorPresentationTail.doctorLocalShow.Tent.Source == source)
            {
                plugin.npcDoctorPresentationTail.doctorLocalShow.Bottle = spawned.GetComponent<tk2dBaseSprite>();
                plugin.PublishDoctorShow(true);
            }
            return spawned;
        }

        public static GameObject NpcDoctorFairySpawn(GameActor actor, GameObject prefab, Vector3 offset,
            float duration, bool alreadyMiddleCenter, SmashTentController source)
        {
            GameObject spawned = actor.PlayFairyEffectOnActor(prefab, offset, duration, alreadyMiddleCenter);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.npcDoctorPresentationTail.doctorLocalShow != null && plugin.npcDoctorPresentationTail.doctorLocalShow.Tent.Source == source)
                plugin.npcDoctorPresentationTail.doctorLocalShow.Fairy = spawned.GetComponent<tk2dBaseSprite>();
            return spawned;
        }

        public static void NpcDoctorInteractPrefix(TalkDoerLite __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 != GameManager.Instance.PrimaryPlayer) return;
            foreach (DoctorTent tent in plugin.npcDoctorPresentationTail.doctorTents)
                if (tent.Source != null && (tent.Source.DrGreet == __instance || tent.Source.DrSmash == __instance))
                {
                    ReleaseDoctorMask(tent);
                    foreach (DoctorRemoteShow remote in plugin.npcDoctorPresentationTail.doctorRemoteShows)
                        if (remote.Tent == tent && remote.Sprites != null)
                            for (int index = 0; index < 4; index++) remote.Sprites[index].renderer.enabled = false;
                }
        }

        public static void NpcDoctorOutlinesPostfix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.sprite == null) return;
            foreach (DoctorTent tent in plugin.npcDoctorPresentationTail.doctorTents)
            {
                if (!tent.Masked || tent.Source == null
                    || (tent.Source.DrGreet != __instance && tent.Source.DrSmash != __instance)) continue;
                tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(__instance.sprite);
                if (outlines == null) continue;
                for (int i = 0; i < outlines.Length; i++)
                {
                    tk2dSprite outline = outlines[i];
                    if (outline == null || outline.renderer == null) continue;
                    Renderer renderer = outline.renderer;
                    if (!tent.Renderers.Contains(renderer))
                    { tent.Renderers.Add(renderer); tent.Enabled.Add(renderer.enabled); }
                    renderer.enabled = false;
                }
            }
        }

        private static NpcDoctorVisual CaptureDoctorVisual(tk2dBaseSprite sprite, Vector3 relative)
        {
            if (sprite == null) return new NpcDoctorVisual();
            Vector3 position = sprite.transform.position - relative;
            return new NpcDoctorVisual { Sprite = sprite.spriteId,
                Flags = (byte)((sprite.gameObject.activeInHierarchy && sprite.renderer.enabled ? 1 : 0)
                    | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0)), X = position.x, Y = position.y, Z = position.z,
                Height = sprite.HeightOffGround, ScaleX = sprite.scale.x, ScaleY = sprite.scale.y };
        }

        private void PublishDoctorShow(bool immediate = false)
        {
            DoctorLocalShow show = npcDoctorPresentationTail.doctorLocalShow;
            if (show == null || (!immediate && Time.unscaledTime < show.SendAt)) return;
            bool interrupted = show.Tent.Source == null || show.Player == null
                || !show.Tent.Source.gameObject.activeInHierarchy || (show.Ended && !show.Completed);
            bool complete = !interrupted && show.Completed && (show.Fairy == null || !show.Fairy.gameObject.activeInHierarchy);
            NpcDoctorFrame frame = new NpcDoctorFrame { Slot = IsClient ? mySlot : (byte)0,
                Sequence = ++npcDoctorPresentationTail.doctorSequence, Phase = interrupted ? NpcDoctorPhase.Interrupted
                    : complete ? NpcDoctorPhase.Complete : NpcDoctorPhase.Active,
                X = show.Tent.Position.x, Y = show.Tent.Position.y };
            if (show.Tent.Source != null && show.Tent.Source.gameObject.activeInHierarchy)
            {
                for (int index = 0; index < 3; index++) frame.Visuals[index] = CaptureDoctorVisual(show.Tent.Templates[index], Vector3.zero);
                frame.Visuals[3] = CaptureDoctorVisual(show.Bottle, Vector3.zero);
                if (!interrupted) frame.Visuals[4] = CaptureDoctorVisual(show.Fairy, show.Player.transform.position);
                TalkDoerLite greet = show.Tent.Source.DrGreet, smash = show.Tent.Source.DrSmash;
                frame.GreetIdle = (ushort)(greet.spriteAnimator.GetClipIdByName(greet.aiAnimator.IdleAnimation.GetInfo(greet.aiAnimator.FacingDirection).name) + 1);
                frame.SmashIdle = (ushort)(smash.spriteAnimator.GetClipIdByName(smash.aiAnimator.IdleAnimation.GetInfo(smash.aiAnimator.FacingDirection).name) + 1);
            }
            else if (show.Tent.LocalFrame != null)
            {
                Array.Copy(show.Tent.LocalFrame.Visuals, frame.Visuals, 4);
                frame.GreetIdle = show.Tent.LocalFrame.GreetIdle; frame.SmashIdle = show.Tent.LocalFrame.SmashIdle;
            }
            show.Tent.LocalFrame = frame;
            byte[] packet = NpcDoctorWire.Write(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            show.SendAt = Time.unscaledTime + 0.05f;
            if (frame.Phase != NpcDoctorPhase.Active) npcDoctorPresentationTail.doctorLocalShow = null;
        }

        private void HandleDoctorUplink(byte[] packet, Peer connection)
        {
            NpcDoctorFrame frame = NpcDoctorWire.Read(packet);
            if (frame.Slot != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            if (!AcceptDoctorFrame(frame)) return;
            BroadcastWorldPacket(packet);
        }

        private void HandleDoctorFrame(byte[] packet)
        {
            NpcDoctorFrame frame = NpcDoctorWire.Read(packet);
            if (frame.Slot != mySlot) AcceptDoctorFrame(frame);
        }

        private bool AcceptDoctorFrame(NpcDoctorFrame frame)
        {
            DoctorRemoteShow show = npcDoctorPresentationTail.doctorRemoteShows.Find(value => value.Frame.Slot == frame.Slot
                && value.Frame.X == frame.X && value.Frame.Y == frame.Y);
            if (show != null && show.Sequence != 0 && unchecked((int)(frame.Sequence - show.Sequence)) <= 0) return false;
            if (show == null)
            {
                show = new DoctorRemoteShow();
                npcDoctorPresentationTail.doctorRemoteShows.Add(show);
            }
            else if (show.Sequence == 0 && frame.Phase == NpcDoctorPhase.Active)
            {
                show.BottleObserved = false;
                show.BottleSoundPending = false;
            }
            bool bottleVisible = (frame.Visuals[3].Flags & 1) != 0;
            if (bottleVisible && !show.BottleObserved)
                show.BottleSoundPending = !frame.Replay && frame.Phase == NpcDoctorPhase.Active
                    && FloorAlreadyStandsHere(currentFloorDescriptor);
            show.BottleObserved |= bottleVisible;
            show.Frame = frame;
            show.Sequence = frame.Sequence;
            show.Validated = false;
            return true;
        }

        private void ReplayDoctorPresentation(Peer peer)
        {
            foreach (DoctorTent tent in npcDoctorPresentationTail.doctorTents)
                if (tent.LocalFrame != null)
                    SendWorldPacket(NpcDoctorWire.Write(tent.LocalFrame, ProtocolRevision, true), peer.handle);
            foreach (DoctorRemoteShow show in npcDoctorPresentationTail.doctorRemoteShows)
                if (show.Frame.Slot != peer.assignedSlot)
                    SendWorldPacket(NpcDoctorWire.Write(show.Frame, ProtocolRevision, true), peer.handle);
        }

        private void RepublishLocalDoctorPresentation()
        {
            foreach (DoctorTent tent in npcDoctorPresentationTail.doctorTents)
            {
                if (tent.LocalFrame == null) continue;
                tent.LocalFrame.Slot = mySlot;
                tent.LocalFrame.Sequence = ++npcDoctorPresentationTail.doctorSequence;
                SendWorldPacket(NpcDoctorWire.Write(tent.LocalFrame, ProtocolRevision, true), manualPeer);
            }
        }

        private static void ReleaseDoctorMask(DoctorTent tent)
        {
            if (!tent.Masked) return;
            for (int index = 0; index < tent.Renderers.Count; index++)
                if (tent.Renderers[index] != null) tent.Renderers[index].enabled = tent.Enabled[index];
            tent.Masked = false;
            tent.DisplaySlot = -1;
        }

        private void TickDoctorPresentation()
        {
            if (!sessionStarted) { ClearDoctorPresentation(); return; }
            if (!FloorAlreadyStandsHere(currentFloorDescriptor)) return;
            if (npcDoctorPresentationTail.doctorLocalShow == null && npcDoctorPresentationTail.doctorRemoteShows.Count == 0) return;
            BindDoctorTents();
            PublishDoctorShow();
            foreach (DoctorRemoteShow show in new List<DoctorRemoteShow>(npcDoctorPresentationTail.doctorRemoteShows))
            {
                if (show.Tent == null)
                    show.Tent = npcDoctorPresentationTail.doctorTents.Find(value => (value.Position - new Vector2(show.Frame.X, show.Frame.Y)).sqrMagnitude < 0.01f);
                if (show.Tent == null || show.Tent.Source == null) { RemoveDoctorShow(show); continue; }
                if (!show.Validated)
                {
                    bool valid = true;
                    for (int index = 0; index < 5; index++)
                        valid &= show.Frame.Visuals[index].Sprite < show.Tent.Templates[index].Collection.spriteDefinitions.Length;
                    tk2dSpriteAnimationClip greet = show.Tent.Source.DrGreet.spriteAnimator.GetClipById(show.Frame.GreetIdle - 1);
                    tk2dSpriteAnimationClip smash = show.Tent.Source.DrSmash.spriteAnimator.GetClipById(show.Frame.SmashIdle - 1);
                    valid &= greet != null && (greet.name == "drgreet_idle_left" || greet.name == "drgreet_idle_right")
                        && smash != null && (smash.name == "drsmash_idle_left" || smash.name == "drsmash_idle_right");
                    if (!valid) { RemoveDoctorShow(show); continue; }
                    show.Validated = true;
                }
            }
            foreach (DoctorTent tent in npcDoctorPresentationTail.doctorTents)
            {
                if (tent.Source == null) continue;
                bool local = tent.LocalUsed || tent.Source.IsProcessing || tent.Source.DrGreet.IsTalking || tent.Source.DrSmash.IsTalking
                    || tent.Source.DrGreet.TalkingPlayer == GameManager.Instance.PrimaryPlayer
                    || tent.Source.DrSmash.TalkingPlayer == GameManager.Instance.PrimaryPlayer
                    || (npcDoctorPresentationTail.doctorLocalShow != null && npcDoctorPresentationTail.doctorLocalShow.Tent == tent);
                bool sameRoom = GameManager.Instance.PrimaryPlayer != null
                    && GameManager.Instance.PrimaryPlayer.CurrentRoom == tent.Position.GetAbsoluteRoom();
                DoctorRemoteShow selected = npcDoctorPresentationTail.doctorRemoteShows.Find(value => value.Tent == tent
                    && value.Frame.Slot == tent.DisplaySlot && value.Frame.Phase == NpcDoctorPhase.Active);
                if (local || !sameRoom) ReleaseDoctorMask(tent);
                else if (selected == null)
                {
                    ReleaseDoctorMask(tent);
                    for (int slot = 0; slot <= MaxPeers; slot++)
                    {
                        selected = npcDoctorPresentationTail.doctorRemoteShows.Find(value => value.Frame.Slot == slot && value.Tent == tent
                            && value.Frame.Phase == NpcDoctorPhase.Active);
                        if (selected != null) { tent.DisplaySlot = slot; break; }
                    }
                    if (selected == null && !tent.LocalUsed)
                    {
                        selected = npcDoctorPresentationTail.doctorRemoteShows.Find(value => value.Tent == tent && value.Frame.Phase != NpcDoctorPhase.Active);
                        if (selected != null) tent.DisplaySlot = selected.Frame.Slot;
                    }
                }
                if (!local && sameRoom && tent.DisplaySlot >= 0)
                {
                    for (int index = 0; index < tent.Renderers.Count; index++)
                    {
                        Renderer renderer = tent.Renderers[index];
                        if (renderer == null) continue;
                        if (!tent.Masked) tent.Enabled[index] = renderer.enabled;
                        renderer.enabled = false;
                    }
                    tent.Masked = true;
                }
                foreach (DoctorRemoteShow show in npcDoctorPresentationTail.doctorRemoteShows)
                {
                    if (show.Tent != tent) continue;
                    if (!sameRoom) show.BottleSoundPending = false;
                    if (show.Sprites == null && !sameRoom) continue;
                    if (show.Sprites == null)
                    {
                        show.Sprites = new tk2dSprite[5];
                        show.IdleAnimators = new tk2dSpriteAnimator[2];
                        for (int index = 0; index < show.Sprites.Length; index++)
                        {
                            tk2dBaseSprite template = tent.Templates[index];
                            GameObject visual = new GameObject("etgm-doctor-visual");
                            visual.layer = template.gameObject.layer;
                            visual.transform.parent = npcDoctorPresentationTail.doctorDungeon.transform;
                            tk2dSprite sprite = tk2dBaseSprite.AddComponent<NpcDoctorSprite>(visual, template.Collection, template.spriteId);
                            sprite.automaticallyManagesDepth = false;
                            sprite.IsPerpendicular = template.IsPerpendicular;
                            sprite.color = template.color;
                            show.Sprites[index] = sprite;
                            if (index < 2)
                            {
                                tk2dSpriteAnimator animator = visual.AddComponent<tk2dSpriteAnimator>();
                                animator.Library = (index == 0 ? tent.Source.DrGreet : tent.Source.DrSmash).spriteAnimator.Library;
                                animator.enabled = false;
                                show.IdleAnimators[index] = animator;
                            }
                        }
                    }
                    Vector3 patient = Vector3.zero;
                    bool hasPatient = false;
                    foreach (KeyValuePair<int, Peer> remote in remotePlayers)
                    {
                        GameObject ghost;
                        if (remote.Value.assignedSlot == show.Frame.Slot && ghosts.TryGetValue(remote.Key, out ghost) && ghost != null)
                        { patient = ghost.transform.position; hasPatient = true; break; }
                    }
                    for (int index = 0; index < show.Sprites.Length; index++)
                    {
                        tk2dSprite sprite = show.Sprites[index];
                        NpcDoctorVisual visual = show.Frame.Visuals[index];
                        bool visible = sameRoom && (visual.Flags & 1) != 0
                            && (index == 4 ? hasPatient : !local && tent.DisplaySlot == show.Frame.Slot);
                        sprite.renderer.enabled = visible;
                        if (index < 2)
                        {
                            tk2dSpriteAnimator animator = show.IdleAnimators[index];
                            bool idle = visible && show.Frame.Phase != NpcDoctorPhase.Active;
                            animator.enabled = idle;
                            if (idle)
                            {
                                tk2dSpriteAnimationClip clip = animator.GetClipById((index == 0 ? show.Frame.GreetIdle : show.Frame.SmashIdle) - 1);
                                if (!animator.IsPlaying(clip)) animator.Play(clip);
                            }
                        }
                        if (!visible) continue;
                        if (index >= 2 || show.Frame.Phase == NpcDoctorPhase.Active)
                            sprite.SetSprite(tent.Templates[index].Collection, visual.Sprite);
                        sprite.FlipX = (visual.Flags & 2) != 0; sprite.FlipY = (visual.Flags & 4) != 0;
                        sprite.scale = new Vector3(visual.ScaleX, visual.ScaleY, 1f);
                        sprite.HeightOffGround = visual.Height;
                        sprite.transform.position = new Vector3(visual.X, visual.Y, visual.Z) + (index == 4 ? patient : Vector3.zero);
                    }
                    if (show.BottleSoundPending)
                    {
                        show.BottleSoundPending = false;
                        if (show.Frame.Phase == NpcDoctorPhase.Active && show.Sprites[3].renderer.enabled)
                            AkSoundEngine.PostEvent(tent.Source.BottleSmashVFX.GetComponent<tk2dSpriteAnimator>().DefaultClip.frames[0].eventAudio,
                                show.Sprites[3].gameObject);
                    }
                }
            }
        }

        private void RemoveDoctorShow(DoctorRemoteShow show)
        {
            if (show.Sprites != null)
                foreach (tk2dSprite sprite in show.Sprites) if (sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            if (show.Tent != null && show.Tent.DisplaySlot == show.Frame.Slot) ReleaseDoctorMask(show.Tent);
            npcDoctorPresentationTail.doctorRemoteShows.Remove(show);
        }

        private void RemoveDoctorParticipant(int slot)
        {
            foreach (DoctorRemoteShow show in npcDoctorPresentationTail.doctorRemoteShows)
            {
                if (show.Frame.Slot != slot) continue;
                if (show.Frame.Phase == NpcDoctorPhase.Active)
                {
                    show.Frame.Phase = NpcDoctorPhase.Interrupted;
                    show.Frame.Visuals[4] = new NpcDoctorVisual();
                }
                show.BottleSoundPending = false;
                show.Sequence = 0;
            }
        }

        private void ClearDoctorPresentation()
        {
            while (npcDoctorPresentationTail.doctorRemoteShows.Count > 0) RemoveDoctorShow(npcDoctorPresentationTail.doctorRemoteShows[npcDoctorPresentationTail.doctorRemoteShows.Count - 1]);
            foreach (DoctorTent tent in npcDoctorPresentationTail.doctorTents) ReleaseDoctorMask(tent);
            npcDoctorPresentationTail.doctorTents.Clear(); npcDoctorPresentationTail.doctorLocalShow = null; npcDoctorPresentationTail.doctorDungeon = null;
            npcDoctorPresentationTail.doctorSequence = 0;
        }
    }
}
