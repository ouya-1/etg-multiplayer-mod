using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EtgMultiplayer
{
    internal static class BouncyShotPerfGoopRegressionTests
    {
        private static int checks;
        private static int failures;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition)
            {
                Console.WriteLine("PASS " + label);
                return;
            }
            failures++;
            Console.WriteLine("FAIL " + label);
        }

        private static void TestGoopOpRingAndValidateOps()
        {
            Check(GoopWire.NonNegativeRadiusInRange(0f), "goop-nonnegative-radius-accepts-zero");
            Check(!GoopWire.NonNegativeRadiusInRange(-0.01f), "goop-nonnegative-radius-rejects-negative");
            Check(!GoopWire.NonNegativeRadiusInRange(float.NaN), "goop-nonnegative-radius-rejects-nan");
            Check(!GoopWire.NonNegativeRadiusInRange(65f), "goop-nonnegative-radius-rejects-oversize");

            GoopWireError error;
            List<GoopOpWire> ops = new List<GoopOpWire>();
            GoopOpWire op = new GoopOpWire
            {
                opId = 10UL,
                tick = 5u,
                remainingTicks = 120u,
                definitionIndex = 0,
                sourceCauseId = GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone),
                kind = GoopWire.OpRing,
                ax = 12f,
                ay = 14f,
                bx = 0f,
                by = 2.5f,
                cx = 0f
            };
            ops.Add(op);
            byte[] packet = GoopWire.BuildOps(ops, 1u, 5u, false, WireProtocol.Revision);
            Check(GoopWire.ValidateOps(packet, WireProtocol.Revision, 1, out error) && error == GoopWireError.None,
                "goop-opring-zero-minradius-accepted");

            op.bx = -0.25f;
            ops[0] = op;
            byte[] negMin = GoopWire.BuildOps(ops, 2u, 5u, false, WireProtocol.Revision);
            Check(!GoopWire.ValidateOps(negMin, WireProtocol.Revision, 1, out error) && error == GoopWireError.RadiusOutOfRange,
                "goop-opring-negative-minradius-rejected");

            op.bx = 0f;
            op.by = 0f;
            ops[0] = op;
            byte[] zeroMax = GoopWire.BuildOps(ops, 3u, 5u, false, WireProtocol.Revision);
            Check(!GoopWire.ValidateOps(zeroMax, WireProtocol.Revision, 1, out error) && error == GoopWireError.RadiusOutOfRange,
                "goop-opring-zero-maxradius-rejected");

            op.bx = 3f;
            op.by = 2f;
            ops[0] = op;
            byte[] inverted = GoopWire.BuildOps(ops, 4u, 5u, false, WireProtocol.Revision);
            Check(!GoopWire.ValidateOps(inverted, WireProtocol.Revision, 1, out error) && error == GoopWireError.RadiusOutOfRange,
                "goop-opring-inverted-radii-rejected");

            op.kind = GoopWire.OpCircle;
            op.bx = 1.5f;
            op.by = 0f;
            op.definitionIndex = 3;
            ops[0] = op;
            byte[] midFloorNewDef = GoopWire.BuildOps(ops, 5u, 6u, false, WireProtocol.Revision);
            uint seq;
            List<GoopOpWire> decoded;
            Check(GoopWire.TryReadOps(midFloorNewDef, WireProtocol.Revision, null, out seq, out decoded, out error)
                && decoded.Count == 1 && decoded[0].definitionIndex == 3,
                "goop-tryreadops-null-defcount-allows-per-op-definition-recovery");

            Check(GoopWire.IsGeometryValid(GoopWire.OpRing, 1f, 2f, 0f, 2.5f, 0f),
                "goop-geometry-valid-accepts-opring-zero-minradius");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpRing, 1f, 2f, -1f, 2f, 0f),
                "goop-geometry-valid-rejects-opring-negative-minradius");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpCircle, 1f, 2f, 0f, 0f, 0f),
                "goop-geometry-valid-rejects-circle-zero-radius");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpCircle, 1f, 2f, float.NaN, 0f, 0f),
                "goop-geometry-valid-rejects-circle-nan-radius");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpRect, 5f, 5f, 5f, 9f, 0f),
                "goop-geometry-valid-rejects-inverted-rect");
        }

        private static void TestImpactVfxBurstLimiter()
        {
            CompatProjectileImpactVfxBurstLimiter limiter = new CompatProjectileImpactVfxBurstLimiter(12);
            Check(limiter.Allow(10.00f, 151, 1, 10.1f, 20.1f), "vfx-limiter-first-allowed");
            Check(!limiter.Allow(10.01f, 151, 1, 10.9f, 20.9f), "vfx-limiter-same-cell-same-kind-coalesced");
            Check(limiter.Allow(10.01f, 151, 2, 10.9f, 20.9f), "vfx-limiter-different-kind-allowed");
            Check(limiter.Allow(10.045f, 151, 1, 10.9f, 20.9f), "vfx-limiter-same-cell-after-40ms-allowed");

            limiter.Clear();
            int accepted = 0;
            for (int i = 0; i < 20; i++)
            {
                if (limiter.Allow(20.01f, 151, 1, i * 4f, 0f)) accepted++;
            }
            Check(accepted == 12, "vfx-limiter-window-cap-enforced");
            Check(limiter.Allow(20.065f, 151, 1, 100f, 0f), "vfx-limiter-resets-after-50ms-window");
        }

        private static void TestSourceContracts(string projectRoot)
        {
            string goop = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerGoop.cs"), Encoding.UTF8);
            string rocket = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerRocketSync.cs"), Encoding.UTF8);
            string shots = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerShots.cs"), Encoding.UTF8);
            string prod = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerPlayerShotProduction.cs"), Encoding.UTF8);
            string vfx = File.ReadAllText(Path.Combine(projectRoot, "src", "EtgMultiplayerCompatProjectileImpactVfx.cs"), Encoding.UTF8);

            Check(goop.Contains("GoopWire.IsGeometryValid(op, ax, ay, bx, by, cx)")
                && goop.Contains("if (!replay && remaining == GoopWire.MissingRemainingTicks) remaining = 1u;")
                && goop.Contains("GoopWire.TryReadOpsInto(packet, ProtocolRevision, null, receivedGoopOps, out sequence, out error)"),
                "contract-goop-guards-and-midfloor-def-handling");
            Check(rocket.Contains("AcquireTeammateShotVisual") && rocket.Contains("ReleaseTeammateShotVisual")
                && rocket.Contains("ClearTeammateShotVisualPool") && rocket.Contains("TeammateShotVisualPoolCapacity"),
                "contract-rocket-sync-visual-pool");
            Check(shots.Contains("AcquireTeammateShot(") && shots.Contains("ReleaseTeammateShotToPool(")
                && shots.Contains("ClearTeammateShotVisualPool();") && shots.Contains("shot.visualPrimed = true;")
                && shots.Contains("PlayerShotHasBounceModifier(") && shots.Contains("PlayerShotNonModelInterval("),
                "contract-player-shots-pool-dirtygate-bounce-throttle");
            Check(prod.Contains("entry.modelAllowsBounceReanchor") && prod.Contains("playerShotModelBounceReanchors++;")
                && prod.Contains("PlayerShotModelNextInterval(batch[i], localPlayerShots.Count)"),
                "contract-production-bounce-reanchor-and-density-interval");
            Check(vfx.Contains("compatProjectileImpactSenderLimiter.Allow(")
                && vfx.Contains("compatProjectileImpactReceiverLimiter.Allow(")
                && vfx.Contains("compatProjectileImpactSenderLimiter.Clear();"),
                "contract-impact-vfx-burst-limiters-wired");
        }

        public static int Main(string[] args)
        {
            string projectRoot = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            TestGoopOpRingAndValidateOps();
            TestImpactVfxBurstLimiter();
            TestSourceContracts(projectRoot);
            Console.WriteLine("BOUNCY_SHOT_PERF_GOOP checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
