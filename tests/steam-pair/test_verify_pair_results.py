"""Synthetic report validation tests, not live Steam evidence."""
import copy
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "native" / "steamnet_bridge" / "tools"))
from verify_pair_results import RUNTIME_HASH, verify
from prepare_pair_jobs import prepare

HASHES = {"SteamPairHost.exe": "a" * 64, "etgm_steamnet_bridge.dll": "b" * 64,
          "steam_api64.dll": RUNTIME_HASH}


def drain(finished_at, polls):
    return {"ownEvidence": True, "evidenceAt": finished_at, "validSamples": 2, "freshSamples": 1,
            "pollsAtStart": polls, "pollsAtEnd": polls + 1, "statsFailures": 0,
            "peerGone": False, "peerGoneAt": 0, "lastPending": 0, "lastUnacked": 0,
            "completedAt": finished_at - 1.5, "endedAt": finished_at + 0.1}


def bulk_record(host, index, enabled=True):
    """Synthetic bulk phase: the sender reports its ledger invariants plus the receipt it read back,
    the receiver reports what it measured and the close that proves its receipt was read."""
    if not enabled:
        return {"enabled": False, "datagrams": 0, "datagramBytes": 1024,
                "startedAt": 12.9 + index, "endedAt": 12.95 + index}
    receipt = {"cycle": index + 1, "bytes": 49152, "checksum": "0f1e2d3c4b5a6978", "receivedAt": 13.35 + index}
    common = {"enabled": True, "datagrams": 48, "datagramBytes": 1024, "checksum": "0f1e2d3c4b5a6978",
              "startedAt": 12.9 + index, "endedAt": 13.4 + index}
    if host:
        common.update({"transferId": 100 + index + 1, "bytes": 49152, "completed": True, "appliedAccepted": True,
                       "acceptedDatagrams": 48, "wouldBlocks": 0, "superseded": 0, "refusedByCredit": 0,
                       "refusedByWindow": 0, "refusedByPeerCap": 0, "malformedOpens": 0, "suspensions": 0,
                       "expiredRetires": 0, "abandoned": 0, "staleApplied": 0, "trackerActiveAfter": 0,
                       "trackerSnapshotBytesAfter": 0, "trackerRemainingBytesAfter": 0,
                       "bulkPendingBytesAfter": 0, "bulkPendingPeakBytes": 4096, "bulkWindowViolations": 0,
                       "bulkTransferRejects": 0, "bulkTransfersStarted": 1, "bulkTransfersDone": 1,
                       "peerPendingBytesAfter": 0, "peerPendingPeakBytes": 49152,
                       "peerPendingIndexViolations": 0, "peerPendingReleases": 1, "remoteReceipt": receipt})
    else:
        common.update({"expectedBytes": 49152, "receivedBytes": 49152, "packets": 48,
                       "otherLanePackets": 0, "landed": True, "receiptSent": True,
                       "receiptSentAt": 13.3 + index, "peerClosedAfterReceipt": True, "peerGoneAt": 13.35 + index})
    return common


def cycle_record(index, token, host=True, bulk=True):
    """One reconnect cycle: its own connection, workload, drain evidence and cleanup proof."""
    return {
        "cycle": index + 1, "generation": index + 1, "startedAt": 1.0 + index, "connectionToken": token,
        "sent": [8, 8, 8, 384], "received": [8, 8, 8, 384], "remoteApplied": [8, 8, 8, 384],
        "maxOutstandingPerLane": 16, "rejectedConnections": 0,
        "retiredReceiptProbes": 0 if index == 0 else 1,
        "retiredReceiptsRejected": 0 if index == 0 else 1,
        "retiredReceiptRemoteAppliedAtProbe": -1 if index == 0 else 0,
        "completedAt": 11.0 + index, "queryEvidence": {"PeerStatsPolls": 4 + index},
        "finishDrain": drain(12.5 + index, 4 + index),
        "bulk": bulk_record(host, index, bulk),
        "connectionsAfterClose": 0, "listenerClosed": True, "eventsQueuedAfterClose": 0,
        "resourcesAfterCycle": {"liveConnections": 0, "livePollGroups": 0, "liveListenSockets": 0,
            "liveBuffers": 0, "doubleFreeDetected": 0, "foreignFreeCallbacks": 0, "messagesReceived": 500,
            "messagesReleasedAfterReceive": 500, "messagesAllocated": 501, "messagesHandedToRuntime": 500,
            "messagesReleasedByBridge": 1},
        "endedAt": 13.6 + index,
    }


def endpoint(host, cycles=1, bulk=True):
    role = "host" if host else "join"
    local, remote = ("76561198000000001", "76561198000000002")
    if not host:
        local, remote = remote, local
    records = [cycle_record(index, index + 1, host, bulk) for index in range(cycles)]
    last = records[len(records) - 1]
    return {
        "schema": 1, "status": "PASS", "exitCode": 0, "live": True, "cleanupOk": True,
        "role": role, "runId": "synthetic", "productVerified": False, "sessionId": 1,
        "connectionToken": last["connectionToken"], "maxOutstandingPerLane": 16, "network": "synthetic-only",
        "sent": last["sent"], "received": last["received"], "remoteApplied": last["remoteApplied"],
        "cycles": records, "cyclesRequested": cycles,
        "connectionTokens": [record["connectionToken"] for record in records],
        "runtimeSteamId": local, "runtimeAppId": 480,
        "identity": {"schema": 1, "appId": 480, "abi": 4, "wireRevision": 80, "bridgeBuild": 2026092801,
                     "virtualPort": 27841, "runId": "synthetic", "role": role, "localId": local, "remoteId": remote,
                     "hostHash": HASHES["SteamPairHost.exe"], "runtimeHash": RUNTIME_HASH,
                     "bridgeHash": HASHES["etgm_steamnet_bridge.dll"]},
        "contextBeforeClose": {"droppedEvents": 0},
        "finishDrain": last["finishDrain"],
        "contextAfterClose": {"contextOpen": 0, "registeredSinks": 0, "queueDepth": 0},
        "resourcesBeforeContextClose": {"liveConnections": 0, "livePollGroups": 0, "liveListenSockets": 0,
            "liveBuffers": 0, "doubleFreeDetected": 0, "foreignFreeCallbacks": 0, "messagesReceived": 500,
            "messagesReleasedAfterReceive": 500, "messagesAllocated": 501, "messagesHandedToRuntime": 500,
            "messagesReleasedByBridge": 1},
    }


class VerifierTests(unittest.TestCase):
    def test_receipt_drives_tracker_retirement(self):
        host, join = endpoint(True), endpoint(False)
        bulk = host["cycles"][0]["bulk"]
        bulk.update(bulkEvidenceVersion=2, workReservations=48, trackerActiveBeforeReceipt=1,
                    trackerSnapshotBytesBeforeReceipt=49152, unconfirmedBeforeReceipt=True, appliedAt=13.36)
        self.assertTrue(verify(host, join, "synthetic", HASHES)["receiptGatedTrackerVerified"])
        for field, value in (("trackerActiveBeforeReceipt", 0), ("trackerSnapshotBytesBeforeReceipt", 0),
                             ("unconfirmedBeforeReceipt", False), ("workReservations", 47),
                             ("appliedAt", 13.0)):
            bad = copy.deepcopy(host)
            bad["cycles"][0]["bulk"][field] = value
            with self.assertRaises(ValueError, msg=field):
                verify(bad, join, "synthetic", HASHES)
        self.assertFalse(verify(endpoint(True), join, "synthetic", HASHES)["receiptGatedTrackerVerified"])

    def test_matching_reports(self):
        result = verify(endpoint(True), endpoint(False), "synthetic", HASHES)
        self.assertTrue(result["adapterBaselineVerified"])
        self.assertFalse(result["productVerified"])
        self.assertEqual(result["route"]["host"], "unknown")

    def test_cycle_matrix(self):
        """Reconnect loops are checked per cycle: fresh token, own drain, own cleanup."""
        def mutated(path, value, report=None):
            root = copy.deepcopy(join if report is None else report)
            target = root
            rows = path.split(".")
            for row in rows[:-1]:
                target = target[int(row)] if isinstance(target, list) else target[row]
            last = rows[-1]
            target[int(last) if isinstance(target, list) else last] = value
            return root

        host, join = endpoint(True, cycles=3), endpoint(False, cycles=3)
        result = verify(host, join, "synthetic", HASHES)
        self.assertTrue(result["cyclesVerified"])
        self.assertNotIn("reconnect cycles", result["notVerified"])
        self.assertNotIn("tracker/governor bulk phase", result["notVerified"])
        self.assertIn("reconnect-cycle", result["scope"])
        self.assertIn("product tracker bulk phase", result["scope"])

        for path, value in [
            ("cycles", []), ("cyclesRequested", 2), ("connectionTokens", [1]), ("connectionTokens.0", 9),
            ("cycles.1.connectionToken", 1), ("cycles.1.cycle", 1), ("cycles.1.generation", 1),
            ("cycles.1.rejectedConnections", -1), ("cycles.1.sent", [8, 8, 8, 8]),
            ("cycles.2.retiredReceiptProbes", 0), ("cycles.2.retiredReceiptsRejected", 0),
            ("cycles.2.retiredReceiptRemoteAppliedAtProbe", 1), ("cycles.2.retiredReceiptsRejected", 2),
            ("cycles.0.retiredReceiptProbes", 1),
            ("cycles.1.connectionsAfterClose", 1), ("cycles.1.listenerClosed", False),
            ("cycles.1.eventsQueuedAfterClose", 2), ("cycles.1.resourcesAfterCycle.liveBuffers", 1),
            ("cycles.1.resourcesAfterCycle.messagesReleasedByBridge", 0),
            ("cycles.1.finishDrain.evidenceAt", 0), ("sent", [8, 8, 8, 8]), ("connectionToken", 9),
            ("cycles.1.bulk.landed", False), ("cycles.1.bulk.receivedBytes", 49151),
            ("cycles.1.bulk.packets", 47), ("cycles.1.bulk.otherLanePackets", 1),
            ("cycles.1.bulk.checksum", "0f1e2d3c4b5a6979"), ("cycles.1.bulk.datagrams", 0),
            ("cycles.1.bulk.receiptSent", False), ("cycles.1.bulk.peerClosedAfterReceipt", False),
            ("cycles.1.bulk.receiptSentAt", 0), ("cycles.1.bulk.peerGoneAt", 1.0),
            ("cycles.0.bulk", {"enabled": False, "datagrams": 0, "datagramBytes": 1024,
                               "startedAt": 1.0, "endedAt": 1.1}),
        ]:
            with self.assertRaises(ValueError, msg=path):
                verify(host, mutated(path, value), "synthetic", HASHES)

        for path, value in [
            ("cycles.1.bulk.completed", False), ("cycles.1.bulk.appliedAccepted", False),
            ("cycles.1.bulk.acceptedDatagrams", 47), ("cycles.1.bulk.bytes", 49151),
            ("cycles.1.bulk.trackerSnapshotBytesAfter", 1), ("cycles.1.bulk.trackerActiveAfter", 1),
            ("cycles.1.bulk.bulkWindowViolations", 1), ("cycles.1.bulk.bulkTransfersStarted", 2),
            ("cycles.1.bulk.peerPendingBytesAfter", 1024), ("cycles.1.bulk.checksum", "zz"),
            ("cycles.1.bulk.enabled", "yes"), ("cycles.1.bulk.remoteReceipt", None),
            ("cycles.1.bulk.remoteReceipt.cycle", 1), ("cycles.1.bulk.remoteReceipt.bytes", 49151),
            ("cycles.1.bulk.remoteReceipt.checksum", "0f1e2d3c4b5a6979"),
            ("cycles.1.bulk.remoteReceipt.receivedAt", 0),
        ]:
            with self.assertRaises(ValueError, msg=path):
                verify(host, mutated(path, value, host), "synthetic", HASHES)

        off_host, off_join = endpoint(True, cycles=2, bulk=False), endpoint(False, cycles=2, bulk=False)
        result = verify(off_host, off_join, "synthetic", HASHES)
        self.assertIn("tracker/governor bulk phase", result["notVerified"])
        with self.assertRaises(ValueError):
            verify(host, mutated("cycles.1.bulk.checksum", "deadbeefdeadbeef"), "synthetic", HASHES)

        with self.assertRaises(ValueError):
            verify(host, endpoint(False, cycles=2), "synthetic", HASHES)

        # A report from before the loop existed still validates, but the gap is named.
        legacy_host, legacy_join = endpoint(True), endpoint(False)
        for legacy in (legacy_host, legacy_join):
            for key in ("cycles", "cyclesRequested", "connectionTokens"):
                legacy.pop(key)
        result = verify(legacy_host, legacy_join, "synthetic", HASHES)
        self.assertFalse(result["cyclesVerified"])
        self.assertIn("reconnect cycles", result["notVerified"])
        self.assertIn("baseline only", result["scope"])

    def test_negative_matrix(self):
        mutations = [
            ("status", "READY"), ("status", "TIMEOUT"), ("exitCode", 1), ("exitCode", False),
            ("live", False), ("cleanupOk", False), ("role", "host"), ("runId", "stale"),
            ("sessionId", 0), ("connectionToken", 0), ("maxOutstandingPerLane", 17),
            ("sent", [8, 8, 8, 16]), ("remoteApplied", [8, 8, 8, 0]), ("received", [8, 8, 8, 383]),
            ("runtimeAppId", 311690), ("runtimeSteamId", "76561198000000001"),
            ("productVerified", True), ("identity.hostHash", "old"), ("identity.bridgeHash", "other"),
            ("identity.abi", 5), ("identity.virtualPort", 27842), ("identity.runId", "stale"),
            ("identity.localId", "76561198000000001"), ("identity.remoteId", "76561198000000003"),
            ("contextBeforeClose.droppedEvents", 1), ("contextAfterClose.registeredSinks", 1),
            ("finishDrain.ownEvidence", False), ("finishDrain.freshSamples", 0),
            ("finishDrain.validSamples", 0), ("finishDrain.pollsAtEnd", 4),
            ("finishDrain.lastPending", 4096), ("finishDrain.lastUnacked", 4096),
            ("finishDrain.peerGone", True), ("finishDrain.evidenceAt", 0),
            ("resourcesBeforeContextClose.liveConnections", 1), ("resourcesBeforeContextClose.liveBuffers", 1),
            ("resourcesBeforeContextClose.messagesReleasedAfterReceive", 499),
            ("resourcesBeforeContextClose.messagesReleasedByBridge", 0),
        ]
        for path, value in mutations:
            with self.subTest(path=path, value=value):
                report = endpoint(False)
                parent = report
                parts = path.split(".")
                for part in parts[:-1]:
                    parent = parent[part]
                parent[parts[-1]] = value
                with self.assertRaises(ValueError):
                    verify(endpoint(True), report, "synthetic", HASHES)

    def test_missing_fields(self):
        original = endpoint(False)
        for key in original:
            with self.subTest(key=key):
                report = copy.deepcopy(original)
                del report[key]
                with self.assertRaises(ValueError):
                    verify(endpoint(True), report, "synthetic", HASHES)

    def test_peer_loss_ordering(self):
        """The live join shape: our own reading first, the peer goes away afterwards."""
        report = endpoint(False)
        report["finishDrain"].update({"peerGone": True, "peerGoneAt": 13.5})
        result = verify(endpoint(True), report, "synthetic", HASHES)
        self.assertTrue(result["adapterBaselineVerified"])
        for closed_at, label in ((12.4, "peer closed before the reading"), (0, "no marker at all"),
                                 ("13.5", "marker is not a number")):
            with self.subTest(peerGoneAt=closed_at, label=label):
                stale = endpoint(False)
                stale["finishDrain"].update({"peerGone": True, "peerGoneAt": closed_at})
                with self.assertRaises(ValueError):
                    verify(endpoint(True), stale, "synthetic", HASHES)

    def test_wrong_requested_run(self):
        with self.assertRaises(ValueError):
            verify(endpoint(True), endpoint(False), "actual-run", HASHES)

    @patch("prepare_pair_jobs.package_hashes", return_value=HASHES)
    def test_job_generation_is_preflight_and_not_submitted(self, _):
        docs = prepare(".", "76561198000000001", "76561198000000002", "job-test", r"C:\EtgmAgent\tools\pair")
        self.assertNotIn("--live", docs["host-command.json"]["argv"])
        self.assertNotIn("--live", docs["guest-job.json"]["arguments"])
        self.assertFalse(docs["plan.json"]["submitted"])
        self.assertEqual(docs["guest-job.json"]["sha256"], HASHES["SteamPairHost.exe"])
        self.assertIn('"user-mode NAT"', docs["guest-job.json"]["arguments"])
        self.assertEqual(docs["plan.json"]["cycles"], 1)
        self.assertIn("--cycles", docs["host-command.json"]["argv"])
        self.assertEqual(docs["host-command.json"]["argv"][-4:], ["--cycles", "1", "--bulk-datagrams", "48"])
        self.assertIn("--cycles 1", docs["guest-job.json"]["arguments"])
        self.assertEqual(docs["plan.json"]["bulkDatagrams"], 48)
        self.assertIn("--bulk-datagrams 48", docs["guest-job.json"]["arguments"])

    @patch("prepare_pair_jobs.package_hashes", return_value=HASHES)
    def test_job_cycle_passthrough(self, _):
        docs = prepare(".", "76561198000000001", "76561198000000002", "job-cycles",
                       r"C:\EtgmAgent\tools\pair", True, 180, 27841, 3)
        self.assertEqual(docs["plan.json"]["cycles"], 3)
        self.assertEqual(docs["host-command.json"]["argv"][-5:],
                         ["--cycles", "3", "--bulk-datagrams", "48", "--live"])
        self.assertIn("--cycles 3", docs["guest-job.json"]["arguments"])
        for cycles in (0, 6, "3"):
            with self.subTest(cycles=cycles), self.assertRaises(ValueError):
                prepare(".", "76561198000000001", "76561198000000002", "job-cycles",
                        r"C:\EtgmAgent\tools\pair", True, 180, 27841, cycles)

    @patch("prepare_pair_jobs.package_hashes", return_value=HASHES)
    def test_job_bulk_passthrough(self, _):
        for bulk in (0, 256):
            with self.subTest(bulk=bulk):
                docs = prepare(".", "76561198000000001", "76561198000000002", "job-bulk",
                               r"C:\EtgmAgent\tools\pair", True, 180, 27841, 2, bulk)
                self.assertEqual(docs["plan.json"]["bulkDatagrams"], bulk)
                self.assertIn("--bulk-datagrams " + str(bulk), docs["guest-job.json"]["arguments"])
        for bulk in (257, -1, "48"):
            with self.subTest(bulk=bulk), self.assertRaises(ValueError):
                prepare(".", "76561198000000001", "76561198000000002", "job-bulk",
                        r"C:\EtgmAgent\tools\pair", True, 180, 27841, 2, bulk)

    @patch("prepare_pair_jobs.package_hashes", return_value=HASHES)
    def test_job_generation_guards(self, _):
        for directory in (r"C:\Elsewhere\pair", r"C:\EtgmAgent\tools\..\pair",
                          r"C:\EtgmAgent\tools-evil\pair", r"\\nas\EtgmAgent\tools\pair",
                          r"C:\EtgmAgent\tools", r"C:\EtgmAgent\tools\pair:stream"):
            with self.subTest(directory=directory), self.assertRaises(ValueError):
                prepare(".", "76561198000000001", "76561198000000002", "run", directory)
        with self.assertRaises(ValueError):
            prepare(".", "76561198000000001", "76561198000000001", "run", r"C:\EtgmAgent\tools\pair")
        with self.assertRaises(ValueError):
            prepare(".", "76561198000000001", "76561198000000002", "../run", r"C:\EtgmAgent\tools\pair")


if __name__ == "__main__":
    unittest.main()
