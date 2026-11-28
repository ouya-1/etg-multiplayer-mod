// #868: this fixture reuses the complete WeaponPresentation fixture, not a second gun algorithm.
// Runner supplies verbatim Session FeedPlayout, Mod's selected-body block and Weapons members.
// Actual PlayoutClock/History and pose gate execute; Unity transforms/tk2d/resources remain stand-ins.
using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte FlagFlipX = 1;
        private readonly ConfigEntry<bool> cfgRemotePlayout = new ConfigEntry<bool> { Value = true };
        private readonly ConfigEntry<bool> cfgRemotePlayerArrivalExtrapolation = new ConfigEntry<bool>();
        private long playoutExtrapolatedFrames, playoutInterpolatedFrames, playoutLegacyFrames;
        private bool observedBodyFlip;
        private byte observedBodyFrame;
        private sealed partial class Peer
        {
            public readonly PositionSampleHistory history = new PositionSampleHistory();
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public Vector3 netPos, prevNetPos;
            public float lastPoseRenderTime, poseUpdatedAt;
            public byte clipIndex, clipFrame, clipFlags, presClip, presFrame, presClipFlags;
            public bool flipX, presFlip;
            public float sprLocalX, presSprX;
        }
        // Legacy position interpolation is a boundary in this test. All primary regression roots
        // are fixed, so no invented interpolation determines either A/B placement result.
        private static Vector3 InterpEntityHistory(PositionSampleHistory history, Vector3 previous,
            Vector3 current, float lastTime, float interval) { return current; }
        private void DriveGhostAnimation(Peer peer, int slot, GameObject body)
        { observedBodyFlip = peer.presFlip; observedBodyFrame = peer.presFrame; }

        private static byte[] WeaponPose(uint seq, uint tick, bool flip, ushort angle,
            float offsetX, float offsetY, ushort gun = 10, byte phase = 0, ushort operation = 0)
        {
            byte[] data = Footer(gun, 2, phase);
            data[6] = flip ? FlagFlipX : (byte)0;
            data[7] = 1;
            data[20] = flip ? (byte)2 : (byte)1;
            data[21] = 128;
            BitConverter.GetBytes(20f).CopyTo(data, 8);
            BitConverter.GetBytes(30f).CopyTo(data, 12);
            BitConverter.GetBytes(1f).CopyTo(data, 16);
            BitConverter.GetBytes((ushort)1).CopyTo(data, 22);
            BitConverter.GetBytes(seq).CopyTo(data, 24);
            BitConverter.GetBytes(tick).CopyTo(data, 28);
            BitConverter.GetBytes(angle).CopyTo(data, WeaponFooterOffset + 5);
            WriteQuantised(data, WeaponFooterOffset + 8, offsetX);
            WriteQuantised(data, WeaponFooterOffset + 10, offsetY);
            BitConverter.GetBytes(operation).CopyTo(data, WeaponPhaseOffset + 1);
            return data;
        }
        // Admitted-pose boundary: real gate/history/feed/footer ordering, without SDK/room dispatch.
        // Payload marker supplied by test data is not an identity receipt or replacement hash gate.
        private bool ReceiveWeaponPose(Peer peer, byte[] data, float arrival, uint payloadMarker)
        {
            Time.unscaledTime = arrival;
            uint seq = BitConverter.ToUInt32(data, 24), tick = BitConverter.ToUInt32(data, 28);
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            if (peer.poseGate.Watermark.Resets == 0UL)
                peer.poseGate.Watermark.Reset("fixture-bind", WireProtocol.OriginKey(peer.originBinding), session);
            float historyStamp;
            PoseAcceptResult accepted = peer.poseGate.Ingest(session, WireProtocol.OriginKey(peer.originBinding),
                peer.originBinding, peer.originBinding, seq, tick, true, payloadMarker, 1, arrival, out historyStamp);
            if (!accepted.Accepted) return false;
            if (accepted.Discontinuity) peer.history.Clear();
            IngestWeaponFooter(peer, data);
            Vector3 root = new Vector3(BitConverter.ToSingle(data, 8), BitConverter.ToSingle(data, 12),
                BitConverter.ToSingle(data, 16));
            peer.history.Add(root.x, root.y, historyStamp, seq);
            FeedPlayout(peer, data, root, seq, tick, arrival, accepted.SameSampleRevision);
            peer.prevNetPos = peer.netPos;
            peer.netPos = root;
            peer.lastPoseRenderTime = historyStamp;
            peer.flipX = (data[6] & FlagFlipX) != 0;
            peer.clipIndex = data[7]; peer.clipFrame = data[20];
            peer.sprLocalX = (data[21] - 128) / 8f;
            peer.lastPacketTime = arrival;
            return true;
        }
        private static Rig PlayoutRig()
        {
            var r = PresentedRig();
            r.p.ReceiveWeaponPose(r.peer, WeaponPose(1, 1000, false, 0, 1.5f, -.5f), 1f, 1);
            return r;
        }
        private static bool GunAt(Rig r, float x, float y, ushort angle, bool mirrored)
        {
            return r.Present && Near(r.Sprite.transform.position.x, x) && Near(r.Sprite.transform.position.y, y)
                && Near(r.Sprite.transform.localRotation.z, angle * 360f / 65535f) && r.Sprite.FlipY == mirrored;
        }
        private static void RecordWeaponView(Rig r, string name)
        {
            Console.WriteLine("VIEW " + name + " renderTime=" + r.peer.playoutClock.RenderTime(Time.unscaledTime)
                + " bodyFlip=" + r.p.observedBodyFlip + " bodyFrame=" + r.p.observedBodyFrame
                + " gunX=" + r.Sprite.transform.position.x + " gunY=" + r.Sprite.transform.position.y
                + " gunAngle=" + r.Sprite.transform.localRotation.z + " gunFlip=" + r.Sprite.FlipY
                + " footerAngle=" + r.peer.remoteGunAngle + " phase=" + r.peer.remotePhase
                + " operation=" + r.peer.remoteOperationId);
        }
        public static int PrimaryWeaponChargeMain()
        {
            // Separate entry preserves the original primary 12 cases and baseline 12/2 result.
            // Real primary/MirrorGun/UpdateRemoteChargeVisual/EnsureRemoteChargeAnchor execute;
            // UsesVfx=false excludes native spawn callbacks, NOT the anchor/flip product code.
            Case("868-charge latest mirror stays latched at C90 while body remains A0", delegate {
                var r = PresentedRig();
                var module = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Charged };
                module.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { UsesVfx = false });
                PickupObjectDatabase.Guns[10].DefaultModule = module;
                var descriptor = r.p.DescriptorFor(1);
                descriptor.muzzleAnchor = new Vector2(descriptor.handAnchor.x, descriptor.handAnchor.y + .75f);
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(1, 1000, false, 0, 1.5f, -.5f, 10, PhaseCharge, 7), 1f, 1);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1f);
                var visualObject = r.Sprite.gameObject;
                var state = r.p.remoteChargeStates[1];
                var anchor = state.anchor;
                bool initial = !r.p.remoteGunVisuals[1].mirrored && !state.lastMirrored
                    && Near(anchor.transform.localPosition.y, .75f);
                bool admittedB = r.p.ReceiveWeaponPose(r.peer,
                    WeaponPose(2, 1050, true, 32768, -.75f, .5f, 10, PhaseCharge, 7), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                bool bodyB = !r.p.observedBodyFlip && r.p.observedBodyFrame == 1;
                bool mirrorB = state.lastMirrored;
                float yB = anchor.transform.localPosition.y;
                bool admittedC = r.p.ReceiveWeaponPose(r.peer,
                    WeaponPose(3, 1060, true, 16384, -.75f, .5f, 10, PhaseCharge, 7), 1.055f, 3);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.055f);
                bool bodyC = !r.p.observedBodyFlip && r.p.observedBodyFrame == 1;
                bool mirrorC = state.lastMirrored;
                float yC = anchor.transform.localPosition.y;
                Console.WriteLine("CHARGE_VIEW B mirror=" + mirrorB + " anchorY=" + yB
                    + " C mirror=" + mirrorC + " anchorY=" + yC + " bodyA=" + (bodyB && bodyC)
                    + " phase=" + r.peer.remotePhase + " operation=" + r.peer.remoteOperationId
                    + " errors=" + r.p.remoteChargeErrors + " nativeSpawnCallbacks=NOTRUN");
                return initial && admittedB && admittedC && bodyB && bodyC && mirrorB && mirrorC
                    && Near(yB, -.75f) && Near(yC, -.75f)
                    && r.Sprite.gameObject == visualObject && state.anchor == anchor
                    && object.ReferenceEquals(state, r.p.remoteChargeStates[1])
                    && state.operationId == 7 && r.peer.remoteOperationId == 7 && r.peer.remotePhase == PhaseCharge
                    && r.p.remoteChargeErrors == 0;
            });
            Console.WriteLine("PRIMARY_CHARGE checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
        public static int PrimaryWeaponPlayoutMain()
        {
            // Same root, same known drawable gun; the clock's FIRST query is AFTER B arrives.
            Case("868-A body and primary geometry select A after footer B", delegate {
                var r = PlayoutRig();
                bool admitted = r.p.ReceiveWeaponPose(r.peer,
                    WeaponPose(2, 1050, true, 32768, -.75f, .5f, 10, 1, 7), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                RecordWeaponView(r, "A");
                return admitted && r.peer.playoutHistory.Count == 2 && r.peer.playoutClock.RenderTime(1.05f) < 0f
                    && !r.p.observedBodyFlip && r.p.observedBodyFrame == 1
                    && GunAt(r, 21.5f, 29.5f, 0, false)
                    && r.peer.remoteGunAngle == 32768 && Near(r.peer.remoteGunOffset.x, -.75f)
                    && r.peer.remotePhase == 1 && r.peer.remoteOperationId == 7;
            });
            Case("868-B body and primary geometry advance to B", delegate {
                var r = PlayoutRig();
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.12f);
                RecordWeaponView(r, "B");
                return r.p.observedBodyFlip && r.p.observedBodyFrame == 2 && GunAt(r, 19.25f, 30.5f, 32768, true);
            });
            Case("868-buffer-off returns latest geometry after buffered draw", delegate {
                var r = PlayoutRig();
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                r.p.cfgRemotePlayout.Value = false;
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.06f);
                return r.p.observedBodyFlip && GunAt(r, 19.25f, 30.5f, 32768, true);
            });
            Case("868-first sample preserves current footer", delegate {
                var r = PlayoutRig(); r.p.DrawWeaponPlayout(r.peer, r.ghost, 1f);
                return r.p.playoutLegacyFrames == 1 && !r.p.observedBodyFlip && GunAt(r, 21.5f, 29.5f, 0, false);
            });
            Case("868-outage holds last geometry with actual extrapolation cap", delegate {
                var r = PlayoutRig();
                byte[] b = WeaponPose(2, 1050, true, 32768, -.75f, .5f);
                BitConverter.GetBytes(21f).CopyTo(b, 8);
                r.p.ReceiveWeaponPose(r.peer, b, 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 3f);
                float x, y; PlayoutFrame state; bool extrapolated;
                r.peer.playoutHistory.Sample(10f, out x, out y, out state, out extrapolated);
                return Near(x, 23f) && Near(y, 30f) && extrapolated && r.p.observedBodyFlip
                    && GunAt(r, 22.25f, 30.5f, 32768, true);
            });
            Case("868-real gate refuses duplicate and old pose before footer", delegate {
                var r = PlayoutRig();
                byte[] b = WeaponPose(2, 1050, true, 32768, -.75f, .5f);
                bool accepted = r.p.ReceiveWeaponPose(r.peer, b, 1.05f, 2);
                bool duplicate = r.p.ReceiveWeaponPose(r.peer, b, 1.06f, 2);
                bool old = r.p.ReceiveWeaponPose(r.peer, WeaponPose(1, 1000, false, 0, 1.5f, -.5f), 1.07f, 1);
                return accepted && !duplicate && !old && r.peer.playoutHistory.Count == 2
                    && r.peer.remoteGunAngle == 32768;
            });
            Case("868-same-seq revision replaces body and geometry without new clock sample", delegate {
                var r = PlayoutRig();
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f), 1.05f, 2);
                float delay = r.peer.playoutClock.Delay;
                bool revised = r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, false, 16384, .5f, .75f), 1.06f, 3);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.12f);
                return revised && r.peer.playoutHistory.Count == 2 && r.peer.playoutClock.Delay == delay
                    && !r.p.observedBodyFlip && GunAt(r, 20.5f, 30.75f, 16384, false);
            });
            Case("868-teleport does not blend old geometry into new root", delegate {
                var r = PlayoutRig();
                byte[] b = WeaponPose(2, 1050, true, 32768, -.75f, .5f);
                BitConverter.GetBytes(40f).CopyTo(b, 8);
                r.p.ReceiveWeaponPose(r.peer, b, 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.09f);
                bool before = !r.p.observedBodyFlip && GunAt(r, 21.5f, 29.5f, 0, false);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.12f);
                return before && r.p.observedBodyFlip && GunAt(r, 39.25f, 30.5f, 32768, true);
            });
            Case("868-swap keeps current descriptor and never uses another gun geometry", delegate {
                var r = PlayoutRig(); Register(11, r.atlas);
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(11, r.atlas, 2));
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f, 11), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                return !r.p.observedBodyFlip && r.p.remoteGunVisuals[1].gunId == 11
                    && GunAt(r, 19.25f, 30.5f, 32768, true);
            });
            Case("868-current missing descriptor gates even when A was drawable", delegate {
                var r = PlayoutRig();
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f, 11), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                return !r.Present && r.peer.remoteGunGated && r.p.sends == 1;
            });
            Case("868-current throw retires immediately despite buffered A", delegate {
                var r = PlayoutRig(); r.p.DrawWeaponPlayout(r.peer, r.ghost, 1f);
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f, 10, PhaseThrownOut, 9), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                return !r.Present && r.peer.remotePhase == PhaseThrownOut && r.peer.remoteOperationId == 9;
            });
            Case("868-visibility decision still uses current shooter hidden state", delegate {
                var r = PlayoutRig();
                r.p.ReceiveWeaponPose(r.peer, WeaponPose(2, 1050, true, 32768, -.75f, .5f), 1.05f, 2);
                r.p.DrawWeaponPlayout(r.peer, r.ghost, 1.05f);
                r.peer.remoteBodyHidden = true; r.peer.poseSeq = 2;
                Frame(r, 1.05f, false); Frame(r, 1.42f, false);
                return !r.Sprite.renderer.enabled && !r.ghost.GetComponent<tk2dBaseSprite>().renderer.enabled;
            });
            Console.WriteLine("PRIMARY_PLAYOUT checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class PrimaryWeaponPlayoutEntry
    {
        public static int Main(string[] args)
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            if (args.Length == 1 && args[0] == "legacy") return EtgMultiplayerPlugin.Main();
            if (args.Length == 1 && args[0] == "chargeonly") return EtgMultiplayerPlugin.PrimaryWeaponChargeMain();
            return EtgMultiplayerPlugin.PrimaryWeaponPlayoutMain();
        }
    }
}
