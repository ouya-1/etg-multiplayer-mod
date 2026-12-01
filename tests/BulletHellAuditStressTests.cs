using System;
using System.Diagnostics;
using System.IO;
using EtgMultiplayer;

public static class BulletHellAuditStressTests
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

    private static long SimulateEnemyBulletHellRecords(int bulletCount, float durationSec, float tickDt, float minInterval, out long packets, out long bytes)
    {
        const int headerSize = 16;
        const int recordSize = 52;
        const int maxRecordsPerPacket = 22;
        float[] lastSent = new float[bulletCount];
        for (int i = 0; i < bulletCount; i++) lastSent[i] = -10f;

        long totalRecords = 0;
        packets = 0;
        bytes = 0;
        int ticks = (int)(durationSec / tickDt);
        for (int t = 0; t < ticks; t++)
        {
            float now = t * tickDt;
            int sentThisTick = 0;
            for (int i = 0; i < bulletCount; i++)
            {
                // Every curving/accelerating boss bullet violates linear drift every tick
                if (now - lastSent[i] >= minInterval)
                {
                    lastSent[i] = now;
                    sentThisTick++;
                }
            }
            if (sentThisTick > 0)
            {
                totalRecords += sentThisTick;
                int chunks = (sentThisTick + maxRecordsPerPacket - 1) / maxRecordsPerPacket;
                packets += chunks;
                bytes += (long)chunks * headerSize + (long)sentThisTick * recordSize;
            }
        }
        return totalRecords;
    }

    public static int Main(string[] args)
    {
        string projectRoot = args.Length > 0 ? args[0] : ".";

        // 1. Enemy bullet-hell adaptive density throttling (200 curving/accelerating boss bullets, 2.0s @ 60Hz)
        float lowInterval = EnemyThrottleProbe.HostProjectileMinCorrectionInterval(40);
        float midInterval = EnemyThrottleProbe.HostProjectileMinCorrectionInterval(100);
        float highInterval = EnemyThrottleProbe.HostProjectileMinCorrectionInterval(200);
        Check(Math.Abs(lowInterval - 0.0329f) < 0.0001f, "enemy-density-low-keeps-30hz");
        Check(Math.Abs(midInterval - 0.050f) < 0.0001f, "enemy-density-mid-throttles-20hz");
        Check(Math.Abs(highInterval - 0.066f) < 0.0001f, "enemy-density-high-throttles-15hz");

        long basePackets, baseBytes, optPackets, optBytes;
        long baseRecords = SimulateEnemyBulletHellRecords(200, 2.0f, 1f / 60f, lowInterval, out basePackets, out baseBytes);
        long optRecords = SimulateEnemyBulletHellRecords(200, 2.0f, 1f / 60f, highInterval, out optPackets, out optBytes);
        int recordDropPct = (int)((baseRecords - optRecords) * 100L / baseRecords);
        int byteDropPct = (int)((baseBytes - optBytes) * 100L / baseBytes);
        Console.WriteLine("METRIC enemy_200_curving_2s baseline_records=" + baseRecords + " after_records=" + optRecords
            + " record_reduction_pct=" + recordDropPct + " baseline_kbps=" + (baseBytes / 2048.0).ToString("F1")
            + " after_kbps=" + (optBytes / 2048.0).ToString("F1") + " byte_reduction_pct=" + byteDropPct);
        Check(recordDropPct >= 45 && byteDropPct >= 45, "enemy-200-bullet-hell-bandwidth-reduced-ge-45pct (pct=" + byteDropPct + ")");

        // 2. Zero-allocation GC stress test (10,000 iterations of hot-path limiters & interval checks)
        ProjectileDestroyAudioBurstLimiter audioLimiter = new ProjectileDestroyAudioBurstLimiter(10);
        CompatExploderVfxGate exploderGate = new CompatExploderVfxGate();
        CompatExploderVfxWire.Frame frame = new CompatExploderVfxWire.Frame
        {
            OwnerSlot = 0,
            Flags = CompatExploderVfxWire.FlagPlayDefaultSfx,
            Sequence = 1u,
            X = 10f,
            Y = 12f,
            NormalX = 0f,
            NormalY = 1f,
            Radius = 3f,
            EffectHash = 0x55AA1234u
        };
        // Warmup
        CompatExploderSuppressReason reason;
        audioLimiter.Allow(0.1, 1f, 2f);
        exploderGate.TryAcceptSend(ref frame, 0, 100u, out reason);
        audioLimiter.Clear();
        exploderGate.Clear();

        Stopwatch sw = new Stopwatch();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long memBefore = GC.GetTotalMemory(true);
        sw.Start();
        int allowedAudio = 0, allowedExplode = 0;
        for (int i = 0; i < 10000; i++)
        {
            if (audioLimiter.Allow(1.0 + i * 0.0005, (i % 8) * 3f, 5f)) allowedAudio++;
            frame.Sequence = (uint)(i + 1);
            frame.X = (i % 16) * 2f;
            if (exploderGate.TryAcceptSend(ref frame, 0, (uint)(1000 + i), out reason)) allowedExplode++;
            float iv = EnemyThrottleProbe.HostProjectileMinCorrectionInterval(i % 220);
            if (iv < 0f) allowedAudio--;
        }
        sw.Stop();
        long memAfter = GC.GetTotalMemory(false);
        long allocDelta = memAfter - memBefore;
        Console.WriteLine("METRIC hotpath_10k_stress elapsed_ms=" + sw.Elapsed.TotalMilliseconds.ToString("F2")
            + " alloc_bytes=" + allocDelta + " allowed_audio=" + allowedAudio + " allowed_exploder=" + allowedExplode);
        Check(allocDelta <= 4096, "hotpath-10k-zero-heap-alloc (delta=" + allocDelta + ")");
        Check(sw.Elapsed.TotalMilliseconds < 50.0, "hotpath-10k-under-50ms (ms=" + sw.Elapsed.TotalMilliseconds.ToString("F2") + ")");

        // 3. Static verification of Batch 2 zero-alloc & piecewise re-anchor generalization
        string projSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerProjectiles.cs"));
        Check(!projSrc.Contains("BroadcastProjectileChunk(new List<NetworkProjectile>"), "projectiles-no-single-list-alloc");
        Check(projSrc.Contains("scratchProjectileRigidbodies"), "projectiles-scratch-rigidbody-list");

        string poolSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerProjectilePooling.cs"));
        Check(poolSrc.Contains("GetComponentsInChildren<Rigidbody2D>(true, scratchProjectileRigidbodies)"), "pooling-zero-alloc-rigidbody-restore");

        string shotsSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerShots.cs"));
        Check(shotsSrc.Contains("playerShotOverrideMotionFields")
            && shotsSrc.Contains("TeleportProjModifier")
            && shotsSrc.Contains("PierceProjModifier")
            && shotsSrc.Contains("HungryProjectileModifier"),
            "playershots-generalized-reanchor-and-dict-cache");

        string ghostSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerGhostShots.cs"));
        Check(ghostSrc.Contains("scratchGhostShotFrames") && ghostSrc.Contains("scratchGhostShotClear"), "ghostshots-scratch-lists");

        string orbitalSrc = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerOrbitalDamage.cs"));
        Check(orbitalSrc.Contains("scratchBlueGuonTargets"), "orbital-damage-scratch-list");

        Console.WriteLine("BULLET_HELL_AUDIT_STRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
