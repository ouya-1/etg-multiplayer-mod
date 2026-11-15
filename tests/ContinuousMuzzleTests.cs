using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ContinuousMuzzleRig
        {
            public readonly Rig view = new Rig(false);
            public readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            public readonly Gun gun;
            public readonly PlayerController player;
            public readonly VFXPool source;

            public ContinuousMuzzleRig(bool descriptor = true)
            {
                Register(595, view.atlas);
                gun = PickupObjectDatabase.Guns[595];
                gun.DefaultModule = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam };
                gun.Volley = new ProjectileVolleyData();
                gun.Volley.projectiles.Add(gun.DefaultModule);
                gun.Volley.projectiles.Add(new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam });
                source = new VFXPool { type = VFXPoolType.Single,
                    effects = new[] { new VFXComplex {
                        effects = new object[] { new GameObject("VFX_Life_Orb_Gun_Muzzleflash") } } } };
                gun.usesContinuousMuzzleFlash = true;
                gun.muzzleFlashEffects = source;
                gun.gunSwitchGroup = "Life_Orb";
                player = new GameObject("source-player").AddComponent<PlayerController>();
                player.CurrentGun = gun;
                gun.CurrentOwner = player;
                gun.transform.parent = player.transform;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                GameManager.AUDIO_ENABLED = true;
                sender.mySlot = 1;
                sender.localOriginBinding = view.peer.originBinding;
                sender.WriteWeaponFooter(new byte[WeaponFooterOffset + WeaponFooterSize]);
                if (descriptor) Describe();
            }

            public void Describe()
            {
                view.p.IngestWeaponDescriptor(view.peer, sender.BuildWeaponDescriptor());
            }

            public byte[] Sample(byte phase)
            {
                gun.IsFiring = phase == PhaseFire;
                gun.IsReloading = phase == PhaseReload;
                gun.IsCharging = phase == PhaseCharge;
                byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
                sender.WriteWeaponFooter(packet);
                return packet;
            }

            public void Receive(byte[] packet)
            {
                view.peer.lastPacketTime = Time.unscaledTime;
                view.peer.poseSeq++;
                view.p.IngestWeaponFooter(view.peer, packet);
            }

            public void Accept(byte phase, ushort operation, byte flags)
            {
                byte[] packet = Footer(595, 0, phase);
                BitConverter.GetBytes(operation).CopyTo(packet, WeaponPhaseOffset + 1);
                packet[WeaponPhaseOffset + 3] = flags;
                Receive(packet);
            }

            public void Draw() { view.Draw(); }
            public RemoteGunPresentation Record { get { return view.p.RemoteGunPresentationRecord(1); } }
            public VFXPool Pool { get { return Record.muzzlePool; } }
            public void RebuildBody()
            {
                view.p.ghosts.Remove(1);
                view.p.PruneRemoteGunVisuals();
                view.p.ghosts[1] = view.ghost;
            }
        }

        private static void ContinuousCase(string name, Func<bool> run)
        {
            Case(name, delegate {
                VFXPool.Created = VFXPool.SpawnCalls = VFXPool.DestroyCalls = 0;
                AkSoundEngine.ShotPosts = AkSoundEngine.LoopStops = AkSoundEngine.PlayingStops = 0;
                return run();
            });
        }

        private static void ContinuousMuzzleCases()
        {
            ContinuousCase("continuous-595-two-beams-single-pool-edge", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                return rig.gun.Volley.projectiles.Count == 2 && rig.Pool != null
                    && rig.Pool.type == VFXPoolType.Single && !ReferenceEquals(rig.Pool, rig.source)
                    && !ReferenceEquals(rig.Pool.effects[0], rig.source.effects[0])
                    && ReferenceEquals(rig.Pool.effects[0].effects, rig.source.effects[0].effects)
                    && rig.Pool.lastParent == rig.view.p.remoteGunVisuals[1].go.transform
                    && rig.source.spawns == 0 && VFXPool.SpawnCalls == 1 && rig.Record.starts == 1
                    && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-missed-first-edge-state-recovers", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Sample(PhaseFire);
                byte[] state = rig.Sample(PhaseFire); rig.Receive(state); rig.Draw();
                return state[WeaponPhaseOffset + 3] == 0 && rig.Pool != null && rig.Record.starts == 1
                    && rig.Record.lastStartOperation == 0 && AkSoundEngine.ShotPosts == 0;
            });
            ContinuousCase("continuous-late-descriptor-state-recovers", delegate {
                var rig = new ContinuousMuzzleRig(false);
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                bool gated = !rig.view.Present && VFXPool.SpawnCalls == 0;
                rig.Receive(rig.Sample(PhaseFire)); rig.Describe(); rig.Draw();
                return gated && rig.Pool != null && VFXPool.SpawnCalls == 1 && AkSoundEngine.ShotPosts == 0;
            });
            ContinuousCase("continuous-flags3-repeat-draw-keeps-current-fire", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Sample(PhaseReload);
                byte[] transition = rig.Sample(PhaseFire); rig.Receive(transition); rig.Draw();
                VFXPool first = rig.Pool;
                for (int frame = 0; frame < 4; frame++) rig.Draw();
                return transition[WeaponPhaseOffset + 3] == 3 && first != null
                    && ReferenceEquals(first, rig.Pool) && first.destroys == 0
                    && rig.Record.starts == 1 && rig.Record.retirements == 0 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-stale-body-same-op-state-recovers", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                VFXPool first = rig.Pool;
                ushort operation = rig.view.peer.remoteOperationId;
                Time.unscaledTime += 3.1f;
                bool stale = !rig.view.p.RemotePoseFresh(rig.view.peer);
                rig.RebuildBody();
                bool retired = first.destroys == 1 && !rig.Record.active;
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                return stale && retired && rig.view.peer.remoteOperationId == operation && rig.Pool != null
                    && !ReferenceEquals(first, rig.Pool) && rig.Record.starts == 2 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-same-edge-body-rebuild-restores-only-vfx", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                rig.RebuildBody(); rig.Draw();
                return rig.Pool != null && rig.Record.starts == 2 && AkSoundEngine.ShotPosts == 1
                    && AkSoundEngine.PlayingStops == 1 && AkSoundEngine.LoopStops == 1;
            });
            ContinuousCase("continuous-captured-late-latches-after-bit-clears", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, 1); rig.Draw();
                VFXPool first = rig.Pool;
                GameObject audio = rig.Record.audio;
                rig.Accept(PhaseFire, 7, FlagFireCaptured); rig.Draw();
                rig.Accept(PhaseFire, 7, 0); rig.Draw(); rig.Draw();
                return first.destroys == 1 && rig.Pool == null && rig.Record.sharedVfxDeferred
                    && ReferenceEquals(audio, rig.Record.audio) && !audio.destroyQueued
                    && rig.Record.sharedPoolLateRetires == 1 && rig.Record.starts == 1
                    && VFXPool.SpawnCalls == 1 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-captured-without-edge-survives-body-rebuild", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, FlagFireCaptured); rig.Draw();
                rig.Accept(PhaseFire, 7, 0); rig.RebuildBody(); rig.Draw();
                return rig.Record.sharedVfxDeferred && rig.Pool == null && VFXPool.SpawnCalls == 0
                    && rig.Record.starts == 0 && AkSoundEngine.ShotPosts == 0;
            });
            ContinuousCase("continuous-captured-edge-survives-body-rebuild", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, (byte)(1 | FlagFireCaptured)); rig.Draw();
                GameObject audio = rig.Record.audio;
                rig.RebuildBody(); rig.Accept(PhaseFire, 7, 0); rig.Draw();
                return audio != null && audio.destroyQueued && rig.Record.sharedVfxDeferred
                    && !rig.Record.active && rig.Pool == null && VFXPool.SpawnCalls == 0
                    && rig.Record.starts == 1 && AkSoundEngine.ShotPosts == 1 && AkSoundEngine.LoopStops == 1;
            });
            ContinuousCase("continuous-new-op-clears-captured-state", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, (byte)(1 | FlagFireCaptured)); rig.Draw();
                rig.Accept(PhaseFire, 8, 0); rig.Draw();
                return !rig.Record.sharedVfxDeferred && rig.Pool != null && rig.Record.operationId == 8
                    && VFXPool.SpawnCalls == 1 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-new-captured-op-retires-old-before-latch", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, 1); rig.Draw();
                VFXPool old = rig.Pool;
                rig.Accept(PhaseFire, 8, FlagFireCaptured); rig.Draw();
                return old.destroys == 1 && rig.Record.retirements == 1 && rig.Record.sharedVfxDeferred
                    && rig.Record.sharedPoolLateRetires == 0 && rig.Pool == null && VFXPool.SpawnCalls == 1;
            });
            ContinuousCase("continuous-active-audio-missing-pool-recovers", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.gun.muzzleFlashEffects = null;
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                GameObject audio = rig.Record.audio;
                rig.gun.muzzleFlashEffects = rig.source;
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                return rig.Pool != null && audio != null && ReferenceEquals(audio, rig.Record.audio)
                    && !audio.destroyQueued && rig.Record.audioPosted && rig.Record.playingId == 1
                    && rig.Record.starts == 2 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-state-repeats-do-not-create-or-count", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, 0); rig.Draw();
                int created = VFXPool.Created;
                for (int frame = 0; frame < 10; frame++) rig.Draw();
                return rig.Pool != null && rig.Record.starts == 1 && rig.Record.ineligible == 0
                    && VFXPool.Created == created && VFXPool.SpawnCalls == 1 && AkSoundEngine.ShotPosts == 0;
            });
            ContinuousCase("continuous-late-edge-adds-audio-keeps-pool", delegate {
                var rig = new ContinuousMuzzleRig();
                rig.Accept(PhaseFire, 7, 0); rig.Draw();
                VFXPool first = rig.Pool;
                rig.Accept(PhaseFire, 7, 1); rig.Draw(); rig.Draw();
                return first != null && ReferenceEquals(first, rig.Pool) && VFXPool.SpawnCalls == 1
                    && rig.Record.starts == 2 && rig.Record.lastStartOperation == 7 && AkSoundEngine.ShotPosts == 1;
            });
            ContinuousCase("continuous-empty-edge-keeps-existing-pool-without-noeffect", delegate {
                var rig = new ContinuousMuzzleRig(); GameManager.AUDIO_ENABLED = false;
                rig.Accept(PhaseFire, 7, 0); rig.Draw();
                VFXPool first = rig.Pool;
                rig.Accept(PhaseFire, 7, 1); rig.Draw();
                return first != null && ReferenceEquals(first, rig.Pool) && rig.Record.starts == 1
                    && rig.Record.ineligible == 0 && AkSoundEngine.ShotPosts == 0;
            });
            ContinuousCase("continuous-current-idle-retires-once", delegate {
                var rig = new ContinuousMuzzleRig(); rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                VFXPool first = rig.Pool;
                rig.Receive(rig.Sample(PhaseIdle)); rig.Draw(); rig.Draw();
                return first.destroys == 1 && !rig.Record.active && rig.Record.retirements == 1
                    && AkSoundEngine.LoopStops == 1 && AkSoundEngine.PlayingStops == 1;
            });
            ContinuousCase("continuous-old-op-stop-cannot-retire-current", delegate {
                var rig = new ContinuousMuzzleRig(); rig.Accept(PhaseFire, 8, 1); rig.Draw();
                VFXPool first = rig.Pool;
                rig.Accept(PhaseIdle, 7, 2); rig.Draw();
                return rig.Record.active && ReferenceEquals(first, rig.Pool) && first.destroys == 0
                    && rig.Record.staleOperations == 1 && AkSoundEngine.LoopStops == 0;
            });
            ContinuousCase("continuous-origin-revocation-retires", delegate {
                var rig = new ContinuousMuzzleRig(); rig.Accept(PhaseFire, 7, 1); rig.Draw();
                VFXPool first = rig.Pool;
                rig.view.peer.originBinding++; rig.Draw();
                return first.destroys == 1 && !rig.Record.active && !rig.view.Present;
            });
            ContinuousCase("continuous-operation-wrap-restores-state", delegate {
                var rig = new ContinuousMuzzleRig(); rig.Accept(PhaseFire, ushort.MaxValue, 1); rig.Draw();
                VFXPool first = rig.Pool;
                rig.Accept(PhaseFire, 1, 0); rig.Draw();
                return first.destroys == 1 && rig.Pool != null && rig.Record.operationId == 1
                    && rig.Record.staleOperations == 0 && rig.Record.starts == 2;
            });
            ContinuousCase("continuous-no-native-resource-state-silent", delegate {
                var rig = new ContinuousMuzzleRig(); rig.Accept(PhaseFire, 7, 0); rig.Draw();
                rig.view.p.RetireRemoteGunPresentation(1, "fixture-boundary");
                rig.view.p.gunVisualResources.Remove(595);
                long skipped = rig.Record.ineligible;
                int reads = PickupObjectDatabase.Reads, created = VFXPool.Created, logs = rig.view.p.logs.Count;
                for (int frame = 0; frame < 5; frame++)
                    rig.view.p.TickRemoteGunPresentation(1, rig.view.peer, rig.view.p.DescriptorFor(1),
                        rig.view.p.remoteGunVisuals[1]);
                return rig.Record.ineligible == skipped && PickupObjectDatabase.Reads == reads
                    && VFXPool.Created == created && rig.view.p.logs.Count == logs;
            });
            ContinuousCase("continuous-audio-only-state-preserves-emitter-and-counts", delegate {
                var rig = new ContinuousMuzzleRig(); rig.gun.usesContinuousMuzzleFlash = false;
                rig.Receive(rig.Sample(PhaseFire)); rig.Draw();
                GameObject audio = rig.Record.audio;
                rig.Receive(rig.Sample(PhaseFire));
                int reads = PickupObjectDatabase.Reads, logs = rig.view.p.logs.Count;
                for (int frame = 0; frame < 10; frame++) rig.Draw();
                return audio != null && ReferenceEquals(audio, rig.Record.audio) && !audio.destroyQueued
                    && rig.Record.starts == 1 && rig.Record.ineligible == 0 && rig.Record.audioPosted
                    && rig.Record.playingId == 1 && PickupObjectDatabase.Reads - reads == 10
                    && rig.view.p.logs.Count == logs && AkSoundEngine.ShotPosts == 1 && VFXPool.SpawnCalls == 0;
            });
            ContinuousCostCase("continuous-ordinary-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Projectile;
            });
            ContinuousCostCase("continuous-noncontinuous-beam-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.gun.usesContinuousMuzzleFlash = false;
            });
            ContinuousCostCase("continuous-null-pool-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.gun.muzzleFlashEffects = null;
            });
            ContinuousCostCase("continuous-none-pool-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.source.type = VFXPoolType.None;
            });
            ContinuousCostCase("continuous-null-groups-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.source.effects = null;
            });
            ContinuousCostCase("continuous-empty-groups-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.source.effects = new VFXComplex[0];
            });
            ContinuousCostCase("continuous-empty-complexes-state-silent", delegate(ContinuousMuzzleRig rig) {
                rig.source.effects = new[] { null, new VFXComplex(), new VFXComplex { effects = new object[0] } };
            });
        }

        private static void ContinuousCostCase(string name, Action<ContinuousMuzzleRig> configure)
        {
            ContinuousCase(name, delegate {
                var rig = new ContinuousMuzzleRig(); configure(rig);
                rig.Accept(PhaseFire, 7, 0); rig.Draw();
                long skipped = rig.Record.ineligible;
                int reads = PickupObjectDatabase.Reads, created = VFXPool.Created, logs = rig.view.p.logs.Count;
                for (int frame = 0; frame < 10; frame++) rig.Draw();
                return skipped == 0 && rig.Record.ineligible == 0 && rig.Record.starts == 0
                    && PickupObjectDatabase.Reads - reads == 10 && VFXPool.Created == created
                    && VFXPool.SpawnCalls == 0 && rig.view.p.logs.Count == logs && AkSoundEngine.ShotPosts == 0;
            });
        }

        public static int ContinuousMuzzleMain()
        {
            ContinuousMuzzleCases();
            Console.WriteLine("CONTINUOUS_MUZZLE checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }

    public static class ContinuousMuzzleEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.ContinuousMuzzleMain(); }
    }
}
