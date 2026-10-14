using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void RunPlayerShotMotionTests()
        {
            Case("motion-pool-reuse-does-not-sample-next-birth", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(20, 0);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                projectile.sprite.transform.position = new Vector3(99, 8, 4);
                p.ForgetLocalPlayerShot(projectile, false);
                Require(shot.frame.position.x == 2 && shot.frame.velocity.sqrMagnitude == 0,
                    "Pool reuse sampled the next birth into the retired ID.");
            });
            Case("motion-live-sampling-preserves-native-velocity", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(20, 9);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                Require(shot.frame.velocity.x == 20 && shot.frame.velocity.y == 9
                    && shot.replayUntil == 0, "Terminal freezing changed live native motion.");
            });
            Case("motion-terminal-captures-position-and-stops", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(21, 9);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                projectile.sprite.transform.position = new Vector3(4.5f, 5, 4);
                p.ForgetLocalPlayerShot(projectile);
                Require(shot.frame.position.x == 4.5f && shot.frame.position.y == 5,
                    "Terminal replay used the preceding snapshot instead of the final position.");
                Require(shot.frame.velocity.sqrMagnitude == 0,
                    "Terminal replay retained a velocity after native motion ended.");
            });
            Case("motion-terminal-retries-are-stationary", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(21, 9);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                p.ForgetLocalPlayerShot(projectile);
                p.sent.Clear();
                for (int i = 0; i < 3; i++) p.Step();
                int poses = 0;
                foreach (Transmission transmission in p.sent)
                {
                    byte[] packet = Inner(transmission.data);
                    if (packet[4] != MsgPlayerShots) continue;
                    poses++;
                    Require(BitConverter.ToSingle(packet, PlayerShotHeaderSize + 24) == 0f
                        && BitConverter.ToSingle(packet, PlayerShotHeaderSize + 28) == 0f,
                        "A new replay sequence restarts extrapolation with an obsolete velocity.");
                }
                Require(poses >= 2 && shot.replayUntil > 0, "Repeated terminal pose control was not exercised.");
            });
            Case("motion-invalid-terminal-position-keeps-valid-sample", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(20, 0);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                projectile.sprite.transform.position = new Vector3(float.NaN, 8, 4);
                p.ForgetLocalPlayerShot(projectile);
                Require(shot.frame.position.x == 2 && shot.frame.position.y == 3
                    && shot.frame.velocity.sqrMagnitude == 0,
                    "Invalid terminal position replaced the last valid sample or left extrapolation active.");
            });
            Case("motion-ended-sample-is-frozen", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = p.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(20, 0);
                p.Step();
                PlayerShot shot = p.localPlayerShots[projectile];
                p.ForgetLocalPlayerShot(projectile);
                projectile.sprite.transform.position = new Vector3(99, 8, 4);
                projectile.specRigidbody.Velocity = new Vector2(100, 100);
                p.EndPlayerShotProduction(shot);
                p.Step();
                Require(shot.frame.position.x == 2 && shot.frame.velocity.sqrMagnitude == 0,
                    "A repeated ending read a reused object's pose or restarted its old velocity.");
            });
        }
    }
}
