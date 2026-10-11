import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import (RECOVERY_JOURNAL_INCOME_FILES, RECOVERY_JOURNAL_INCOME_SHAPES,
                    recovery_commit_shapes, recovery_journal_income_state)

CURRENT = "snapshot_applied_income_cut_native_acceptance_open"
JOURNAL = "EtgMultiplayerRecoveryJournal.cs"
STATE = "EtgMultiplayerRecoveryState.cs"


def sources(directory=PROJECT / "src"):
    return {name: (directory / name).read_text(encoding="utf-8-sig")
            for name in RECOVERY_JOURNAL_INCOME_FILES if (directory / name).is_file()}


class RecoveryJournalIncomeTests(unittest.TestCase):
    def test_current_and_crlf_are_source_only(self):
        for data in (sources(), {name: text.replace("\n", "\r\n") for name, text in sources().items()}):
            result = recovery_journal_income_state(data)
            self.assertEqual(result["state"], CURRENT)
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_actual_frozen_v45_counterexample(self):
        data = sources(PROJECT / "local/sync-implementation-20261009-084000/recovery-journal-before-src-20261010-202755-676")
        self.assertEqual(recovery_journal_income_state(data)["state"], "original_snapshot_balance_ahead_of_income_cut")

    def test_accepted_pre_transaction_shape_remains_source_only(self):
        data = sources(PROJECT / "local/sync-implementation-20261009-084000/shrine-identity-review-20261011-082743-166/full-source")
        result = recovery_journal_income_state(data)
        self.assertEqual(result["state"], CURRENT)
        self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_every_transaction_marker_is_owned(self):
        for name, start, end, markers in recovery_commit_shapes(sources()).values():
            for marker in markers:
                with self.subTest(method=start, marker=marker):
                    data = sources()
                    block = data[name].partition(start)[2].partition(end)[0]
                    data[name] = data[name].replace(block, block.replace(marker, "/* removed */")) + "\n" + marker
                    self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_staged_income_must_adopt_before_reconcile(self):
        data = sources()
        name = "EtgMultiplayerRecoveryCommit.cs"
        marker = "ReconcileIncomeJournal(restore.walletAfter);"
        data[name] = data[name].replace(marker, "").replace(
            "restore.walletAfter.AdoptBaseline(", marker + "\nrestore.walletAfter.AdoptBaseline(")
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_nonce_contract_cannot_downgrade_by_removing_sender(self):
        data = sources()
        name = "EtgMultiplayerReconnect.cs"
        data[name] = data[name].replace("private void SendClientRecoveryHandshake(",
                                       "private void RemovedRecoverySender(").replace(
            "SendClientRecoveryHandshake();",
            "SendTo(BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId), manualPeer);")
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_current_protocol_cannot_downgrade_to_inline_handshake(self):
        data = sources()
        name = "EtgMultiplayerReconnect.cs"
        data["EtgMultiplayerProtocol.cs"] = (PROJECT / "src/EtgMultiplayerProtocol.cs").read_text(
            encoding="utf-8-sig")
        data[name] = data[name].replace("private void SendClientRecoveryHandshake(",
                                       "private void RemovedRecoverySender(").replace(
            "SendClientRecoveryHandshake();",
            "SendTo(BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId), manualPeer);")
        data[name] = data[name].replace("RecoveryHandshakeNonceOffset", "RemovedNonceOffset")
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_physical_and_identity_connections_each_require_own_guard(self):
        name = "EtgMultiplayerReconnect.cs"
        start, end = "private bool ClientRecoveryHandshakeCurrent(", "private void SendClientRecoveryHandshake("
        marker = "&& current != null && current.handle.Equals(pending.connection) && current.assignedSlot == 0"
        for occurrence in (0, 1):
            with self.subTest(occurrence=occurrence):
                data = sources()
                block = data[name].partition(start)[2].partition(end)[0]
                self.assertEqual(block.count(marker), 2)
                offset = block.index(marker) if occurrence == 0 else block.rindex(marker)
                changed = block[:offset] + "/* missing connection guard */" + block[offset + len(marker):]
                data[name] = data[name].replace(block, changed)
                self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_nonce_copy_must_precede_send(self):
        data = sources()
        name = "EtgMultiplayerReconnect.cs"
        marker = "Array.Copy(clientRecoveryHandshake.nonce.ToByteArray(), 0, packet, RecoveryHandshakeNonceOffset, 16);"
        data[name] = data[name].replace(marker, "").replace(
            "SendTo(packet, manualPeer);", "SendTo(packet, manualPeer);\n            " + marker)
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_every_capture_marker_is_owned(self):
        for marker in RECOVERY_JOURNAL_INCOME_SHAPES:
            with self.subTest(marker=marker):
                data = sources()
                data[JOURNAL] = data[JOURNAL].replace(marker, "/* removed */") + "\n" + marker
                self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_unknown_client_and_host_formats_rejected(self):
        for old, new in (("ClientJournalFormat = 11;", "ClientJournalFormat = 10;"),
                         ("ClientJournalFormat = 11;", "ClientJournalFormat = 12;"),
                         ("RecoveryFormat = 10;", "RecoveryFormat = 11;")):
            data = sources()
            data[STATE] = data[STATE].replace(old, new)
            self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_post_capture_income_sample_rejected(self):
        data = sources()
        marker = "ulong commit = wallet.InMemoryAppliedCommit;"
        data[JOURNAL] = data[JOURNAL].replace(marker, "").replace(
            "journal.incomeCommit = commit;", marker + "\n            journal.incomeCommit = commit;")
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_income_file_durability_rule_remains_required(self):
        data = sources()
        data["EtgMultiplayerCurrency.cs"] = data["EtgMultiplayerCurrency.cs"].replace(
            "wallet.AdoptPendingBaseline(", "wallet.AdoptBaseline(")
        self.assertNotEqual(recovery_journal_income_state(data)["state"], CURRENT)

    def test_empty_and_marker_bags_cannot_promote(self):
        for data in ({}, {JOURNAL: "\n".join(RECOVERY_JOURNAL_INCOME_SHAPES)}):
            self.assertEqual(recovery_journal_income_state(data)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
