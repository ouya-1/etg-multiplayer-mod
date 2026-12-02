using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public sealed class GameObject { }
    public struct Vector3 { }
    public static class Time
    {
        public static float deltaTime;
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
    }
}

public static class BraveTime
{
    public static float DeltaTime;
}

public sealed class Gun
{
    public GameObject shellCasing, clipObject;
    public int shellsToLaunchOnReload, reloadShellLaunchFrame, clipsToLaunchOnReload, reloadClipLaunchFrame;
    public string reloadAnimation, emptyReloadAnimation;
}

public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static object GetById(int id) { return Guns[id]; }
}

public sealed class FixturePickupMap
{
    public Gun ShadowGun(ushort id) { return PickupObjectDatabase.Guns[id]; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly FixturePickupMap pickupWireMap = new FixturePickupMap();
        private const int MaxPeers = 3;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private const byte PhaseIdle = 0, PhaseReload = 2;
        private sealed class Peer
        {
            public ushort remoteGunId = 35, remoteOperationId = 10, remoteGunAngle;
            public byte remotePhase = PhaseReload;
        }
        private struct RemoteSecondarySample
        {
            public bool present;
            public byte phase;
            public ushort operationId, angle;
        }
        private sealed class ConfigEntry { public float Value = 20f; }
        private readonly ConfigEntry cfgSendRateHz = new ConfigEntry();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples =
            new Dictionary<int, RemoteSecondarySample>();
        private readonly Peer[] remoteReloadPeer = new Peer[MaxPeers + 1];
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        private long remoteReloadNoConfig, remoteReloadCancelSkips, remoteReloadShells, remoteReloadClips;
        private int shellCalls, clipCalls;
        private bool mountAvailable = true;
        private static int checks, failures;

        private void RemoteReloadLog(string text) { }
        private static float RemoteGunClipFps(Gun gun, string clipName, out bool fallback)
        {
            fallback = false;
            return 10f;
        }
        private bool RemoteCasingWorldPosition(int slot, ushort gunId, string childName, float angle,
            out Vector3 position, out string source, out bool fallback)
        {
            position = new Vector3();
            source = childName;
            fallback = false;
            return mountAvailable;
        }
        private void SpawnRemoteShellCasing(GameObject prefab, Vector3 position, float angle) { shellCalls++; }
        private void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle) { clipCalls++; }
        private void StartCoroutine(IEnumerator routine)
        {
            if (routine.MoveNext()) routines.Add(routine);
        }
        private void Advance(float unitySeconds, float gameSeconds)
        {
            Time.deltaTime = unitySeconds;
            BraveTime.DeltaTime = gameSeconds;
            for (int index = routines.Count - 1; index >= 0; index--)
                if (!routines[index].MoveNext()) routines.RemoveAt(index);
        }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Rig(bool secondary, bool immediate = false)
        {
            PickupObjectDatabase.Guns.Clear();
            PickupObjectDatabase.Guns[35] = new Gun {
                shellCasing = new GameObject(), shellsToLaunchOnReload = 6, reloadShellLaunchFrame = immediate ? 0 : 2,
                clipObject = new GameObject(), clipsToLaunchOnReload = 1, reloadClipLaunchFrame = immediate ? 0 : 3,
                reloadAnimation = "reload"
            };
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            plugin.remotePlayers[1] = peer;
            plugin.remoteReloadPeer[1] = peer;
            plugin.remoteSecondarySamples[1] = new RemoteSecondarySample {
                present = true, phase = PhaseReload, operationId = 10
            };
            plugin.Advance(0f, 0f);
            plugin.StartRemoteReloadCasings(1, peer, secondary, 35, 10);
            Check(plugin.routines.Count == 1 && plugin.shellCalls == 0 && plugin.clipCalls == 0,
                "configured-reload-waits-" + (secondary ? "secondary" : "primary"));
            return plugin;
        }
        private static void ClockCases(bool secondary)
        {
            string hand = secondary ? "secondary" : "primary";
            EtgMultiplayerPlugin zeroDelay = Rig(secondary, true);
            zeroDelay.Advance(0.016f, 0.016f);
            Check(zeroDelay.shellCalls == 6 && zeroDelay.clipCalls == 1 && zeroDelay.routines.Count == 0, "zero-delay-first-update-" + hand);
            EtgMultiplayerPlugin plugin = Rig(secondary);
            plugin.Advance(0.35f, 0.1f);
            Check(plugin.shellCalls == 0 && plugin.clipCalls == 0 && plugin.routines.Count == 1,
                "hitch-does-not-cross-game-delay-" + hand);
            plugin.Advance(0.35f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 0 && plugin.routines.Count == 1,
                "hitch-shell-before-clip-at-game-time-" + hand);
            plugin.Advance(0.35f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 1 && plugin.routines.Count == 0,
                "hitch-clip-after-third-game-frame-" + hand);
            plugin.Advance(0.35f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 1, "completed-once-" + hand);

            plugin = Rig(secondary);
            plugin.Advance(0.09f, 0.09f);
            plugin.Advance(0.09f, 0.09f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 0, "ordinary-shell-delay-" + hand);
            plugin.Advance(0.09f, 0.09f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 0, "ordinary-clip-still-waits-" + hand);
            plugin.Advance(0.01f, 0.01f);
            Check(plugin.clipCalls == 1 && plugin.routines.Count == 0, "ordinary-clip-delay-" + hand);

            plugin = Rig(secondary);
            for (int frame = 0; frame < 5; frame++) plugin.Advance(0f, 0f);
            Check(plugin.shellCalls == 0 && plugin.clipCalls == 0 && plugin.routines.Count == 1,
                "pause-retains-pending-ejections-" + hand);
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 0, "resume-shell-delay-" + hand);
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.clipCalls == 1 && plugin.routines.Count == 0, "resume-clip-delay-" + hand);
        }
        private static void CancelCases(bool secondary)
        {
            string hand = secondary ? "secondary" : "primary";
            for (int mode = 0; mode < 4; mode++)
            {
                EtgMultiplayerPlugin plugin = Rig(secondary);
                Peer peer = plugin.remotePlayers[1];
                if (mode == 0)
                {
                    peer.remotePhase = PhaseIdle;
                    RemoteSecondarySample sample = plugin.remoteSecondarySamples[1];
                    sample.phase = PhaseIdle;
                    plugin.remoteSecondarySamples[1] = sample;
                }
                else if (mode == 1)
                {
                    peer.remoteOperationId++;
                    RemoteSecondarySample sample = plugin.remoteSecondarySamples[1];
                    sample.operationId++;
                    plugin.remoteSecondarySamples[1] = sample;
                }
                else if (mode == 2) plugin.remotePlayers[1] = new Peer();
                else plugin.remotePlayers.Remove(1);
                plugin.Advance(0.35f, 0.1f);
                Check(plugin.shellCalls == 0 && plugin.clipCalls == 0 && plugin.routines.Count == 0
                    && plugin.remoteReloadCancelSkips == 1, "cancel-before-ejection-" + mode + "-" + hand);
            }
            EtgMultiplayerPlugin partial = Rig(secondary);
            partial.Advance(0.1f, 0.1f);
            partial.Advance(0.1f, 0.1f);
            partial.remotePlayers.Remove(1);
            partial.Advance(0.1f, 0.1f);
            Check(partial.shellCalls == 6 && partial.clipCalls == 0 && partial.routines.Count == 0,
                "cancel-after-shell-keeps-clip-unspawned-" + hand);
        }
        private static void HandIsolationCases()
        {
            EtgMultiplayerPlugin plugin = Rig(true);
            plugin.remotePlayers[1].remotePhase = PhaseIdle;
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 1, "primary-phase-does-not-cancel-secondary");
            plugin = Rig(false);
            plugin.remoteSecondarySamples.Clear();
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.shellCalls == 6 && plugin.clipCalls == 1, "secondary-absence-does-not-cancel-primary");
            plugin = Rig(true);
            plugin.remoteSecondarySamples.Clear();
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.shellCalls == 0 && plugin.clipCalls == 0 && plugin.routines.Count == 0,
                "secondary-absence-cancels-secondary");
        }
        public static int RunReloadCasingClock()
        {
            ClockCases(false);
            ClockCases(true);
            CancelCases(false);
            CancelCases(true);
            HandIsolationCases();
            EtgMultiplayerPlugin plugin = Rig(false);
            plugin.mountAvailable = false;
            plugin.Advance(0.1f, 0.1f);
            plugin.Advance(0.1f, 0.1f);
            Check(plugin.shellCalls == 0 && plugin.clipCalls == 0 && plugin.routines.Count == 0,
                "missing-mount-cancels-before-spawn");
            Console.WriteLine("RELOAD_CASING_CLOCK checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class ReloadCasingClockEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunReloadCasingClock(); }
}
