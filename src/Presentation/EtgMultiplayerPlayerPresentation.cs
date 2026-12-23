using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

// R8.4 (plan 11.5): the one writer for a remote teammate's presentation.
//
// Before this file, a ghost's body renderer was whatever the instantiated prefab happened to have,
// its gun was enabled by the gun drive and its outline did not exist: three separate places, none
// of which knew about the others.  Here every reason that can hide or flash a remote body is turned
// into one decision per frame, and that decision is applied to the body, the gun and the outline in
// the same place.  The reasons are the plan's: the link (a peer whose samples stopped), the body
// resource, the shooter's own game hiding its body (teleport, spawn, any native reason - the
// receiver mirrors what the shooter is actually drawing), the co-op life state (downed, host
// authoritative and revision-gated), stealth (ability visibility) and readiness.
//
// Two policies are spelled out because the plan asks for them to be defined rather than implied:
//   * Downed does not hide the body.  A downed teammate stays visible (the rescue markers already
//     exist); the state is recorded so a later, stale "visible" can never clear it.
//   * Stealth does not hide the body either: the game's SetIsStealthed only affects AI targeting
//     and plays a VFX, it does not disable a renderer.  Forcing a friendly invisible player visible
//     would be a gameplay change; hiding them would show less than the shooter's own screen.  The
//     state is recorded and reported instead.
// Hurt flash is a tint window driven by the *vitals* channel's real damage counter - a start and an
// end derived from a monotonic sequence, not a per-frame renderer bool and not a private field.
namespace EtgMultiplayer
{
    internal sealed class PlayerPresentationRuntime
    {
        internal const int DeathPresentationOffset = RoomFootprintWire.Offset + RoomFootprintWire.Size;
        internal const int DeathPresentationSize = 5;
        internal const byte DeathPresentationHollow = 1;
        internal const byte DeathPresentationArmorless = 2;
        internal const byte DeathPresentationShip = 4;
        internal const byte DeathPresentationDowned = 8;
        internal const byte DeathPresentationAltCostume = 16;
        internal const byte DeathPresentationOverrideMask = 0x60;
        internal const int DeathPresentationOverrideShift = 5;
        internal const byte OverrideAnimNone = 0;
        internal const byte OverrideAnimRat = 1;
        internal const byte OverrideAnimCormorant = 2;
        internal const byte OverrideAnimPaydayMask = 3;

        internal const float OverrideAnimRetrySeconds = 1f;

        private static void ApplyRemoteHollowPresentation(RemotePresentation state, tk2dBaseSprite body,
            bool hollow, bool visible)
        {
            HollowPosePresentation.ApplyRemoteHollowPresentation(ref state.hollowMaterial, ref state.hollowShaderFlag,
                ref state.hollowTrail, body, hollow, visible);
        }

        private static void ReleaseRemoteHollowPresentation(RemotePresentation state)
        {
            HollowPosePresentation.ReleaseRemoteHollowPresentation(ref state.hollowMaterial, state.hollowShaderFlag,
                ref state.hollowTrail);
        }

        // Reason bits.  Every one of them can only be set through SetPresentationReason, which
        // carries the revision of the channel it came from.
        private const int PresLink = 1 << 0;           // no live, current-floor sample for this peer
        private const int PresBodyResource = 1 << 1;   // no drawable body for this peer
        private const int PresShooterHidden = 1 << 2;  // the shooter's own game is hiding its body
        private const int PresDowned = 1 << 3;         // co-op life: downed (informational, see above)
        private const int PresStealth = 1 << 4;        // ability visibility (informational)
        private const int PresReady = 1 << 5;          // this process has not started / is loading
        internal const int PresReasonCount = 6;
        // Only three reasons actually hide a remote body.  Readiness is recorded but does not:
        // the lobby is exactly where teammates must stay visible, and "no local player" or "wrong
        // floor" is already handled by the ghost lifecycle (the body is gone, not hidden).  Making
        // readiness a hide reason put every pre-session frame into the hidden count, which is the
        // opposite of what the plan's Ready input is for.
        private const int PresHiddenMask = PresLink | PresBodyResource | PresShooterHidden;

        internal readonly Dictionary<int, RemotePresentation> remotePresentations =
            new Dictionary<int, RemotePresentation>();

        private sealed class PlayerPresentationState
        {
            internal readonly List<int> scratchPresentationSlots = new List<int>();
            internal float hideSinceAt;
            internal long presentationStaleIgnored, presentationStealthFrames, presentationTicks;
            // #646：金属皮 shader 的应用/还原/取不到次数。
            internal long metalSkinApplied, metalSkinRestored, metalSkinMissing;
            // Which reason was holding a body hidden, so a large hidden-frame count can be attributed
            // instead of guessed at.
            internal readonly long[] presentationHiddenByReason = new long[PresReasonCount];
            internal float flashSeconds = 0.25f;
        }

        private readonly PlayerPresentationState playerPresentationState = new PlayerPresentationState();

        // 隐藏迟滞（见 `TickPresentation`）：键 = `Peer.assignedSlot`，值 = 该端"开始满足隐藏条件"的时刻。
        private readonly Dictionary<int, float> hideSince = new Dictionary<int, float>();
        private const float HideGraceSeconds = 0.35f;
        private long presentationHiddenFrames, presentationDownedFrames, presentationFlashes, presentationFlips;
        // R10.1: what this end actually applied for a downed peer - the grey frames and the times it
        // really turned a remote gun's renderer off.  Counters of applied presentation, never of
        // intent, so the fixture can compare them with the native colours it reads itself.
        private long presentationDownedGreyFrames, presentationDownedGunHidden;
        // Classify the timing sample only. A local bind or any remote build attempt is
        // cold, even if no sprite was created. Marking never limits later work this frame.
        internal sealed class PlayerOutlineColdFrameMarkerCore
        {
            private bool outlineCreatedThisFrame;
            internal bool IsMarked { get { return outlineCreatedThisFrame; } }
            internal void Mark() { outlineCreatedThisFrame = true; }
            internal void Clear() { outlineCreatedThisFrame = false; }
        }

        internal readonly PlayerOutlineColdFrameMarkerCore playerOutlineColdFrameMarker = new PlayerOutlineColdFrameMarkerCore();
        // Warm-path allocation evidence: the managed heap is sampled around this frame's own work
        // every sixteenth frame and the delta accumulated.  A process-wide before/after over a
        // window cannot attribute anything (the fixture's own polling and Unity allocate far more),
        // while this measures the tick that is being claimed to be allocation-free.
        private long presentationAllocDeltaBytes, presentationAllocSamples;
        private const float HurtFlashSeconds = 0.14f;
        private const float HurtBlinkSeconds = 0.85f;
        private const float HurtBlinkInterval = 0.10f;
        private const float HurtTriggerDedupeSeconds = 0.18f;

        internal void TriggerRemoteHurtPresentation(EtgMultiplayerPlugin.PlayerPresentationPort port, int slot)
        {
            if (slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers) return;
            RemotePresentation state = PresentationFor(slot);
            float now = Time.unscaledTime;
            if (now - state.hurtTriggeredAt < HurtTriggerDedupeSeconds) return;
            state.hurtTriggeredAt = now;
            state.hurtFlashUntil = now + HurtFlashSeconds;
            state.hurtBlinkUntil = now + HurtBlinkSeconds;
            state.flashUntil = now + playerPresentationState.flashSeconds;
            state.flashes++;
            presentationFlashes++;
            GameObject ghost;
            if (port.TryGhost(slot, out ghost) && ghost != null)
            {
                try { AkSoundEngine.PostEvent("Play_CHR_general_hurt_01", ghost); }
                catch (Exception) { }
            }
        }

        internal RemotePresentation PresentationFor(int slot)
        {
            RemotePresentation state;
            if (remotePresentations.TryGetValue(slot, out state)) return state;
            state = new RemotePresentation();
            remotePresentations[slot] = state;
            return state;
        }

        // A channel publishes a reason with the revision it belongs to (pose sequence, co-op life
        // revision, ...).  A datagram that arrives late therefore cannot clear a newer state: the
        // plan's "迟到 Visible 不能覆盖更新的 Downed/AbilityHidden" is this comparison, and the
        // ignored attempts are counted so the check can prove the path was taken.
        private void SetPresentationReason(RemotePresentation state, int reason, bool on, uint revision)
        {
            if (state == null) return;
            int index = ReasonIndex(reason);
            if (revision != 0u && state.reasonRevision[index] != 0u
                && unchecked((int)(revision - state.reasonRevision[index])) < 0)
            {
                playerPresentationState.presentationStaleIgnored++;
                return;
            }
            if (revision != 0u) state.reasonRevision[index] = revision;
            if (on) state.reasons |= reason;
            else state.reasons &= ~reason;
        }

        private static int ReasonIndex(int reason)
        {
            switch (reason)
            {
                case PresLink: return 0;
                case PresBodyResource: return 1;
                case PresShooterHidden: return 2;
                case PresDowned: return 3;
                case PresStealth: return 4;
                default: return 5;
            }
        }

        // Called once per frame from the ghost drive, after the ghosts themselves were updated.
        // Returns the number of bodies whose visibility was written this frame.
        internal int TickPresentation(EtgMultiplayerPlugin.PlayerPresentationPort port, float dt)
        {
            long start = Stopwatch.GetTimestamp();
            bool sampleAlloc = (playerPresentationState.presentationTicks & 15) == 0;
            long heapBefore = sampleAlloc ? GC.GetTotalMemory(false) : 0L;
            port.TickLocalOutline();
            int applied = 0;
            playerPresentationState.presentationTicks++;
            foreach (KeyValuePair<int, EtgMultiplayerPlugin.Peer> kv in port.Peers)
            {
                EtgMultiplayerPlugin.Peer peer = kv.Value;
                GameObject ghost;
                if (!port.TryGhost(kv.Key, out ghost) || ghost == null) continue;
                RemotePresentation state = PresentationFor(peer.assignedSlot);
                uint poseRevision = peer.hasPoseSeq ? peer.poseSeq : 0u;
                // 与 `TickGhosts` 同一份口径（含层号迟滞）：层号不一致在宽限内**不隐藏**，避免
                // "队友一直闪烁"（用户 2026-09-23 现场报，读数 `hiddenBy[link…]` 占绝对多数）。
                bool sameFloorNow = peer.floor == port.CurrentFloor;
                float mismatchNow = port.FloorMismatchSeconds(peer, sameFloorNow);
                bool alive = peer.hasPos && peer.hasIdentity && port.PoseFresh(peer)
                    && (sameFloorNow || mismatchNow < EtgMultiplayerPlugin.PlayerPresentationPort.FloorGraceSeconds);
                SetPresentationReason(state, PresLink, !alive, poseRevision);
                SetPresentationReason(state, PresBodyResource, BodySpriteFor(kv.Key, ghost) == null, 0u);
                SetPresentationReason(state, PresShooterHidden, peer.remoteBodyHidden, poseRevision);
                SetPresentationReason(state, PresStealth, peer.remoteStealthed, poseRevision);
                // Readiness is a real input here: an unloaded level must not be presented as a peer
                // that vanished, and a loaded one must not be presented from a stale reason set.
                bool levelReady = false;
                try
                {
                    GameManager gm = GameManager.Instance;
                    levelReady = gm != null && !gm.IsLoadingLevel;
                }
                catch (Exception) { }
                SetPresentationReason(state, PresReady, !(port.SessionStarted && levelReady), 0u);
                bool lifeDown;
                if (port.TryGetDowned(peer.assignedSlot, out lifeDown))
                {
                    // R10.1 (plan 13.2): the authority's phase decides how this end presents the
                    // peer.  Downed (and the sticky Cancelled) means grey body and no gun on *this*
                    // end too; Recovering means the body is back.  Stale "visible" still cannot
                    // clear it: the reason is stamped with the life revision it came from.
                    SetPresentationReason(state, PresDowned, lifeDown, port.LifeRevision);
                    if (lifeDown) presentationDownedFrames++;
                }
                if (peer.remoteStealthed) playerPresentationState.presentationStealthFrames++;

                // 用户 2026-09-23 三次现场反馈"角色/队友一直闪烁"：实测 `ghostFlips` ≈ **17 次/秒**
                // （与姿态包速率同阶）⇒ 隐藏判据在**逐包抖动**，不是"某一次状态变化"。
                // 这里给"隐藏"统一加**迟滞**：任何隐藏理由要**连续** `HideGraceSeconds` 成立才真的藏，
                // 任一理由一恢复立刻显示。效果：
                //   · 真隐藏（队友在别的层 / 长时间没包）⇒ 0.35s 后照常藏，语义不变；
                //   · 逐包抖动 ⇒ 只在持续超过 0.35s 时才藏 ⇒ 高频闪烁消失。
                bool hideWanted = (state.reasons & PresHiddenMask) != 0;
                if (hideWanted)
                {
                    if (!hideSince.TryGetValue(peer.assignedSlot, out playerPresentationState.hideSinceAt))
                        hideSince[peer.assignedSlot] = Time.unscaledTime;
                }
                else hideSince.Remove(peer.assignedSlot);
                float hiddenFor = 0f;
                if (hideSince.TryGetValue(peer.assignedSlot, out playerPresentationState.hideSinceAt))
                    hiddenFor = Time.unscaledTime - playerPresentationState.hideSinceAt;
                bool visible = !hideWanted || hiddenFor < HideGraceSeconds;
                if ((port.ViewFlags & PastSceneWire.ViewFlags.Ark) != 0
                    && ((port.ViewFlags & PastSceneWire.ViewFlags.AllPlayersHidden) != 0
                        || peer.assignedSlot == 0 && (port.ViewFlags & PastSceneWire.ViewFlags.HostBodyHidden) != 0))
                    visible = false;
                if (!visible)
                {
                    int hiddenBits = state.reasons & PresHiddenMask;
                    for (int i = 0; i < PresReasonCount; i++)
                        if ((hiddenBits & (1 << i)) != 0) playerPresentationState.presentationHiddenByReason[i]++;
                }
                bool changed = visible != state.visible;
                // The flash window: started by a real damage-count increase on the vitals channel
                // and ended by its own deadline, so the receiver never needs a renderer bool.
                EtgMultiplayerPlugin.PlayerPresentationPort.DamageSource vitals = port.DamageAt(peer.assignedSlot);
                if (vitals.Exists)
                {
                    double seen;
                    if (lastFlashDamage.TryGetValue(peer.assignedSlot, out seen))
                    {
                        if (vitals.Taken > seen + 0.001d)
                        {
                            TriggerRemoteHurtPresentation(port, peer.assignedSlot);
                        }
                    }
                    lastFlashDamage[peer.assignedSlot] = vitals.Taken;
                }
                bool flash = Time.unscaledTime < state.flashUntil;
                bool wasVisible = state.visible;
                ApplyPresentation(port, kv.Key, ghost, peer, state, visible, flash, lifeDown, changed);
                // 用户 2026-09-23 现场报"队友一直闪烁"：**把闪烁变成可测量的量** —— 每帧统计
                // "可见性真的翻转了"的次数（不是隐藏帧数，因为一段连续隐藏只算一次翻转）。
                if (visible != wasVisible) presentationFlips++;
                state.visible = visible;
                state.applied++;
                applied++;
                if (!visible) presentationHiddenFrames++;
            }
            // A frame counts as warm unless an outline was created in it; the cold ones are
            // measured and reported separately.
            port.RecordOutlineCpu((float)((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency),
                !playerOutlineColdFrameMarker.IsMarked);
            playerOutlineColdFrameMarker.Clear();
            // P5-25②：他人视图的 meter 表现（燃烧的火星/火苗、愤怒的黑烟）。放在轮廓 CPU 记账
            // **之后**：这一段是状态表现，不该被算进 outline 的温路径样本。
            port.TickMeterPresentation(dt);
            if (sampleAlloc)
            {
                presentationAllocDeltaBytes += GC.GetTotalMemory(false) - heapBefore;
                presentationAllocSamples++;
            }
            return applied;
        }

        internal readonly Dictionary<int, double> lastFlashDamage = new Dictionary<int, double>();

        // The single place a remote body, its gun and its outline are made visible or invisible.
        private void ApplyPresentation(EtgMultiplayerPlugin.PlayerPresentationPort port, int key, GameObject ghost,
            EtgMultiplayerPlugin.Peer peer, RemotePresentation state,
            bool visible, bool flash, bool downed, bool changed)
        {
            try
            {
                bool hurtBlinkOff = !downed && visible && Time.unscaledTime < state.hurtBlinkUntil
                    && (Mathf.FloorToInt((Time.unscaledTime - state.hurtTriggeredAt) / HurtBlinkInterval) & 1) == 1;
                bool drawVisible = visible && !hurtBlinkOff;
                tk2dBaseSprite body = BodySpriteFor(key, ghost);
                if (body != null)
                {
                    Renderer renderer = body.renderer;
                    if (renderer != null && renderer.enabled != drawVisible) renderer.enabled = drawVisible;
                    Color tint = !downed && flash ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
                    if (body.color != tint) body.color = tint;
                    if (downed && visible) presentationDownedGreyFrames++;
                    // 只在状态变化时动材质：`.material` 会克隆、`.shader.name` 是字符串比较，
                    // 每帧无条件跑一遍是白花的热路径开销。
                    if (metalSkinLast.ContainsKey(key) ? metalSkinLast[key] != peer.remoteMetalSkin
                        : peer.remoteMetalSkin)
                        ApplyRemoteMetalSkin(key, body, peer.remoteMetalSkin);
                    ApplyRemoteHollowPresentation(state, body, peer.remoteHollow, drawVisible);
                }
                port.EnsureRemoteOutline(peer.assignedSlot, body, peer.charIdentity);
                port.SetRemoteOutlineVisible(peer.assignedSlot, drawVisible && port.HighlightTeammates);
                port.ApplyScarfVisibility(peer.assignedSlot, drawVisible);
                if (SetRemoteGunVisible(port, peer, ghost, drawVisible && !downed) && downed)
                    presentationDownedGunHidden++;
            }
            catch (Exception) { }
        }

        // #646：对端身体此刻是否处在金属皮 shader 下。原生那次是
        // `usesOverrideMaterial = true` + `SetOverrideShader("Brave/ItemSpecific/MetalSkinShader")`
        // （`decompiled/ReflectShieldPlayerItem.cs:26-27`），收尾 `ClearOverrideShader` +
        // 恢复 `usesOverrideMaterial`（`:42-45`）。这里只切 ghost 自己那份 renderer 的 shader，
        // 不碰共享 collection 材质。
        //
        // 原 shader 按槽位记住一次：解除时还原成**它自己原来那份**，
        // 不写死成某个默认名（角色/皮肤不同，默认 shader 也可能不同）。
        internal readonly Dictionary<int, Shader> metalSkinOriginalShader = new Dictionary<int, Shader>();
        // 上一次已应用的状态；缺项 = 还没应用过（默认 false）。
        internal readonly Dictionary<int, bool> metalSkinLast = new Dictionary<int, bool>();

        private void ApplyRemoteMetalSkin(int slot, tk2dBaseSprite body, bool active)
        {
            if (body == null || body.renderer == null) return;
            Material material = body.renderer.material;
            if (material == null || material.shader == null) return;
            Shader original;
            bool known = metalSkinOriginalShader.TryGetValue(slot, out original);
            if (active)
            {
                if (material.shader.name == EtgMultiplayerPlugin.PlayerPresentationPort.MetalShaderName) return;
                Shader shader = ShaderCache.Acquire(EtgMultiplayerPlugin.PlayerPresentationPort.MetalShaderName);
                if (shader == null) { playerPresentationState.metalSkinMissing++; return; }
                if (!known) metalSkinOriginalShader[slot] = material.shader;
                material.shader = shader;
                metalSkinLast[slot] = true;
                playerPresentationState.metalSkinApplied++;
                return;
            }
            metalSkinLast[slot] = false;
            // 不生效：只有确实被我们换过才还原。
            if (!known || material.shader.name != EtgMultiplayerPlugin.PlayerPresentationPort.MetalShaderName) return;
            material.shader = original;
            metalSkinOriginalShader.Remove(slot);
            playerPresentationState.metalSkinRestored++;
        }

        internal readonly Dictionary<int, GhostBody> ghostBodies = new Dictionary<int, GhostBody>();

        internal GhostBody GhostBodyFor(int key, GameObject ghost)
        {
            GhostBody cached;
            if (ghostBodies.TryGetValue(key, out cached) && cached.ghost == ghost) return cached;
            GhostBody body = new GhostBody();
            body.ghost = ghost;
            body.animator = FindBodyAnimator(ghost);
            body.animatorSprite = body.animator != null ? body.animator.GetComponent<tk2dBaseSprite>() : null;
            body.sprite = body.animatorSprite != null ? body.animatorSprite : ghost.GetComponentInChildren<tk2dBaseSprite>(true);
            ghostBodies[key] = body;
            return body;
        }

        private static tk2dSpriteAnimator FindBodyAnimator(GameObject ghost)
        {
            if (ghost == null) return null;
            tk2dSpriteAnimator[] animators = ghost.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
                if (animators[i].gameObject.name == "PlayerSprite") return animators[i];
            int best = 0;
            tk2dSpriteAnimator bestAnimator = null;
            for (int i = 0; i < animators.Length; i++)
            {
                int n = (animators[i].Library != null && animators[i].Library.clips != null)
                    ? animators[i].Library.clips.Length : 0;
                if (n > best) { best = n; bestAnimator = animators[i]; }
            }
            return bestAnimator;
        }

        internal static tk2dBaseSprite FindBodySprite(GameObject ghost)
        {
            tk2dSpriteAnimator animator = FindBodyAnimator(ghost);
            if (animator != null)
            {
                tk2dBaseSprite sprite = animator.GetComponent<tk2dBaseSprite>();
                if (sprite != null) return sprite;
            }
            return ghost != null ? ghost.GetComponentInChildren<tk2dBaseSprite>(true) : null;
        }

        internal tk2dBaseSprite BodySpriteFor(int key, GameObject ghost)
        {
            if (ghost == null) return null;
            return GhostBodyFor(key, ghost).sprite;
        }

        // The gun drive owns *which* gun is drawn; this is only the visibility half of it, so the
        // two never disagree about a hidden body holding a visible gun.  Returns true when this call
        // really changed a renderer, which is what the downed-presentation counter reports.
        private static bool SetRemoteGunVisible(EtgMultiplayerPlugin.PlayerPresentationPort port, EtgMultiplayerPlugin.Peer peer,
            GameObject ghost, bool visible)
        {
            // #225: both hands of a dual pair are one visibility decision; the rule itself lives in
            // the gun drive so a hidden/downed body can never keep one gun of the pair visible.
            if ((port.ViewFlags & PastSceneWire.ViewFlags.Ark) != 0
                && (port.ViewFlags & PastSceneWire.ViewFlags.GunsHidden) != 0) visible = false;
            return port.SetRemoteGunVisualsVisible(peer, ghost, visible && !peer.remotePetting);
        }

        internal void ReleasePresentation(EtgMultiplayerPlugin.PlayerPresentationPort port, int slot)
        {
            if (slot < 0) return;
            port.ReleasePlayerCosmicBody(slot);
            RemotePresentation presentation;
            if (remotePresentations.TryGetValue(slot, out presentation))
            {
                if (presentation.ghostMaterial != null) port.RestoreGhostFormMaterial(presentation);
                ReleaseRemoteHollowPresentation(presentation);
            }
            remotePresentations.Remove(slot);
            lastFlashDamage.Remove(slot);
            Shader originalMetalShader;
            if (metalSkinOriginalShader.TryGetValue(slot, out originalMetalShader) && originalMetalShader != null)
            {
                GhostBody cachedBody;
                if (ghostBodies.TryGetValue(slot, out cachedBody) && cachedBody != null && cachedBody.sprite != null && cachedBody.sprite.renderer != null)
                {
                    Material bodyMaterial = cachedBody.sprite.renderer.material;
                    if (bodyMaterial != null && bodyMaterial.shader != null
                        && bodyMaterial.shader.name == EtgMultiplayerPlugin.PlayerPresentationPort.MetalShaderName)
                        bodyMaterial.shader = originalMetalShader;
                }
            }
            metalSkinOriginalShader.Remove(slot);
            metalSkinLast.Remove(slot);
            hideSince.Remove(slot);
            // #643：这一槽位的围巾副本与 seq 记忆跟着身体一起退役（换人/换层/退会/销毁）。
            port.ReleaseScarfMesh(slot);
            port.ReleaseRemoteOutline(slot, "peer-gone", true);
        }

        internal string DescribePresentation(EtgMultiplayerPlugin.PlayerPresentationPort port)
        {
            int visible = 0, stateCount = 0;
            foreach (KeyValuePair<int, RemotePresentation> kv in remotePresentations)
            {
                stateCount++;
                if (kv.Value.visible) visible++;
            }
            return "pres=vis" + visible + "/" + stateCount + ":hiddenFrames" + presentationHiddenFrames
                + ":hiddenBy[link" + playerPresentationState.presentationHiddenByReason[0] + " body" + playerPresentationState.presentationHiddenByReason[1]
                + " shooter" + playerPresentationState.presentationHiddenByReason[2] + " ready" + playerPresentationState.presentationHiddenByReason[5] + "]"
                + ":stealthFrames" + playerPresentationState.presentationStealthFrames + ":downedFrames" + presentationDownedFrames
                + ":downedGrey" + presentationDownedGreyFrames + ":downedGunHidden" + presentationDownedGunHidden
                + ":flash" + presentationFlashes + ":flips" + presentationFlips
                + ":nudges" + port.FrameNudges + ":wouldRestart" + port.FrameWouldRestart + ":stale" + playerPresentationState.presentationStaleIgnored
                + ":ticks" + playerPresentationState.presentationTicks + ":alloc" + presentationAllocDeltaBytes
                + "/" + presentationAllocSamples
                // R10.3（协议 46）：远端两个颜色通道的落地情况（应用次数/材质缺属性/值变化次数）。
                + " bodyOverride=" + port.OverrideColorApplied + "/" + port.OverrideColorMissing
                + "/" + port.OverrideColorChanges
                + " bodyFlat=" + port.FlatColorApplied + "/" + port.FlatColorMissing
                + "/" + port.FlatColorChanges + " " + port.DescribeOutlines();
        }
    }

    internal sealed class RemotePresentation
    {
        public int reasons;
        public readonly uint[] reasonRevision = new uint[PlayerPresentationRuntime.PresReasonCount];
        public bool visible = true;
        public float flashUntil;
        public float hurtTriggeredAt = -10f;
        public float hurtFlashUntil;
        public float hurtBlinkUntil;
        public long flashes;
        public long applied;
        public Material ghostMaterial;
        public float ghostShaderFlag;
        public Material hollowMaterial;
        public float hollowShaderFlag;
        public PlayerShotAfterImage hollowTrail;
    }

    // The body sprite and its animator, resolved once per ghost.  GetComponentsInChildren
    // allocates an array, and doing it per frame inside the presentation tick is exactly how
    // "the warm path allocates nothing" stops being true - the tick-scoped measurement below
    // caught 344B/frame before this cache existed.
    internal sealed class GhostBody
    {
        public GameObject ghost;
        public tk2dBaseSprite sprite;
        public tk2dBaseSprite animatorSprite;
        public tk2dSpriteAnimator animator;
    }
}
