import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import FLOOR_READINESS_SHAPES, floor_readiness_state


class FloorReadinessReviewTests(unittest.TestCase):
    def setUp(self):
        self.floors = (PROJECT / "src/EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig")
        self.mod = (PROJECT / "src/EtgMultiplayerMod.cs").read_text(encoding="utf-8-sig")

    def test_actual_current_and_prior_barrier(self):
        for newline in ("\n", "\r\n"):
            floors = self.floors.replace("\n", newline)
            mod = self.mod.replace("\n", newline)
            result = floor_readiness_state(floors, mod)
            self.assertEqual(result["state"], "shared_client_readiness_gate_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        old = self.floors.replace(FLOOR_READINESS_SHAPES[1], FLOOR_READINESS_SHAPES[1].replace(
            "&& ExplicitFloorRecoveryReady()",
            "&& NativeFloorReady(currentFloorDescriptor) && lastFollowedFloor == 1"))
        self.assertEqual(floor_readiness_state(old, self.mod)["state"],
                         "original_client_begin_bypasses_full_readiness")

    def test_each_gate_shape_required_in_its_method(self):
        for index, marker in enumerate(FLOOR_READINESS_SHAPES):
            with self.subTest(index=index):
                floors, mod = self.floors, self.mod
                if index == 3:
                    mod = mod.replace(marker, "") + "\n" + marker
                else:
                    floors = floors.replace(marker, "") + "\n" + marker
                self.assertEqual(floor_readiness_state(floors, mod)["state"], "unrecognized")

    def test_namespace_waiter_native_layout_and_recovery_mutations(self):
        for token in ("floor.epoch == sessionEpoch", "floor.generation == myFloor",
                      "lastFollowedFloor == floor.generation", "clientLoadingFloor == null",
                      "NativeFloorReady(floor)", "LocalLayoutHash() != 0u",
                      "!clientHostResumeRequired", "!clientRecoveryRequired",
                      "lobbyGameplayBeginSeen", "!lobbyGameplayBegun"):
            with self.subTest(token=token):
                self.assertEqual(floor_readiness_state(
                    self.floors.replace(token, "true"), self.mod)["state"], "unrecognized")
        for token in ("!pendingStartSeen", "followLoadTimer < 0f",
                      "&& ExplicitFloorRecoveryReady();"):
            with self.subTest(token=token):
                self.assertEqual(floor_readiness_state(
                    self.floors, self.mod.replace(token, ""))["state"], "unrecognized")

    def test_markers_without_owners_cannot_promote(self):
        self.assertEqual(floor_readiness_state("\n".join(FLOOR_READINESS_SHAPES),
                                              FLOOR_READINESS_SHAPES[3])["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
