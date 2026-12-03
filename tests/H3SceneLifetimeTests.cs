using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dungeonator { public sealed class RoomHandler { } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering;
        private int hostFloorCounter = 6;
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 255;
        private object manualPeer;
        private int worldBroadcasts, rememberedPlans, revivalCommits;
        private readonly bool[] connected = { true, true, true, true };
        private sealed class Peer { }
        private sealed class PlayerVitals { public byte flags; }
        private sealed class CoopLife { public int deaths = 1; }
        private sealed class GunSoulWorldTransfer { public GunSoulResetWire.Frame frame; }
        private GunSoulWorldTransfer gunSoulWorldPendingLive;
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly CoopLife life = new CoopLife();
        private bool CoopSlotConnected(int slot) { return connected[slot]; }
        private Peer FindPeerBySlot(int slot) { return null; }
        private bool DrillRoomRecoveryActive(Peer peer) { return false; }
        private void CaptureGunSoulWorldRetirements() { }
        private void BeginGunSoulWorldRecovery() { throw new NotSupportedException(); }
        private bool GunSoulLivePlayerReady() { return true; }
        private void HandleGunSoulResetFrame(GunSoulResetWire.Frame frame) { throw new NotSupportedException(); }
        private void TickGunSoulOnlineRecovery() { }
        private void SendWorldPacket(byte[] packet, object peer) { throw new NotSupportedException(); }
        private void StartCoroutine(IEnumerator routine) { throw new NotSupportedException(); }
        private IEnumerator RunGunSoulWorld() { throw new NotSupportedException(); }
        private void SendGunSoulAck(uint sequence, byte reached) { throw new NotSupportedException(); }
        private void BroadcastCoopLife() { }
        private CoopLife GetCoopLife(int slot) { return life; }
        private void CommitCoopRevival(int slot, int deaths, int rescuer, int floor) { revivalCommits++; }
        private bool FinishGunSoulReset() { return true; }
        private void RememberGunSoulWorldPlan(GunSoulResetPlan plan) { rememberedPlans++; }
        private void BroadcastWorldPacket(byte[] packet) { worldBroadcasts++; }
        private void ApplyArkSceneFollowers(bool hidden) { }
        private Texture ResolvePastSceneTexture(string name) { return null; }

        private static void GunSoulDeparture()
        {
            foreach (bool departed in new[] { false, true })
            foreach (bool retainVitals in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                GameManager.Instance = new GameManager();
                plugin.connected[2] = !departed;
                if (retainVitals) plugin.playerVitals[2] = new PlayerVitals { flags = 33 };
                GunSoulResetPlan plan = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame {
                    phase = 2, selected = 2, members = 15, sequence = 1, deaths = 1, participant = Guid.NewGuid() } };
                plugin.gunSoulReset = plan;
                for (int slot = 0; slot <= MaxPeers; slot++) plan.receipts[slot] = 2;
                plan.worldPackets.Add(new byte[] { 1 });
                bool failed = false;
                try { plugin.TickGunSoulReset(); }
                catch (KeyNotFoundException) { failed = true; }
                PastSceneTests.Check(!failed && plan.frame.phase == 3 && plan.released && plugin.rememberedPlans == 1
                    && plugin.worldBroadcasts >= 2 && plan.worldPackets.Count == 0,
                    "GunSoul phase2 completes without selected vitals " + departed + retainVitals);
                PastSceneTests.Check(plugin.revivalCommits == (departed ? 0 : 1),
                    "GunSoul revival only for connected holder " + departed + retainVitals);
                if (retainVitals) PastSceneTests.Check(plugin.playerVitals[2].flags == 1, "GunSoul clears waiting flag");
            }
        }

        private static void ViewRestoration()
        {
            foreach (bool destroyed in new[] { false, true })
            foreach (bool initial in new[] { false, true })
            {
                PlayerController player = new GameObject("player").AddComponent<PlayerController>();
                player.gameObject.AddComponent<Renderer>();
                CameraController camera = new GameObject("camera").AddComponent<CameraController>();
                camera.controllerCamera = new GameObject("controller").AddComponent<Camera>();
                GameManager.Instance = new GameManager { PrimaryPlayer = player, MainCameraController = camera };
                Pixelator pixelator = new GameObject("pixelator").AddComponent<Pixelator>();
                Pixelator.Instance = pixelator;
                SENaturalBloomAndDirtyLens bloom = pixelator.gameObject.AddComponent<SENaturalBloomAndDirtyLens>();
                dfGUIManager ui = new GameObject("UI").AddComponent<dfGUIManager>();
                ui.RenderCamera = new GameObject("UI camera").AddComponent<Camera>();
                GameUIRoot.Instance = new GameUIRoot { Manager = ui };
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                pixelator.DoRenderGBuffer = pixelator.DoFinalNonFadedLayer = pixelator.DoOcclusionLayer = pixelator.DoMinimap = initial;
                camera.LockToRoom = camera.controllerCamera.isTransitioning = initial;
                ui.RenderCamera.enabled = initial;
                GameManager.Instance.PreventPausing = initial;
                pixelator.fade = 0.23f; pixelator.FadeColor = new Color(0.2f, 0.3f, 0.4f, 0.5f);
                bloom.bloomIntensity = 1.7f; pixelator.saturation = 0.6f; pixelator.m_gammaAdjustment = 0.8f;
                Shader.SetGlobalFloat("_Tubiness", 0.37f);
                PastSceneWire.Frame view = PastSceneTests.View(0);
                view.Values[13] = view.Values[14] = view.Values[15] = view.Values[16] = view.Values[18] = initial ? 0f : 1f;
                view.Values[22] = view.Values[23] = view.Values[24] = initial ? 0f : 1f;
                view.Values[17] = 0.9f; view.Values[19] = 0.2f; view.Values[20] = 0.1f; view.Values[21] = 0.3f;
                plugin.pastSceneViewFrame = view;
                plugin.ApplyPastSceneView(); plugin.ApplyPastSceneView();
                if (destroyed) UnityEngine.Object.Destroy(player.gameObject);
                plugin.ClearPastSceneViewProjection();
                PastSceneTests.Check(pixelator.DoRenderGBuffer == initial && pixelator.DoFinalNonFadedLayer == initial
                    && pixelator.DoOcclusionLayer == initial && pixelator.DoMinimap == initial
                    && camera.LockToRoom == initial && camera.controllerCamera.isTransitioning == initial
                    && ui.RenderCamera.enabled == initial && Shader.GetGlobalFloat("_Tubiness") == 0.37f
                    && bloom.bloomIntensity == 1.7f && pixelator.saturation == 0.6f && pixelator.m_gammaAdjustment == 0.8f,
                    "all eleven view states restored " + destroyed + initial);
                PastSceneTests.Check(GameManager.Instance.PreventPausing == initial && pixelator.fade == 0.23f
                    && pixelator.FadeColor.r == 0.2f && !GameUIRoot.Instance.Hidden.Contains(PastSceneInput),
                    "global view cleanup survives destroyed player " + destroyed + initial);
                if (!destroyed) PastSceneTests.Check(!player.Input.Contains(PastSceneInput), "surviving player input restored");
                pixelator.saturation = 0.42f; plugin.ClearPastSceneViewProjection();
                PastSceneTests.Check(pixelator.saturation == 0.42f, "cleanup does not replay released snapshot");
            }
        }

        public static int Main()
        {
            PastSceneTests.Case("GunSoul departure", GunSoulDeparture);
            PastSceneTests.Case("view restoration", ViewRestoration);
            Console.WriteLine("H3_SCENES checks=" + PastSceneTests.Checks + " failures=" + PastSceneTests.Failures);
            return PastSceneTests.Failures == 0 ? 0 : 1;
        }
    }
}
