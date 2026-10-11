import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import (RECOVERY_INVENTORY_FAILURE_FILES, RECOVERY_INVENTORY_FAILURE_SHAPES,
                    recovery_inventory_failure_shapes, recovery_inventory_failure_state)

CURRENT = "partial_inventory_refused_actor_quarantined_native_acceptance_open"
STATE = "EtgMultiplayerRecoveryState.cs"


def sources(directory=PROJECT / "src"):
    return {name: (directory / name).read_text(encoding="utf-8-sig")
            for name in RECOVERY_INVENTORY_FAILURE_FILES if (directory / name).is_file()}


class RecoveryInventoryFailureTests(unittest.TestCase):
    def test_current_and_crlf_are_source_only(self):
        for data in (sources(), {name: text.replace("\n", "\r\n") for name, text in sources().items()}):
            result = recovery_inventory_failure_state(data)
            self.assertEqual(result["state"], CURRENT)
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_actual_frozen_before_partial_return(self):
        data = sources(PROJECT / "local/sync-implementation-20261009-084000/recovery-equipment-before-src-20261010-211634-598")
        self.assertEqual(recovery_inventory_failure_state(data)["state"], "original_partial_inventory_can_commit")

    def test_accepted_pre_transaction_shape_remains_source_only(self):
        data = sources(PROJECT / "local/sync-implementation-20261009-084000/shrine-identity-review-20261011-082743-166/full-source")
        result = recovery_inventory_failure_state(data)
        self.assertEqual(result["state"], CURRENT)
        self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_every_marker_owned_by_actual_method(self):
        for key, (name, start, end, markers) in recovery_inventory_failure_shapes(sources()).items():
            for marker in markers:
                with self.subTest(method=key, marker=marker):
                    data = sources()
                    block = data[name].partition(start)[2]
                    if end:
                        block = block.partition(end)[0]
                    data[name] = data[name].replace(block, block.replace(marker, "/* removed */")) + "\n" + marker
                    self.assertNotEqual(recovery_inventory_failure_state(data)["state"], CURRENT)

    def test_native_reservation_must_precede_creation(self):
        data = sources()
        marker = "recoveryInventoryQuarantine.Add(player);"
        data[STATE] = data[STATE].replace(marker, "").replace("player.inventory.DestroyAllGuns();", marker + "\nplayer.inventory.DestroyAllGuns();")
        self.assertNotEqual(recovery_inventory_failure_state(data)["state"], CURRENT)

    def test_callers_must_not_publish_before_restore(self):
        for key in ("preload", "client_tick", "host", "host_tick"):
            name, start, end, markers = recovery_inventory_failure_shapes(sources())[key]
            data = sources()
            block = data[name].partition(start)[2]
            if end:
                block = block.partition(end)[0]
            changed = block.replace(markers[1], "").replace(markers[0], markers[1] + "\n" + markers[0])
            data[name] = data[name].replace(block, changed)
            self.assertNotEqual(recovery_inventory_failure_state(data)["state"], CURRENT)

    def test_transaction_must_reserve_then_run_native_then_publish(self):
        for first, second in (
            ("clientJournalRestores.Add(player, restore);",
             "if (!clientRecoveryInventoryPrepared) ApplyRecoveryInventory(player, restore.snapshot.inventory);"),
            ("player.WarpToPoint(restore.snapshot.position, false, true);",
             "InstallLocalNpcTrades(restore.trades);"),
        ):
            data = sources()
            name = "EtgMultiplayerRecoveryCommit.cs"
            data[name] = data[name].replace(second, "").replace(first, second + "\n" + first)
            self.assertNotEqual(recovery_inventory_failure_state(data)["state"], CURRENT)

    def test_fallback_inventory_cannot_promote(self):
        data = sources()
        data[STATE] = data[STATE].replace("completed = true;", "RestoreFallbackGun(player);\ncompleted = true;")
        self.assertNotEqual(recovery_inventory_failure_state(data)["state"], CURRENT)

    def test_empty_or_marker_bags_unrecognized(self):
        for data in ({}, {STATE: "\n".join(marker for row in RECOVERY_INVENTORY_FAILURE_SHAPES.values() for marker in row[3])}):
            self.assertEqual(recovery_inventory_failure_state(data)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
