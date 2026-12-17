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

        private sealed class MeduziProjectileVisualsState
        {
            internal readonly Dictionary<uint, uint> meduziProjectileSequences = new Dictionary<uint, uint>();
            internal readonly Dictionary<uint, byte[]> meduziProjectilePending = new Dictionary<uint, byte[]>();
            internal readonly Dictionary<uint, float> meduziArcRadius = new Dictionary<uint, float>();
            internal readonly Dictionary<uint, float> meduziArcAge = new Dictionary<uint, float>();
            internal readonly Dictionary<uint, Projectile> meduziArcProjectiles = new Dictionary<uint, Projectile>();
            internal readonly HashSet<uint> meduziArcLogs = new HashSet<uint>();
            internal readonly HashSet<string> meduziProjectileLogs = new HashSet<string>();
            internal readonly List<uint> meduziArcScratch = new List<uint>();
            internal int meduziArcReplayDepth;
        }

        private readonly MeduziProjectileVisualsState meduziVisualsState = new MeduziProjectileVisualsState();

        private readonly Dictionary<uint, byte[]> meduziProjectileLatest = new Dictionary<uint, byte[]>();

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
            byte[] old;
            float radius = arc.m_currentRadius;
            if (meduziProjectileLatest.TryGetValue(id, out old) && old[16] == MeduziPresentationWire.ProjectileArc
                && Mathf.Abs(BitConverter.ToSingle(old, 32) - radius) < 0.125f) return;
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
            meduziProjectileLatest[id] = packet;
            BroadcastWorldPacket(packet);
            LogBoth("meduzi projectile host id=" + id + " kind=" + kind + " reset=" + reset);
        }

        private void HandleMeduziProjectileVisual(byte[] packet)
        {
            if (!MeduziPresentationWire.ValidProjectile(packet, ProtocolRevision)) return;
            uint id = BitConverter.ToUInt32(packet, 12), sequence = BitConverter.ToUInt32(packet, 8), old;
            if (meduziVisualsState.meduziProjectileSequences.TryGetValue(id, out old) && !BossChildrenWire.IsNewer(sequence, old)) return;
            meduziVisualsState.meduziProjectileSequences[id] = sequence;
            if (meduziVisualsState.meduziProjectilePending.Count >= MeduziProjectileVisualLimit && !meduziVisualsState.meduziProjectilePending.ContainsKey(id)) return;
            meduziVisualsState.meduziProjectilePending[id] = packet;
            NetworkProjectile state;
            if (projectilesState.remoteProjectiles.TryGetValue(id, out state)) ApplyMeduziProjectileVisual(id, state.projectile);
        }

        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile)
        {
            if (meduziVisualsState.meduziProjectilePending.Count == 0 || projectile == null) return;
            byte[] packet;
            if (!meduziVisualsState.meduziProjectilePending.TryGetValue(id, out packet)) return;
            if (packet[16] == MeduziPresentationWire.ProjectileUv)
            {
                UVScrollTriggerableInitializer scroll = projectile.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null && projectile.sprite != null) scroll = projectile.sprite.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null)
                {
                    if (meduziVisualsState.meduziProjectileLogs.Add("missing-uv:" + id))
                        LogBoth("meduzi uv replay missing id=" + id + " sprite=" + (projectile.sprite != null ? 1 : 0));
                    return;
                }
                meduziVisualsState.meduziProjectilePending.Remove(id);
                if (packet[17] != 0) scroll.ResetAnimation();
                else
                {
                    MeshRenderer renderer = scroll.GetComponent<MeshRenderer>();
                    if (renderer == null && projectile.sprite != null) renderer = projectile.sprite.GetComponent<MeshRenderer>();
                    if (renderer == null) { meduziVisualsState.meduziProjectilePending[id] = packet; return; }
                    renderer.material.SetFloat("_TimeOffset", BitConverter.ToSingle(packet, 20));
                    renderer.material.SetFloat("_ForcedFrame", -1f);
                    if (meduziVisualsState.meduziProjectileLogs.Add("uv-replay:" + id))
                        LogBoth("meduzi uv replay id=" + id + " offset=" + renderer.material.GetFloat("_TimeOffset").ToString("F4")
                            + " forcedFrame=" + renderer.material.GetFloat("_ForcedFrame").ToString("F0") + " sprite=" + (projectile.sprite != null ? 1 : 0));
                }
                LogBoth("meduzi projectile client id=" + id + " kind=uv reset=" + packet[17]);
                return;
            }
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            bool created = arc == null;
            if (created) arc = projectile.gameObject.AddComponent<BulletArcLightningController>();
            meduziVisualsState.meduziProjectilePending.Remove(id);
            meduziVisualsState.meduziArcProjectiles[id] = projectile;
            meduziVisualsState.meduziArcReplayDepth++;
            try
            {
                // Native line creation only; Update() also damages players and remains disabled.
                if (created)
                    arc.Initialize(new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24)),
                        BitConverter.ToSingle(packet, 28), "Meduzi", BitConverter.ToSingle(packet, 36),
                        BitConverter.ToSingle(packet, 40), BitConverter.ToSingle(packet, 32));
                arc.m_center = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
                arc.m_velocity = BitConverter.ToSingle(packet, 28);
                float startAngle = BitConverter.ToSingle(packet, 36);
                arc.m_startAngle = startAngle;
                // Native Initialize normalizes a wrapped interval into a positive angular span.
                // Do the same on subsequent packets, where Initialize must not recreate the line.
                float endAngle = BitConverter.ToSingle(packet, 40);
                while (endAngle < startAngle) endAngle += 360f;
                arc.m_endAngle = endAngle;
                meduziVisualsState.meduziArcAge[id] = BitConverter.ToSingle(packet, 44);
            }
            catch (Exception exception)
            {
                RetireMeduziArc(id, projectile);
                if (meduziVisualsState.meduziArcLogs.Add(id)) LogBoth("meduzi arc replay failed id=" + id + ": " + exception.Message);
                return;
            }
            finally { meduziVisualsState.meduziArcReplayDepth--; }
            arc.enabled = false;
            meduziVisualsState.meduziArcRadius[id] = BitConverter.ToSingle(packet, 32);
            DrawMeduziArc(id, arc);
            if (meduziVisualsState.meduziArcLogs.Add(id))
            {
                LineRenderer line = arc.GetComponent<LineRenderer>();
                LogBoth("meduzi arc replay id=" + id + " line=" + (line != null ? 1 : 0) + " vertices=" + (line != null ? line.positionCount : 0)
                    + " enabled=" + (arc.enabled ? 1 : 0) + " radius=" + meduziVisualsState.meduziArcRadius[id].ToString("F4"));
            }
        }

        private void TickMeduziProjectileVisuals()
        {
            if (meduziVisualsState.meduziArcRadius.Count == 0) return;
            meduziVisualsState.meduziArcScratch.Clear();
            foreach (uint key in meduziVisualsState.meduziArcRadius.Keys) meduziVisualsState.meduziArcScratch.Add(key);
            for (int i = 0; i < meduziVisualsState.meduziArcScratch.Count; i++)
            {
                uint id = meduziVisualsState.meduziArcScratch[i]; float radius;
                NetworkProjectile state;
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state) || state.projectile == null
                    || !meduziVisualsState.meduziArcRadius.TryGetValue(id, out radius))
                {
                    Projectile orphan;
                    meduziVisualsState.meduziArcProjectiles.TryGetValue(id, out orphan);
                    RetireMeduziArc(id, orphan);
                    continue;
                }
                BulletArcLightningController arc = state.projectile.GetComponent<BulletArcLightningController>();
                if (arc == null) continue;
                float delta = BraveTime.DeltaTime;
                float age;
                if (meduziVisualsState.meduziArcAge.TryGetValue(id, out age)) meduziVisualsState.meduziArcAge[id] = age + delta;
                meduziVisualsState.meduziArcRadius[id] = radius + delta * arc.m_velocity;
                DrawMeduziArc(id, arc);
            }
        }

        private void DrawMeduziArc(uint id, BulletArcLightningController arc)
        {
            if (arc == null) return;
            try { arc.m_currentRadius = meduziVisualsState.meduziArcRadius[id]; arc.UpdateRendering(); }
            catch (Exception exception) { if (meduziVisualsState.meduziArcLogs.Add(id)) LogBoth("meduzi arc render failed: " + exception); }
        }

        private void RetireMeduziArc(uint id, Projectile projectile)
        {
            if (projectile == null)
            {
                meduziVisualsState.meduziArcRadius.Remove(id); meduziVisualsState.meduziArcAge.Remove(id); meduziVisualsState.meduziArcProjectiles.Remove(id);
                return;
            }
            if (!meduziVisualsState.meduziArcProjectiles.ContainsKey(id) && !meduziVisualsState.meduziArcRadius.ContainsKey(id)) return;
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            meduziVisualsState.meduziArcRadius.Remove(id); meduziVisualsState.meduziArcAge.Remove(id); meduziVisualsState.meduziArcProjectiles.Remove(id);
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
            NetworkProjectile state;
            Projectile tracked;
            if (projectilesState.remoteProjectiles.TryGetValue(id, out state)) RetireMeduziArc(id, state.projectile);
            else if (meduziVisualsState.meduziArcProjectiles.TryGetValue(id, out tracked)) RetireMeduziArc(id, tracked);
            meduziVisualsState.meduziProjectileSequences.Remove(id); meduziVisualsState.meduziProjectilePending.Remove(id);
            meduziProjectileLatest.Remove(id); meduziVisualsState.meduziArcRadius.Remove(id); meduziVisualsState.meduziArcAge.Remove(id); meduziVisualsState.meduziArcLogs.Remove(id);
        }

        private void ClearMeduziProjectileVisuals()
        {
            List<uint> retiring = new List<uint>(meduziVisualsState.meduziArcProjectiles.Keys);
            for (int i = 0; i < retiring.Count; i++)
            {
                Projectile projectile = meduziVisualsState.meduziArcProjectiles[retiring[i]];
                RetireMeduziArc(retiring[i], projectile);
            }
            meduziVisualsState.meduziProjectileSequences.Clear(); meduziVisualsState.meduziProjectilePending.Clear();
            meduziProjectileLatest.Clear(); meduziVisualsState.meduziArcRadius.Clear(); meduziVisualsState.meduziArcAge.Clear();
            meduziVisualsState.meduziArcProjectiles.Clear(); meduziVisualsState.meduziArcLogs.Clear(); meduziVisualsState.meduziProjectileLogs.Clear();
        }
    }
}
