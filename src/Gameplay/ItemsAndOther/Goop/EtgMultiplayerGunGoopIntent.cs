using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using W = EtgMultiplayer.GoopWire;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private struct GunGoopWindow
        {
            public uint binding, sequence;
            public float since, reload;
            public int used;
        }

        private readonly GunGoopWindow[] gunGoopWindows = new GunGoopWindow[MaxPeers + 1];
        private sealed class GunGoopIntentState
        {
            public uint gunGoopSequence;
            public float nextGunBeam;
            public readonly List<Vector2> gunGoopPoints = new List<Vector2>(W.GunMaxPoints);
            public readonly Dictionary<GoopDefinition, GoopDefinition> ignitableGoopDefs =
                new Dictionary<GoopDefinition, GoopDefinition>();
        }

        private GoopDefinition GetIgnitableGoopDefinition(GoopDefinition source)
        {
            if (source == null || source.CanBeIgnited) return source;
            GoopDefinition cached;
            if (gunGoopIntent.ignitableGoopDefs.TryGetValue(source, out cached) && cached != null)
                return cached;
            cached = UnityEngine.Object.Instantiate<GoopDefinition>(source);
            cached.CanBeIgnited = true;
            gunGoopIntent.ignitableGoopDefs[source] = cached;
            return cached;
        }

        private readonly GunGoopIntentState gunGoopIntent = new GunGoopIntentState();

        // Separate patch type: the friendly-author hooks own their own Harmony state.
        private static class GunGoopScope
        {
            [ThreadStatic] private static GoopModifier current;

            public static bool Modifier(GoopModifier __instance, out GoopModifier __state)
            {
                __state = current;
                current = __instance;
                Projectile p = current == null ? null : current.projectile;
                return p == null || (!IsShadowProjectile(p) && !IsShadowPlayer(p.Owner));
            }

            public static bool Beam(BasicBeamController __instance, GoopModifier __0, out GoopModifier __state)
            {
                __state = current;
                current = __0;
                return !IsShadowBeam(__instance) && !IsShadowPlayer(__instance.Owner);
            }

            public static void End(GoopModifier __state) { current = __state; }

            [HarmonyPriority(Priority.First + 100)]
            public static void Line(Vector2 __0, Vector2 __1)
            {
                Capture(W.GunLine, __0, __1, null);
            }

            [HarmonyPriority(Priority.First + 100)]
            public static void Circle(Vector2 __0)
            {
                Capture(W.GunCollision, __0, __0, null);
            }

            [HarmonyPriority(Priority.First + 100)]
            public static void Points(List<Vector2> __0)
            {
                Capture(W.GunBeam, Vector2.zero, Vector2.zero, __0);
            }

            private static void Capture(byte phase, Vector2 a, Vector2 b, List<Vector2> points)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || current == null
                    || plugin.goopState.applyingNetworkGoop || current.projectile == null) return;
                Gun gun = current.projectile.PossibleSourceGun;
                if (gun == null && (phase == W.GunBeam || phase == W.GunLine))
                {
                    BasicBeamController beam = current.GetComponent<BasicBeamController>();
                    if (beam != null) gun = beam.Gun;
                }
                plugin.SendGunGoop(gun, current, phase, a, b, points);
            }

            public static void Install(Harmony h)
            {
                Type t = typeof(GunGoopScope), m = typeof(DeadlyDeadlyGoopManager);
                HarmonyMethod end = new HarmonyMethod(t, "End"), mod = new HarmonyMethod(t, "Modifier");
                h.Patch(AccessTools.Method(typeof(GoopModifier), "Update"), prefix: mod, finalizer: end);
                foreach (Type arg in new Type[] { typeof(CollisionData), typeof(Vector2) })
                    h.Patch(AccessTools.Method(typeof(GoopModifier), "SpawnCollisionGoop", new Type[] { arg }),
                        prefix: mod, finalizer: end);
                h.Patch(AccessTools.Method(typeof(BasicBeamController), "HandleGoopFrame"),
                    prefix: new HarmonyMethod(t, "Beam"), finalizer: end);
                h.Patch(AccessTools.Method(m, "AddGoopLine"), prefix: new HarmonyMethod(t, "Line"));
                h.Patch(AccessTools.Method(m, "AddGoopPoints"), prefix: new HarmonyMethod(t, "Points"));
                h.Patch(AccessTools.Method(m, "TimedAddGoopCircle"), prefix: new HarmonyMethod(t, "Circle"));
            }
        }

        private static GoopModifier GunGoopTemplate(Gun gun, int module)
        {
            ProjectileModule m = gun.Volley != null && gun.Volley.projectiles != null
                && module < gun.Volley.projectiles.Count ? gun.Volley.projectiles[module]
                : module == 0 ? gun.DefaultModule : null;
            if (m == null || m.projectiles == null || m.projectiles.Count != 1 || m.projectiles[0] == null)
                return null;
            return m.projectiles[0].GetComponent<GoopModifier>();
        }

        private void SendGunGoop(Gun gun, GoopModifier mod, byte phase, Vector2 a, Vector2 b, List<Vector2> points)
        {
            if (!IsClient || !sessionStarted || !TransportReady || !HasManualPeer || gun == null
                || !GameManager.HasInstance || myFloor <= 0 || localOriginBinding == 0) return;
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            if (owner == null || gun.CurrentOwner != owner) return;
            int count = phase == W.GunBeam ? (points == null ? 0 : Math.Min(points.Count, W.GunMaxPoints))
                : phase == W.GunCollision ? 1 : 2;
            if (count == 0 || (phase == W.GunBeam && Time.unscaledTime < gunGoopIntent.nextGunBeam)) return;
            byte module = 0;
            ushort synergy = 0;
            if (phase != W.GunIgnite)
            {
                if (mod == null || mod.goopDefinition == null) return;
                if (mod.IsSynergyContingent)
                {
                    if (!mod.SynergyViable || !owner.HasActiveBonusSynergy(mod.RequiredSynergy)) return;
                    synergy = (ushort)mod.RequiredSynergy;
                }
                else if ((phase == W.GunBeam || (phase == W.GunLine && mod.SpawnAtBeamEnd && mod.GetComponent<BeamController>() != null))
                    && mod.projectile != null && (mod.projectile.damageTypes & CoreDamageTypes.Ice) != 0)
                {
                    ModifyBeamSynergyProcessor beamSyn = mod.GetComponent<ModifyBeamSynergyProcessor>();
                    if (beamSyn != null && beamSyn.AddsFreezeEffect && owner.HasActiveBonusSynergy(beamSyn.SynergyToCheck))
                        synergy = (ushort)beamSyn.SynergyToCheck;
                }
                for (; module < 16; module++)
                {
                    GoopModifier source = GunGoopTemplate(gun, module);
                    if (source == null) continue;
                    if (source.goopDefinition == mod.goopDefinition) break;
                    GoopDefinitionModificationSynergyProcessor[] procs =
                        source.GetComponents<GoopDefinitionModificationSynergyProcessor>();
                    bool matchedProc = false;
                    for (int pi = 0; procs != null && pi < procs.Length; pi++)
                    {
                        GoopDefinitionModificationSynergyProcessor proc = procs[pi];
                        if (proc == null || !owner.HasActiveBonusSynergy(proc.RequiredSynergy)) continue;
                        if ((proc.ChangesGoopDefinition && proc.ChangedDefinition == mod.goopDefinition)
                            || (proc.MakesGoopIgnitable && mod.goopDefinition != null && mod.goopDefinition.CanBeIgnited))
                        {
                            synergy = (ushort)proc.RequiredSynergy;
                            matchedProc = true;
                            break;
                        }
                    }
                    if (matchedProc) break;
                }
                if (module == 16) return;
            }
            if (phase == W.GunBeam) gunGoopIntent.nextGunBeam = Time.unscaledTime + 0.08f;
            if (++gunGoopIntent.gunGoopSequence == 0) gunGoopIntent.gunGoopSequence++;
            byte[] packet = W.GunRequest((ushort)myFloor, localOriginBinding, mySlot, gunGoopIntent.gunGoopSequence,
                ToWireGunId(EffectiveGunPickupId(gun)), module, synergy, phase, count, ProtocolRevision);
            for (int i = 0; i < count; i++)
            {
                Vector2 v = points == null ? (i == 0 ? a : b)
                    : points[count == 1 ? 0 : i * (points.Count - 1) / (count - 1)];
                W.WriteSingle(packet, W.GunHeader + i * 8, v.x);
                W.WriteSingle(packet, W.GunHeader + i * 8 + 4, v.y);
            }
            if (W.GunRequestValid(packet, 0, packet.Length, ProtocolRevision)) SendWorldPacket(packet, manualPeer);
        }

        private void HandleGunGoop(byte[] d, Peer peer)
        {
            if (!hosting || IsClient || !sessionStarted || peer == null
                || !W.GunRequestValid(d, 0, d.Length, ProtocolRevision)) return;
            int slot = d[14], phase = d[13];
            Peer remote;
            if (slot != peer.assignedSlot || FindPeerBySlot(slot) != peer || peer.originBinding != W.ReadUInt32(d,8)
                || currentEnvelopeBinding != peer.originBinding || hostFloorCounter != W.ReadUInt16(d,6)
                || !remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                || remote.floor != hostFloorCounter || IsCoopDown(slot)) return;
            int id = FromWireGunId(W.ReadUInt16(d,20));
            if (id != remote.remoteGunId || id == NoRemoteGun || !PickupObjectDatabase.HasInstance) return;
            Gun gun = PickupObjectDatabase.GetById(id) as Gun;
            if (gun == null) return;
            GoopModifier mod = GunGoopTemplate(gun, d[22]);
            bool ignite = phase == W.GunIgnite;
            ushort sentSynergy = W.ReadUInt16(d, 23);
            bool isBeamMod = mod != null && mod.GetComponent<BeamController>() != null;
            bool beamEndLine = phase == W.GunLine && isBeamMod && mod.SpawnAtBeamEnd;
            ModifyBeamSynergyProcessor beamSyn = (phase == W.GunBeam || beamEndLine) && mod != null && !mod.IsSynergyContingent
                ? mod.GetComponent<ModifyBeamSynergyProcessor>() : null;
            bool freezeBeamGoop = beamSyn != null && beamSyn.AddsFreezeEffect
                && sentSynergy == (ushort)beamSyn.SynergyToCheck && sentSynergy != 0;
            GoopDefinitionModificationSynergyProcessor matchedGoopSyn = null;
            if (mod != null && !mod.IsSynergyContingent && sentSynergy != 0)
            {
                GoopDefinitionModificationSynergyProcessor[] procs =
                    mod.GetComponents<GoopDefinitionModificationSynergyProcessor>();
                for (int pi = 0; procs != null && pi < procs.Length; pi++)
                {
                    if (procs[pi] != null && (ushort)procs[pi].RequiredSynergy == sentSynergy)
                    {
                        matchedGoopSyn = procs[pi];
                        break;
                    }
                }
            }
            bool synergyAllowed = mod != null && (mod.IsSynergyContingent
                ? sentSynergy == (ushort)mod.RequiredSynergy
                : (sentSynergy == 0 || freezeBeamGoop || matchedGoopSyn != null));
            if (mod == null || mod.goopDefinition == null
                || !synergyAllowed
                || (ignite && (id != 196 || d[22] != 0))
                || (phase == W.GunCollision && !mod.SpawnGoopOnCollision)
                || (phase == W.GunBeam && (!mod.SpawnGoopInFlight || !isBeamMod))
                || (phase == W.GunLine && !beamEndLine && (!mod.SpawnGoopInFlight || isBeamMod))) return;
            GoopDefinition effectiveDef = mod.goopDefinition;
            DeadlyDeadlyGoopManager goopManager = mod.Manager;
            if (matchedGoopSyn != null)
            {
                if (matchedGoopSyn.ChangesGoopDefinition && matchedGoopSyn.ChangedDefinition != null)
                    effectiveDef = matchedGoopSyn.ChangedDefinition;
                if (matchedGoopSyn.MakesGoopIgnitable && effectiveDef != null && !effectiveDef.CanBeIgnited)
                    effectiveDef = GetIgnitableGoopDefinition(effectiveDef);
                goopManager = effectiveDef != null
                    ? DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(effectiveDef) : null;
            }
            if (!ignite && goopManager == null) return;
            GunGoopWindow window = gunGoopWindows[slot];
            if (window.binding != peer.originBinding) window = new GunGoopWindow { binding = peer.originBinding };
            uint seq = W.ReadUInt32(d,16);
            float now = Time.unscaledTime;
            if (window.sequence != 0 && unchecked((int)(seq - window.sequence)) <= 0) return;
            if (now - window.since >= 1f) { window.since = now; window.used = 0; }
            if (window.used >= 48 || (ignite && now < window.reload)) return;
            Vector2 center = remote.netPos;
            gunGoopIntent.gunGoopPoints.Clear();
            for (int i = 0; i < d[15]; i++)
            {
                int p = W.GunHeader + i * 8;
                Vector2 v = new Vector2(W.ReadSingle(d,p), W.ReadSingle(d,p+4));
                if (!((v - center).sqrMagnitude <= (ignite ? 49f : 1600f))
                    || (i > 0 && (v - gunGoopIntent.gunGoopPoints[i-1]).sqrMagnitude > 36f)) return;
                gunGoopIntent.gunGoopPoints.Add(v);
            }
            Vector2 a = gunGoopIntent.gunGoopPoints[0], b = gunGoopIntent.gunGoopPoints[gunGoopIntent.gunGoopPoints.Count - 1];
            if (ignite && ((a-center).sqrMagnitude > 16f || Mathf.Abs((b-a).magnitude - 2.5f) > 0.05f)) return;
            window.sequence = seq;
            window.used++;
            if (ignite) window.reload = now + 0.4f;
            gunGoopWindows[slot] = window;
            RunWithFriendlyGoopAuthor(delegate {
                if (ignite) DeadlyDeadlyGoopManager.IgniteGoopsLine(a, b, 2f);
                else if (phase == W.GunLine)
                {
                    goopManager.AddGoopLine(a, b, beamEndLine ? mod.BeamEndRadius : mod.InFlightSpawnRadius);
                    if (beamEndLine && freezeBeamGoop && effectiveDef != null && effectiveDef.CanBeFrozen)
                        DeadlyDeadlyGoopManager.FreezeGoopsLine(a, b, 1f);
                }
                else if (phase == W.GunCollision) goopManager.TimedAddGoopCircle(a, mod.CollisionSpawnRadius);
                else
                {
                    goopManager.AddGoopPoints(gunGoopIntent.gunGoopPoints, mod.InFlightSpawnRadius, center, 1.75f);
                    if (id == 608)
                        for (int j = 1; j < gunGoopIntent.gunGoopPoints.Count; j++)
                            DeadlyDeadlyGoopManager.ElectrifyGoopsLine(gunGoopIntent.gunGoopPoints[j-1], gunGoopIntent.gunGoopPoints[j], 1f);
                    if (freezeBeamGoop && effectiveDef != null && effectiveDef.CanBeFrozen)
                        for (int j = 1; j < gunGoopIntent.gunGoopPoints.Count; j++)
                            DeadlyDeadlyGoopManager.FreezeGoopsLine(gunGoopIntent.gunGoopPoints[j-1], gunGoopIntent.gunGoopPoints[j], 1f);
                }
            });
        }
    }
}
