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
        private static readonly FieldInfo ArcCenter = AccessTools.Field(typeof(BulletArcLightningController), "m_center");
        private static readonly FieldInfo ArcVelocity = AccessTools.Field(typeof(BulletArcLightningController), "m_velocity");
        private static readonly FieldInfo ArcRadius = AccessTools.Field(typeof(BulletArcLightningController), "m_currentRadius");
        private static readonly FieldInfo ArcStart = AccessTools.Field(typeof(BulletArcLightningController), "m_startAngle");
        private static readonly FieldInfo ArcEnd = AccessTools.Field(typeof(BulletArcLightningController), "m_endAngle");
        private static readonly MethodInfo ArcDraw = AccessTools.Method(typeof(BulletArcLightningController), "UpdateRendering");
        private static readonly MethodInfo ArcRetire = AccessTools.Method(typeof(BulletArcLightningController), "OnDespawned");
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
            if (!hostProjectileIds.TryGetValue(projectile, out id))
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
            if (plugin == null || !plugin.hosting || plugin.meduziArcReplayDepth > 0 || __instance == null || ArcRadius == null) return;
            Projectile projectile = __instance.GetComponent<Projectile>(); uint id;
            if (projectile == null) return;
            if (plugin.hostProjectileIds.TryGetValue(projectile, out id))
                plugin.CaptureMeduziProjectileVisual(id, projectile);
            else if (plugin.meduziProjectileLogs.Add("arc-unregistered:" + projectile.GetInstanceID()))
                plugin.LogBoth("meduzi arc host unregistered projectile=" + projectile.name + " owner=" + (projectile.Owner == null ? "-" : projectile.Owner.name));
        }

        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile)
        {
            if (!hosting || projectile == null || ArcRadius == null) return;
            BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
            if (arc == null) return;
            byte[] old;
            float radius = (float)ArcRadius.GetValue(arc);
            if (meduziProjectileLatest.TryGetValue(id, out old) && old[16] == MeduziPresentationWire.ProjectileArc
                && Mathf.Abs(BitConverter.ToSingle(old, 32) - radius) < 0.125f) return;
            SendMeduziProjectileVisual(id, MeduziPresentationWire.ProjectileArc, 0,
                ((Vector2)ArcCenter.GetValue(arc)).x, ((Vector2)ArcCenter.GetValue(arc)).y,
                (float)ArcVelocity.GetValue(arc), radius, (float)ArcStart.GetValue(arc),
                (float)ArcEnd.GetValue(arc), Mathf.Max(0f, radius / Mathf.Max(0.01f, (float)ArcVelocity.GetValue(arc))));
        }

        private void SendMeduziProjectileVisual(uint id, byte kind, byte reset,
            float a, float b, float velocity, float radius, float start, float end, float age)
        {
            byte[] packet = new byte[MeduziPresentationWire.ProjectileSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = MsgMeduziProjectileVisual; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(++meduziSequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 12, 4);
            packet[16] = kind; packet[17] = reset;
            float[] values = { a, b, velocity, radius, start, end, age, 0f };
            for (int i = 0; i < values.Length; i++) Array.Copy(BitConverter.GetBytes(values[i]), 0, packet, 20 + i * 4, 4);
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
            if (remoteProjectiles.TryGetValue(id, out state)) ApplyMeduziProjectileVisual(id, state.projectile);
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
                ArcCenter.SetValue(arc, new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24)));
                ArcVelocity.SetValue(arc, BitConverter.ToSingle(packet, 28));
                ArcStart.SetValue(arc, BitConverter.ToSingle(packet, 36));
                ArcEnd.SetValue(arc, BitConverter.ToSingle(packet, 40));
                // Native Initialize normalizes a wrapped interval into a positive angular span.
                // Do the same on subsequent packets, where Initialize must not recreate the line.
                float startAngle = BitConverter.ToSingle(packet, 36);
                float endAngle = BitConverter.ToSingle(packet, 40);
                while (endAngle < startAngle) endAngle += 360f;
                ArcEnd.SetValue(arc, endAngle);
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
                if (!remoteProjectiles.TryGetValue(id, out state) || state.projectile == null
                    || !meduziArcRadius.TryGetValue(id, out radius))
                {
                    Projectile orphan;
                    meduziArcProjectiles.TryGetValue(id, out orphan);
                    RetireMeduziArc(id, orphan);
                    continue;
                }
                BulletArcLightningController arc = state.projectile.GetComponent<BulletArcLightningController>();
                if (arc == null || ArcVelocity == null) continue;
                float delta = BraveTime.DeltaTime;
                float age;
                if (meduziArcAge.TryGetValue(id, out age)) meduziArcAge[id] = age + delta;
                meduziArcRadius[id] = radius + delta * (float)ArcVelocity.GetValue(arc);
                DrawMeduziArc(id, arc);
            }
        }

        private void DrawMeduziArc(uint id, BulletArcLightningController arc)
        {
            if (ArcRadius == null || ArcDraw == null || arc == null) return;
            try { ArcRadius.SetValue(arc, meduziArcRadius[id]); ArcDraw.Invoke(arc, null); }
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
            if (arc == null || ArcRetire == null) return;
            // This is the projectile's own visual retirement, not a separately fabricated effect.
            // Native OnDespawned zeroes/destroys the LineRenderer and controller. Damage remains
            // owned by the authority; disabling Update never adds a second collision source.
            arc.enabled = false;
            try { ArcRetire.Invoke(arc, null); }
            catch (Exception exception) { LogBoth("meduzi arc retire failed id=" + id + ": " + exception.Message); }
        }

        private void ForgetMeduziProjectileVisual(uint id)
        {
            NetworkProjectile state;
            Projectile tracked;
            if (remoteProjectiles.TryGetValue(id, out state)) RetireMeduziArc(id, state.projectile);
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
