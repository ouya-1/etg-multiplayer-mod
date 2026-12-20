using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgMeduziProjectileVisual = MeduziPresentationWire.ProjectileMessage;
        private const int MeduziProjectileVisualLimit = 512;

        private struct MeduziArcReplay
        {
            internal Projectile Projectile;
            internal float Radius;
        }

        private sealed class MeduziProjectileVisualsState
        {
            internal readonly Dictionary<uint, float> lastSentArcRadius = new Dictionary<uint, float>();
            internal readonly Dictionary<uint, uint> meduziProjectileSequences = new Dictionary<uint, uint>();
            internal readonly Dictionary<uint, MeduziPresentationWire.ProjectileVisual> meduziProjectilePending = new Dictionary<uint, MeduziPresentationWire.ProjectileVisual>();
            internal readonly Dictionary<uint, MeduziArcReplay> activeArcs = new Dictionary<uint, MeduziArcReplay>();
            internal readonly HashSet<uint> meduziArcLogs = new HashSet<uint>();
            internal readonly HashSet<string> meduziProjectileLogs = new HashSet<string>();
            internal readonly List<uint> meduziArcScratch = new List<uint>();
            internal int meduziArcReplayDepth;
        }

        private readonly MeduziProjectileVisualsState meduziVisualsState = new MeduziProjectileVisualsState();

        private void InstallMeduziProjectileHooks(Harmony harmony)
        {
            MethodInfo trigger = AccessTools.Method(typeof(UVScrollTriggerableInitializer), "TriggerAnimation");
            MethodInfo reset = AccessTools.Method(typeof(UVScrollTriggerableInitializer), "ResetAnimation");
            if (trigger != null) harmony.Patch(trigger, postfix: new HarmonyMethod(GetType(), "MeduziUvPostfix"));
            if (reset != null) harmony.Patch(reset, postfix: new HarmonyMethod(GetType(), "MeduziUvPostfix"));
            MethodInfo init = AccessTools.Method(typeof(BulletArcLightningController), "Initialize");
            if (init != null) harmony.Patch(init, postfix: new HarmonyMethod(GetType(), "MeduziArcInitializePostfix"));
        }

        public static void MeduziUvPostfix(UVScrollTriggerableInitializer __instance, MethodBase __originalMethod)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            plugin.SendMeduziUv(__instance, __originalMethod.Name == "ResetAnimation");
        }

        private void SendMeduziUv(UVScrollTriggerableInitializer scroll, bool reset)
        {
            // MeduziScream1/2 explicitly resolve this component on Projectile.sprite, not the bullet root.
            Projectile projectile = scroll.GetComponentInParent<Projectile>(); uint id;
            if (projectile == null) return;
            if (!projectilesState.hostProjectileIds.TryGetValue(projectile, out id))
            {
                if (meduziVisualsState.meduziProjectileLogs.Add("uv-unregistered:" + projectile.GetInstanceID()))
                    LogBoth("meduzi uv host unregistered projectile=" + projectile.name + " owner=" + (projectile.Owner == null ? "-" : projectile.Owner.name));
                return;
            }
            float offset = 0f;
            if (!reset && scroll.NumberFrames > 0 && scroll.TimePerFrame > 0f)
            {
                offset = Time.realtimeSinceStartup % (scroll.NumberFrames * scroll.TimePerFrame);
                Renderer renderer = scroll.GetComponent<MeshRenderer>();
                if (renderer == null && projectile.sprite != null) renderer = projectile.sprite.GetComponent<MeshRenderer>();
                if (renderer != null) offset = renderer.material.GetFloat("_TimeOffset");
                if (meduziVisualsState.meduziProjectileLogs.Add("uv-host:" + id))
                    LogBoth("meduzi uv host id=" + id + " reset=" + (reset ? 1 : 0) + " offset=" + offset.ToString("F4") + " sprite=" + (projectile.sprite != null ? 1 : 0));
            }
            meduziVisualsState.lastSentArcRadius.Remove(id);
            SendMeduziProjectileVisual(id, MeduziPresentationWire.ProjectileUv, reset ? (byte)1 : (byte)0, offset, 0f, 0f, 0f, 0f, 0f, 0f);
        }

        public static void MeduziArcInitializePostfix(BulletArcLightningController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziVisualsState.meduziArcReplayDepth > 0 || __instance == null) return;
            Projectile projectile = __instance.GetComponent<Projectile>(); uint id;
            if (projectile == null) return;
            if (plugin.projectilesState.hostProjectileIds.TryGetValue(projectile, out id))
                plugin.CaptureMeduziProjectileVisual(id, projectile);
            else if (plugin.meduziVisualsState.meduziProjectileLogs.Add("arc-unregistered:" + projectile.GetInstanceID()))
                plugin.LogBoth("meduzi arc host unregistered projectile=" + projectile.name + " owner=" + (projectile.Owner == null ? "-" : projectile.Owner.name));
        }

        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile)
        {
            if (!hosting || projectile == null) return;
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            if (arc == null) return;
            float previous;
            float radius = arc.m_currentRadius;
            if (meduziVisualsState.lastSentArcRadius.TryGetValue(id, out previous) && Mathf.Abs(previous - radius) < 0.125f) return;
            meduziVisualsState.lastSentArcRadius[id] = radius;
            SendMeduziProjectileVisual(id, MeduziPresentationWire.ProjectileArc, 0,
                arc.m_center.x, arc.m_center.y,
                arc.m_velocity, radius, arc.m_startAngle,
                arc.m_endAngle, Mathf.Max(0f, radius / Mathf.Max(0.01f, arc.m_velocity)));
        }

        private void SendMeduziProjectileVisual(uint id, byte kind, byte reset,
            float a, float b, float velocity, float radius, float start, float end, float age)
        {
            byte[] packet = new byte[MeduziPresentationWire.ProjectileSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = MsgMeduziProjectileVisual; packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, meduziEventSequenceCore.Next());
            ProjectileWire.WriteUInt32(packet, 12, id);
            packet[16] = kind; packet[17] = reset;
            ProjectileWire.WriteSingle(packet, 20, a);
            ProjectileWire.WriteSingle(packet, 24, b);
            ProjectileWire.WriteSingle(packet, 28, velocity);
            ProjectileWire.WriteSingle(packet, 32, radius);
            ProjectileWire.WriteSingle(packet, 36, start);
            ProjectileWire.WriteSingle(packet, 40, end);
            ProjectileWire.WriteSingle(packet, 44, age);
            ProjectileWire.WriteSingle(packet, 48, 0f);
            BroadcastWorldPacket(packet);
            LogBoth("meduzi projectile host id=" + id + " kind=" + kind + " reset=" + reset);
        }

        private void HandleMeduziProjectileVisual(byte[] packet)
        {
            MeduziPresentationWire.ProjectileVisual visual;
            if (!MeduziPresentationWire.TryReadProjectile(packet, ProtocolRevision, out visual)) return;
            uint id = visual.Id, old;
            if (meduziVisualsState.meduziProjectileSequences.TryGetValue(id, out old) && !BossChildrenWire.IsNewer(visual.Sequence, old)) return;
            meduziVisualsState.meduziProjectileSequences[id] = visual.Sequence;
            if (meduziVisualsState.meduziProjectilePending.Count >= MeduziProjectileVisualLimit && !meduziVisualsState.meduziProjectilePending.ContainsKey(id)) return;
            meduziVisualsState.meduziProjectilePending[id] = visual;
            NetworkProjectile state;
            if (projectilesState.remoteProjectiles.TryGetValue(id, out state)) ApplyMeduziProjectileVisual(id, state.projectile);
        }

        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile)
        {
            if (meduziVisualsState.meduziProjectilePending.Count == 0 || projectile == null) return;
            MeduziPresentationWire.ProjectileVisual visual;
            if (!meduziVisualsState.meduziProjectilePending.TryGetValue(id, out visual)) return;
            if (visual.Kind == MeduziPresentationWire.ProjectileUv)
            {
                UVScrollTriggerableInitializer scroll = projectile.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null && projectile.sprite != null) scroll = projectile.sprite.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null)
                {
                    if (meduziVisualsState.meduziProjectileLogs.Add("missing-uv:" + id))
                        LogBoth("meduzi uv replay missing id=" + id + " sprite=" + (projectile.sprite != null ? 1 : 0));
                    return;
                }
                if (visual.Reset != 0)
                {
                    meduziVisualsState.meduziProjectilePending.Remove(id);
                    scroll.ResetAnimation();
                }
                else
                {
                    MeshRenderer renderer = scroll.GetComponent<MeshRenderer>();
                    if (renderer == null && projectile.sprite != null) renderer = projectile.sprite.GetComponent<MeshRenderer>();
                    if (renderer == null) return;
                    meduziVisualsState.meduziProjectilePending.Remove(id);
                    renderer.material.SetFloat("_TimeOffset", visual.OffsetOrCenterX);
                    renderer.material.SetFloat("_ForcedFrame", -1f);
                    if (meduziVisualsState.meduziProjectileLogs.Add("uv-replay:" + id))
                        LogBoth("meduzi uv replay id=" + id + " offset=" + renderer.material.GetFloat("_TimeOffset").ToString("F4")
                            + " forcedFrame=" + renderer.material.GetFloat("_ForcedFrame").ToString("F0") + " sprite=" + (projectile.sprite != null ? 1 : 0));
                }
                LogBoth("meduzi projectile client id=" + id + " kind=uv reset=" + visual.Reset);
                return;
            }
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            bool created = arc == null;
            if (created) arc = projectile.gameObject.AddComponent<BulletArcLightningController>();
            meduziVisualsState.meduziProjectilePending.Remove(id);
            meduziVisualsState.activeArcs[id] = new MeduziArcReplay { Projectile = projectile, Radius = visual.Radius };
            meduziVisualsState.meduziArcReplayDepth++;
            try
            {
                // Native line creation only; Update() also damages players and remains disabled.
                Vector2 center = new Vector2(visual.OffsetOrCenterX, visual.CenterY);
                if (created) arc.Initialize(center, visual.Velocity, "Meduzi", visual.StartAngle, visual.EndAngle, visual.Radius);
                arc.m_center = center;
                arc.m_velocity = visual.Velocity;
                arc.m_startAngle = visual.StartAngle;
                // Native Initialize normalizes a wrapped interval into a positive angular span.
                // Do the same on subsequent packets, where Initialize must not recreate the line.
                float endAngle = visual.EndAngle;
                while (endAngle < visual.StartAngle) endAngle += 360f;
                arc.m_endAngle = endAngle;
            }
            catch (Exception exception)
            {
                RetireMeduziArc(id, projectile);
                if (meduziVisualsState.meduziArcLogs.Add(id)) LogBoth("meduzi arc replay failed id=" + id + ": " + exception.Message);
                return;
            }
            finally { meduziVisualsState.meduziArcReplayDepth--; }
            arc.enabled = false;
            DrawMeduziArc(id, arc, visual.Radius);
            if (meduziVisualsState.meduziArcLogs.Add(id))
            {
                LineRenderer line = arc.GetComponent<LineRenderer>();
                LogBoth("meduzi arc replay id=" + id + " line=" + (line != null ? 1 : 0) + " vertices=" + (line != null ? line.positionCount : 0)
                    + " enabled=" + (arc.enabled ? 1 : 0) + " radius=" + visual.Radius.ToString("F4"));
            }
        }

        private void TickMeduziProjectileVisuals()
        {
            if (meduziVisualsState.activeArcs.Count == 0) return;
            meduziVisualsState.meduziArcScratch.Clear();
            foreach (uint key in meduziVisualsState.activeArcs.Keys) meduziVisualsState.meduziArcScratch.Add(key);
            for (int i = 0; i < meduziVisualsState.meduziArcScratch.Count; i++)
            {
                uint id = meduziVisualsState.meduziArcScratch[i];
                MeduziArcReplay replay;
                if (!meduziVisualsState.activeArcs.TryGetValue(id, out replay)) continue;
                NetworkProjectile state;
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state) || state.projectile == null)
                {
                    RetireMeduziArc(id, replay.Projectile);
                    continue;
                }
                BulletArcLightningController arc = state.projectile.GetComponent<BulletArcLightningController>();
                if (arc == null) continue;
                replay.Radius += BraveTime.DeltaTime * arc.m_velocity;
                meduziVisualsState.activeArcs[id] = replay;
                DrawMeduziArc(id, arc, replay.Radius);
            }
        }

        private void DrawMeduziArc(uint id, BulletArcLightningController arc, float radius)
        {
            if (arc == null) return;
            try { arc.m_currentRadius = radius; arc.UpdateRendering(); }
            catch (Exception exception) { if (meduziVisualsState.meduziArcLogs.Add(id)) LogBoth("meduzi arc render failed: " + exception); }
        }

        private void RetireMeduziArc(uint id, Projectile projectile)
        {
            if (!meduziVisualsState.activeArcs.Remove(id) || projectile == null) return;
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            if (arc == null) return;
            // This is the projectile's own visual retirement, not a separately fabricated effect.
            // Native OnDespawned zeroes/destroys the LineRenderer and controller. Damage remains
            // owned by the authority; disabling Update never adds a second collision source.
            arc.enabled = false;
            try { arc.OnDespawned(); }
            catch (Exception exception) { LogBoth("meduzi arc retire failed id=" + id + ": " + exception.Message); }
        }

        private void ForgetMeduziProjectileVisual(uint id)
        {
            MeduziArcReplay replay;
            if (meduziVisualsState.activeArcs.TryGetValue(id, out replay)) RetireMeduziArc(id, replay.Projectile);
            meduziVisualsState.meduziProjectileSequences.Remove(id); meduziVisualsState.meduziProjectilePending.Remove(id);
            meduziVisualsState.lastSentArcRadius.Remove(id); meduziVisualsState.meduziArcLogs.Remove(id);
        }

        private void ClearMeduziProjectileVisuals()
        {
            List<uint> retiring = new List<uint>(meduziVisualsState.activeArcs.Keys);
            for (int i = 0; i < retiring.Count; i++)
            {
                RetireMeduziArc(retiring[i], meduziVisualsState.activeArcs[retiring[i]].Projectile);
            }
            meduziVisualsState.meduziProjectileSequences.Clear(); meduziVisualsState.meduziProjectilePending.Clear();
            meduziVisualsState.lastSentArcRadius.Clear(); meduziVisualsState.activeArcs.Clear();
            meduziVisualsState.meduziArcLogs.Clear(); meduziVisualsState.meduziProjectileLogs.Clear();
        }
    }
}
