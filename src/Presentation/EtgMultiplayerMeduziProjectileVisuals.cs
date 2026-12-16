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
        private readonly Dictionary<uint, uint> meduziProjectileSequences = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, byte[]> meduziProjectilePending = new Dictionary<uint, byte[]>();
        private readonly Dictionary<uint, byte[]> meduziProjectileLatest = new Dictionary<uint, byte[]>();
        private readonly Dictionary<uint, float> meduziArcRadius = new Dictionary<uint, float>();
        private readonly Dictionary<uint, float> meduziArcAge = new Dictionary<uint, float>();
        private readonly Dictionary<uint, Projectile> meduziArcProjectiles = new Dictionary<uint, Projectile>();
        private readonly HashSet<uint> meduziArcLogs = new HashSet<uint>();
        private readonly HashSet<string> meduziProjectileLogs = new HashSet<string>();
        private readonly List<uint> meduziArcScratch = new List<uint>();
        private int meduziArcReplayDepth;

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
                if (meduziProjectileLogs.Add("uv-unregistered:" + projectile.GetInstanceID()))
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
                if (meduziProjectileLogs.Add("uv-host:" + id))
                    LogBoth("meduzi uv host id=" + id + " reset=" + (reset ? 1 : 0) + " offset=" + offset.ToString("F4") + " sprite=" + (projectile.sprite != null ? 1 : 0));
            }
            SendMeduziProjectileVisual(id, MeduziPresentationWire.ProjectileUv, reset ? (byte)1 : (byte)0, offset, 0f, 0f, 0f, 0f, 0f, 0f);
        }

        public static void MeduziArcInitializePostfix(BulletArcLightningController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziArcReplayDepth > 0 || __instance == null) return;
            Projectile projectile = __instance.GetComponent<Projectile>(); uint id;
            if (projectile == null) return;
            if (plugin.projectilesState.hostProjectileIds.TryGetValue(projectile, out id))
                plugin.CaptureMeduziProjectileVisual(id, projectile);
            else if (plugin.meduziProjectileLogs.Add("arc-unregistered:" + projectile.GetInstanceID()))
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
            ProjectileWire.WriteUInt32(packet, 8, ++meduziSequence);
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
            if (meduziProjectileSequences.TryGetValue(id, out old) && !BossChildrenWire.IsNewer(sequence, old)) return;
            meduziProjectileSequences[id] = sequence;
            if (meduziProjectilePending.Count >= MeduziProjectileVisualLimit && !meduziProjectilePending.ContainsKey(id)) return;
            meduziProjectilePending[id] = packet;
            NetworkProjectile state;
            if (projectilesState.remoteProjectiles.TryGetValue(id, out state)) ApplyMeduziProjectileVisual(id, state.projectile);
        }

        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile)
        {
            if (meduziProjectilePending.Count == 0 || projectile == null) return;
            byte[] packet;
            if (!meduziProjectilePending.TryGetValue(id, out packet)) return;
            if (packet[16] == MeduziPresentationWire.ProjectileUv)
            {
                UVScrollTriggerableInitializer scroll = projectile.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null && projectile.sprite != null) scroll = projectile.sprite.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null)
                {
                    if (meduziProjectileLogs.Add("missing-uv:" + id))
                        LogBoth("meduzi uv replay missing id=" + id + " sprite=" + (projectile.sprite != null ? 1 : 0));
                    return;
                }
                meduziProjectilePending.Remove(id);
                if (packet[17] != 0) scroll.ResetAnimation();
                else
                {
                    MeshRenderer renderer = scroll.GetComponent<MeshRenderer>();
                    if (renderer == null && projectile.sprite != null) renderer = projectile.sprite.GetComponent<MeshRenderer>();
                    if (renderer == null) { meduziProjectilePending[id] = packet; return; }
                    renderer.material.SetFloat("_TimeOffset", BitConverter.ToSingle(packet, 20));
                    renderer.material.SetFloat("_ForcedFrame", -1f);
                    if (meduziProjectileLogs.Add("uv-replay:" + id))
                        LogBoth("meduzi uv replay id=" + id + " offset=" + renderer.material.GetFloat("_TimeOffset").ToString("F4")
                            + " forcedFrame=" + renderer.material.GetFloat("_ForcedFrame").ToString("F0") + " sprite=" + (projectile.sprite != null ? 1 : 0));
                }
                LogBoth("meduzi projectile client id=" + id + " kind=uv reset=" + packet[17]);
                return;
            }
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            bool created = arc == null;
            if (created) arc = projectile.gameObject.AddComponent<BulletArcLightningController>();
            meduziProjectilePending.Remove(id);
            meduziArcProjectiles[id] = projectile;
            meduziArcReplayDepth++;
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
                meduziArcAge[id] = BitConverter.ToSingle(packet, 44);
            }
            catch (Exception exception)
            {
                RetireMeduziArc(id, projectile);
                if (meduziArcLogs.Add(id)) LogBoth("meduzi arc replay failed id=" + id + ": " + exception.Message);
                return;
            }
            finally { meduziArcReplayDepth--; }
            arc.enabled = false;
            meduziArcRadius[id] = BitConverter.ToSingle(packet, 32);
            DrawMeduziArc(id, arc);
            if (meduziArcLogs.Add(id))
            {
                LineRenderer line = arc.GetComponent<LineRenderer>();
                LogBoth("meduzi arc replay id=" + id + " line=" + (line != null ? 1 : 0) + " vertices=" + (line != null ? line.positionCount : 0)
                    + " enabled=" + (arc.enabled ? 1 : 0) + " radius=" + meduziArcRadius[id].ToString("F4"));
            }
        }

        private void TickMeduziProjectileVisuals()
        {
            if (meduziArcRadius.Count == 0) return;
            meduziArcScratch.Clear();
            foreach (uint key in meduziArcRadius.Keys) meduziArcScratch.Add(key);
            for (int i = 0; i < meduziArcScratch.Count; i++)
            {
                uint id = meduziArcScratch[i]; float radius;
                NetworkProjectile state;
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state) || state.projectile == null
                    || !meduziArcRadius.TryGetValue(id, out radius))
                {
                    Projectile orphan;
                    meduziArcProjectiles.TryGetValue(id, out orphan);
                    RetireMeduziArc(id, orphan);
                    continue;
                }
                BulletArcLightningController arc = state.projectile.GetComponent<BulletArcLightningController>();
                if (arc == null) continue;
                float delta = BraveTime.DeltaTime;
                float age;
                if (meduziArcAge.TryGetValue(id, out age)) meduziArcAge[id] = age + delta;
                meduziArcRadius[id] = radius + delta * arc.m_velocity;
                DrawMeduziArc(id, arc);
            }
        }

        private void DrawMeduziArc(uint id, BulletArcLightningController arc)
        {
            if (arc == null) return;
            try { arc.m_currentRadius = meduziArcRadius[id]; arc.UpdateRendering(); }
            catch (Exception exception) { if (meduziArcLogs.Add(id)) LogBoth("meduzi arc render failed: " + exception); }
        }

        private void RetireMeduziArc(uint id, Projectile projectile)
        {
            if (projectile == null)
            {
                meduziArcRadius.Remove(id); meduziArcAge.Remove(id); meduziArcProjectiles.Remove(id);
                return;
            }
            if (!meduziArcProjectiles.ContainsKey(id) && !meduziArcRadius.ContainsKey(id)) return;
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            meduziArcRadius.Remove(id); meduziArcAge.Remove(id); meduziArcProjectiles.Remove(id);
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
            else if (meduziArcProjectiles.TryGetValue(id, out tracked)) RetireMeduziArc(id, tracked);
            meduziProjectileSequences.Remove(id); meduziProjectilePending.Remove(id);
            meduziProjectileLatest.Remove(id); meduziArcRadius.Remove(id); meduziArcAge.Remove(id); meduziArcLogs.Remove(id);
        }

        private void ClearMeduziProjectileVisuals()
        {
            List<uint> retiring = new List<uint>(meduziArcProjectiles.Keys);
            for (int i = 0; i < retiring.Count; i++)
            {
                Projectile projectile = meduziArcProjectiles[retiring[i]];
                RetireMeduziArc(retiring[i], projectile);
            }
            meduziProjectileSequences.Clear(); meduziProjectilePending.Clear();
            meduziProjectileLatest.Clear(); meduziArcRadius.Clear(); meduziArcAge.Clear();
            meduziArcProjectiles.Clear(); meduziArcLogs.Clear(); meduziProjectileLogs.Clear();
        }
    }
}
