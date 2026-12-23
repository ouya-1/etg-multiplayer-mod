using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    using PhaseWire = EtgMultiplayer.EtgMultiplayerPlugin.PacketValidationValues;

    internal static class SpectrePhaseFlow
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct SpectresBytes
        {
            [FieldOffset(0)] public uint U;
            [FieldOffset(0)] public ushort H;
            [FieldOffset(0)] public float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }

            public void Write2(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
            }
        }

        // Host-authoritative replay of the Spectre's native attack cycle
        // (SpectreTeleportBehavior).  The main body's position, animation and
        // visibility already arrive through the regular enemy snapshot; this
        // message carries the cycle PHASE so clients can replay the parts the
        // frozen dummy cannot derive on its own:
        //   - the HauntCopies (分身) activating and orbiting the target,
        //   - the AIShooter gun/hand renderers switching off for the cycle,
        //   - the shadow sprites fading in and out with the teleport clips.
        //
        //  [8..9]  ushort enemyId
        //  [10]    phase   0 None, 1 TeleportOut, 2 Gone1, 3 HauntIn,
        //                  4 Haunt, 5 HauntOut, 6 Gone2, 7 TeleportIn
        //  [11]    count   spectres in the formation (main body + copies)
        //  [12..15] float  hauntAngle (degrees, host-decided)
        //  [16..19] uint   per-enemy revision (monotonic; drops stale packets)
        internal const byte MsgSpectrePhase = 0x81;

        private static readonly FieldInfo SpectreStateField =
            AccessTools.Field(typeof(SpectreTeleportBehavior), "m_state");
        private static readonly FieldInfo SpectreAngleField =
            AccessTools.Field(typeof(SpectreTeleportBehavior), "m_hauntAngle");

        internal sealed class SpectrePhaseBroadcast
        {
            public byte phase;
            public float angle;
            public byte count;
            public uint revision;
            public float enteredAt;
            public float lastSent = -99f;
        }

        internal sealed class ClientSpectreView
        {
            public byte phase;
            public float angle;
            public byte count;
            public uint revision;
            public byte appliedPhase = 255;
            public bool resolved;
            public SpectreTeleportBehavior behavior;   // the dummy's own prefab component
            public AIShooter shooter;
            public tk2dBaseSprite mainShadow;
            public AIAnimator[] copies = new AIAnimator[0];
            public tk2dBaseSprite[] copyShadows;
        }

        // The private enemy records stay with the plugin. Neither a client adapter
        // nor any presentation helper has a transport or a publication method.
        internal interface IHost<TEnemy>
        {
            AIActor Actor(TEnemy enemy);
            void Publish(byte[] packet);
        }

        internal interface IClient<TEnemy>
        {
            AIActor Actor(TEnemy enemy);
            byte ClipIndex(TEnemy enemy);
            byte FrameIndex(TEnemy enemy);
            bool Flip(TEnemy enemy);
            bool IsEnemyTombstoned(int id);
            bool IsPresented(tk2dBaseSprite sprite);
            void LogBoth(string message);
        }

        // The teleport behavior is not a component: it lives inside the
        // BehaviorSpeculator's attack list, possibly nested in groups.
        private static SpectreTeleportBehavior FindSpectreBehavior(AttackBehaviorBase attack)
        {
            if (attack is SpectreTeleportBehavior) return (SpectreTeleportBehavior)attack;
            IAttackBehaviorGroup group = attack as IAttackBehaviorGroup;
            if (group != null)
                for (int i = 0; i < group.Count; i++)
                {
                    SpectreTeleportBehavior found = FindSpectreBehavior(group.GetAttackBehavior(i));
                    if (found != null) return found;
                }
            return null;
        }

        private static SpectreTeleportBehavior FindSpectreBehavior(AIActor actor)
        {
            if (actor == null || actor.behaviorSpeculator == null
                || actor.behaviorSpeculator.AttackBehaviors == null) return null;
            foreach (AttackBehaviorBase attack in actor.behaviorSpeculator.AttackBehaviors)
            {
                SpectreTeleportBehavior found = FindSpectreBehavior(attack);
                if (found != null) return found;
            }
            return null;
        }

        // ---------- host: poll the live behavior and broadcast transitions ----------

        internal static void TickHost<TEnemy, TPort>(TPort port, Dictionary<int, TEnemy> enemyStates,
            Dictionary<int, SpectrePhaseBroadcast> ledger, Dictionary<int, SpectreTeleportBehavior> behaviors,
            ref float pollTimer, float dt) where TPort : struct, IHost<TEnemy>
        {
            pollTimer -= dt;
            if (pollTimer > 0f) return;
            pollTimer = 0.1f;

            foreach (KeyValuePair<int, TEnemy> kv in enemyStates)
            {
                AIActor actor = port.Actor(kv.Value);
                if (actor == null) continue;
                SpectreTeleportBehavior behavior;
                if (!behaviors.TryGetValue(kv.Key, out behavior))
                {
                    try { behavior = FindSpectreBehavior(actor); }
                    catch { behavior = null; }
                    behaviors[kv.Key] = behavior;  // cache the negative too
                }
                if (behavior == null || SpectreStateField == null || SpectreAngleField == null) continue;

                int state;
                try { state = Convert.ToInt32(SpectreStateField.GetValue(behavior)); }
                catch { continue; }
                if (state < 0 || state > 7) continue;
                float angle;
                try { angle = Convert.ToSingle(SpectreAngleField.GetValue(behavior)); }
                catch { angle = 0f; }
                int count = 1 + (behavior.HauntCopies != null ? behavior.HauntCopies.Count : 0);
                if (count > 16) count = 16;

                SpectrePhaseBroadcast entry;
                ledger.TryGetValue(kv.Key, out entry);
                if (entry != null && entry.phase == (byte)state && Mathf.Abs(entry.angle - angle) < 0.01f)
                    continue;
                ledger[kv.Key] = new SpectrePhaseBroadcast
                {
                    phase = (byte)state,
                    angle = angle,
                    count = (byte)count,
                    revision = (entry != null ? entry.revision : 0u) + 1u,
                    enteredAt = Time.unscaledTime
                };
            }

            List<int> drop = null;
            foreach (KeyValuePair<int, SpectrePhaseBroadcast> kv in ledger)
            {
                // Dead/removed enemies stop broadcasting; the client destroys
                // the dummy through the regular enemy-removal path.
                if (!enemyStates.ContainsKey(kv.Key))
                {
                    if (drop == null) drop = new List<int>();
                    drop.Add(kv.Key);
                    continue;
                }
                SpectrePhaseBroadcast entry = kv.Value;
                // The idle phase only needs a few redundant sends; the active
                // cycle keeps resending so one lost datagram cannot freeze a
                // spectre mid-attack on a client.  A never-sent entry
                // (lastSent = -99) must transmit regardless of phase.
                bool neverSent = entry.lastSent < -50f;
                if (entry.phase == 0 && !neverSent && Time.unscaledTime - entry.enteredAt > 2.5f) continue;
                if (!neverSent && Time.unscaledTime - entry.lastSent < 0.5f) continue;
                entry.lastSent = Time.unscaledTime;
                port.Publish(BuildSpectrePhase(kv.Key, entry));
            }
            if (drop != null)
                for (int i = 0; i < drop.Count; i++)
                {
                    ledger.Remove(drop[i]);
                    behaviors.Remove(drop[i]);
                }
        }

        private static byte[] BuildSpectrePhase(int id, SpectrePhaseBroadcast entry)
        {
            byte[] pkt = new byte[PhaseWire.PacketSize];
            new SpectresBytes { U = PhaseWire.Magic }.Write4(pkt, 0);
            pkt[4] = MsgSpectrePhase;
            pkt[5] = 0;
            pkt[6] = 0;
            pkt[7] = PhaseWire.ProtocolRevision;
            new SpectresBytes { H = (ushort)id }.Write2(pkt, 8);
            pkt[10] = entry.phase;
            pkt[11] = entry.count;
            new SpectresBytes { F = entry.angle }.Write4(pkt, 12);
            new SpectresBytes { U = entry.revision }.Write4(pkt, 16);
            return pkt;
        }

        // ---------- client: receive and replay on the frozen dummy ----------

        internal static void Receive(byte[] data, Dictionary<int, ClientSpectreView> clientSpectreViews,
            ref long spectrePhasesReceived, ref long spectreHauntPhasesReceived)
        {
            if (data.Length < PhaseWire.PacketSize) return;
            int id = BitConverter.ToUInt16(data, 8);
            byte phase = data[10];
            byte count = data[11];
            float angle = BitConverter.ToSingle(data, 12);
            uint revision = BitConverter.ToUInt32(data, 16);
            if (phase > 7 || count == 0 || count > 16 || !PhaseWire.IsFinite(angle)) return;
            ClientSpectreView view;
            if (!clientSpectreViews.TryGetValue(id, out view))
            {
                view = new ClientSpectreView();
                clientSpectreViews[id] = view;
            }
            if (revision < view.revision) return;
            if (revision == view.revision && phase == view.phase) return;
            view.phase = phase;
            view.angle = angle;
            view.count = count;
            view.revision = revision;
            spectrePhasesReceived++;
            if (phase >= 3 && phase <= 5) spectreHauntPhasesReceived++;
        }

        internal static void TickClient<TEnemy, TPort>(TPort port, Dictionary<int, TEnemy> enemyStates,
            Dictionary<int, ClientSpectreView> clientSpectreViews) where TPort : struct, IClient<TEnemy>
        {
            if (clientSpectreViews.Count == 0) return;
            List<int> drop = null;
            foreach (KeyValuePair<int, ClientSpectreView> kv in clientSpectreViews)
            {
                TEnemy st;
                if (!enemyStates.TryGetValue(kv.Key, out st) || port.Actor(st) == null)
                {
                    if (port.IsEnemyTombstoned(kv.Key))
                    {
                        if (drop == null) drop = new List<int>();
                        drop.Add(kv.Key);
                    }
                    continue;
                }
                if (!ResolveSpectreView(port, kv.Value, st))
                {
                    if (drop == null) drop = new List<int>();
                    drop.Add(kv.Key);
                    continue;
                }
                ClientSpectreView view = kv.Value;
                if (view.appliedPhase != view.phase)
                    ApplySpectrePhase(port, kv.Key, view, st);
                bool haunt = view.phase >= 3 && view.phase <= 5;
                if (haunt) DriveSpectreHaunt(port, view, st);
                if (view.phase == 1 || view.phase == 3 || view.phase == 5 || view.phase == 7)
                    FadeSpectreShadows(port, view, st);
            }
            if (drop != null)
                for (int i = 0; i < drop.Count; i++) clientSpectreViews.Remove(drop[i]);
        }

        private static bool ResolveSpectreView<TEnemy, TPort>(TPort port, ClientSpectreView view, TEnemy st)
            where TPort : struct, IClient<TEnemy>
        {
            if (view.resolved) return view.behavior != null;
            view.resolved = true;
            try
            {
                view.behavior = FindSpectreBehavior(port.Actor(st));
                if (view.behavior == null) return false;
                view.shooter = port.Actor(st).aiShooter;
                if (port.Actor(st).ShadowObject == null && port.Actor(st).HasShadow)
                {
                    // The dummy's AIActor.Start never ran (its components are
                    // frozen), so the lazily-built blob shadow is missing;
                    // build it through the native generator like Start would.
                    MethodInfo build = typeof(GameActor).GetMethod("GenerateDefaultBlobShadow",
                        BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(float) }, null);
                    if (build != null)
                        build.Invoke(port.Actor(st), new object[] { port.Actor(st).shadowHeightOffset });
                }
                if (port.Actor(st).ShadowObject != null)
                    view.mainShadow = port.Actor(st).ShadowObject.GetComponent<tk2dBaseSprite>();
                view.copies = view.behavior.HauntCopies != null
                    ? view.behavior.HauntCopies.ToArray() : new AIAnimator[0];
            }
            catch (Exception e)
            {
                port.LogBoth("spectre view resolve failed: " + e.Message);
                return false;
            }
            return true;
        }

        private static void ApplySpectrePhase<TEnemy, TPort>(TPort port, int id, ClientSpectreView view, TEnemy st)
            where TPort : struct, IClient<TEnemy>
        {
            byte phase = view.phase;
            view.appliedPhase = phase;
            try
            {
                // Native hides the gun and hands for the whole cycle and only
                // restores them when TeleportIn finishes.
                if (view.shooter != null)
                    view.shooter.ToggleGunAndHandRenderers(phase == 0, "");
                bool haunt = phase >= 3 && phase <= 5;
                // Shadows stay on through the animations and only disappear
                // while the spectre is fully gone (Gone1/Gone2).
                SetSpectreShadowsEnabled(view, phase != 2 && phase != 6);
                SetSpectreCopiesActive<TEnemy, TPort>(port, view, haunt);
                if (haunt)
                {
                    EnsureSpectreCopyShadows(view);
                    DriveSpectreHaunt(port, view, st);
                }
                if (phase == 0) SetSpectreShadowAlpha(view, 1f);
                port.LogBoth("spectre " + id + " phase -> " + phase
                    + " (copies " + (haunt ? "haunting" : "idle") + ")");
            }
            catch (Exception e)
            {
                port.LogBoth("spectre phase apply failed: " + e.Message);
            }
        }

        // Native positions every spectre (main body included) on a circle
        // around the target; because the main body's position is already
        // synced, the copies only need the RELATIVE offset from it, which
        // cancels out both the orbit center and the sprite-pivot correction.
        private static void DriveSpectreHaunt<TEnemy, TPort>(TPort port, ClientSpectreView view, TEnemy st)
            where TPort : struct, IClient<TEnemy>
        {
            if (view.copies.Length == 0 || view.count < 2) return;
            float distance = view.behavior != null ? view.behavior.HauntDistance : 5f;
            if (distance <= 0f || !PhaseWire.IsFinite(distance)) distance = 5f;
            Vector3 main = port.Actor(st).transform.position;
            float step = 360f / view.count;
            Vector2 baseOrbit = BraveMathCollege.DegreesToVector(view.angle, distance);
            for (int i = 1; i < view.count && i <= view.copies.Length; i++)
            {
                AIAnimator copy = view.copies[i - 1];
                if (copy == null) continue;
                Vector2 offset = BraveMathCollege.DegreesToVector(view.angle + step * i, distance) - baseOrbit;
                copy.transform.position = new Vector3(main.x + offset.x, main.y + offset.y, main.y);
                tk2dBaseSprite sprite = null;
                try { sprite = copy.sprite; } catch { }
                if (sprite != null)
                {
                    if (!port.IsPresented(sprite))
                    {
                        ApplySpectreClipFrame(sprite, copy.GetComponent<tk2dSpriteAnimator>(),
                            port.ClipIndex(st), port.FrameIndex(st));
                        sprite.FlipX = port.Flip(st);
                    }
                    sprite.UpdateZDepth();
                }
            }
        }

        private static void ApplySpectreClipFrame(tk2dBaseSprite sprite, tk2dSpriteAnimator animator,
            byte clipIndex, byte frameIndex)
        {
            try
            {
                if (animator == null || animator.Library == null || animator.Library.clips == null
                    || clipIndex >= animator.Library.clips.Length) return;
                tk2dSpriteAnimationClip clip = animator.Library.clips[clipIndex];
                if (clip.frames.Length == 0) return;
                int sid = clip.frames[Mathf.Clamp(frameIndex, 0, clip.frames.Length - 1)].spriteId;
                if (sprite.spriteId != sid) sprite.spriteId = sid;
                if (sprite.renderer != null) sprite.renderer.enabled = true;
            }
            catch (Exception) { }
        }

        private static void FadeSpectreShadows<TEnemy, TPort>(TPort port, ClientSpectreView view, TEnemy st)
            where TPort : struct, IClient<TEnemy>
        {
            if (view.behavior == null || view.behavior.shadowSupport != SpectreTeleportBehavior.ShadowSupport.Fade)
                return;
            float progress = SpectreClipProgress(port, st);
            // The "in" phases fade the shadow up with the clip, the "out"
            // phases fade it down, matching the native ContinuousUpdate.
            float alpha = (view.phase == 3 || view.phase == 7) ? progress : 1f - progress;
            SetSpectreShadowAlpha(view, alpha);
        }

        private static float SpectreClipProgress<TEnemy, TPort>(TPort port, TEnemy st)
            where TPort : struct, IClient<TEnemy>
        {
            try
            {
                tk2dSpriteAnimator pa = port.Actor(st).GetComponent<tk2dSpriteAnimator>();
                if (pa == null) pa = port.Actor(st).GetComponentInChildren<tk2dSpriteAnimator>();
                if (pa != null && pa.Library != null && pa.Library.clips != null
                    && port.ClipIndex(st) < pa.Library.clips.Length)
                {
                    tk2dSpriteAnimationClip clip = pa.Library.clips[port.ClipIndex(st)];
                    if (clip.frames.Length > 0)
                        return Mathf.Clamp01((port.FrameIndex(st) + 1f) / clip.frames.Length);
                }
            }
            catch (Exception) { }
            return 1f;
        }

        private static void SetSpectreCopiesActive<TEnemy, TPort>(TPort port, ClientSpectreView view, bool active)
            where TPort : struct, IClient<TEnemy>
        {
            for (int i = 0; i < view.copies.Length; i++)
            {
                AIAnimator copy = view.copies[i];
                if (copy == null || copy.gameObject == null) continue;
                if (port.IsPresented(copy.sprite)) continue;
                if (copy.gameObject.activeSelf != active)
                    copy.gameObject.SetActive(active);
            }
        }

        private static void EnsureSpectreCopyShadows(ClientSpectreView view)
        {
            if (view.copyShadows != null) return;
            tk2dBaseSprite template = view.mainShadow;
            List<tk2dBaseSprite> shadows = new List<tk2dBaseSprite>();
            for (int i = 0; i < view.copies.Length; i++)
            {
                AIAnimator copy = view.copies[i];
                tk2dBaseSprite clone = null;
                if (copy != null && template != null)
                {
                    try
                    {
                        clone = UnityEngine.Object.Instantiate(template);
                        clone.transform.parent = copy.transform;
                        clone.transform.localPosition = template.transform.localPosition;
                        if (copy.sprite != null) copy.sprite.AttachRenderer(clone);
                        clone.UpdateZDepth();
                    }
                    catch { clone = null; }
                }
                shadows.Add(clone);
            }
            view.copyShadows = shadows.ToArray();
        }

        private static void SetSpectreShadowsEnabled(ClientSpectreView view, bool enabled)
        {
            SetShadowRenderer(view.mainShadow, enabled);
            if (view.copyShadows == null) return;
            for (int i = 0; i < view.copyShadows.Length; i++)
                SetShadowRenderer(view.copyShadows[i], enabled);
        }

        private static void SetShadowRenderer(tk2dBaseSprite shadow, bool enabled)
        {
            if (shadow == null || shadow.renderer == null) return;
            if (shadow.renderer.enabled != enabled) shadow.renderer.enabled = enabled;
        }

        private static void SetSpectreShadowAlpha(ClientSpectreView view, float alpha)
        {
            SetShadowAlpha(view.mainShadow, alpha);
            if (view.copyShadows == null) return;
            for (int i = 0; i < view.copyShadows.Length; i++)
                SetShadowAlpha(view.copyShadows[i], alpha);
        }

        private static void SetShadowAlpha(tk2dBaseSprite shadow, float alpha)
        {
            if (shadow == null) return;
            Color c = shadow.color;
            alpha = Mathf.Clamp01(alpha);
            if (Mathf.Abs(c.a - alpha) > 0.02f)
                shadow.color = new Color(c.r, c.g, c.b, alpha);
        }

        internal static void Clear(Dictionary<int, SpectrePhaseBroadcast> ledger,
            Dictionary<int, SpectreTeleportBehavior> behaviors, Dictionary<int, ClientSpectreView> clientSpectreViews)
        {
            ledger.Clear();
            behaviors.Clear();
            clientSpectreViews.Clear();
        }

        internal static void Remove(int id, Dictionary<int, SpectrePhaseBroadcast> ledger,
            Dictionary<int, SpectreTeleportBehavior> behaviors, Dictionary<int, ClientSpectreView> clientSpectreViews)
        {
            ledger.Remove(id);
            behaviors.Remove(id);
            clientSpectreViews.Remove(id);
        }
    }
}
