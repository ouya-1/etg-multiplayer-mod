using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

public class ModuleShootData
{
    public float chargeTime;
    public bool needsReload, onCooldown, chargeFired;
    public ProjectileModule.ChargeProjectile lastChargeProjectile;
    public BeamController beam;
    public int beamKnockbackID;
}
public class ProjectileData { }
public class KnockbackDoer { public void EndContinuousKnockback(int id) { } }
public class GameActor { public KnockbackDoer knockbackDoer = new KnockbackDoer(); }
public class PlayerStats
{
    public enum StatType { ChargeAmountMultiplier }
    public float GetStatValue(StatType stat) { return 1f; }
}
public partial class PlayerController : GameActor { public PlayerStats stats = new PlayerStats(); }
public class CameraController { public void StopContinuousScreenShake(Gun gun) { } }
public partial class GameManager
{
    public static bool AUDIO_ENABLED;
    public CameraController MainCameraController = new CameraController();
}
public class BeamController
{
    public bool knocksShooterBack;
    public static implicit operator bool(BeamController beam) { return beam != null; }
    public void CeaseAttack() { }
}
public static class BraveTime { public static float DeltaTime; }
public static class GlobalItemIds { public const int Starpew = 737; }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public partial class ProjectileModule
{
    public bool finalShot;
    public bool triggerCooldownForAnyChargeAmount;
    public bool IsFinalShot(ModuleShootData runtime, object owner) { return finalShot; }
    public partial class ChargeProjectile
    {
        public Projectile Projectile;
        public string AdditionalWwiseEvent;
    }
}
public class GunFixtureBase { public GameObject gameObject = new GameObject(); }
public partial class Gun : GunFixtureBase
{
    public Transform muzzleOffset, barrelOffset = new Transform();
    public readonly Dictionary<ProjectileModule, ModuleShootData> m_moduleData = new Dictionary<ProjectileModule, ModuleShootData>();
    public object CurrentOwner;
    public bool m_isCritting, m_isContinuousMuzzleFlashOut;
    public float gunAngle;
    public int shellsToLaunchOnFire, shellCasingOnFireFrameDelay;
    public Vector3 CasingLaunchPoint;
    public bool UsesRechargeLikeActiveItem, m_cachedIsGunBlocked, usesContinuousFireAnimation;
    public bool OverrideFinaleAudio, isAudioLoop, m_isAudioLooping, PreventNormalFireAudio, doesScreenShake;
    public float m_remainingActiveCooldownAmount;
    public GameActor m_owner = new PlayerController();
    public string dischargeAnimation;
    public List<ModuleShootData> m_activeBeams = new List<ModuleShootData>();
    public readonly List<ProjectileModule> releasedModules = new List<ProjectileModule>();
    public void HandleShootAnimation(ProjectileModule module) { }
    public void HandleChargeEffects(ProjectileModule.ChargeProjectile previous, ProjectileModule.ChargeProjectile next) { }
    public void EndChargeIntensity() { }
    public void DoScreenShake() { }
    public void ShootSingleProjectile(ProjectileModule module, ProjectileData data) { releasedModules.Add(module); }
    public void DecrementAmmoCost(ProjectileModule module) { }
    public void TriggerModuleCooldown(ProjectileModule module) { }
    public void Play(string animation) { }
    public void PlayIdleAnimation() { }
    public bool ReleaseVolleyForFixture() { return HandleEndGunShoot(Volley); }
    public void SpawnShellCasingAtPosition(Vector3 position) { }
    public void StartCoroutine(IEnumerator routine) { }
    public IEnumerator HandleShellCasingFireDelay() { yield break; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PacketSize = 24;
        private static void LogBoth(string message) { throw new InvalidOperationException(message); }

        private sealed class MuzzleRig
        {
            internal readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            internal readonly EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            internal readonly List<string> output = new List<string>();
            internal readonly Gun held, source;
            internal readonly ProjectileModule runtime;
            internal readonly VFXPool live, original;
            internal byte[] packet;
            private uint sequence;
            private readonly Guid incarnation = Guid.NewGuid();
            private readonly WireSessionKey session = new WireSessionKey(Guid.NewGuid(), 1);

            internal MuzzleRig()
            {
                PickupObjectDatabase.Guns.Clear();
                Time.unscaledTime = 10f;
                original = Pool("override", output);
                original.effects = new[] { new VFXComplex { effects = new[] {
                    new VFXObject { effect = new GameObject(), attached = true, usesZHeight = true, zHeight = 1f }
                } } };
                live = CopyPool(original, "live");
                runtime = Charged(live);
                held = new Gun { PickupObjectId = 274, DefaultModule = runtime, singleModule = runtime,
                    muzzleFlashEffects = Pool("normal", output), finalMuzzleFlashEffects = Pool("final", output),
                    CriticalMuzzleFlashEffects = Pool("critical", output), reloadEffects = Pool("reload", output),
                    emptyReloadEffects = Pool("empty", output) };
                held.m_moduleData[runtime] = new ModuleShootData { chargeTime = 1f };
                source = new Gun { PickupObjectId = 274, singleModule = Charged(original),
                    muzzleFlashEffects = held.muzzleFlashEffects, finalMuzzleFlashEffects = held.finalMuzzleFlashEffects,
                    CriticalMuzzleFlashEffects = held.CriticalMuzzleFlashEffects, reloadEffects = held.reloadEffects,
                    emptyReloadEffects = held.emptyReloadEffects };
                source.DefaultModule = source.singleModule;
                PickupObjectDatabase.Guns[274] = source;
                receiver.currentPeer = new Peer { gun = source, remoteGunId = 274 };
                receiver.currentPeer.poseGate.Watermark.Reset("muzzle-fixture", incarnation, session);
                GameObject visual = new GameObject();
                receiver.remoteGunVisuals[1] = new RemoteGunVisual { go = visual, body = new GameObject(), aimAngle = 16384 };
                receiver.remoteGunVfxLeases[1] = new RemoteGunVfxLease { go = visual };
                receiver.remoteGunVfxReplay = receiver.ReplayRemoteGunVfx;
                Instance = sender;
                GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { CurrentGun = held } };
            }

            internal void Shoot()
            {
                Instance = sender;
                GameManager.Instance.PrimaryPlayer.CurrentGun = held;
                held.HandleShootEffects(runtime);
            }
            internal byte[] Write(byte phase)
            { packet = sender.WriteMuzzleFooterFixture(held, phase); return packet; }
            internal bool Receive(byte[] data, bool nextSequence)
            {
                if (nextSequence) sequence++;
                float renderTime;
                PoseAcceptResult accepted = receiver.currentPeer.poseGate.Ingest(session, incarnation, 1, 1,
                    sequence, 0, false, PosePayloadHash(data), 1, Time.unscaledTime, out renderTime);
                if (accepted.Accepted) receiver.ReadMuzzleFooterFixture(receiver.currentPeer, data);
                return accepted.Accepted;
            }
            internal void Draw() { receiver.ReplayRemoteGunVfx(1); }
            internal void Deliver()
            {
                Write(PhaseIdle);
                if (!Receive(packet, true)) throw new InvalidOperationException("new pose rejected");
                Draw();
            }
            internal int Count(string label) { return output.FindAll(delegate(string item) { return item == label; }).Count; }
            internal uint Address { get { return packet.Length >= 74 ? BitConverter.ToUInt32(packet, 70) : 0u; } }
        }

        private static VFXPool Pool(string label, List<string> output)
        { return new VFXPool { label = label, spawns = output }; }

        private static ProjectileModule Charged(VFXPool pool)
        {
            ProjectileModule module = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Charged };
            module.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {
                ChargeTime = 0.5f, UsedProperties = (ProjectileModule.ChargeProjectileProperties)32, OverrideMuzzleFlashVfxPool = pool });
            return module;
        }

        private static VFXPool CopyPool(VFXPool source, string label)
        {
            VFXPool clone = Pool(label, source.spawns);
            clone.type = source.type;
            clone.effects = new VFXComplex[source.effects.Length];
            for (int group = 0; group < clone.effects.Length; group++)
            {
                VFXObject[] items = source.effects[group].effects;
                clone.effects[group] = new VFXComplex { effects = new VFXObject[items.Length] };
                for (int index = 0; index < items.Length; index++)
                {
                    VFXObject item = items[index];
                    clone.effects[group].effects[index] = new VFXObject { effect = item.effect, attached = item.attached,
                        orphaned = item.orphaned, persistsOnDeath = item.persistsOnDeath, usesZHeight = item.usesZHeight,
                        zHeight = item.zHeight, alignment = item.alignment, destructible = item.destructible };
                }
            }
            return clone;
        }

        private static void MuzzleCase(string name, Func<bool> assertion)
        {
            try { Check(assertion(), name); }
            catch (Exception error)
            {
                Console.WriteLine("ERROR " + name + " " + error.GetType().Name + ": " + error.Message);
                Check(false, name);
            }
        }

        private static void MuzzleTransportCases()
        {
            MuzzleCase("muzzle-pose-layout-91", delegate { MuzzleRig rig = new MuzzleRig(); return rig.Write(PhaseIdle).Length == 91; });
            MuzzleCase("muzzle-footprint-offset-74", delegate { return RoomFootprintWire.Offset == 74; });
            MuzzleCase("muzzle-secondary-offset-56", delegate { return WeaponSecondaryOffset == 56 && WeaponSecondaryBlockSize == 14; });
            MuzzleCase("muzzle-native-override-wins-final-critical", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.runtime.finalShot = true; rig.held.m_isCritting = true; rig.Shoot();
                return rig.Count("live") == 1 && rig.Count("normal") == 0 && rig.Count("final") == 0 && rig.Count("critical") == 0;
            });
            MuzzleCase("muzzle-capture-override-flags", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); return (rig.Write(PhaseIdle)[WeaponPhaseOffset + 3] & 0x1c) == 0x1c;
            });
            MuzzleCase("muzzle-footer-address-274", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver();
                return rig.Address == 274u && rig.receiver.currentPeer.remoteMuzzleOverrideAddress == 274u;
            });
            MuzzleCase("muzzle-replay-db-override", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver();
                return rig.Count("override") == 1 && rig.Count("normal") == 0;
            });
            MuzzleCase("muzzle-replay-held-anchor", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver();
                return rig.original.lastParent == rig.receiver.remoteGunVfxLeases[1].go.transform
                    && Math.Abs(rig.original.lastAngle - 90f) < 0.01f;
            });
            MuzzleCase("muzzle-repeated-draw-once", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver(); int count = rig.output.Count; rig.Draw(); rig.Draw();
                return rig.output.Count == count;
            });
            MuzzleCase("muzzle-replay-scope-not-recaptured", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Write(PhaseIdle); rig.Receive(rig.packet, true);
                Instance = rig.receiver; GameManager.Instance.PrimaryPlayer.CurrentGun = rig.source; rig.Draw();
                return rig.receiver.gunVfxEvents.Count == 0;
            });
            MuzzleCase("muzzle-hash-excludes-whole-footer", delegate {
                MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle); uint before = PosePayloadHash(data);
                for (int offset = WeaponFooterOffset; offset < RoomFootprintWire.Offset; offset++) data[offset] ^= 0x35;
                return PosePayloadHash(data) == before;
            });
            MuzzleCase("muzzle-hash-excludes-new-address", delegate {
                MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle); uint before = PosePayloadHash(data);
                for (int offset = 70; offset < 74; offset++) data[offset] ^= 0x35;
                return PosePayloadHash(data) == before;
            });
            MuzzleCase("muzzle-address-only-same-seq-rejected", delegate {
                MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle); rig.Receive(data, true); data[70] ^= 1;
                return !rig.Receive(data, false);
            });
            MuzzleCase("muzzle-hash-still-includes-room", delegate {
                MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle); uint before = PosePayloadHash(data);
                data[RoomFootprintWire.Offset + 1] = 1; return PosePayloadHash(data) != before;
            });
            MuzzleCase("muzzle-footprint-exact-length", delegate {
                RoomFootprint footprint; MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle);
                RoomFootprintWire.Write(data, new RoomFootprint { Present = true, MinX = 2, MaxX = 3, MinY = 4, MaxY = 5 });
                return RoomFootprintWire.TryRead(data, out footprint) && footprint.MinX == 2
                    && !RoomFootprintWire.TryRead(new byte[data.Length - 1], out footprint)
                    && !RoomFootprintWire.TryRead(new byte[data.Length + 1], out footprint);
            });
            MuzzleCase("muzzle-unknown-address-drops", delegate {
                MuzzleRig rig = new MuzzleRig(); byte[] data = rig.Write(PhaseIdle);
                data[WeaponPhaseOffset + 3] = 0x1c; BitConverter.GetBytes(60000u).CopyTo(data, 70);
                rig.Receive(data, true); rig.Draw(); return rig.output.Count == 0 && rig.receiver.gunVfxDropped == 1;
            });
        }

        private static void MuzzleCatalogCases()
        {
            MuzzleCase("muzzle-canonical-alternate-after-null", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.source.RawSourceVolley = new ProjectileVolleyData();
                rig.source.RawSourceVolley.projectiles.Add(null); rig.source.alternateVolley = new ProjectileVolleyData();
                rig.source.alternateVolley.projectiles.Add(Charged(rig.original)); rig.Shoot(); rig.Deliver();
                return rig.Address == (274u | (1u << 16)) && rig.Count("override") == 1;
            });
            MuzzleCase("muzzle-canonical-final-after-duplicate", delegate {
                MuzzleRig rig = new MuzzleRig(); ProjectileModule head = new ProjectileModule();
                head.finalVolley = new ProjectileVolleyData(); head.finalVolley.projectiles.Add(Charged(rig.original));
                rig.source.RawSourceVolley = new ProjectileVolleyData();
                rig.source.RawSourceVolley.projectiles.Add(head); rig.source.RawSourceVolley.projectiles.Add(head);
                rig.source.alternateVolley = new ProjectileVolleyData(); rig.source.alternateVolley.projectiles.Add(null);
                rig.Shoot(); rig.Deliver(); return rig.Address == (274u | (3u << 16)) && rig.Count("override") == 1;
            });
            MuzzleCase("muzzle-charge-index-preserved", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.source.singleModule.chargeProjectiles.Insert(0, null);
                rig.Shoot(); rig.Deliver(); return rig.Address == (274u | (1u << 24)) && rig.Count("override") == 1;
            });
            MuzzleCase("muzzle-equivalent-first-match", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.source.singleModule.chargeProjectiles.Add(rig.source.singleModule.chargeProjectiles[0]);
                rig.Shoot(); rig.Deliver(); return rig.Address == 274u && rig.Count("override") == 1;
            });
            MuzzleCase("muzzle-duct-tape-candidate", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.held.PickupObjectId = 22;
                rig.held.DuctTapeMergedGunIDs = new List<int> { 274 }; rig.Shoot(); rig.Deliver();
                return rig.Address == 274u && rig.Count("override") == 1;
            });
            MuzzleCase("muzzle-current-before-merged", delegate {
                MuzzleRig rig = new MuzzleRig(); PickupObjectDatabase.Guns[22] = new Gun { singleModule = Charged(rig.original) };
                rig.held.DuctTapeMergedGunIDs = new List<int> { 22 }; rig.Shoot(); rig.Deliver(); return rig.Address == 274u;
            });
            MuzzleCase("muzzle-no-whole-database-search", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.held.PickupObjectId = 22; rig.Shoot(); rig.Write(PhaseIdle);
                return (rig.packet[WeaponPhaseOffset + 3] & FlagFireCaptured) == 0 && rig.sender.gunVfxDropped == 1;
            });
            MuzzleCase("muzzle-address-batches-stay-separate", delegate {
                MuzzleRig rig = new MuzzleRig(); VFXPool next = Pool("next", rig.output);
                next.effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = new GameObject() } } } };
                rig.source.singleModule.chargeProjectiles.Add(Charged(next).chargeProjectiles[0]);
                rig.Shoot(); rig.runtime.chargeProjectiles[0].OverrideMuzzleFlashVfxPool = next; rig.Shoot();
                rig.Deliver(); bool first = FireCount(rig.packet[WeaponPhaseOffset + 3]) == 1 && rig.sender.gunVfxEvents.Count == 1;
                rig.Deliver(); return first && rig.Address == (274u | (1u << 24)) && rig.Count("override") == 1 && rig.Count("next") == 2;
            });
            MuzzleCase("muzzle-same-address-count-batch", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Shoot(); rig.Deliver();
                return FireCount(rig.packet[WeaponPhaseOffset + 3]) == 2 && rig.Count("override") == 2;
            });
            MuzzleCase("muzzle-new-seq-address-changes-fire-token", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver(); ushort operation = rig.receiver.currentPeer.remoteOperationId;
                VFXPool next = Pool("next", rig.output);
                next.effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = new GameObject() } } } };
                rig.source.singleModule.chargeProjectiles.Add(Charged(next).chargeProjectiles[0]);
                rig.runtime.chargeProjectiles[0].OverrideMuzzleFlashVfxPool = next; rig.Shoot(); rig.Write(PhaseIdle);
                BitConverter.GetBytes(operation).CopyTo(rig.packet, WeaponPhaseOffset + 1);
                rig.Receive(rig.packet, true); rig.Draw(); rig.Draw();
                return rig.Count("override") == 1 && rig.Count("next") == 2;
            });
            MuzzleCase("muzzle-normal-footer-clears-address", delegate {
                MuzzleRig rig = new MuzzleRig(); rig.Shoot(); rig.Deliver(); rig.runtime.chargeProjectiles[0].UsedProperties = 0;
                rig.Shoot(); rig.Deliver(); return rig.Address == 0u && rig.receiver.currentPeer.remoteMuzzleOverrideAddress == 0u && rig.Count("normal") == 2;
            });
        }

        private static MuzzleRig MatterAntimatterRig(float chargeTime)
        {
            MuzzleRig rig = new MuzzleRig();
            ProjectileModule ordinary = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.SemiAutomatic };
            rig.held.Volley = new ProjectileVolleyData();
            rig.held.Volley.projectiles.Add(ordinary); rig.held.Volley.projectiles.Add(rig.runtime);
            rig.held.RawSourceVolley = rig.held.Volley; rig.held.DefaultModule = ordinary;
            rig.held.m_moduleData[ordinary] = new ModuleShootData();
            rig.held.m_moduleData[rig.runtime].chargeTime = chargeTime;
            ProjectileModule.ChargeProjectile charged = rig.runtime.chargeProjectiles[0];
            charged.ChargeTime = 1.5f; charged.UsedProperties = (ProjectileModule.ChargeProjectileProperties)48;
            charged.Projectile = new Projectile();
            rig.source.RawSourceVolley = new ProjectileVolleyData();
            rig.source.RawSourceVolley.projectiles.Add(new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.SemiAutomatic });
            ProjectileModule catalogCharge = Charged(rig.original);
            catalogCharge.chargeProjectiles[0].ChargeTime = 1.5f;
            catalogCharge.chargeProjectiles[0].UsedProperties = (ProjectileModule.ChargeProjectileProperties)48;
            catalogCharge.chargeProjectiles[0].Projectile = new Projectile();
            rig.source.RawSourceVolley.projectiles.Add(catalogCharge);
            BraveTime.DeltaTime = 0f;
            return rig;
        }

        private static void MatterAntimatterEndCases()
        {
            MuzzleCase("muzzle-274-used-properties48-not-charge-vfx", delegate {
                MuzzleRig rig = MatterAntimatterRig(1.5f); ProjectileModule.ChargeProjectile charge = rig.runtime.chargeProjectiles[0];
                return (int)charge.UsedProperties == 48 && charge.UsesOverrideMuzzleFlashVfxPool && !charge.UsesVfx;
            });
            MuzzleCase("muzzle-274-end-below-threshold-no-event", delegate {
                MuzzleRig rig = MatterAntimatterRig(1.49f); bool fired = rig.held.ReleaseVolleyForFixture(); rig.Write(PhaseIdle);
                return !fired && rig.held.releasedModules.Count == 0 && rig.sender.gunVfxCaptured == 0
                    && (rig.packet[WeaponPhaseOffset + 3] & FlagFireCaptured) == 0;
            });
            MuzzleCase("muzzle-274-end-second-module-effects-reachable", delegate {
                MuzzleRig rig = MatterAntimatterRig(1.5f); bool fired = rig.held.ReleaseVolleyForFixture();
                return fired && rig.held.releasedModules.Count == 1 && rig.held.releasedModules[0] == rig.runtime
                    && rig.Count("live") == 1 && rig.Count("normal") == 0 && rig.sender.gunVfxCaptured == 1;
            });
            MuzzleCase("muzzle-274-end-canonical-274-1-0", delegate {
                MuzzleRig rig = MatterAntimatterRig(1.5f); rig.held.ReleaseVolleyForFixture(); rig.Deliver();
                return rig.Address == (274u | (1u << 16)) && rig.receiver.currentPeer.remoteMuzzleOverrideAddress == rig.Address;
            });
            MuzzleCase("muzzle-274-end-replays-override", delegate {
                MuzzleRig rig = MatterAntimatterRig(1.5f); rig.held.ReleaseVolleyForFixture(); rig.Deliver();
                return rig.Count("override") == 1 && rig.Count("normal") == 0;
            });
        }

        private static void MuzzleConfigurationCases()
        {
            string[] fields = { "resource", "orphaned", "attached", "persists", "uses-height", "height", "alignment", "destructible", "type", "groups-null", "groups-empty", "effects-null", "effects-empty", "group-order", "effect-order" };
            foreach (string field in fields)
            {
                string captured = field;
                MuzzleCase("muzzle-config-" + captured, delegate {
                    MuzzleRig rig = new MuzzleRig(); VFXObject item = rig.live.effects[0].effects[0];
                    switch (captured)
                    {
                        case "resource": item.effect = new GameObject(); break;
                        case "orphaned": item.orphaned = !item.orphaned; break;
                        case "attached": item.attached = !item.attached; break;
                        case "persists": item.persistsOnDeath = !item.persistsOnDeath; break;
                        case "uses-height": item.usesZHeight = !item.usesZHeight; break;
                        case "height": item.zHeight += 1f; break;
                        case "alignment": item.alignment = VFXAlignment.NormalAligned; break;
                        case "destructible": item.destructible = !item.destructible; break;
                        case "type": rig.live.type = VFXPoolType.Single; break;
                        case "groups-null": rig.original.effects = null; break;
                        case "groups-empty": rig.original.effects = new VFXComplex[0]; break;
                        case "effects-null": rig.live.effects[0].effects = null; break;
                        case "effects-empty": rig.live.effects[0].effects = new VFXObject[0]; break;
                        case "group-order":
                            VFXComplex extra = new VFXComplex { effects = new[] { new VFXObject { effect = new GameObject() } } };
                            rig.live.effects = new[] { extra, rig.live.effects[0] };
                            rig.original.effects = new[] { rig.original.effects[0], extra }; break;
                        case "effect-order":
                            VFXObject other = new VFXObject { effect = new GameObject() };
                            rig.live.effects[0].effects = new[] { other, item };
                            rig.original.effects[0].effects = new[] { rig.original.effects[0].effects[0], other }; break;
                    }
                    rig.Shoot(); rig.Write(PhaseIdle);
                    return rig.sender.gunVfxDropped == 1 && (rig.packet[WeaponPhaseOffset + 3] & FlagFireCaptured) == 0;
                });
            }
        }

        public static int RunChargeMuzzle()
        {
            Harmony harmony = new Harmony("etgm.fixture.charge-muzzle");
            try
            {
                new EtgMultiplayerPlugin().InstallMuzzleFixture(harmony);
                MuzzleTransportCases(); MuzzleCatalogCases(); MuzzleConfigurationCases(); MatterAntimatterEndCases();
            }
            finally { Instance = null; GameManager.Instance = null; }
            Console.WriteLine("CHARGE-MUZZLE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class ChargeMuzzleOverrideTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunChargeMuzzle(); }
}
