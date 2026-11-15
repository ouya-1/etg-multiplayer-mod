using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static Sample NextScene(Rig rig, byte pendingBits)
        {
            rig.sender.reloadScenePendingGun = rig.gun;
            rig.sender.reloadScenePendingBits = pendingBits;
            return rig.Next(PhaseReload);
        }

        private static void SceneSilentRenders()
        {
            Rig rig = new Rig();
            Sample sample = NextScene(rig, 3);
            Check(rig.Receive(sample), "scene-silence-admitted");
            rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1, "scene-initial-kinds");
            Time.unscaledTime += 0.5f;
            rig.Draw(); rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                "scene-same-pose-half-second-once");
            Time.unscaledTime += 2f;
            rig.Draw(); rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                "scene-same-pose-two-seconds-once");
            Check(rig.receiver.scenePlaced == 1 && rig.Count("reload") == 1,
                "scene-silence-placed-operation-once");
        }

        private static void SceneNextSequence()
        {
            Rig rig = new Rig();
            Sample first = NextScene(rig, 3);
            Check(rig.Receive(first), "scene-next-sequence-first-admitted");
            rig.Draw();
            Sample second = NextScene(rig, 3);
            Check(second.operation == first.operation && second.sequence != first.sequence && rig.Receive(second),
                "scene-next-sequence-admitted-same-op");
            rig.Draw(); rig.Draw();
            Check(rig.receiver.sceneSpawns == 2 && rig.receiver.sceneDigs == 2,
                "scene-next-sequence-both-kinds-rendered");
            Check(!rig.Receive(second) && !rig.Receive(first), "scene-duplicate-stale-rejected");
            int spawnCount = rig.receiver.sceneSpawns, digCount = rig.receiver.sceneDigs;
            rig.Draw();
            Check(rig.receiver.sceneSpawns == spawnCount && rig.receiver.sceneDigs == digCount,
                "scene-rejected-pose-does-not-dispatch");
            Check(rig.receiver.scenePlaced == 1 && rig.Count("reload") == 1,
                "scene-next-sequence-keeps-placed-operation");
        }

        private static void SceneKindRevision()
        {
            Rig rig = new Rig();
            Sample first = NextScene(rig, 1);
            Check(rig.Receive(first), "scene-kind-revision-first-admitted");
            rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 0, "scene-first-kind-only");
            Sample revision = new Sample { sequence = first.sequence, payloadMarker = 100,
                operation = first.operation, phase = first.phase, flags = (byte)(first.flags | FlagShotCountMask) };
            Check(rig.Receive(revision), "scene-kind-revision-admitted");
            rig.Draw(); rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                "scene-revision-adds-other-kind-once");
            Time.unscaledTime += 0.5f;
            rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                "scene-revision-kinds-stay-consumed");
        }

        private static void SceneFireGates()
        {
            for (int mode = 0; mode < 2; mode++)
            {
                Rig rig = new Rig();
                Sample first = rig.Next(mode == 0 ? PhaseFire : PhaseReload);
                first.flags = (byte)(FlagShotCountMask | (mode == 0 ? 0 : FlagFireCaptured));
                Check(rig.Receive(first), "scene-fire-gate-admitted-" + mode);
                rig.Draw(); rig.Draw();
                Check(rig.receiver.sceneSpawns == 0 && rig.receiver.sceneDigs == 0,
                    "scene-fire-gate-blocks-kinds-" + mode);
                Sample revision = new Sample { sequence = first.sequence, payloadMarker = 100,
                    operation = first.operation, phase = PhaseReload, flags = FlagShotCountMask };
                Check(rig.Receive(revision), "scene-fire-gate-revision-admitted-" + mode);
                rig.Draw(); rig.Draw();
                Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                    "scene-fire-gate-did-not-consume-kinds-" + mode);
            }
        }

        private static void SceneOperationRevision()
        {
            Rig rig = new Rig();
            Sample first = NextScene(rig, 3);
            Check(rig.Receive(first), "scene-operation-revision-first-admitted");
            rig.Draw();
            Sample revision = new Sample { sequence = first.sequence, payloadMarker = 100,
                operation = (ushort)(first.operation + 1), phase = first.phase, flags = first.flags };
            Check(rig.Receive(revision), "scene-operation-revision-admitted");
            rig.Draw(); rig.Draw();
            Check(rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1,
                "scene-operation-revision-does-not-repeat-kinds");
            Check(rig.receiver.scenePlaced == 2 && rig.Count("reload") == 2,
                "scene-placed-new-operation-still-dispatches");
        }

        public static int RunReloadSceneDedupe()
        {
            Console.WriteLine("BOUNDARY actual pose gate, pending drain, render replay, scene dispatch, Spawn/Dig methods and dedupe helper; captured pending events and revisions are fixture inputs; coroutine scheduling is counted by resource/lifetime stubs; no native press or Unity execution.");
            SceneSilentRenders(); SceneNextSequence(); SceneKindRevision(); SceneFireGates(); SceneOperationRevision();
            Console.WriteLine("RELOAD-SCENE-DEDUPE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class ReloadSceneDedupeTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunReloadSceneDedupe(); }
}
