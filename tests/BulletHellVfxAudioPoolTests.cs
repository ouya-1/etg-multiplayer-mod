using System;
using System.IO;
using EtgMultiplayer;

public static class BulletHellVfxAudioPoolTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool cond, string name)
    {
        checks++;
        if (!cond)
        {
            failures++;
            Console.WriteLine("FAIL " + name);
        }
        else
        {
            Console.WriteLine("PASS " + name);
        }
    }

    public static int Main(string[] args)
    {
        string projectRoot = args.Length > 0 ? args[0] : ".";

        // 1. 0x67 Destroy Audio Burst Limiter: 60-bullet Blank/wall-slam storm
        ProjectileDestroyAudioBurstLimiter senderLimiter = new ProjectileDestroyAudioBurstLimiter(10);
        int stormSent = 0;
        for (int i = 0; i < 60; i++)
        {
            // 60 enemy bullets dying within 10ms across 12 cells (5 bullets per cell)
            float x = (i % 12) * 2.5f + 0.2f * (i / 12);
            float y = 10f;
            if (senderLimiter.Allow(1.000 + (i * 0.0001), x, y)) stormSent++;
        }
        int stormSavedPct = (60 - stormSent) * 100 / 60;
        Console.WriteLine("METRIC destroy_audio_60_storm baseline_packets=60 after_packets=" + stormSent + " reduction_pct=" + stormSavedPct);
        Check(stormSent <= 10 && stormSent >= 1, "destroy-audio-60-storm-capped-at-10 (sent=" + stormSent + ")");
        Check(stormSavedPct >= 80, "destroy-audio-reduction-ge-80pct (pct=" + stormSavedPct + ")");

        // Same-cell spatial dedup within 40ms
        senderLimiter.Clear();
        int sameCellSent = 0;
        for (int i = 0; i < 20; i++)
        {
            if (senderLimiter.Allow(2.000 + i * 0.001, 5.1f, 5.2f)) sameCellSent++;
        }
        Check(sameCellSent == 1, "destroy-audio-same-cell-20-coalesces-to-1 (sent=" + sameCellSent + ")");
        // After 50ms window expires, allows again
        Check(senderLimiter.Allow(2.060, 5.1f, 5.2f), "destroy-audio-allows-after-50ms-window");

        // 2. 0x3D CompatExploderVfxGate: 40-cluster-explosion storm within 30ms
        CompatExploderVfxGate exploderGate = new CompatExploderVfxGate();
        int exploderSent = 0;
        for (uint i = 0; i < 40u; i++)
        {
            CompatExploderVfxWire.Frame frame = new CompatExploderVfxWire.Frame
            {
                OwnerSlot = 0,
                Flags = CompatExploderVfxWire.FlagPlayDefaultSfx,
                Sequence = i + 1u,
                X = 10f + i * 0.5f,
                Y = 12f,
                NormalX = 0f,
                NormalY = 1f,
                Radius = 3f,
                ShakeMagnitude = 0f,
                ShakeTime = 0f,
                EffectHash = 0x12345678u
            };
            CompatExploderSuppressReason reason;
            if (exploderGate.TryAcceptSend(ref frame, 0, 1000u + (i / 2u), out reason))
                exploderSent++;
        }
        int exploderSavedPct = (40 - exploderSent) * 100 / 40;
        Console.WriteLine("METRIC exploder_40_storm baseline_packets=40 after_packets=" + exploderSent + " reduction_pct=" + exploderSavedPct);
        Check(exploderSent == CompatExploderVfxGate.SenderBurstMaxPerWindow,
            "exploder-40-storm-capped-at-6 (sent=" + exploderSent + ")");
        // Next window (>= 50ms later) accepts again
        {
            CompatExploderVfxWire.Frame frame = new CompatExploderVfxWire.Frame
            {
                OwnerSlot = 0,
                Flags = CompatExploderVfxWire.FlagPlayDefaultSfx,
                Sequence = 99u,
                X = 30f,
                Y = 12f,
                NormalX = 0f,
                NormalY = 1f,
                Radius = 3f,
                EffectHash = 0x12345678u
            };
            CompatExploderSuppressReason reason;
            Check(exploderGate.TryAcceptSend(ref frame, 0, 1060u, out reason), "exploder-allows-next-50ms-window");
        }

        // 3. Static contracts for pooled presentation, afterimage caps, exploder sound pool, mesh buffer reuse
        string afterImageSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerShotAfterImage.cs"));
        Check(afterImageSrc.Contains("MaxActiveShotTrails = 24") && afterImageSrc.Contains("MaxShadowsPerTrail = 6"),
            "afterimage-caps-present");

        string exploderSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerCompatExploderVfx.cs"));
        Check(exploderSrc.Contains("RentCompatExplosionSoundEmitter") && !exploderSrc.Contains("UnityEngine.Object.Destroy(soundSource, 5f)"),
            "exploder-sound-pooled-no-5s-destroy");

        string presSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerProjectilePresentation.cs"));
        Check(presSrc.Contains("remoteProjectilePresentationPool") && presSrc.Contains("GetComponentsInChildren<ProjectileSpawnedTrailModifier>(true, view.spawned)"),
            "enemy-presentation-pooled-zero-alloc-getcomponents");

        string meshSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerMeshes.cs"));
        Check(meshSrc.Contains("remote.indices == null || remote.indices.Length != indexCount") && meshSrc.Contains("remote.normals == null || remote.normals.Length != vertexCount"),
            "player-mesh-reuses-indices-and-normals");

        Console.WriteLine("BULLET_HELL_VFX_AUDIO_POOL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
