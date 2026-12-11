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
            Check(!(bool)CallStatic("ShouldExemptReplicaDiscard", false, false, false, false),
                "b07-unowned-replica-not-exempt");
            Check((bool)CallStatic("ShouldExemptReplicaDiscard", true, false, false, false),
                "b07-alive-nonterminal-exempt");
            Check((bool)CallStatic("ShouldExemptReplicaDiscard", false, true, false, false),
                "b07-active-death-playback-exempt");
            Check((bool)CallStatic("ShouldExemptReplicaDiscard", false, false, true, false),
                "b07-pending-death-visual-exempt");
            Check((bool)CallStatic("ShouldExemptReplicaDiscard", false, false, false, true),
                "b07-active-gunon-replay-exempt");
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
            TestBug08DynamicSpriteFromTextureIdentity();
            TestBug09ParallelPunchoutMusicIsolation();
            TestBug10BundlePrefabIndex();
            TestBug12DragunWorldReadinessGate();
            Console.WriteLine("BATCH2_BOSS_PAST_MUSIC_TESTS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
