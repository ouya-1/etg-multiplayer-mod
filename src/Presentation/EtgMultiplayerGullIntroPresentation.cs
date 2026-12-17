using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string GullEnemyGuid = "ec6b674e0acd4553b47ee94493d66422";
        private const float GullIntroDelayedLandSeconds = 0.8f;
        private const float GullIntroVoiceMaximumSeconds = 40f;
        private readonly Dictionary<GatlingGullIntroDoer, byte> gullDispatchedPhases = new Dictionary<GatlingGullIntroDoer, byte>();

        private sealed class GullIntroPresentationTailState
        {
            internal readonly Dictionary<int, GullIntroVoice> gullIntroVoices = new Dictionary<int, GullIntroVoice>();
            internal int gullIntroVoicesCreated, gullIntroLandingShakes;
            internal bool gullIntroErrorLogged;
        }
        private readonly GullIntroPresentationTailState gullIntroTail = new GullIntroPresentationTailState();

        private sealed class GullIntroVoice
        {
            public int id, clipMisses;
            public GameObject go;
            public tk2dSpriteAnimator animator;
            public bool pumping;
            public float createdAt;
            public float delayedLandAt = -1f;
            public int phase = -1;
        }

        private static IEnumerable<CodeInstruction> GullDispatchedPhaseTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Switch)
                {
                    CodeInstruction copy = new CodeInstruction(OpCodes.Dup);
                    copy.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return copy;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "RecordGullDispatchedPhase"));
                }
                yield return instruction;
            }
        }

        private static void RecordGullDispatchedPhase(int phase, GatlingGullIntroDoer source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            if (phase <= 12) plugin.gullDispatchedPhases[source] = (byte)phase;
            else if (phase == 14) plugin.gullDispatchedPhases.Remove(source);
        }

        private static bool IsGullIntroActor(AIActor actor)
        {
            return actor != null && string.Equals(actor.EnemyGuid, GullEnemyGuid, StringComparison.OrdinalIgnoreCase);
        }

        private void TrackGullIntroPresentation(BossFrame frame, AIActor actor)
        {
            if (!IsClient || frame == null || !IsGullIntroActor(actor) || (frame.flags & 9) != 9) return;
            GullIntroVoice voice;
            if (!gullIntroTail.gullIntroVoices.TryGetValue(frame.id, out voice))
            {
                try { voice = CreateGullIntroVoice(frame.id, actor); }
                catch (Exception error) { GullIntroLogError("voice creation failed id=" + frame.id + ": " + error.Message); return; }
                if (voice == null) return;
            }
            if (Time.unscaledTime - voice.createdAt > GullIntroVoiceMaximumSeconds)
            {
                FinishGullIntroPresentation(frame.id);
                return;
            }
            if (frame.phase < voice.phase)
            {
                voice.phase = -1;
                voice.pumping = false;
                voice.delayedLandAt = -1f;
                if (voice.animator != null) { voice.animator.enabled = true; voice.animator.Stop(); }
            }
            for (int phase = voice.phase + 1; phase <= frame.gullExecutedPhase; phase++)
            {
                ApplyGullIntroPhase(voice, actor, phase);
                voice.phase = phase;
            }
            if (frame.phase >= 13 && voice.phase < 13)
            {
                ApplyGullIntroPhase(voice, actor, 13);
                voice.phase = 13;
            }
            if (voice.go != null) voice.go.transform.position = actor.transform.position;
        }

        private GullIntroVoice CreateGullIntroVoice(int id, AIActor actor)
        {
            tk2dBaseSprite body = actor.sprite;
            tk2dSpriteAnimator source = actor.spriteAnimator;
            if (body == null || body.Collection == null || source == null || source.Library == null)
            {
                GullIntroLogError("voice skipped id=" + id + " reason=no-sprite-animator");
                return null;
            }
            tk2dSprite sprite = CreateRocketSprite(body, "EtgmGullIntroVoice_" + id);
            if (sprite == null) return null;
            sprite.renderer.enabled = false;
            tk2dSpriteAnimator animator = tk2dSpriteAnimator.AddComponent(sprite.gameObject, source.Library, source.DefaultClipId);
            if (animator == null)
            {
                UnityEngine.Object.Destroy(sprite.gameObject);
                return null;
            }
            GullIntroVoice voice = new GullIntroVoice { id = id, go = sprite.gameObject, animator = animator, createdAt = Time.unscaledTime };
            gullIntroTail.gullIntroVoices[id] = voice;
            gullIntroTail.gullIntroVoicesCreated++;
            LogBoth("GULL INTRO voice created id=" + id + " clip=" + source.DefaultClipId + " total=" + gullIntroTail.gullIntroVoicesCreated);
            return voice;
        }

        private void ApplyGullIntroPhase(GullIntroVoice voice, AIActor actor, int phase)
        {
            try
            {
                switch (phase)
                {
                case 2: voice.pumping = true; break;
                case 4:
                    if (voice.animator != null) voice.animator.enabled = false;
                    PlayGullIntroClip(voice, "fly", phase);
                    break;
                case 5: PlayGullIntroClip(voice, "pick_up", phase); break;
                case 6: PlayGullIntroClip(voice, "fly_pick_up", phase); break;
                case 7:
                    if (PlayGullIntroClip(voice, "land_feathered", phase)) voice.animator.Stop();
                    break;
                case 8: voice.delayedLandAt = Time.unscaledTime + GullIntroDelayedLandSeconds; break;
                case 9:
                    GatlingGullIntroDoer intro = actor.GetComponent<GatlingGullIntroDoer>();
                    if (intro != null && intro.landingShakeSettings != null && GameManager.Instance != null && GameManager.Instance.MainCameraController != null)
                    {
                        GameManager.Instance.MainCameraController.DoScreenShake(intro.landingShakeSettings, null);
                        gullIntroTail.gullIntroLandingShakes++;
                        LogBoth("GULL INTRO landing shake replayed id=" + voice.id + " phase=" + phase + " total=" + gullIntroTail.gullIntroLandingShakes);
                    }
                    break;
                case 10:
                    voice.delayedLandAt = -1f;
                    PlayGullIntroClip(voice, "awaken_feathered", phase);
                    break;
                case 11: PlayGullIntroClip(voice, "awaken_plucked", phase); break;
                case 13:
                    if (voice.animator != null) voice.animator.enabled = true;
                    voice.pumping = false;
                    break;
                }
            }
            catch (Exception error) { GullIntroLogError("phase " + phase + " failed id=" + voice.id + ": " + error.Message); }
        }

        private bool PlayGullIntroClip(GullIntroVoice voice, string clipName, int phase)
        {
            if (voice.animator == null) return false;
            tk2dSpriteAnimationClip clip = voice.animator.GetClipByName(clipName);
            if (clip == null)
            {
                if (voice.clipMisses++ < 4) LogBoth("GULL INTRO clip missing clip=" + clipName + " phase=" + phase + " id=" + voice.id);
                return false;
            }
            voice.animator.Play(clip);
            return true;
        }

        private void PumpGullIntroVoices()
        {
            foreach (GullIntroVoice voice in gullIntroTail.gullIntroVoices.Values)
            {
                if (voice.animator == null) continue;
                if (voice.delayedLandAt > 0f && Time.unscaledTime >= voice.delayedLandAt)
                {
                    voice.delayedLandAt = -1f;
                    PlayGullIntroClip(voice, "land_feathered", 8);
                }
                if (voice.pumping) voice.animator.UpdateAnimation(Time.unscaledDeltaTime);
            }
        }

        private void FinishGullIntroPresentation(int id)
        {
            GullIntroVoice voice;
            if (!gullIntroTail.gullIntroVoices.TryGetValue(id, out voice)) return;
            gullIntroTail.gullIntroVoices.Remove(id);
            if (voice.go != null) UnityEngine.Object.Destroy(voice.go);
            LogBoth("GULL INTRO voice finished id=" + id + " phase=" + voice.phase);
        }

        private void ClearGullIntroPresentation()
        {
            foreach (int id in new List<int>(gullIntroTail.gullIntroVoices.Keys)) FinishGullIntroPresentation(id);
            gullDispatchedPhases.Clear();
            bossIntroPhaseSeen.Clear();
            LogBoth("GULL INTRO summary voices=" + gullIntroTail.gullIntroVoicesCreated + " shakes=" + gullIntroTail.gullIntroLandingShakes);
            gullIntroTail.gullIntroVoicesCreated = gullIntroTail.gullIntroLandingShakes = 0;
            gullIntroTail.gullIntroErrorLogged = false;
        }

        private void GullIntroLogError(string message)
        {
            if (gullIntroTail.gullIntroErrorLogged) return;
            gullIntroTail.gullIntroErrorLogged = true;
            LogBoth("GULL INTRO error: " + message);
        }
    }
}
