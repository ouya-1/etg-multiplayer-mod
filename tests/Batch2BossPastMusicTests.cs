using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

namespace EtgMultiplayerTests
{
    public static class Batch2BossPastMusicTests
    {
        private static readonly BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static int checks;
        private static int failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition)
            {
                failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static object CallStatic(string methodName, params object[] args)
        {
            MethodInfo mi = typeof(EtgMultiplayerPlugin).GetMethod(methodName, StaticAny);
            if (mi == null) throw new MissingMethodException("EtgMultiplayerPlugin." + methodName);
            return mi.Invoke(null, args);
        }

        private static void TestBug07GunonReplicaDiscardExemption()
        {
            Check(!ReplicaDiscardManager.ShouldExemptReplicaDiscard(false, false, false, false),
                "b07-unowned-replica-not-exempt");
            Check(ReplicaDiscardManager.ShouldExemptReplicaDiscard(true, false, false, false),
                "b07-alive-nonterminal-exempt");
            Check(ReplicaDiscardManager.ShouldExemptReplicaDiscard(false, true, false, false),
                "b07-active-death-playback-exempt");
            Check(ReplicaDiscardManager.ShouldExemptReplicaDiscard(false, false, true, false),
                "b07-pending-death-visual-exempt");
            Check(ReplicaDiscardManager.ShouldExemptReplicaDiscard(false, false, false, true),
                "b07-active-gunon-replay-exempt");
        }

        private static void TestDiscardLeaseLifecycle()
        {
            ReplicaDiscardManager manager = new ReplicaDiscardManager();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            IReplicaDiscardHost port = host;
            long fallbacks = 0;
            AIActor a = new AIActor();
            AIActor b = new AIActor();
            UnityEngine.Time.unscaledTime = 10f;
            host.gunonReplayLeases[1] = new EtgMultiplayerPlugin.GunonReplayLease { Actor = a };
            manager.Schedule(port, a);
            Check(a.gameObject.leases == 0, "b07-active-gunon-not-scheduled");
            host.gunonReplayLeases[1].Finished = true;
            host.gunonReplayLeases[2] = new EtgMultiplayerPlugin.GunonReplayLease { Actor = b };
            Check(!port.HasGunonReplay(a) && port.HasGunonReplay(b), "b07-finished-or-foreign-gunon-not-exempt");
            host.gunonReplayLeases.Clear();
            a.gameObject.activeInHierarchy = false;
            manager.Schedule(port, null);
            manager.Schedule(port, a);
            Check(a.gameObject.leases == 0, "b07-inactive-not-scheduled");
            a.gameObject.activeInHierarchy = true;
            manager.Schedule(port, a);
            manager.Schedule(port, a);
            Check(a.gameObject.leases == 1, "b07-dedup-owned-lease");
            UnityEngine.Time.unscaledTime = 12.999f;
            manager.Tick(port, true, ref fallbacks);
            Check(!a.gameObject.latest.destroyed && fallbacks == 0, "b07-three-second-grace");
            UnityEngine.Time.unscaledTime = 13f;
            manager.Tick(port, false, ref fallbacks);
            Check(!a.gameObject.latest.destroyed && fallbacks == 0, "b07-client-only");
            manager.Tick(port, true, ref fallbacks);
            Check(a.gameObject.latest.destroyed && a.gameObject.destroyed && a.gameObject.calls == "PSD" && fallbacks == 1,
                "b07-exact-deadline-unowned-fallback");

            for (int i = 0; i < 4; i++)
            {
                a = new AIActor();
                manager.Schedule(port, a);
                var state = new EtgMultiplayerPlugin.EnemyState { actor = a, clientTerminal = i != 0 };
                host.enemyStates[1] = state;
                host.activeEnemyDeaths[a.gameObject.GetInstanceID()] = new EtgMultiplayerPlugin.EnemyDeathPlayback {
                    body = i == 1 ? a.gameObject : b.gameObject
                };
                if (i == 2) host.pendingEnemyDeathVisuals.Add(new EtgMultiplayerPlugin.PendingEnemyDeathVisual { state = state });
                if (i == 3) host.gunonReplayLeases[1] = new EtgMultiplayerPlugin.GunonReplayLease { Actor = a };
                UnityEngine.Time.unscaledTime += 3f;
                manager.Tick(port, true, ref fallbacks);
                Check(a.gameObject.latest.destroyed && !a.gameObject.destroyed && a.gameObject.calls == "" && fallbacks == 1,
                    "b07-real-host-exemption-" + i);
                host.activeEnemyDeaths.Clear(); host.pendingEnemyDeathVisuals.Clear(); host.gunonReplayLeases.Clear();
            }
            for (int mode = 1; mode <= 2; mode++)
            {
                a = new AIActor();
                a.gameObject.despawnMode = mode;
                host.enemyStates[1] = new EtgMultiplayerPlugin.EnemyState { actor = a, clientTerminal = true };
                host.activeEnemyDeaths[a.gameObject.GetInstanceID()] = new EtgMultiplayerPlugin.EnemyDeathPlayback { body = b.gameObject };
                manager.Schedule(port, a);
                UnityEngine.Time.unscaledTime += 3f;
                manager.Tick(port, true, ref fallbacks);
                Check(a.gameObject.latest.destroyed && a.gameObject.destroyed == (mode == 2) && a.gameObject.calls == "PSD"
                    && fallbacks == 1 + mode, "b07-terminal-and-wrong-body-not-exempt-" + mode);
            }
            a = new AIActor();
            manager.Schedule(port, a);
            var lost = a.gameObject.latest;
            lost.GetType().GetMethod("OnDisable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(lost, null);
            manager.Schedule(port, b);
            manager.Clear();
            Check(lost.destroyed && !a.gameObject.destroyed && b.gameObject.latest.destroyed && b.gameObject.destroyed,
                "b07-clear-respects-lease-ownership");
            manager.Tick(port, true, ref fallbacks);
            Check(fallbacks == 3, "b07-clear-drains-without-fallback");
        }

        private static void TestBug08DynamicSpriteFromTextureIdentity()
        {
            // Static tk2d collection must keep collectionName (avoiding "atlas0" ambiguity)
            Check(PastSceneCapture.ResolveMaterialTextureKey(
                    "atlas0", "Boss_Final_Pilot_Collection", false, false, "")
                == "Boss_Final_Pilot_Collection",
                "b08-static-collection-keeps-collection-name");

            // Dynamic tk2dSpriteFromTexture must emit underlying texture name, not "SpriteFromTexture ..."
            Check(PastSceneCapture.ResolveMaterialTextureKey(
                    "bulletman_ending_party_001",
                    "SpriteFromTexture bulletman_ending_party_001",
                    true, true, "bulletman_ending_party_001")
                == "bulletman_ending_party_001",
                "b08-sft-emits-underlying-texture-name");

            // Transient collection without sft component falls back to mainTextureName
            Check(PastSceneCapture.ResolveMaterialTextureKey(
                    "bulletman_ending_party_002",
                    "SpriteFromTexture bulletman_ending_party_002",
                    true, false, "")
                == "bulletman_ending_party_002",
                "b08-transient-falls-back-to-main-texture");

            // Prefix-only fallback strips "SpriteFromTexture "
            Check(PastSceneCapture.ResolveMaterialTextureKey(
                    "", "SpriteFromTexture bulletman_ending_party_008", false, false, "")
                == "bulletman_ending_party_008",
                "b08-prefix-only-strips-prefix");

            // Transient third-party Mod atlas with generic "atlas0" mainTexture must keep collectionName
            Check(PastSceneCapture.ResolveMaterialTextureKey(
                    "atlas0", "CustomMod_Dynamic_Collection", true, false, "")
                == "CustomMod_Dynamic_Collection",
                "b08-transient-mod-atlas0-keeps-collection-name");

            // Non-tk2d plain material keeps mainTextureName
            Check(PastSceneCapture.ResolveMaterialTextureKey("Clockhair", "", false, false, "")
                == "Clockhair",
                "b08-non-tk2d-keeps-main-texture");
        }

        private static void TestBug09ParallelPunchoutMusicIsolation()
        {
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", true, false, true).ToString() == "YieldControl",
                "b09-yield-blocks-play-during-punchout");
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", true, false, false).ToString() == "YieldControl",
                "b09-yield-blocks-stop-during-punchout");
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", true, true, false).ToString() == "YieldControl",
                "b09-stays-yielded-while-active");
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", false, true, true).ToString() == "ResumeActiveTrack",
                "b09-resumes-host-track-after-punchout-if-playing");
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", false, true, false).ToString() == "AbsorbStoppedAfterYield",
                "b09-absorbs-stopped-after-punchout-without-spurious-end");
            Check(CallStatic("EvaluateParallelPunchoutMusicControl", false, false, true).ToString() == "Normal",
                "b09-normal-outside-punchout");
        }

        private static void TestBug10BundlePrefabIndex()
        {
            Dictionary<string, List<string>> empty = (Dictionary<string, List<string>>)CallStatic("BuildBundlePrefabIndexFromNames", new object[] { null });
            Check(empty != null && empty.Count == 0, "b10-null-names-empty-map");

            string[] paths = new string[] {
                "assets/other/Boss_Final_Bulletman_Collection.prefab",
                "assets/sprites/enemies/boss_final_bulletman_collection data/Boss_Final_Bulletman_Collection.prefab",
                "assets/sprites/enemies/boss_final_bulletman_collection data/atlas0.png",
                "assets\\sprites\\ending\\Playable_Bulletman_Ending_Collection.PREFAB",
                ""
            };
            Dictionary<string, List<string>> map = (Dictionary<string, List<string>>)CallStatic("BuildBundlePrefabIndexFromNames", new object[] { paths });
            Check(map.Count == 2, "b10-indexes-only-unique-prefabs");
            Check(map["Boss_Final_Bulletman_Collection"].Count == 2
                && map["boss_final_bulletman_collection"][0] == paths[0]
                && map["boss_final_bulletman_collection"][1] == paths[1],
                "b10-preserves-all-same-name-candidates-case-insensitive");
            Check(map["playable_bulletman_ending_collection"].Count == 1
                && map["playable_bulletman_ending_collection"][0] == paths[3],
                "b10-handles-backslash-and-upper-ext");
            Check(!map.ContainsKey("atlas0"), "b10-skips-non-prefab-assets");
        }

        private static void TestBug12DragunWorldReadinessGate()
        {
            Check(!(bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, true, true, false, false, false),
                "b12-rejects-before-target-native-floor-ready");
            Check(!(bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, true, true, true, false, true),
                "b12-rejects-while-following-host-load");
            Check(!(bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, true, true, false, true, true),
                "b12-rejects-while-client-loading-floor-set");
            Check(!(bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, true, true, true, false, false, true),
                "b12-rejects-while-is-loading-level");
            Check(!(bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, false, true, false, false, true),
                "b12-rejects-when-dungeon-null");
            Check((bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, true, true, false, false, true),
                "b12-accepts-when-target-floor-ready");
            Check((bool)CallStatic("ShouldAcceptDragunIntroForWorld",
                    true, false, true, false, false, false, false),
                "b12-accepts-legacy-no-descriptor-when-loaded");
        }

        public static int Main()
        {
            TestBug07GunonReplicaDiscardExemption();
            TestDiscardLeaseLifecycle();
            TestBug08DynamicSpriteFromTextureIdentity();
            TestBug09ParallelPunchoutMusicIsolation();
            TestBug10BundlePrefabIndex();
            TestBug12DragunWorldReadinessGate();
            Console.WriteLine("BATCH2_BOSS_PAST_MUSIC_TESTS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
