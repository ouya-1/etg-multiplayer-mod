using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PacketSize = 24, MaxPeers = 4;
        private const byte ProtocolRevision = 255;
        private bool sessionStarted = true;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 77;
            public ushort remoteGunId, remoteGunSprite, remoteGunAngle, remoteOperationId;
            public byte remoteGunState, remotePhase, remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public Vector2 remoteGunOffset;
            public Color remoteOverrideColor, remoteFlatColor;
            public bool hasRemoteOverrideColor, hasRemoteFlatColor;
        }
        private sealed class ConfigEntry<T> { public T Value; }
        private readonly ConfigEntry<float> cfgSendRateHz = new ConfigEntry<float> { Value = 20f };
        private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
        private int casingSchedules, shellCalls;
        private void SendWeaponDescriptor() { }
        private void WriteDeathPresentation(byte[] packet, PlayerController player) { }
        private static void IngestDeathPresentation(Peer peer, byte[] packet) { }
        private void DisposeRemoteSecondaryGunVisual(int slot, string reason) { }
        private void LogBoth(string message) { }
        private bool verboseLogs = true;
        private static EtgMultiplayerPlugin Instance;
        private bool IsLocalTrickGunAlternate(Gun gun) { return false; }
        private static int EffectiveGunPickupId(Gun gun) { return gun.PickupObjectId; }
        private static ushort ToWireGunId(int id) { return (ushort)id; }
        private static ushort FromWireGunId(int id) { return (ushort)id; }
        private StockGunMap pickupWireMap = new StockGunMap();
        private sealed class StockGunMap
        {
            public int ToWirePickupId(int id, bool gun) { return id; }
            public Gun ShadowGun(ushort id) { return PickupObjectDatabase.GetById(id) as Gun; }
        }
        private bool RemoteGunShotSeen(int slot, float since) { return false; }
        private GunVisualResource ResolveGunVisual(ushort gunId)
        { return new GunVisualResource { nativeGun = PickupObjectDatabase.GetById(gunId) as Gun }; }
        private bool RemoteCasingWorldPosition(int slot, ushort gunId, string childName, float angle,
            out Vector3 position, out string source, out bool fallback)
        { position = Vector3.zero; source = "fixture-mount"; fallback = false; return true; }
        private void SpawnRemoteShellCasing(GameObject prefab, Vector3 position, float angle) { shellCalls++; }
        private void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle)
        { throw new InvalidOperationException("22/35 have no reload clip"); }
        private void StartCoroutine(IEnumerator routine)
        {
            casingSchedules++;
            if (routine.MoveNext()) scheduled.Add(routine);
        }
        private void Advance(float seconds)
        {
            Time.deltaTime = seconds;
            BraveTime.DeltaTime = seconds;
            Time.unscaledTime += seconds;
            for (int index = scheduled.Count - 1; index >= 0; index--)
                if (!scheduled[index].MoveNext()) scheduled.RemoveAt(index);
        }

        private sealed class DualRig
        {
            public readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            public readonly EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            public readonly Peer peer = new Peer();
            public readonly Gun primary, secondary;
            public DualRig()
            {
                Time.unscaledTime = 10f;
                Time.deltaTime = 0f;
                PickupObjectDatabase.Guns.Clear();
                PlayerController player = new GameObject("owner").AddComponent<PlayerController>();
                primary = MakeGun(35, player, 0.7f);
                secondary = MakeGun(22, player, 0.7f);
                player.CurrentGun = primary;
                player.CurrentSecondaryGun = secondary;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                receiver.remotePlayers[1] = peer;
            }
            private static Gun MakeGun(int gunId, PlayerController owner, float reloadTime)
            {
                string animation = gunId == 35 ? "BulletBro_Revolver_Green_reload" : "BulletBro_Revolver_Red_reload";
                tk2dSpriteAnimator animator = new GameObject("animator").AddComponent<tk2dSpriteAnimator>();
                animator.Library = new tk2dSpriteAnimation {
                    clips = new object[] { new tk2dSpriteAnimationClip { name = animation, fps = 12f } }
                };
                Gun gun = new Gun { PickupObjectId = gunId, CurrentOwner = owner,
                    shellCasing = new GameObject("ShellCasing"), shellsToLaunchOnReload = 6,
                    reloadShellLaunchFrame = 2, reloadAnimation = animation, spriteAnimator = animator,
                    AdjustedReloadTime = reloadTime };
                gun.transform.parent = owner.transform;
                PickupObjectDatabase.Guns[gunId] = gun;
                return gun;
            }
            public byte[] Write()
            {
                byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
                sender.WriteWeaponFooter(packet);
                return packet;
            }
            public byte[] Deliver()
            {
                byte[] packet = Write();
                receiver.IngestWeaponFooter(peer, packet);
                return packet;
            }
            public ushort SecondaryOperation { get { return receiver.remoteSecondarySamples[1].operationId; } }
            public RemoteGunOperation Operation { get { return receiver.remoteGunOperations[1]; } }
        }

        private static int dualChecks, dualFailures, dualErrors;
        private static void CheckDual(bool condition, string name)
        {
            dualChecks++;
            if (!condition) dualFailures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void RunDual(string name, Action body)
        {
            try { body(); }
            catch (Exception error)
            { dualErrors++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private static void TwinReload()
        {
            DualRig rig = new DualRig();
            rig.Deliver();
            rig.primary.IsReloading = true;
            rig.secondary.IsFiring = true;
            byte[] first = rig.Deliver();
            ushort primaryOperation = rig.peer.remoteOperationId;
            ushort secondaryOperation = rig.SecondaryOperation;
            float reloadStarted = rig.Operation.reloadStartedAt;
            CheckDual(first.Length == WeaponFooterOffset + WeaponFooterSize && WeaponSecondaryOffset == 56
                && first[WeaponFooterOffset] == 255
                && rig.peer.remoteGunId == 35 && rig.peer.remotePhase == PhaseReload
                && rig.receiver.remoteSecondarySamples[1].phase == PhaseFire, "twin-footer-native-phases");
            CheckDual(rig.receiver.casingSchedules == 1 && rig.Operation.reloads == 1,
                "twin-first-reload-schedules-once");
            rig.secondary.IsFiring = false;
            rig.receiver.Advance(0.05f);
            rig.Deliver();
            rig.receiver.Advance(0.15f);
            CheckDual(rig.receiver.shellCalls == 6 && rig.receiver.remoteReloadShells == 6
                && rig.receiver.scheduled.Count == 0, "twin-first-six-shells-before-next-click");
            rig.receiver.Advance(0.15f);
            rig.secondary.IsFiring = true;
            rig.Deliver();
            CheckDual(rig.peer.remoteOperationId == primaryOperation, "twin-secondary-fire-keeps-primary-operation");
            CheckDual(rig.peer.remoteOperationFlags == 0 && rig.SecondaryOperation != secondaryOperation,
                "twin-secondary-edge-without-primary-edge");
            CheckDual(rig.receiver.casingSchedules == 1, "twin-secondary-fire-no-second-schedule");
            CheckDual(rig.Operation.reloads == 1 && rig.Operation.reloadStartedAt == reloadStarted,
                "twin-secondary-fire-keeps-reload-window");
            rig.receiver.Advance(0.2f);
            CheckDual(rig.receiver.shellCalls == 6 && rig.receiver.remoteReloadShells == 6,
                "twin-secondary-fire-no-second-six-shells");
            int schedules = rig.receiver.casingSchedules;
            int reloads = rig.Operation.reloads;
            rig.Deliver();
            rig.Deliver();
            CheckDual(rig.receiver.casingSchedules == schedules && rig.Operation.reloads == reloads,
                "twin-stable-footer-does-not-reschedule");
            rig.receiver.Advance(0.15f);
            rig.primary.IsReloading = false;
            rig.secondary.IsFiring = false;
            rig.Deliver();
            CheckDual(rig.Operation.reloadEndedAt >= rig.Operation.reloadStartedAt
                && rig.receiver.casingSchedules == schedules, "twin-idle-closes-reload");
            int shells = rig.receiver.shellCalls;
            rig.receiver.Advance(0.3f);
            rig.primary.IsReloading = true;
            rig.Deliver();
            CheckDual(rig.receiver.casingSchedules == schedules + 1 && rig.Operation.reloads == reloads + 1,
                "twin-new-primary-reload-schedules-again");
            rig.receiver.Advance(0.2f);
            CheckDual(rig.receiver.shellCalls == shells + 6, "twin-new-primary-reload-emits-six");
        }
        private static void FireIsolation()
        {
            DualRig rig = new DualRig();
            rig.secondary.IsFiring = true;
            rig.Deliver();
            ushort secondaryOperation = rig.SecondaryOperation;
            ushort primaryOperation = rig.peer.remoteOperationId;
            rig.sender.QueueGunVfxEvent(rig.primary, GunVfxFireNormal);
            rig.Deliver();
            CheckDual(rig.peer.remoteOperationId == primaryOperation + 1
                && (rig.peer.remoteOperationFlags & FlagFireCaptured) != 0, "fire-drain-advances-primary");
            CheckDual(rig.SecondaryOperation == secondaryOperation, "fire-drain-keeps-secondary-operation");
            primaryOperation = rig.peer.remoteOperationId;
            rig.secondary.IsFiring = false;
            rig.Deliver();
            rig.secondary.IsFiring = true;
            rig.Deliver();
            CheckDual(rig.peer.remoteOperationId == primaryOperation, "later-secondary-edge-keeps-primary-operation");
            CheckDual(rig.SecondaryOperation != secondaryOperation, "later-secondary-edge-advances-own-operation");
        }
        private static void SceneIsolation()
        {
            DualRig rig = new DualRig();
            rig.secondary.IsFiring = true;
            rig.Deliver();
            ushort secondaryOperation = rig.SecondaryOperation;
            ushort primaryOperation = rig.peer.remoteOperationId;
            rig.sender.QueueReloadSceneEvent(rig.primary, ReloadSceneSpawnPending, "fixture-capture-boundary");
            rig.Deliver();
            CheckDual(rig.peer.remoteOperationId == primaryOperation + 1
                && (rig.peer.remoteOperationFlags & 64) != 0, "scene-capture-advances-primary");
            CheckDual(rig.SecondaryOperation == secondaryOperation, "scene-capture-keeps-secondary-operation");
            rig.primary.IsReloading = true;
            rig.Deliver();
            primaryOperation = rig.peer.remoteOperationId;
            secondaryOperation = rig.SecondaryOperation;
            rig.sender.QueueReloadSceneEvent(rig.primary, ReloadSceneDigPending, "fixture-reload-boundary");
            rig.Deliver();
            CheckDual(rig.peer.remoteOperationId == primaryOperation && rig.SecondaryOperation == secondaryOperation
                && (rig.peer.remoteOperationFlags & 128) != 0, "scene-during-reload-keeps-both-operations");
        }
        private static void Wrap(bool secondary)
        {
            DualRig rig = new DualRig();
            rig.sender.localOperationId = ushort.MaxValue;
            FieldInfo secondaryCounter = typeof(EtgMultiplayerPlugin).GetField("localSecondaryOperationId",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (secondaryCounter != null) secondaryCounter.SetValue(rig.sender, ushort.MaxValue);
            byte[] before = rig.Write();
            if (secondary) rig.secondary.IsFiring = true;
            else rig.primary.IsFiring = true;
            byte[] after = rig.Write();
            int ownOffset = secondary ? WeaponSecondaryOffset + 11 : WeaponPhaseOffset + 1;
            int otherOffset = secondary ? WeaponPhaseOffset + 1 : WeaponSecondaryOffset + 11;
            string hand = secondary ? "secondary" : "primary";
            CheckDual(BitConverter.ToUInt16(after, ownOffset) == 1, hand + "-wrap-skips-zero");
            CheckDual(BitConverter.ToUInt16(after, otherOffset) == BitConverter.ToUInt16(before, otherOffset),
                hand + "-wrap-keeps-other-hand");
            byte[] stable = rig.Write();
            CheckDual(BitConverter.ToUInt16(stable, ownOffset) == 1, hand + "-stable-after-wrap");
        }
        public static int RunDualWieldOperations()
        {
            RunDual("twin-reload", TwinReload);
            RunDual("fire", FireIsolation);
            RunDual("scene", SceneIsolation);
            RunDual("primary-wrap", delegate { Wrap(false); });
            RunDual("secondary-wrap", delegate { Wrap(true); });
            Console.WriteLine("DUAL_WIELD_OPERATION checks=" + dualChecks + " failures=" + dualFailures
                + " errors=" + dualErrors + " native=false");
            return dualErrors != 0 ? 2 : dualFailures == 0 ? 0 : 1;
        }
    }
}

public static class DualWieldOperationTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunDualWieldOperations(); }
}
