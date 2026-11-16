using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int cases, checks, failures, errors;
        private static string currentCase;
        private RoomHandler room;
        private PlayerController player;
        private NpcWinchesterGame game;
        private sealed class AssertionFailure : Exception { }

        private static void Check(bool valid, string name)
        {
            checks++;
            if (!valid) failures++;
            Console.WriteLine((valid ? "PASS " : "FAIL ") + currentCase + ": " + name);
        }
        private static void Need(bool valid, string name)
        {
            Check(valid, name);
            if (!valid) throw new AssertionFailure();
        }
        private static void Run(string name, Action body)
        {
            currentCase = name; cases++;
            try { body(); }
            catch (AssertionFailure) { }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
        }
        private static GameObject Root(string name)
        {
            GameObject root = new GameObject(name);
            root.AddComponent<tk2dSprite>();
            root.AddComponent<tk2dSpriteAnimator>();
            root.AddComponent<SpeculativeRigidbody>();
            return root;
        }
        private void Reset()
        {
            Instance = this;
            npcWinchesterGames.Clear();
            npcPersonalSpawnPlayer = null; npcPersonalSpawnOwner = Guid.Empty;
            npcWinchesterChestInitializing = null; spawningSharedPickup = false;
            ClientRecoveryBlocked = false;
            ChestFixture.ClearObservations();
            UnityEngine.Random.Next = 0.5f;
            PassiveItem.RatRing = false;
            PickupObjectDatabase.Items.Clear(); PickupObjectDatabase.Reads = 0; PickupObjectDatabase.Ready = true;
            foreach (int id in new[] { 101, 202, 303, 404 })
            {
                GameObject root = Root("item-" + id);
                PickupObject pickup = id < 300 ? (PickupObject)root.AddComponent<Gun>()
                    : id == 303 ? (PickupObject)root.AddComponent<PassiveItem>() : root.AddComponent<PlayerItem>();
                pickup.PickupObjectId = id;
                PickupObjectDatabase.Items.Add(id, pickup);
            }
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.Instance = new GameManager();
            RewardManager rewards = GameManager.Instance.RewardManager;
            rewards.D_Chest = Root("D").AddComponent<Chest>();
            rewards.C_Chest = Root("C").AddComponent<Chest>();
            rewards.B_Chest = Root("B").AddComponent<Chest>();
            rewards.A_Chest = Root("A").AddComponent<Chest>();
            rewards.S_Chest = Root("S").AddComponent<Chest>();
            rewards.Synergy_Chest = Root("Synergy").AddComponent<Chest>();
            player = new GameObject("player").AddComponent<PlayerController>();
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            room = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(100, 100) } };
            game = new NpcWinchesterGame { source = 100,
                controller = new GameObject("controller").AddComponent<ArtfulDodgerRoomController>() };
            game.controller.gamePlayingPlayer = player;
            npcWinchesterGames.Add(game);
        }
        private Chest Spawn(byte template, params int[] contents)
        {
            Chest chest = NpcDodgerSpawnChest(NpcPersonalChestTemplate(template), new IntVector2(103, 107), room, true, game.controller);
            chest.contents = contents == null ? null : contents.Select(id => PickupObjectDatabase.GetById(id)).ToList();
            chest.ForceUnlock();
            Need(game.rewardChest != null && game.rewardChest.chest == chest && IsNpcPersonalReward(chest), "shared-spawn-tracks-chest");
            return chest;
        }
        private static byte[] Encode(NpcWinchesterChest saved)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteNpcWinchesterChest(writer, saved);
                return stream.ToArray();
            }
        }
        private static NpcWinchesterChest Decode(byte[] bytes)
        {
            using (BinaryReader reader = new BinaryReader(new MemoryStream(bytes)))
            {
                NpcWinchesterChest saved = ReadNpcWinchesterChest(reader);
                if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Unread chest section tail.");
                return saved;
            }
        }
        private byte[] Save() { return Encode(CaptureNpcWinchesterChest(game.rewardChest)); }
        private NpcWinchesterChest Rebuild(byte[] bytes)
        {
            Reset();
            NpcWinchesterChest saved = Decode(bytes);
            ChestFixture.ClearObservations();
            UnityEngine.Random.Next = 0;
            ClientRecoveryBlocked = true;
            game.rewardChest = RestoreNpcWinchesterChest(saved, room, new ClientJournalRestore { player = player });
            return game.rewardChest;
        }
        private void Resume()
        {
            ClientRecoveryBlocked = false;
            ChestFixture.Start(ResumeNpcWinchesterGame(game));
            ChestFixture.Frames(20);
        }
        private static List<PickupObject> Ground()
        { return ChestFixture.Ground.Where(pickup => pickup != null).Distinct().ToList(); }
        private void Present(Chest chest)
        {
            chest.IsOpen = true; chest.pickedUp = true;
            ChestFixture.Start(chest.FixturePresent());
        }

        private void CaseCold()
        {
            Reset();
            Chest chest = Spawn(0, 101, 303);
            chest.forceContentIds.Add(404);
            Present(chest); ChestFixture.Frames(20);
            Need(Ground().Count == 2, "cold-input-has-real-ground-records");
            Ground()[0].IgnoredByRat = true; Ground()[0].ClearIgnoredByRatFlagOnPickup = true;
            byte[] bytes = Save();
            PickupObjectDatabase.Ready = false; PickupObjectDatabase.Reads = 0;
            NpcWinchesterChest read = null;
            try { read = Decode(bytes); }
            catch (ColdDatabaseAccess) { Check(false, "cold-decode-no-db"); return; }
            finally { PickupObjectDatabase.Ready = true; }
            Check(PickupObjectDatabase.Reads == 0, "cold-decode-no-db");
            Need(read != null, "cold-decode-returned-record");
            Check(read.contentIds.SequenceEqual(new[] { 101, 303 }) && read.forceContentIds.SequenceEqual(new[] { 404 })
                && read.ground.Count == 2, "cold-decode-preserves-content-forced-ground");
            Check(read.ground[0].ignoredByRat && read.ground[0].clearIgnoredByRatOnPickup, "cold-decode-rat-flags");
            byte[] noChest = Encode(null);
            Check(Decode(noChest) == null, "null-chest-roundtrip");
            bool rejected = false;
            try { Decode(bytes.Take(bytes.Length - 1).ToArray()); }
            catch (IOException) { rejected = true; }
            Check(rejected, "truncated-ground-flags-rejected");
        }

        private void CaseContents()
        {
            foreach (int kind in new[] { 0, 1, 2 })
            {
                Reset();
                Spawn(0, kind == 0 ? null : kind == 1 ? new int[0] : new[] { 101 });
                NpcWinchesterChest live = Rebuild(Save());
                ChestFixture.NextContentId = 202;
                live.chest.DetermineContents(player);
                Check(ChestFixture.ContentRolls == (kind == 2 ? 0 : 1), kind == 1 ? "empty-content-can-roll" : "content-roll-count-" + kind);
                Check(live.chest.contents.Count == 1 && live.chest.contents[0].PickupObjectId == (kind == 2 ? 101 : 202),
                    "content-fixed-or-undecided-" + kind);
                Check(ChestFixture.MimicCalls == 0, "restored-chest-no-mimic-reroll");
            }
        }

        private void CaseClaimed()
        {
            Reset();
            Chest chest = Spawn(3, 101);
            Present(chest); ChestFixture.Frames(20);
            Gun ground = Ground().OfType<Gun>().Single();
            ground.Pickup(player);
            Need(ground == null && player.inventory.AllGuns.Count == 1
                && !ReferenceEquals(ground, player.inventory.AllGuns[0]), "native-pickup-clones-and-destroys-original");
            Check(CaptureNpcWinchesterChest(game.rewardChest).ground.Count == 0, "claimed-destroyed-original-not-captured");
            Rebuild(Save()); Resume();
            Need(Ground().Count == 0 && ChestFixture.SpewCalls == 0, "claimed-original-not-restored");
            if (failures != 0) return;
            Check(game.rewardChest.chest != null && game.rewardChest.chest.IsOpen, "claimed-empty-open-shell-retained");

            Reset(); chest = Spawn(0, 101); Present(chest); ChestFixture.Frames(20);
            ground = Ground().OfType<Gun>().Single();
            ground.HasEverBeenAcquiredByPlayer = true; ground.HasBeenPickedUp = false;
            ground.ammo = 7; ground.Serialized.Add("ground-marker");
            NpcWinchesterChest saved = CaptureNpcWinchesterChest(game.rewardChest);
            Need(saved.ground.Count == 1, "ever-acquired-ground-retained");
            if (failures != 0) return;
            Rebuild(Encode(saved)); Resume();
            Gun restored = Ground().OfType<Gun>().FirstOrDefault();
            Check(restored != null && Ground().OfType<Gun>().Count() == 1
                && restored.HasEverBeenAcquiredByPlayer && !restored.HasBeenPickedUp && restored.ammo == 7
                && restored.Serialized.SequenceEqual(new object[] { "ground-marker" }), "pickup-state-real-roundtrip");
        }

        private void CasePresentation()
        {
            Reset(); Chest chest = Spawn(0, 101, 303);
            Present(chest);
            Need(game.rewardChest.presenting && Ground().Count == 0, "presentation-input-open-unspewed");
            NpcWinchesterChest live = Rebuild(Save());
            Check(Ground().Count == 0 && ChestFixture.SpewCalls == 0, "restore-does-not-spew-synchronously");
            ChestFixture.Start(ResumeNpcWinchesterGame(game));
            ChestFixture.Frames(3);
            Check(live.presenting && ChestFixture.CoroutineStarts == 1 && Ground().Count == 0, "blocked-defers-presentation");
            ClientRecoveryBlocked = false; ChestFixture.Frame();
            Check(ChestFixture.CoroutineStarts == 2 && Ground().Count == 0, "resume-starts-native-present-before-spew");
            int pendingStarts = ChestFixture.CoroutineStarts;
            NpcWinchesterChest pending = RestoreNpcWinchesterChest(live, room, new ClientJournalRestore { player = player });
            ChestFixture.Drain(ResumeNpcWinchesterGame(game));
            Check(ReferenceEquals(pending, live) && ChestFixture.CoroutineStarts == pendingStarts,
                "same-scene-pending-presentation-not-restarted");
            ChestFixture.Frames(20);
            Check(Ground().Select(pickup => pickup.PickupObjectId).OrderBy(id => id).SequenceEqual(new[] { 101, 303 })
                && ChestFixture.SpewCalls == 2, "presentation-eventual-single-loot");
            Check(live.presented && !live.presenting && !live.resumePresentation, "presentation-finished-flags");
            int starts = ChestFixture.CoroutineStarts;
            PlayerController replacementPlayer = new GameObject("replacement-player").AddComponent<PlayerController>();
            NpcWinchesterChest same = RestoreNpcWinchesterChest(live, room, new ClientJournalRestore { player = replacementPlayer });
            ChestFixture.Drain(ResumeNpcWinchesterGame(game));
            Check(ReferenceEquals(same, live) && ChestFixture.CoroutineStarts == starts && ChestFixture.SpewCalls == 2,
                "same-scene-does-not-reopen-coroutine");
            Check(live.ground.All(item => NpcPersonalSource(item.pickup).player == replacementPlayer), "same-scene-rebinds-ground-owner");
            byte[] completed = Save();
            Rebuild(completed); Resume();
            Check(Ground().Count == 2 && ChestFixture.SpewCalls == 0, "spewed-unclaimed-restores-without-spew");
            Check(game.rewardChest.presented && !game.rewardChest.presenting, "spewed-state-not-confused-with-presenting");
            Rebuild(Save()); Resume();
            Check(Ground().Count == 2 && ChestFixture.SpewCalls == 0, "second-restart-no-duplicate-spew");
        }

        private void CasePresentationPrefix()
        {
            Reset(); Chest chest = Spawn(0, 101, 303);
            Present(chest); ChestFixture.Frames(20);
            NpcWinchesterChest saved = CaptureNpcWinchesterChest(game.rewardChest);
            saved.presenting = true; saved.presented = false; saved.spewedContents = 1;
            saved.ground.RemoveAt(1);
            NpcWinchesterChest restored = Rebuild(Encode(saved));
            Check(restored.chest.contents.Select(item => item.PickupObjectId).SequenceEqual(new[] { 303 }), "synthetic-prefix-trimmed");
            Resume();
            Check(Ground().Select(item => item.PickupObjectId).OrderBy(id => id).SequenceEqual(new[] { 101, 303 })
                && ChestFixture.SpewCalls == 1, "synthetic-prefix-not-respewed");
        }

        private void CasePresentationCheckpoint()
        {
            Reset(); Chest chest = Spawn(0, 101, 303);
            Present(chest);
            Rebuild(Save());
            ClientRecoveryBlocked = false;
            ChestFixture.Start(ResumeNpcWinchesterGame(game));
            ChestFixture.Frames(2);
            Need(game.rewardChest.presenting && Ground().Count == 0, "recheckpoint-during-native-presentation");
            Rebuild(Save()); Resume();
            Check(Ground().Count == 2 && ChestFixture.SpewCalls == 2, "recheckpoint-presentation-exactly-once");
        }

        private void CaseRatFlagCombinations()
        {
            foreach (bool ignored in new[] { false, true })
            foreach (bool clearOnPickup in new[] { false, true })
            {
                Reset(); Chest chest = Spawn(0, 101); Present(chest); ChestFixture.Frames(20);
                PickupObject pickup = Ground().Single();
                pickup.IgnoredByRat = ignored; pickup.ClearIgnoredByRatFlagOnPickup = clearOnPickup;
                pickup.gameObject.AddComponent<MimicGunMimicModifier>();
                NpcWinchesterChest decoded = Decode(Save());
                Check(decoded.ground[0].ignoredByRat == ignored && decoded.ground[0].clearIgnoredByRatOnPickup == clearOnPickup,
                    "rat-two-flags-independent-codec");
                Rebuild(Encode(decoded)); Resume();
                pickup = Ground().Single();
                Check(pickup.IgnoredByRat == ignored && pickup.ClearIgnoredByRatFlagOnPickup == clearOnPickup,
                    "rat-two-flags-independent-restore");
                Check(pickup.GetComponent<MimicGunMimicModifier>() != null, "ground-mimic-modifier-restored");
            }
        }

        private void CaseVariants()
        {
            foreach (int variant in new[] { 0, 1, 2, 3 })
            foreach (bool locked in new[] { false, true })
            {
                Reset(); Chest chest = Spawn((byte)variant, 101);
                chest.IsLocked = locked; chest.IsLockBroken = true; chest.IsSealed = true;
                chest.PreventFuse = true; chest.GeneratedMagnificence = 2.75f;
                chest.ChestType = Chest.GeneralChestType.WEAPON;
                chest.IsRainbowChest = variant == 1 || variant == 2; chest.IsGlitched = variant == 3;
                chest.ChestIdentifier = variant == 2 ? Chest.SpecialChestIdentifier.SECRET_RAINBOW : Chest.SpecialChestIdentifier.NORMAL;
                if (variant == 2) chest.RevealSecretRainbow();
                chest.lootTable.overrideItemQualities.Add(variant == 1 ? PickupObject.ItemQuality.S : PickupObject.ItemQuality.A);
                NpcWinchesterForceRainbowDrop.SetValue(chest, true);
                chest.forceContentIds.Add(303);
                Chest restored = Rebuild(Save()).chest;
                Check(UnityEngine.Random.Reads == 0 && ChestFixture.MimicCalls == 0, "variant-no-random-reroll");
                Check(restored.IsRainbowChest == (variant == 1 || variant == 2) && restored.IsGlitched == (variant == 3), "variant-kind-retained");
                Check(restored.IsLocked == locked && restored.IsLockBroken && restored.IsSealed && restored.PreventFuse, "variant-locks-retained");
                Check(restored.ForceRainbowDrop && restored.SecretRevealed == (variant == 2)
                    && restored.ChestIdentifier == chest.ChestIdentifier && restored.ChestType == chest.ChestType
                    && restored.GeneratedMagnificence == 2.75f && restored.forceContentIds.SequenceEqual(new[] { 303 }), "variant-metadata-retained");
                if (restored.IsRainbowChest)
                    Check(restored.lootTable.overrideItemQualities[0] == (variant == 1 ? PickupObject.ItemQuality.S : PickupObject.ItemQuality.A), "rainbow-order-retained");
            }
        }

        private void CaseTerminal()
        {
            foreach (bool broken in new[] { false, true })
            {
                Reset(); Chest chest = Spawn(0, 101);
                Present(chest); ChestFixture.Frames(20);
                chest.IsBroken = broken;
                NpcWinchesterChest restored = Rebuild(Save());
                Check(restored.chest.sprite.spriteId == (broken ? 91 : 81), "terminal-final-sprite");
                Check(restored.chest.IsOpen && restored.chest.IsBroken == broken && !restored.chest.LockAnimator.gameObject.activeSelf,
                    "terminal-native-flags-and-lock-visibility");
                Check(restored.chest.specRigidbody.enabled == !broken
                    && GameManager.Instance.Dungeon.data[new IntVector2(103, 107)].isOccupied == !broken,
                    "terminal-collision-and-occupancy");
                Check(restored.chest.ShadowSprite.gameObject.activeSelf == !broken && ChestFixture.MinimapRegistrations == 0,
                    "terminal-shadow-and-minimap");
                Resume();
                Check(Ground().Count == 1 && ChestFixture.SpewCalls == 0, "terminal-keeps-unclaimed-ground");
            }
        }

        private void CaseRat()
        {
            Reset(); Chest chest = Spawn(0, 101);
            Present(chest); ChestFixture.Frames(20);
            PickupObject original = Ground().Single();
            TalkDoerLite rat = new GameObject("rat").AddComponent<TalkDoerLite>(); rat.Room = room;
            FsmState state = new FsmState();
            ThievingRatGrabby action = new ThievingRatGrabby { Owner = rat.gameObject, TargetObject = original,
                State = state, Fsm = new Fsm { ActiveState = state }, notePrefab = new GameObject("note-prefab").AddComponent<NoteDoer>() };
            action.Configure(rat); PassiveItem.RatRing = true; ChestFixture.RatReplacement = 202;
            ChestFixture.Drain(action.FixtureGrabby());
            Need(original == null && GameStatsManager.Instance.RatTaken == 1, "rat-native-destroys-original");
            PickupObject replacement = Ground().Single();
            Check(replacement.PickupObjectId == 202 && replacement.IgnoredByRat && replacement.ClearIgnoredByRatFlagOnPickup,
                "rat-native-replacement-and-protection");
            NpcWinchesterChest saved = CaptureNpcWinchesterChest(game.rewardChest);
            Need(saved.ground.Count == 1 && saved.ground[0].state.pickupId == 202, "rat-replacement-captured");
            Check(saved.ground[0].ignoredByRat && saved.ground[0].clearIgnoredByRatOnPickup, "rat-flags-captured");
            NpcWinchesterChest decoded = Decode(Encode(saved));
            Check(decoded.ground[0].ignoredByRat && decoded.ground[0].clearIgnoredByRatOnPickup, "rat-flags-codec");
            Rebuild(Encode(saved)); Resume();
            replacement = Ground().Single();
            Check(replacement.PickupObjectId == 202 && replacement.IgnoredByRat && replacement.ClearIgnoredByRatFlagOnPickup, "rat-flags-restored");
            Check(NpcPersonalSource(replacement).player == player && ChestFixture.SpewCalls == 0, "rat-owner-restored-no-respew");
        }

        private void CaseRatUnrelated()
        {
            Reset(); Chest chest = Spawn(0, 101); Present(chest); ChestFixture.Frames(20);
            PickupObject tracked = Ground().Single();
            PickupObject unrelated = LootEngine.SpawnItem(PickupObjectDatabase.GetById(101).gameObject,
                new Vector3(110, 110), Vector2.zero, 0).GetComponent<PickupObject>();
            NpcPersonalRewardSource source = unrelated.gameObject.AddComponent<NpcPersonalRewardSource>();
            source.owner = new Guid("246d1544-1c2b-461e-b597-f68396579749");
            Guid expectedOwner = source.owner;
            TalkDoerLite rat = new GameObject("rat-other-source").AddComponent<TalkDoerLite>(); rat.Room = room;
            FsmState state = new FsmState();
            ThievingRatGrabby action = new ThievingRatGrabby { Owner = rat.gameObject, TargetObject = unrelated,
                State = state, Fsm = new Fsm { ActiveState = state }, notePrefab = new GameObject("note").AddComponent<NoteDoer>() };
            action.Configure(rat); PassiveItem.RatRing = true;
            ChestFixture.Drain(action.FixtureGrabby());
            PickupObject replacement = Ground().Single(pickup => pickup.PickupObjectId == 202);
            Check(NpcPersonalSource(replacement).owner == expectedOwner, "shared-rat-retains-unrelated-owner");
            NpcWinchesterChest saved = CaptureNpcWinchesterChest(game.rewardChest);
            Check(saved.ground.Count == 1 && saved.ground[0].state.pickupId == 101
                && game.rewardChest.ground[0].pickup == tracked, "shared-rat-does-not-hijack-winchester-ground");
            Check(npcPersonalSpawnPlayer == null && npcPersonalSpawnOwner == Guid.Empty, "shared-rat-restores-spawn-context");
        }

        private void InstallFixtureHooks(Harmony harmony)
        {
            InstallNpcWinchesterChestRecoveryHooks(harmony);
            HarmonyMethod clone = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcPersonalCloneTranspiler");
            harmony.Patch(AccessTools.Method(typeof(Chest), "Spawn"), transpiler: clone);
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpawnItem"), transpiler: clone);
            HarmonyMethod site = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcPersonalRewardSiteTranspiler");
            harmony.Patch(AccessTools.Method(typeof(Chest), "SpewContentsOntoGround"), transpiler: site);
            MethodInfo ratMove = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ThievingRatGrabby), "HandleGrabby"));
            harmony.Patch(ratMove, transpiler: site);
            Need(Harmony.GetPatchInfo(ratMove).Transpilers.Any(patch => patch.PatchMethod.Name == "NpcPersonalRewardSiteTranspiler"),
                "rat-real-shared-transpiler-installed");
            Need(Harmony.GetPatchInfo(AccessTools.Method(typeof(Chest), "DetermineContents")).Prefixes.Count > 0,
                "chest-product-hooks-installed");
        }

        public static int Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            string selected = args.Length == 0 ? "all" : args[0];
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Harmony harmony = new Harmony("etgm.winchester.chest.independent");
            Run("hooks", delegate { plugin.InstallFixtureHooks(harmony); });
            if (errors == 0 && failures == 0)
            {
                if (selected == "all" || selected == "cold") Run("cold", plugin.CaseCold);
                if (selected == "all" || selected == "contents") Run("contents", plugin.CaseContents);
                if (selected == "all" || selected == "claimed") Run("claimed", plugin.CaseClaimed);
                if (selected == "all" || selected == "presentation")
                {
                    Run("presentation", plugin.CasePresentation);
                    Run("presentation-checkpoint", plugin.CasePresentationCheckpoint);
                    Run("presentation-synthetic-prefix", plugin.CasePresentationPrefix);
                }
                if (selected == "all" || selected == "variants") Run("variants", plugin.CaseVariants);
                if (selected == "all" || selected == "terminal") Run("terminal", plugin.CaseTerminal);
                if (selected == "all" || selected == "rat")
                {
                    Run("rat", plugin.CaseRat);
                    Run("rat-flags", plugin.CaseRatFlagCombinations);
                    Run("rat-unrelated", plugin.CaseRatUnrelated);
                }
            }
            harmony.UnpatchSelf();
            Console.WriteLine("WINCHESTER-CHEST cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + errors);
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
