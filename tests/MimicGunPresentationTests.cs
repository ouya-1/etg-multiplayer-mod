using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // lane #234-a1 / ticket #234 - Mimic Gun (734) offline mapping contract.
    //
    // These cases do not re-implement the product: they drive the *extracted* product members
    // (WriteWeaponFooter / IngestWeaponFooter / BuildWeaponDescriptor / IngestWeaponDescriptor /
    // UpdateRemoteGunVisual) and assert what the existing zero-wire channel does for the two guns
    // this ticket names: Mimic_Gun 734 and the source gun 38 that the fixture binds
    // (tests/gun-sync/cases.json:10366-10469, sourceGunId=38).
    //
    // Offline only: native Unity/VFX/Wwise execution, real animation playback and native reconnect
    // are NOT covered here. Native evidence stays with the gun-sync runs (Functional/Timing axis).
    // C1-C8 follow build/lane-234-a1/metis-plan.md section 6.2; no product file is modified.
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin MimicNewReceiver(out Peer peer, out GameObject ghost,
            out tk2dSpriteCollectionData atlas)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            peer = new Peer();
            ghost = new GameObject("mimic-body");
            ghost.transform.position = new Vector3(20f, 30f, 1f);
            atlas = Atlas("mimic-atlas");
            plugin.remotePlayers[1] = peer;
            plugin.ghosts[1] = ghost;
            return plugin;
        }

        private static bool MimicVisualOf(EtgMultiplayerPlugin plugin, out RemoteGunVisual visual)
        {
            return plugin.remoteGunVisuals.TryGetValue(1, out visual) && visual.go != null;
        }

        private static bool MimicSetup(EtgMultiplayerPlugin plugin, Peer peer, GameObject ghost,
            tk2dSpriteCollectionData atlas, ushort gunId, ushort frame, ushort revision)
        {
            Register(gunId, atlas);
            plugin.IngestWeaponFooter(peer, Footer(gunId, frame));
            plugin.IngestWeaponDescriptor(peer, Descriptor(gunId, atlas, revision));
            plugin.UpdateRemoteGunVisual(peer, ghost);
            RemoteGunVisual visual;
            return MimicVisualOf(plugin, out visual) && visual.gunId == gunId && visual.sprite != null;
        }

        private static void MimicCase(string name, Func<bool> run)
        {
            Case(name, run);
        }

        internal static int RunMimicGunPresentationCases()
        {
            MimicCase("mimic-C1 forced swap draws 734 and retires source visual", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                if (!MimicSetup(p, peer, ghost, atlas, 38, 2, 1)) return false;
                RemoteGunVisual source;
                if (!MimicVisualOf(p, out source) || source.sprite == null) return false;
                tk2dBaseSprite sourceSprite = source.sprite;
                Register(734, atlas);
                p.IngestWeaponFooter(peer, Footer(734, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(734, atlas, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual mimic;
                return MimicVisualOf(p, out mimic) && mimic.gunId == 734 && mimic.sprite != null
                    && sourceSprite.gameObject.destroyQueued && !sourceSprite.renderer.enabled
                    && p.remoteGunVisualsCreated == 2;
            });

            MimicCase("mimic-C2 intro frame stream re-sprites same object", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                if (!MimicSetup(p, peer, ghost, atlas, 38, 2, 1)) return false;
                Register(734, atlas);
                p.IngestWeaponFooter(peer, Footer(734, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(734, atlas, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual first;
                if (!MimicVisualOf(p, out first) || first.gunId != 734 || first.sprite == null) return false;
                tk2dBaseSprite sprite = first.sprite;
                long created = p.remoteGunVisualsCreated;
                ushort[] frames = new ushort[] { 1, 2, 3, 2, 1 };
                for (int i = 0; i < frames.Length; i++)
                {
                    p.IngestWeaponFooter(peer, Footer(734, frames[i]));
                    p.UpdateRemoteGunVisual(peer, ghost);
                    RemoteGunVisual now;
                    if (!MimicVisualOf(p, out now) || now.gunId != 734 || now.sprite != sprite
                        || now.spriteId != frames[i] || sprite.spriteId != frames[i]
                        || p.remoteGunVisualsCreated != created) return false;
                }
                return true;
            });

            MimicCase("mimic-C3 external-refill restore returns exact source identity", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                if (!MimicSetup(p, peer, ghost, atlas, 38, 2, 1)) return false;
                Register(734, atlas);
                p.IngestWeaponFooter(peer, Footer(734, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(734, atlas, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual mimic;
                if (!MimicVisualOf(p, out mimic) || mimic.gunId != 734 || mimic.sprite == null) return false;
                tk2dBaseSprite mimicSprite = mimic.sprite;
                Register(38, atlas);
                p.IngestWeaponFooter(peer, Footer(38, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(38, atlas, 3));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual restored;
                RemoteWeaponDescriptor descriptor = p.DescriptorFor(1);
                return MimicVisualOf(p, out restored) && restored.gunId == 38
                    && restored.sprite != mimicSprite && mimicSprite.gameObject.destroyQueued
                    && !mimicSprite.renderer.enabled && descriptor != null && descriptor.gunId == 38
                    && p.remoteGunVisualsCreated == 3;
            });

            MimicCase("mimic-C4 mimic gun without descriptor is not drawn and requests once", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                Register(734, atlas);
                p.IngestWeaponFooter(peer, Footer(734, 2));
                for (int i = 0; i < 1000; i++) p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual visual;
                return !MimicVisualOf(p, out visual) && p.sends == 1 && peer.remoteGunGated;
            });

            MimicCase("mimic-C5 no-wire layout unchanged for mimic", delegate
            {
                return WeaponFooterSize == 38 && WeaponSecondaryBlockSize == 14
                    && WeaponFooterOffset == PacketSize + 8 && WeaponFooterOffset == 32
                    && WeaponSecondaryOffset == WeaponFooterOffset + 24 && WeaponSecondaryOffset == 56
                    && WeaponDescriptorSize == 58
                    && WeaponPhaseOffset == WeaponFooterOffset + 12 && WeaponPhaseOffset == 44;
            });

            MimicCase("mimic-C6 gun switch increments equipment revision and resends descriptor once", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                PlayerController player = new PlayerController();
                player.gameObject = new GameObject("mimic-sender");
                tk2dSpriteCollectionData atlas = Atlas("sender-atlas");
                Register(38, atlas);
                Register(734, atlas);
                Gun source = PickupObjectDatabase.Guns[38];
                Gun mimic = PickupObjectDatabase.Guns[734];
                source.transform.parent = player.transform;
                mimic.transform.parent = player.transform;
                player.CurrentGun = source;
                GameManager.Instance = new GameManager();
                GameManager.Instance.PrimaryPlayer = player;
                byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
                p.WriteWeaponFooter(packet);
                ushort revisionAfterSource = p.localEquipmentRevision;
                int sendsAfterSource = p.sends;
                long switchesAfterSource = p.localGunSwitches;
                p.WriteWeaponFooter(packet);
                bool stable = p.localEquipmentRevision == revisionAfterSource && p.sends == sendsAfterSource;
                player.CurrentGun = mimic;
                p.WriteWeaponFooter(packet);
                return revisionAfterSource == 2 && switchesAfterSource == 1 && sendsAfterSource == 1
                    && stable && p.localEquipmentRevision == 3 && p.localGunSwitches == 2 && p.sends == 2;
            });

            MimicCase("mimic-C7 stale mimic footer cannot resurrect after restore", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                if (!MimicSetup(p, peer, ghost, atlas, 38, 2, 1)) return false;
                Register(734, atlas);
                p.IngestWeaponFooter(peer, Footer(734, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(734, atlas, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                Register(38, atlas);
                p.IngestWeaponFooter(peer, Footer(38, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(38, atlas, 3));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual restored;
                if (!MimicVisualOf(p, out restored) || restored.gunId != 38) return false;
                long created = p.remoteGunVisualsCreated;
                p.IngestWeaponFooter(peer, Footer(734, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual stale;
                bool noMimic = !MimicVisualOf(p, out stale) || stale.gunId != 734;
                bool noNewObject = p.remoteGunVisualsCreated == created;
                p.IngestWeaponFooter(peer, Footer(38, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(38, atlas, 4));
                p.UpdateRemoteGunVisual(peer, ghost);
                RemoteGunVisual again;
                return noMimic && noNewObject && MimicVisualOf(p, out again) && again.gunId == 38
                    && p.remoteGunVisualsCreated == created + 1;
            });

            MimicCase("mimic-C8 sequence never draws a third gun id", delegate
            {
                Peer peer; GameObject ghost; tk2dSpriteCollectionData atlas;
                EtgMultiplayerPlugin p = MimicNewReceiver(out peer, out ghost, out atlas);
                Register(38, atlas);
                Register(734, atlas);
                RemoteGunVisual v;
                p.IngestWeaponFooter(peer, Footer(38, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(38, atlas, 1));
                p.UpdateRemoteGunVisual(peer, ghost);
                bool first = MimicVisualOf(p, out v) && v.gunId == 38;
                p.IngestWeaponFooter(peer, Footer(734, 1));
                p.IngestWeaponDescriptor(peer, Descriptor(734, atlas, 2));
                p.UpdateRemoteGunVisual(peer, ghost);
                bool second = MimicVisualOf(p, out v) && v.gunId == 734;
                p.IngestWeaponFooter(peer, Footer(734, 3));
                p.UpdateRemoteGunVisual(peer, ghost);
                bool third = MimicVisualOf(p, out v) && v.gunId == 734;
                p.IngestWeaponFooter(peer, Footer(38, 2));
                p.IngestWeaponDescriptor(peer, Descriptor(38, atlas, 3));
                p.UpdateRemoteGunVisual(peer, ghost);
                bool restored = MimicVisualOf(p, out v) && v.gunId == 38;
                return first && second && third && restored && p.remoteGunVisualsCreated == 3;
            });

            Console.WriteLine("MIMIC_SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }

    // The primary fixture (tests/WeaponPresentationTests.cs) already owns EtgMultiplayerPlugin.Main;
    // the appended block compiles this file with -main:EtgMultiplayer.MimicGunPresentationEntry so
    // the two entry points cannot collide. C#5 only.
    public static class MimicGunPresentationEntry
    {
        public static int Main(string[] args)
        {
            return EtgMultiplayerPlugin.RunMimicGunPresentationCases();
        }
    }
}
