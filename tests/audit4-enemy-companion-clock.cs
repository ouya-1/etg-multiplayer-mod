using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true;
        private int companionFloor = 1;
        private long companionStartupLogged = 1;
        private int companionProxiesLive;
        private long companionHoverProxyAwaitingAnchor;
        private readonly List<int> companionScratchSlots = new List<int>();
        private readonly List<uint> companionScratchKeys = new List<uint>();

        private void LogBoth(string message) { }
        private void EnsureCompanionHoverHooks() { }
        private void EnsureCompanionReplicaHooks() { }
        private void ClearCompanionHoverRegistrations() { }
        private void ClearCompanionProxies(string reason) { companionProxies.Clear(); }
        private void ReleaseLocalCompanions(string reason) { companionLocalLive.Clear(); }
        private bool CompanionLocalReady() { return true; }
        private void RefreshLocalCompanions()
        {
            foreach (LocalCompanion local in companionLocalLive)
                ReadLocalCompanionState(local, local.kind);
        }
        private void ReportCompanionDiagnostics(float delta, bool ready) { }
        private bool CompanionCursorCurrent(int slot) { return true; }
        private bool TryCompanionHoverAnchor(int slot, out Vector2 root)
        {
            root = Vector2.zero;
            return true;
        }
        private void DriveCompanionHoverProxy(CompanionProxy proxy, Vector2 root, float delta) { }

        private CompanionProxy ClockProxy(uint key, byte kind, float initialX, float sourceX)
        {
            var frames = new tk2dSpriteAnimationFrame[16];
            for (int index = 0; index < frames.Length; index++)
                frames[index] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = index };
            var root = new GameObject();
            root.sprite = new tk2dBaseSprite { Collection = collection, transform = root.transform };
            var proxy = new CompanionProxy {
                key = key, kind = kind, slot = 0, go = root, sprite = root.sprite,
                hasDefinition = true, visible = true, lastStateAt = Time.unscaledTime,
                clip = new tk2dSpriteAnimationClip { fps = 20f, frames = frames },
                pos = new Vector2(initialX, 0f)
            };
            float first = proxy.positionClock.Observe(1000u, 9.5f);
            proxy.positionHistory.Add(first, 1u, new PlayoutFrame { x = initialX });
            proxy.latestPositionTime = proxy.positionClock.Observe(1120u, 9.62f);
            proxy.positionHistory.Add(proxy.latestPositionTime, 2u, new PlayoutFrame { x = sourceX });
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(0, out map))
            {
                map = new Dictionary<uint, CompanionProxy>();
                companionProxies[0] = map;
            }
            map[key] = proxy;
            return proxy;
        }

        private static void ClockCase(float scale, int expectedFrame, float expectedFollower, float expectedAverage)
        {
            Time.unscaledTime = 10f;
            BraveTime.ScaledTimeSinceStartup = 10f;
            BraveTime.DeltaTime = 0.1f * scale;
            var plugin = new EtgMultiplayerPlugin();
            plugin.Source();
            CompanionProxy follower = plugin.ClockProxy(1, CompanionKindActor, -8f, expectedFollower);
            CompanionProxy orbital = plugin.ClockProxy(2, CompanionKindOrbital, -4f, expectedAverage);
            CompanionProxy upgraded = plugin.ClockProxy(3, CompanionKindOrbitalUpgrade, -4f, expectedAverage);
            string label = scale == 0f ? "paused" : scale == 0.5f ? "half-speed" : "normal-speed";
            plugin.TickCompanions(0.1f);
            Check(Near(follower.pos.x, expectedFollower), label + "-follower-distance");
            Check(follower.frame == expectedFrame, label + "-follower-frame");
            Check(Near(orbital.pos.x, expectedAverage), label + "-orbital-source-motion");
            Check(Near(upgraded.pos.x, expectedAverage), label + "-upgraded-orbital-source-motion");
            Check(orbital.frame == expectedFrame && upgraded.frame == expectedFrame, label + "-orbital-animation");
            Check(plugin.companionProxiesLive == 3, label + "-proxies-still-present");
            Check(plugin.sent.Count == 1 && CompanionsWire.IsStateShape(plugin.sent[0], ProtocolRevision),
                label + "-state-channel-still-sends");

            if (scale != 0f) return;
            Time.unscaledTime = 10.1f;
            plugin.TickCompanions(0.1f);
            Check(Near(follower.pos.x, -8f) && follower.frame == 0, "paused-second-tick-remains-frozen");
            Time.unscaledTime = 10.2f;
            plugin.TickCompanions(0.1f);
            Check(plugin.sent.Count == 2, "paused-periodic-state-send-uses-wall-clock-delta");
            BraveTime.DeltaTime = 0.1f;
            BraveTime.ScaledTimeSinceStartup += 0.1f;
            Time.unscaledTime = 10.3f;
            follower.latestPositionTime = follower.positionClock.Observe(1240u, Time.unscaledTime);
            follower.positionHistory.Add(follower.latestPositionTime, 3u, new PlayoutFrame { x = -6f });
            plugin.TickCompanions(0.1f);
            Check(Near(follower.pos.x, -6f) && follower.frame == 2, "resume-advances-one-game-step");

            BraveTime.DeltaTime = 0f;
            Time.unscaledTime = 11.7f;
            GameObject followerRoot = follower.go;
            plugin.TickCompanions(0.1f);
            Check(followerRoot.destroyed && follower.go == null, "paused-wall-clock-still-retires-stale-presentation");
            Check(plugin.companionProxies[0].ContainsKey(1) && follower.hasDefinition,
                "presentation-expiry-retains-identity");
            Check(plugin.companionProxiesLive == 0, "paused-stale-proxies-no-longer-live");
            Time.unscaledTime = 25.1f;
            plugin.TickCompanions(0.1f);
            Check(!plugin.companionProxies.ContainsKey(0), "paused-wall-clock-still-expires-identity");
        }

        public static int RunAudit4ClockCases()
        {
            ClockCase(1f, 2, -6f, -2.5f);
            ClockCase(0.5f, 1, -7f, -3.25f);
            ClockCase(0f, 0, -8f, -4f);
            Console.WriteLine("AUDIT4_ENEMY_COMPANION_CLOCK checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class Audit4EnemyCompanionClockTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunAudit4ClockCases(); }
}
