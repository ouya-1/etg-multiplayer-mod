"""Known-baseline red probes for issue #442, not product acceptance tests.

These text checks locate audited omissions only. Names are not a required fix:
alternate implementations can false-fail, and matching text cannot prove a path.
No game assemblies, decompiled methods or asset files are loaded or executed.
"""

import re
import sys
import unittest
from pathlib import Path


class BelloShopStaticTests(unittest.TestCase):
    maxDiff = 300

    @classmethod
    def setUpClass(cls):
        root = Path(__file__).resolve().parent.parent
        cls.sources = {}
        for name in (
            "Mod", "Weapons", "NpcInteraction", "Environment", "Projectiles",
            "HostCheckpointState", "HostContinuation",
        ):
            text = (root / "src" / f"EtgMultiplayer{name}.cs").read_text(
                encoding="utf-8-sig"
            )
            cls.sources[name] = re.sub(r"/\*.*?\*/|//[^\r\n]*", "", text, flags=re.S)

    @classmethod
    def member(cls, file, name, parameters=None):
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name)
            + r"\([^)]*\).*?^        \}",
            cls.sources[file],
        )
        if parameters is not None:
            matches = [text for text in matches if parameters in text.split("\n", 1)[0]]
        if len(matches) != 1:
            raise ValueError(f"Expected one product member: {file}/{name}, found {len(matches)}")
        return matches[0]

    def test_control_remote_body_has_no_native_player_logic(self):
        ghost = self.member("Mod", "MakeGhost")
        self.assertIn("go.GetComponentsInChildren<MonoBehaviour>(true)", ghost)
        self.assertIn("if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;", ghost)
        self.assertIn("UnityEngine.Object.Destroy(mb);", ghost)

    def test_control_weapon_firing_is_not_the_shop_player_fact(self):
        state = self.member("Weapons", "GunStateFlags", "bool secondary")
        self.assertIn("if (gun.IsFiring) flags |= 1;", state)
        footer = self.member("Weapons", "WriteWeaponFooter")
        self.assertIn("state = GunStateFlags(gun, player);", footer)
        self.assertIn("secondaryState = GunStateFlags(secondary, player, true);", footer)
        self.assertNotIn("player.IsFiring", state)

    def test_control_npc_service_is_local_and_static_shop_restore_exists(self):
        admission = self.member("NpcInteraction", "NpcInteractionPrefix")
        self.assertIn("plugin.CanUseLocalNpc(__0)", admission)
        checkpoint = self.sources["HostCheckpointState"]
        self.assertIn("context.shop = BaseShopController.GetStaticShopDataForMidGameSave();", checkpoint)
        self.assertIn("writer.Write(context.shop.EmptyFutureShops);", checkpoint)
        self.assertIn(
            "BaseShopController.LoadFromMidGameSave(context.shop);",
            self.sources["HostContinuation"],
        )

    def test_gap_audited_sender_does_not_capture_player_firing(self):
        sender = self.member("Mod", "TickSend") + self.member("Weapons", "WriteWeaponFooter")
        self.assertIsNotNone(
            re.search(r"\b(?:pc|player)\.IsFiring\b", sender),
            "Audited pose/weapon senders never capture the PlayerController fact Bello reads",
        )

    def test_gap_audited_live_npc_lanes_have_no_bello_reaction_consumer(self):
        live_npc = self.sources["Environment"] + self.sources["NpcInteraction"]
        self.assertIsNotNone(
            re.search(r"\bBaseShopController\b|betrayalWarning", live_npc),
            "Audited live environment/NPC lanes have no ordinary Bello reaction binding",
        )

    def test_gap_audited_bank_filter_does_not_admit_talkdoer_shopkeep(self):
        handler = self.member("Projectiles", "HandleTrapBankProjectile")
        admission = handler.split("if (IsClient)", 1)[0]
        self.assertIsNotNone(
            re.search(r"\bTalkDoerLite\b|\bBaseShopController\b", admission),
            "The no-AIActor Bello bank reaches a filter that admits only turret controllers",
        )


if __name__ == "__main__":
    program = unittest.main(exit=False, verbosity=2)
    result = program.result
    print(
        f"BELLO_SHOP_STATIC checks={result.testsRun} failures={len(result.failures)} "
        f"errors={len(result.errors)} native=false"
    )
    sys.exit(0 if result.wasSuccessful() else 1)
