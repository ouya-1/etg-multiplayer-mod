#requires -Version 7.0
param([ValidateSet(1)][int]$MaxParallel = 1)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ui = Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
$corePath = Join-Path $ui 'EtgMultiplayerTeamEquipmentSynergyCore.cs'
$layoutPath = Join-Path $ui 'EtgMultiplayerDropInfoLayout.cs'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$harness = @'
using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class TeamEquipmentSynergyTests
    {
        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        }

        private static TeamEquipmentMember MakeMember(int slot, string name, bool isLocal, int[] items, int[] undroppable = null, bool lichEye = false, bool everHadMap = false)
        {
            TeamEquipmentMember m = new TeamEquipmentMember
            {
                Slot = slot,
                DisplayName = name,
                IsLocal = isLocal,
                HasSynergyCompletionItem = lichEye,
                EverHadMap = everHadMap
            };
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    if (m.ItemIdSet.Add(items[i])) m.ItemIds.Add(items[i]);
                }
            }
            if (undroppable != null)
            {
                for (int i = 0; i < undroppable.Length; i++)
                    m.UndroppableIds.Add(undroppable[i]);
            }
            return m;
        }

        public static void Main()
        {
            // 1. ParseEquipmentIds: dedup, trim, skip invalid/non-positive
            List<int> parsed = new List<int>();
            HashSet<int> parsedSet = new HashSet<int>();
            TeamEquipmentSynergyCore.ParseEquipmentIds(" 12, 45,12, -1, 0, abc, 101 , 45 ", parsed, parsedSet);
            Assert(parsed.Count == 3 && parsed[0] == 12 && parsed[1] == 45 && parsed[2] == 101, "ParseEquipmentIds dedup & order");
            Assert(parsedSet.Count == 3 && parsedSet.Contains(101), "ParseEquipmentIds set");

            // 2. Standard 2-item swap synergy (both droppable -> Either, symmetric linked highlights)
            TeamEquipmentSynergyRule rule2 = new TeamEquipmentSynergyRule
            {
                SynergyIndex = 10,
                Name = "Ice & Fire",
                MandatoryGunIds = new[] { 100 },
                MandatoryItemIds = new[] { 200 },
                NumberObjectsRequired = 2
            };
            TeamEquipmentMember p0 = MakeMember(0, "Host", true, new[] { 100 });
            TeamEquipmentMember p1 = MakeMember(1, "MateA", false, new[] { 200 });
            TeamEquipmentPartyAnalysis party2 = TeamEquipmentSynergyCore.Analyze(new[] { p0, p1 }, new[] { rule2 }, 137);
            Assert(party2.TotalActionableSynergyPairs == 1, "2-item swap counts as 1 distinct actionable pair");

            TeamEquipmentItemAnalysis a0 = party2.Find(0, 100);
            Assert(a0 != null && a0.HasActionableExchange && a0.ExchangeMatches.Count == 1, "Host gun finds teammate match");
            Assert(a0.ExchangeMatches[0].PartnerSlot == 1 && a0.ExchangeMatches[0].Direction == TeamEquipmentExchangeDirection.Either, "Both droppable => Either");
            Assert(a0.ExchangeMatches[0].PartnerItemIds.Count == 1 && a0.ExchangeMatches[0].PartnerItemIds[0] == 200, "Paired partner item is 200");

            HashSet<long> links = new HashSet<long>();
            party2.CollectLinkedHighlights(0, 100, links);
            Assert(links.Count == 1 && links.Contains(TeamEquipmentSynergyCore.MakeItemKey(1, 200)), "Linked highlight points to teammate item 200");
            party2.CollectLinkedHighlights(1, 200, links);
            Assert(links.Count == 1 && links.Contains(TeamEquipmentSynergyCore.MakeItemKey(0, 100)), "Linked highlight symmetric back to host gun 100");

            // 3. Undroppable direction handling
            TeamEquipmentMember p0Locked = MakeMember(0, "Host", true, new[] { 100 }, new[] { 100 });
            TeamEquipmentMember p1Drop = MakeMember(1, "MateA", false, new[] { 200 });
            TeamEquipmentPartyAnalysis partyOneLock = TeamEquipmentSynergyCore.Analyze(new[] { p0Locked, p1Drop }, new[] { rule2 }, 137);
            Assert(partyOneLock.TotalActionableSynergyPairs == 1, "One undroppable still actionable via partner drop");
            Assert(partyOneLock.Find(0, 100).ExchangeMatches[0].Direction == TeamEquipmentExchangeDirection.ReceiveFromPartner, "Locked owner => ReceiveFromPartner");
            Assert(partyOneLock.Find(1, 200).ExchangeMatches[0].Direction == TeamEquipmentExchangeDirection.GiveToPartner, "Droppable partner => GiveToPartner");

            TeamEquipmentMember p1Locked = MakeMember(1, "MateA", false, new[] { 200 }, new[] { 200 });
            TeamEquipmentPartyAnalysis partyBothLock = TeamEquipmentSynergyCore.Analyze(new[] { p0Locked, p1Locked }, new[] { rule2 }, 137);
            Assert(partyBothLock.TotalActionableSynergyPairs == 0, "Both undroppable => 0 actionable pairs");
            Assert(!partyBothLock.Find(0, 100).HasActionableExchange && partyBothLock.Find(0, 100).ExchangeMatches[0].Direction == TeamEquipmentExchangeDirection.Blocked, "Both undroppable => Blocked");

            // 4. Already-active synergy is not suggested as swap
            TeamEquipmentMember p0Complete = MakeMember(0, "Host", true, new[] { 100, 200 });
            TeamEquipmentMember p1Extra = MakeMember(1, "MateA", false, new[] { 200 });
            TeamEquipmentPartyAnalysis partyActive = TeamEquipmentSynergyCore.Analyze(new[] { p0Complete, p1Extra }, new[] { rule2 }, 137);
            Assert(partyActive.Find(0, 100).ActiveMatches.Count == 1 && partyActive.Find(0, 100).ExchangeMatches.Count == 0, "Active synergy stays in ActiveMatches only");
            Assert(partyActive.Find(1, 200) == null || partyActive.Find(1, 200).ExchangeMatches.Count == 0, "Partner does not suggest giving duplicate to already-complete host");

            // 5. Lich's Eye Bullets anti-noise
            TeamEquipmentMember p0GunOnly = MakeMember(0, "Host", true, new[] { 100 });
            TeamEquipmentMember p1Gunslinger = MakeMember(1, "Gunslinger", false, new[] { 999 }, null, true);
            TeamEquipmentPartyAnalysis partyLich = TeamEquipmentSynergyCore.Analyze(new[] { p0GunOnly, p1Gunslinger }, new[] { rule2 }, 137);
            Assert(partyLich.TotalActionableSynergyPairs == 0, "Gunslinger without paired item must not trigger false swap noise");

            TeamEquipmentMember p0Gunslinger = MakeMember(0, "HostGS", true, new[] { 100 }, null, true);
            TeamEquipmentPartyAnalysis partySelfLich = TeamEquipmentSynergyCore.Analyze(new[] { p0Gunslinger, p1Drop }, new[] { rule2 }, 137);
            Assert(partySelfLich.Find(0, 100).ActiveMatches.Count == 1, "Local Gunslinger sees own gun synergy as Active");

            // 6. 3-object synergy and RequiresAtLeastOneGunAndOneItem
            TeamEquipmentSynergyRule rule3 = new TeamEquipmentSynergyRule
            {
                SynergyIndex = 20,
                Name = "Triad",
                OptionalGunIds = new[] { 301, 302 },
                OptionalItemIds = new[] { 401, 402 },
                NumberObjectsRequired = 3,
                RequiresAtLeastOneGunAndOneItem = true
            };
            TeamEquipmentMember t0 = MakeMember(0, "Host", true, new[] { 301 });
            TeamEquipmentMember t1TwoGuns = MakeMember(1, "Mate", false, new[] { 302 });
            TeamEquipmentPartyAnalysis party3Fail = TeamEquipmentSynergyCore.Analyze(new[] { t0, t1TwoGuns }, new[] { rule3 }, 137);
            Assert(party3Fail.TotalActionableSynergyPairs == 0, "Only 2 guns across 2 players cannot satisfy 3-object gun+item rule");

            TeamEquipmentMember t1TwoItems = MakeMember(1, "Mate", false, new[] { 401, 402 });
            TeamEquipmentPartyAnalysis party3Ok = TeamEquipmentSynergyCore.Analyze(new[] { t0, t1TwoItems }, new[] { rule3 }, 137);
            Assert(party3Ok.TotalActionableSynergyPairs == 1, "1 gun + 2 items across two players satisfies 3-object gun+item rule");
            Assert(party3Ok.Find(0, 301).ExchangeMatches[0].PartnerItemIds.Count == 2, "Lists both partner items involved in 3-object synergy");

            // 7. EverHadMap support for local player
            TeamEquipmentSynergyRule ruleMap = new TeamEquipmentSynergyRule
            {
                SynergyIndex = 30,
                Name = "Cartographer",
                MandatoryGunIds = new[] { 500 },
                MandatoryItemIds = new[] { 137 },
                NumberObjectsRequired = 2
            };
            TeamEquipmentMember m0Map = MakeMember(0, "Host", true, new[] { 500 }, null, false, true);
            TeamEquipmentPartyAnalysis partyMap = TeamEquipmentSynergyCore.Analyze(new[] { m0Map, p1 }, new[] { ruleMap }, 137);
            Assert(partyMap.Find(0, 500).ActiveMatches.Count == 1, "EverHadMap satisfies Map synergy for local player");

            // 8. Pure UI geometry bounds
            float bx, by, bw, bh;
            TeamEquipmentSynergyCore.ComputeTopButtonBounds(1920f, 1080f, 1.5f, 220f, out bx, out by, out bw, out bh);
            Assert(Math.Abs((bx + bw * 0.5f) - 960f) < 1f, "Top button centered");
            Assert(by + bh <= 1080f * 0.12f, "Top button stays inside top 12% safe band outside native teleport zone");

            float px, py, pw, ph;
            TeamEquipmentSynergyCore.ComputeOverlayPanelBounds(1920f, 1080f, 1.5f, by + bh, out px, out py, out pw, out ph);
            Assert(py >= by + bh && py + ph < 1080f, "Overlay panel sits below top button and inside screen");

            float tx, ty;
            TeamEquipmentSynergyCore.ComputeFloatingTooltipBounds(1850f, 950f, 40f, 40f, 360f, 260f, 1920f, 1080f, 12f, 10f, out tx, out ty);
            Assert(tx + 360f <= 1850f, "Tooltip flips left near right edge");
            Assert(ty >= 12f && ty + 260f <= 1080f - 12f, "Tooltip clamps vertically inside screen");

            // 9. DropInfoVisualParser backward compatibility with teammateBadge
            DropInfoVisualModel model = DropInfoVisualParser.Parse("品质 A", "类型 被动", "售价 15",
                "协同 TestSyn (OtherItem)", "简介 效果说明", "", "", new DropInfoVisualLabels());
            Assert(model.synergies.Count == 1 && !model.synergies[0].IsTeammateExchange, "Existing DropInfoVisualParser untouched");
            model.synergies[0].teammateBadge = "可交换";
            Assert(model.synergies[0].IsTeammateExchange, "teammateBadge activates IsTeammateExchange");

            // 10. Ground pickup teammate synergy detection (FindGroundPickupSynergies)
            TeamEquipmentSynergyRule groundRule = new TeamEquipmentSynergyRule
            {
                SynergyIndex = 40,
                Name = "GroundPair",
                MandatoryGunIds = new[] { 601 },
                MandatoryItemIds = new[] { 602 },
                NumberObjectsRequired = 2
            };
            TeamEquipmentMember gLocal = MakeMember(0, "Host", true, new[] { 602 });
            TeamEquipmentMember gMateMatch = MakeMember(1, "Alice", false, new[] { 602 });
            TeamEquipmentMember gMateDup = MakeMember(2, "Bob", false, new[] { 601, 602 });
            TeamEquipmentMember gMateLich = MakeMember(3, "Gunslinger", false, new[] { 999 }, null, true);
            List<TeamEquipmentExchangeMatch> groundMatches = TeamEquipmentSynergyCore.FindGroundPickupSynergies(
                601,
                new[] { gLocal, gMateMatch, gMateDup, gMateLich },
                new[] { groundRule },
                137);
            Assert(groundMatches.Count == 1, "Only remote teammate holding 602 (without 601 or Lich-only) matches ground gun 601");
            Assert(groundMatches[0].PartnerSlot == 1 && groundMatches[0].PartnerName == "Alice", "Matched teammate is Alice");
            Assert(groundMatches[0].PartnerItemIds.Count == 1 && groundMatches[0].PartnerItemIds[0] == 602, "Matched partner item is 602");
            Assert(groundMatches[0].Direction == TeamEquipmentExchangeDirection.GiveToPartner, "Ground pickup direction is GiveToPartner");

            // Ground pickup should not trigger if teammate already satisfies optional pool on their own
            TeamEquipmentSynergyRule groundOptRule = new TeamEquipmentSynergyRule
            {
                SynergyIndex = 41,
                Name = "OptPool",
                OptionalItemIds = new[] { 701, 702, 703 },
                NumberObjectsRequired = 2
            };
            TeamEquipmentMember gMateAlready = MakeMember(1, "Alice", false, new[] { 701, 702 });
            TeamEquipmentMember gMateOne = MakeMember(2, "Bob", false, new[] { 701 });
            List<TeamEquipmentExchangeMatch> optMatches = TeamEquipmentSynergyCore.FindGroundPickupSynergies(
                703,
                new[] { gLocal, gMateAlready, gMateOne },
                new[] { groundOptRule },
                137);
            Assert(optMatches.Count == 1 && optMatches[0].PartnerSlot == 2, "Skips teammate who already completed optional synergy");

            // 11. Ground pickup 3-object gun+item synergy
            TeamEquipmentMember gMateOneItem = MakeMember(1, "MateOne", false, new[] { 401 });
            TeamEquipmentMember gMateTwoItems = MakeMember(2, "MateTwo", false, new[] { 401, 402 });
            List<TeamEquipmentExchangeMatch> gMatches3 = TeamEquipmentSynergyCore.FindGroundPickupSynergies(
                301, new[] { gLocal, gMateOneItem, gMateTwoItems }, new[] { rule3 }, 137);
            Assert(gMatches3.Count == 1 && gMatches3[0].PartnerSlot == 2 && gMatches3[0].PartnerItemIds.Count == 2,
                "Ground 3-object gun+item synergy matches only teammate with both paired items");

            Console.WriteLine("TEAM-EQUIPMENT-SYNERGY-TESTS-PASS");
        }
    }
}
'@

$tmpDir = Join-Path ([IO.Path]::GetTempPath()) ("etgm-team-equip-test-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
try {
    $harnessPath = Join-Path $tmpDir 'TeamEquipmentSynergyTests.cs'
    $exePath = Join-Path $tmpDir 'TeamEquipmentSynergyTests.exe'
    [IO.File]::WriteAllText($harnessPath, $harness, [Text.UTF8Encoding]::new($false))
    & $csc /nologo /target:exe /out:$exePath $corePath $layoutPath $harnessPath
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit $LASTEXITCODE" }
    & $exePath
    if ($LASTEXITCODE -ne 0) { throw "test exe failed with exit $LASTEXITCODE" }
} finally {
    if (Test-Path -LiteralPath $tmpDir) { Remove-Item -Recurse -Force -LiteralPath $tmpDir }
}
