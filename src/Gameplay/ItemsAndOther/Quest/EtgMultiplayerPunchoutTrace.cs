using System;
using System.Globalization;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool punchoutTraceHooksInstalled;
        private LocalPunchoutTrace localPunchoutTrace;

        private static void InstallPunchoutTraceHooks(Harmony harmony)
        {
            Type plugin = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(PunchoutPlayerController), "UpdateInput"),
                postfix: new HarmonyMethod(plugin, "PunchoutBufferPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PunchoutPlayerController.PlayerPunchState), "CanHitOpponent"),
                postfix: new HarmonyMethod(plugin, "PunchoutCheckPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PunchoutPlayerController.PlayerSuperState), "CanHitOpponent"),
                postfix: new HarmonyMethod(plugin, "PunchoutCheckPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PunchoutPlayerController.PlayerBlockState), "Bonk"),
                postfix: new HarmonyMethod(plugin, "PunchoutBlockPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PunchoutController), "Update"),
                postfix: new HarmonyMethod(plugin, "PunchoutFramePostfix"));
        }

        private void BeginLocalPunchoutTrace()
        {
            EndLocalPunchoutTrace("replace");
            if (!punchoutTraceHooksInstalled || fileLog == null || parallelPunchoutLocal == null
                || parallelPunchoutLocal.Player == null || parallelPunchoutLocal.Opponent == null) return;
            localPunchoutTrace = new LocalPunchoutTrace(this, parallelPunchoutLocal);
        }

        private void EndLocalPunchoutTrace(string reason)
        {
            LocalPunchoutTrace trace = localPunchoutTrace;
            if (trace == null) return;
            localPunchoutTrace = null;
            trace.Flush();
            WriteFileLog(trace.key + " exit frame=" + Time.frameCount + " reason=" + reason, false);
        }

        private static void PunchoutBufferPostfix(PunchoutPlayerController __instance, float[] ___m_inputLastPressed)
        {
            LocalPunchoutTrace trace = Instance == null ? null : Instance.localPunchoutTrace;
            if (trace != null && trace.game != null && ReferenceEquals(__instance, trace.game.Player))
                trace.SampleInput(___m_inputLastPressed);
        }

        private static void PunchoutCheckPostfix(PunchoutGameActor.BasicAttackState __instance, bool __result)
        {
            LocalPunchoutTrace trace = Instance == null ? null : Instance.localPunchoutTrace;
            if (trace == null) return;
            trace.EnsureFrame();
            if (ReferenceEquals(__instance, trace.playerAtInput.state))
                trace.canHit = __result;
        }

        private static void PunchoutBlockPostfix(PunchoutPlayerController.PlayerBlockState __instance)
        {
            LocalPunchoutTrace trace = Instance == null ? null : Instance.localPunchoutTrace;
            if (trace != null && trace.game != null && ReferenceEquals(__instance.Actor, trace.game.Player))
            {
                trace.EnsureFrame();
                trace.bonk = true;
            }
        }

        private static void PunchoutFramePostfix(PunchoutController __instance)
        {
            LocalPunchoutTrace trace = Instance == null ? null : Instance.localPunchoutTrace;
            if (trace != null && ReferenceEquals(__instance, trace.game)) trace.FinishFrame();
        }

        private struct PunchoutPose
        {
            public readonly PunchoutGameActor.State state;
            public readonly float health;
            private readonly string clip;
            private readonly int frame;

            public PunchoutPose(PunchoutGameActor actor)
            {
                state = actor.state;
                health = actor.Health;
                tk2dSpriteAnimator animator = actor.spriteAnimator;
                clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
                frame = clip == null ? -1 : animator.CurrentFrame;
            }

            public override string ToString()
            {
                return (state == null ? "idle" : state.GetType().Name) + "/" + (clip ?? "-") + ":" + frame
                    + "/hp" + health.ToString("0.#", CultureInfo.InvariantCulture);
            }
        }

        private sealed class LocalPunchoutTrace
        {
            public readonly PunchoutController game;
            public readonly string key;
            public int raw, polls;
            public PunchoutPose playerAtInput;
            public bool? canHit;
            public bool bonk;
            private readonly EtgMultiplayerPlugin owner;
            private readonly StringBuilder events = new StringBuilder();
            private readonly float[] ages = new float[MinigameActionCount];
            private float[] nativeAges;
            private int inputFrame;
            private PunchoutPose ratAtInput;
            private int pending, attackFrame = -1, stars;
            private float scale, exhaust;
            private string stage, peak;
            private int phase, firstFrame, frames, longFrames, details;
            private float elapsed, scaled, maxDelta;

            public LocalPunchoutTrace(EtgMultiplayerPlugin owner, PunchoutController game)
            {
                this.owner = owner;
                this.game = game;
                key = "PUNCHOUT-LOCAL slot=" + owner.mySlot + " sid=" + owner.parallelPunchoutActiveSessionId;
                owner.WriteFileLog(key + " enter frame=" + Time.frameCount + " bufferMs=" + game.Player.InputBufferTime * 1000f
                    + " bits=0:dodgeL,1:dodgeR,2:block,3:duck,4:punchL,5:punchR,6:super", false);
            }

            // Polls precede the buffer postfix, and FinishFrame may have been skipped.
            public void EnsureFrame()
            {
                int frame = Time.frameCount;
                if (inputFrame == frame) return;
                ClearFrame();
                inputFrame = frame;
            }

            public void SampleInput(float[] buffer)
            {
                EnsureFrame();
                if (buffer == null || buffer.Length < MinigameActionCount || game.Player == null || game.Opponent == null)
                {
                    ClearFrame();
                    return;
                }
                nativeAges = buffer;
                Array.Copy(buffer, ages, MinigameActionCount);
                playerAtInput = new PunchoutPose(game.Player);
                ratAtInput = new PunchoutPose(game.Opponent);
                stars = game.Player.Stars;
                exhaust = game.Player.CurrentExhaust;
                scale = Time.timeScale;
                string current = game.Player.IsDead || game.Opponent.IsDead || playerAtInput.state is PunchoutPlayerController.WinState
                    || ratAtInput.state is PunchoutAIActor.WinState || ratAtInput.state is PunchoutAIActor.EscapeState
                    || owner.parallelPunchoutPendingOutcome != MinigameOutcome.None ? "outro"
                    : PunchoutController.InTutorial ? "tutorial" : ratAtInput.state is PunchoutAIActor.IntroState ? "intro"
                    : ratAtInput.state is PunchoutAIActor.PhaseTransitionState ? "transition" : "fight";
                if (current != stage || phase != game.Opponent.Phase) Flush();
                stage = current;
                phase = game.Opponent.Phase;
            }

            public void FinishFrame()
            {
                int frame = Time.frameCount;
                if (frames++ == 0) firstFrame = frame;
                float delta = Time.unscaledDeltaTime;
                elapsed += delta;
                scaled += BraveTime.DeltaTime;
                if (delta > 0.05f) longFrames++;
                bool newPeak = delta > 0.05f && delta > maxDelta;
                maxDelta = Math.Max(maxDelta, delta);
                // Update can run without UpdateInput. Keep wall timing, never reuse a stale native buffer.
                if (nativeAges == null || inputFrame != frame || game == null || game.Player == null || game.Opponent == null)
                {
                    pending = 0;
                    if (newPeak) peak = "f=" + frame + " noInput";
                    ClearFrame();
                    if (elapsed >= 1f) Flush();
                    return;
                }
                int ready = 0, left = 0;
                for (int action = 0; action < MinigameActionCount; action++)
                {
                    if (ages[action] < game.Player.InputBufferTime) ready |= 1 << action;
                    if (nativeAges[action] < game.Player.InputBufferTime) left |= 1 << action;
                }
                int expired = pending & ~ready;
                int consumed = ready & ~left;
                pending = left;
                bool changed = raw != 0 || consumed != 0 || expired != 0 || canHit.HasValue || bonk
                    || playerAtInput.health != game.Player.Health || ratAtInput.health != game.Opponent.Health;
                bool emit = changed && ++details <= 8;
                if (emit || newPeak)
                {
                    string ageMs = "";
                    for (int action = 0; action < MinigameActionCount; action++)
                        if (((ready | expired) & (1 << action)) != 0)
                            ageMs += action + ":" + (ages[action] * 1000f).ToString("0.##", CultureInfo.InvariantCulture) + ",";
                    PunchoutGameActor.BasicAttackState attack = playerAtInput.state as PunchoutGameActor.BasicAttackState;
                    string check = canHit.HasValue && attack != null ? (canHit.Value ? "1" : "0") + "@" + attackFrame
                        + ":" + attack.DamageFrame : "-";
                    string detail = string.Format(CultureInfo.InvariantCulture,
                        "f={0} dtMs={1:0.##} braveMs={2:0.##} scale={3:0.###} paused={4} focused={5} waitSlot={6} watch={7:0.###}"
                        + " polls={8} raw={9} ready={10} used={11} left={12} expired={13} ageMs={14} canHit={15} bonk={16}"
                        + " player={17}>{18} rat={19}>{20} stars={21}>{22} exhaust={23:0.##}>{24:0.##}",
                        frame, delta * 1000f, BraveTime.DeltaTime * 1000f, scale, GameManager.HasInstance && GameManager.Instance.IsPaused,
                        Application.isFocused, owner.reconnectWait.Slot, owner.superhotApplied ? owner.superhotMultiplier : 1f,
                        polls, raw, ready, consumed, left, expired, ageMs, check, bonk,
                        playerAtInput, new PunchoutPose(game.Player), ratAtInput, new PunchoutPose(game.Opponent),
                        stars, game.Player.Stars, exhaust, game.Player.CurrentExhaust);
                    if (emit) events.Append(" [").Append(detail).Append(']');
                    if (newPeak) peak = emit ? "f=" + frame : detail;
                }
                if (game.Player.state is PunchoutGameActor.BasicAttackState && !ReferenceEquals(game.Player.state, playerAtInput.state))
                    attackFrame = frame;
                ClearFrame();
                if (elapsed >= 1f) Flush();
            }

            private void ClearFrame()
            {
                nativeAges = null;
                playerAtInput = ratAtInput = default(PunchoutPose);
                polls = raw = 0;
                canHit = null;
                bonk = false;
            }

            public void Flush()
            {
                if (frames == 0) return;
                owner.WriteFileLog(string.Format(CultureInfo.InvariantCulture,
                    "{0} stage={1} phase={2} first={3} frames={4} wallMs={5:0.#} braveMs={6:0.#} over50={7} maxMs={8:0.##} omitted={9} peak=[{10}]{11}",
                    key, stage, phase, firstFrame, frames, elapsed * 1000f, scaled * 1000f, longFrames,
                    maxDelta * 1000f, Math.Max(0, details - 8), peak, events), false);
                frames = longFrames = details = 0;
                elapsed = scaled = maxDelta = 0f;
                peak = null;
                events.Length = 0;
            }
        }
    }
}
