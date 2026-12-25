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
            public ulong key, route;
            public uint body, sequence, drawnSequence;
            public Renderer drawable;
            public Mesh mesh;

            public static ulong Route(ulong group, byte hand, ushort operation, byte module)
            {
                return (group << 25) | ((ulong)hand << 24) | ((ulong)operation << 8) | module;
            }

            public sealed class Entry
            {
                public ImpactReceipt value;
                public Entry next;
            }

            public sealed class Registry
            {
                private readonly Dictionary<ulong, Entry> receipts = new Dictionary<ulong, Entry>();
                private readonly Dictionary<ulong, Entry> routes = new Dictionary<ulong, Entry>();
                private Entry spare;

                public int Count { get { return receipts.Count; } }
                public Dictionary<ulong, Entry>.KeyCollection Keys { get { return receipts.Keys; } }

                public Entry Find(ulong key)
                {
                    Entry entry;
                    receipts.TryGetValue(key, out entry);
                    return entry;
                }

                public Entry First(ulong route)
                {
                    Entry entry;
                    routes.TryGetValue(route, out entry);
                    return entry;
                }

                public void Receive(ImpactReceipt receipt)
                {
                    Entry entry = Find(receipt.key);
                    if (entry != null && entry.value.route == receipt.route)
                    {
                        if (entry.value.body == receipt.body) entry.value.sequence = receipt.sequence;
                        else entry.value = receipt;
                        return;
                    }
                    if (entry != null) Remove(receipt.key);
                    entry = spare ?? new Entry();
                    spare = entry.next;
                    entry.value = receipt;
                    entry.next = First(receipt.route);
                    routes[receipt.route] = entry;
                    receipts.Add(receipt.key, entry);
                }

                public void Remove(ulong key)
                {
                    Entry entry = Find(key);
                    if (entry == null) return;
                    ulong route = entry.value.route;
                    Entry head = routes[route];
                    if (head == entry)
                    {
                        if (entry.next == null) routes.Remove(route);
                        else routes[route] = entry.next;
                    }
                    else
                    {
                        while (head.next != entry) head = head.next;
                        head.next = entry.next;
                    }
                    receipts.Remove(key);
                    entry.value = default(ImpactReceipt);
                    entry.next = spare;
                    spare = entry;
                }

                public void Clear()
                {
                    receipts.Clear();
                    routes.Clear();
                    spare = null;
                }
            }
        }

        private readonly ImpactReceipt.Registry beamImpacts = new ImpactReceipt.Registry();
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
                ulong group = PrimaryBeamKey(slot, gun, packet[offset + 1]);
                beamImpacts.Receive(new ImpactReceipt {
                    key = key,
                    route = ImpactReceipt.Route(group, packet[offset + 2],
                        BitConverter.ToUInt16(packet, offset + 8), packet[offset + 3]),
                    body = BitConverter.ToUInt32(packet, offset + 4),
                    sequence = BitConverter.ToUInt32(packet, 12)
                });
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
            ImpactReceipt.Entry entry = beamImpacts.Find(key);
            if (entry == null) return;
            if (entry.value.sequence != sequence) { beamImpacts.Remove(key); return; }
            bool newlyDrawable = entry.value.drawable == null;
            entry.value.drawnSequence = sequence;
            entry.value.mesh = mesh;
            entry.value.drawable = renderer != null && renderer.enabled && PlayerShotHasIndexedMesh(mesh) ? renderer : null;
            if (newlyDrawable && entry.value.drawable != null) SyncShadowPrimaryBeams((int)(key >> 32));
        }

        private ulong ImpactFor(ulong group, Gun gun, BeamController beam, byte hand, ushort operation)
        {
            HashSet<uint> bodies;
            if (operation == 0 || beamImpacts.Count == 0 || !primaryBeamMeshes.TryGetValue(group, out bodies)) return 0;
            int module = ActiveBeamModule(gun, beam);
            if (module < 0) return 0;
            ulong route = ImpactReceipt.Route(group, hand, operation, (byte)module);
            ulong found = 0;
            for (ImpactReceipt.Entry entry = beamImpacts.First(route); entry != null; entry = entry.next)
            {
                ImpactReceipt impact = entry.value;
                if (impact.sequence != impact.drawnSequence || !bodies.Contains(impact.body)) continue;
                Renderer renderer = impact.drawable;
                if (renderer == null || !renderer.enabled || renderer.sharedMaterial == null
                    || !renderer.gameObject.activeInHierarchy || !PlayerShotHasIndexedMesh(impact.mesh)) continue;
                if (found != 0) return 0;
                found = impact.key;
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
