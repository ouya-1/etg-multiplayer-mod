using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void InstallBeamImpactHooks(Harmony harmony)
        {
            HarmonyMethod beforeDraw = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeforeShadowBeamDraw");
            harmony.Patch(AccessTools.Method(typeof(RaidenBeamController), "LateUpdate"), prefix: beforeDraw);
            harmony.Patch(AccessTools.Method(typeof(ReverseBeamController), "LateUpdate"), prefix: beforeDraw);
        }

        private struct ImpactReceipt
        {
            public ulong group;
            public uint body, sequence;
            public ushort operation;
            public byte hand, module;
            public Renderer drawable;
        }

        private readonly Dictionary<ulong, ImpactReceipt> beamImpacts = new Dictionary<ulong, ImpactReceipt>();
        private readonly List<ulong> expiredImpacts = new List<ulong>();

        private static tk2dBaseSprite BeamImpactSprite(BeamController beam)
        {
            var reverse = beam as ReverseBeamController;
            if (reverse != null) return reverse.ImpactRenderer;
            var raiden = beam as RaidenBeamController;
            return raiden != null ? raiden.ImpactRenderer : null;
        }

        private static int ActiveBeamModule(Gun gun, BeamController beam)
        {
            if (gun == null || gun.RuntimeModuleData == null) return -1;
            ProjectileVolleyData volley = gun.Volley;
            int count = volley == null ? 1 : volley.projectiles.Count;
            int found = -1;
            for (int index = 0; index < count && index < 256; index++)
            {
                ProjectileModule module = volley == null ? gun.singleModule : volley.projectiles[index];
                ModuleShootData data;
                if (module == null || !gun.RuntimeModuleData.TryGetValue(module, out data)
                    || data == null || data.beam != beam) continue;
                if (found >= 0) return -1;
                found = index;
            }
            return found;
        }

        private byte[] AttachBeamImpact(LocalPlayerMesh local, byte[] packet)
        {
            TrackedLocalBeam tracked = local.trackedBeam;
            if (tracked == null || tracked.beam == null || tracked.isSubBeam || tracked.reflected || tracked.bodySprite == null
                || !local.isSubSprite || local.sprite != BeamImpactSprite(tracked.beam)
                || packet.Length != CompatBeamMeshWire.ImpactOffset || packet[20] > 3) return packet;
            Gun gun = tracked.beam.Gun;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (gun == null || player == null || gun.PickupObjectId != FromWireGunId(local.frame.shot.template)) return packet;
            bool secondary = gun == player.CurrentSecondaryGun;
            if (!secondary && gun != player.CurrentGun) return packet;
            ushort operation = secondary ? weaponsState.operationReplay.SecondaryId : weaponsState.operationReplay.PrimaryId;
            int module = ActiveBeamModule(gun, tracked.beam);
            MeshFilter filter = tracked.bodySprite.GetComponent<MeshFilter>();
            LocalPlayerMesh body;
            if (operation == 0 || module < 0 || filter == null || !localPlayerMeshes.TryGetValue(filter, out body)
                || body.trackedBeam != tracked || !body.frame.primaryBeam || body.frame.shot.template != local.frame.shot.template)
                return packet;
            const int offset = CompatBeamMeshWire.ImpactOffset;
            byte[] extended = RentPacketBuffer(CompatBeamMeshWire.ImpactSize);
            Buffer.BlockCopy(packet, 0, extended, 0, offset);
            extended[offset] = packet[20];
            extended[20] = CompatBeamMeshWire.ImpactKind;
            extended[offset + 1] = PrimaryBeamType(tracked.beam);
            extended[offset + 2] = (byte)(secondary ? 1 : 0);
            extended[offset + 3] = (byte)module;
            WriteMeshUInt32(extended, offset + 4, body.frame.shot.id);
            WriteMeshShort(extended, offset + 8, operation);
            ReturnPacketBuffer(packet);
            return extended;
        }

        private bool HandleBeamImpact(byte[] packet, out PlayerShotOwnerLease lease)
        {
            lease = null;
            if (!IsCompletePlayerMesh(packet)) return false;
            const int offset = CompatBeamMeshWire.ImpactOffset;
            int slot = packet[5];
            int gun = FromWireGunId(BitConverter.ToUInt16(packet, 16));
            if (gun == NoRemoteGun) return false;
            ulong key = PlayerShotKey(slot, BitConverter.ToUInt32(packet, 8));
            byte[] canonical = RentPacketBuffer(offset);
            try
            {
                Buffer.BlockCopy(packet, 0, canonical, 0, offset);
                canonical[20] = packet[offset];
                if (!HandlePlayerMesh(canonical, out lease)) return false;
                if (lease == null) return true;
                ImpactReceipt next = new ImpactReceipt {
                    group = PrimaryBeamKey(slot, gun, packet[offset + 1]),
                    body = BitConverter.ToUInt32(packet, offset + 4),
                    sequence = BitConverter.ToUInt32(packet, 12),
                    operation = BitConverter.ToUInt16(packet, offset + 8),
                    hand = packet[offset + 2], module = packet[offset + 3]
                };
                ImpactReceipt prior;
                if (beamImpacts.TryGetValue(key, out prior) && prior.group == next.group && prior.body == next.body
                    && prior.operation == next.operation && prior.hand == next.hand && prior.module == next.module)
                    next.drawable = prior.drawable;
                beamImpacts[key] = next;
                return true;
            }
            finally { ReturnPacketBuffer(canonical); }
        }

        private void ExpireBeamImpacts()
        {
            foreach (ulong key in beamImpacts.Keys)
            {
                CompatBeamMeshFrame frame;
                if (!teammateMeshes.ContainsKey(key) && (genericBeamReceiver == null
                    || !genericBeamReceiver.TryGetActiveFrame((int)(key >> 32), (uint)key, out frame)))
                    expiredImpacts.Add(key);
            }
            for (int index = 0; index < expiredImpacts.Count; index++) beamImpacts.Remove(expiredImpacts[index]);
            expiredImpacts.Clear();
        }

        private void BindImpactRenderer(ulong key, uint sequence, Renderer renderer, Mesh mesh)
        {
            ImpactReceipt impact;
            if (!beamImpacts.TryGetValue(key, out impact)) return;
            if (impact.sequence != sequence) { beamImpacts.Remove(key); return; }
            bool newlyDrawable = impact.drawable == null;
            impact.drawable = renderer != null && renderer.enabled && PlayerShotHasIndexedMesh(mesh) ? renderer : null;
            beamImpacts[key] = impact;
            if (newlyDrawable && impact.drawable != null) SyncShadowPrimaryBeams((int)(key >> 32));
        }

        private ulong ImpactFor(ulong group, Gun gun, BeamController beam, byte hand, ushort operation)
        {
            HashSet<uint> bodies;
            if (operation == 0 || beamImpacts.Count == 0 || !primaryBeamMeshes.TryGetValue(group, out bodies)) return 0;
            int module = ActiveBeamModule(gun, beam);
            if (module < 0) return 0;
            ulong found = 0;
            foreach (var pair in beamImpacts)
            {
                ImpactReceipt impact = pair.Value;
                if (impact.group != group || impact.operation != operation || impact.hand != hand || impact.module != module
                    || !bodies.Contains(impact.body)) continue;
                Renderer renderer = impact.drawable;
                if (renderer == null || !renderer.enabled || renderer.sharedMaterial == null || !renderer.gameObject.activeInHierarchy) continue;
                if (found != 0) return 0;
                found = pair.Key;
            }
            return found;
        }

        private static bool BeforeShadowBeamDraw(BeamController __instance)
        {
            HiddenShadowPrimaryBeam hidden;
            if (!hiddenShadowPrimaryBeams.TryGetValue(__instance, out hidden) || hidden.impactKey == 0) return true;
            EtgMultiplayerPlugin plugin = Instance;
            ShadowPeerRig rig;
            Gun gun = __instance.Gun;
            if (plugin == null || gun == null || !plugin.shadowPeers.TryGetValue((int)(hidden.group >> 32), out rig)
                || (gun == rig.activeGun ? plugin.ImpactFor(hidden.group, gun, __instance, 0, rig.primaryBeamOperation)
                    : gun == rig.secondaryGun ? plugin.ImpactFor(hidden.group, gun, __instance, 1, rig.secondaryBeamOperation)
                    : 0) != hidden.impactKey)
            {
                if (hidden.impact != null) hidden.impact.enabled = true;
                hidden.impact = null;
                hidden.impactKey = 0;
                hiddenShadowPrimaryBeams[__instance] = hidden;
                return true;
            }
            tk2dBaseSprite sprite = BeamImpactSprite(__instance);
            if (sprite == null || sprite.renderer == null || hidden.renderer == null || hidden.renderer.enabled) return true;
            if (hidden.impact == null && sprite.renderer.enabled)
            {
                hidden.impact = sprite.renderer;
                hiddenShadowPrimaryBeams[__instance] = hidden;
            }
            if (hidden.impact != sprite.renderer) return true;
            hidden.impact.enabled = false;
            return false;
        }
    }
}
