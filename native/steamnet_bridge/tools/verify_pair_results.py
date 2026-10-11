"""Validate both live endpoint reports. Never start Steam or contact the VM."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

TOTALS = [8, 8, 8, 384]
RUNTIME_HASH = "e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d"
PACKAGE_FILES = (
    "SteamPairHost.exe", "steam_api64.dll", "steam_appid.txt",
    "etgm_steamnet_bridge.dll", "etgm_steamnet_bridge.dll.build.txt",
)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def file_hash(path):
    digest = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def read_json(path):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, "duplicate JSON key")
            result[key] = value
        return result
    with Path(path).open(encoding="utf-8-sig") as stream:
        return json.load(stream, object_pairs_hook=unique)


def package_hashes(directory):
    root = Path(directory)
    hashes = read_json(root / "package.json")
    require(set(hashes) == set(PACKAGE_FILES), "unexpected package manifest")
    for name in PACKAGE_FILES:
        require(hashes[name] == file_hash(root / name), "package hash mismatch: " + name)
    require(hashes["steam_api64.dll"] == RUNTIME_HASH, "unrecognized Steam runtime")
    require((root / "steam_appid.txt").read_text(encoding="utf-8-sig").strip() == "480", "wrong package AppID")
    return hashes


def integer(data, key, minimum=0):
    value = data.get(key)
    require(type(value) is int and value >= minimum, "invalid integer field: " + key)
    return value


def drain_evidence(drain, role):
    """Own drain evidence, never "the loop ended". A peer that went away proves nothing about our queue."""
    require(isinstance(drain, dict), role + ": missing finish-drain evidence")
    for field in ("ownEvidence", "peerGone"):
        require(type(drain.get(field)) is bool, role + ": invalid drain flag: " + field)
    require(drain["ownEvidence"] is True, role + ": no valid zero-queue reading of our own record")
    evidence_at = drain.get("evidenceAt")
    require(type(evidence_at) in (int, float) and evidence_at > 0, role + ": invalid drain evidence time")
    require(integer(drain, "validSamples", 1) >= 1, role + ": no valid drain sample")
    require(integer(drain, "freshSamples", 1) >= 1, role + ": drain evidence is not from a fresh poll")
    for field in ("pollsAtStart", "pollsAtEnd"):
        require(type(drain.get(field)) is int, role + ": invalid poll counter: " + field)
    require(drain["pollsAtEnd"] > drain["pollsAtStart"], role + ": the drain window took no fresh sample")
    for field in ("lastPending", "lastUnacked"):
        require(integer(drain, field) == 0, role + ": drain ended with queued bytes: " + field)
    if drain["peerGone"]:
        closed_at = drain.get("peerGoneAt")
        # Our own reading must have been taken while our record was still connected, so the
        # peer can only go away at or after it. A peer that vanished first means the reading
        # came from a dead record and proves nothing - that is the H01 blind spot.
        require(type(closed_at) in (int, float) and closed_at >= evidence_at,
                role + ": the peer closed before our own drain evidence")
    return drain


def validate_drain(report, role):
    return drain_evidence(report.get("finishDrain"), role)


def bulk_evidence(cycle, where, sender, number):
    """The bulk phase drives the product FrameWorkGovernor + BaselineTransferTracker over the live
    link. The sender reports its own ledger invariants and the receipt the receiver sent back; the
    receiver reports the bytes, checksum and the close that proves its receipt was read. Delivery is
    therefore proven by the handshake, not by a timing window either side could win, and the
    cross-endpoint check compares the sender's receipt against the receiver's own measurement."""
    bulk = cycle.get("bulk")
    require(isinstance(bulk, dict), where + "missing bulk evidence")
    require(type(bulk.get("enabled")) is bool, where + "invalid bulk flag")
    if bulk["enabled"] is False:
        require(integer(bulk, "datagrams") == 0, where + "the disabled bulk phase still sent datagrams")
        return None
    datagrams = integer(bulk, "datagrams", 1)
    datagram_bytes = integer(bulk, "datagramBytes", 1)
    expected = datagrams * datagram_bytes
    checksum = bulk.get("checksum")
    require(isinstance(checksum, str) and re.fullmatch(r"[0-9a-f]{16}", checksum), where + "invalid bulk checksum")
    if sender:
        require(integer(bulk, "bytes", 1) == expected, where + "bulk byte count disagrees with the plan")
        require(bulk.get("completed") is True, where + "the bulk transfer never completed")
        require(bulk.get("appliedAccepted") is True, where + "the product tracker refused its own completion receipt")
        require(integer(bulk, "acceptedDatagrams", 1) == datagrams, where + "the bulk transfer lost datagrams")
        for key in ("superseded", "refusedByCredit", "refusedByWindow", "refusedByPeerCap", "malformedOpens",
                    "suspensions", "expiredRetires", "abandoned", "staleApplied", "trackerActiveAfter",
                    "trackerSnapshotBytesAfter", "trackerRemainingBytesAfter", "bulkPendingBytesAfter",
                    "bulkWindowViolations", "bulkTransferRejects", "peerPendingBytesAfter",
                    "peerPendingIndexViolations"):
            require(integer(bulk, key) == 0, where + "bulk ledger violated: " + key)
        require(integer(bulk, "bulkTransfersStarted", 1) == integer(bulk, "bulkTransfersDone", 1),
                where + "bulk byte accounting left an open transfer")
        integer(bulk, "wouldBlocks")
        receipt = bulk.get("remoteReceipt")
        require(isinstance(receipt, dict), where + "missing the peer's bulk receipt")
        require(integer(receipt, "cycle", 1) == number, where + "the bulk receipt names another cycle")
        require(integer(receipt, "bytes", 1) == expected, where + "the bulk receipt disagrees on the byte count")
        require(receipt.get("checksum") == checksum, where + "the bulk receipt disagrees on the checksum")
        require(receipt.get("receivedAt") is not None and not isinstance(receipt.get("receivedAt"), bool)
                and isinstance(receipt.get("receivedAt"), (int, float)) and receipt["receivedAt"] > 0,
                where + "missing the bulk receipt timestamp")
        if "bulkEvidenceVersion" in bulk:
            require(integer(bulk, "bulkEvidenceVersion") == 2, where + "unsupported bulk evidence version")
            require(integer(bulk, "trackerActiveBeforeReceipt") == 1, where + "tracker retired before receipt")
            require(integer(bulk, "trackerSnapshotBytesBeforeReceipt") == expected,
                    where + "snapshot released before receipt")
            require(bulk.get("unconfirmedBeforeReceipt") is True, where + "credit released before receipt")
            require(integer(bulk, "workReservations") >= datagrams, where + "bulk bypassed work admission")
            applied_at = bulk.get("appliedAt")
            require(type(applied_at) in (int, float) and receipt["receivedAt"] <= applied_at <= bulk["endedAt"],
                    where + "Applied was not driven by the received receipt")
    else:
        require(bulk.get("landed") is True, where + "the peer never reported the bulk payload as landed")
        require(integer(bulk, "expectedBytes", 1) == expected, where + "bulk expectation mismatch")
        require(integer(bulk, "receivedBytes", 1) == expected, where + "bulk receive did not complete")
        require(integer(bulk, "packets") == datagrams, where + "bulk datagrams were not delivered one-for-one")
        require(integer(bulk, "otherLanePackets") == 0, where + "non-bulk packets arrived during the bulk phase")
        require(bulk.get("receiptSent") is True, where + "the bulk receipt was never sent")
        require(bulk.get("peerClosedAfterReceipt") is True,
                where + "the peer never closed after the bulk receipt, so the receipt was not read")
        sent_at = bulk.get("receiptSentAt")
        gone_at = bulk.get("peerGoneAt")
        require(not isinstance(sent_at, bool) and isinstance(sent_at, (int, float)) and sent_at > 0,
                where + "invalid bulk receipt timestamp")
        require(not isinstance(gone_at, bool) and isinstance(gone_at, (int, float)) and gone_at >= sent_at,
                where + "the peer closed before the bulk receipt was sent")
    return bulk


def validate_cycles(report, role):
    """Per-cycle evidence for the reconnect loop: every cycle is its own workload, its own drain and
    its own cleanup proof, and a retired cycle's token or final receipt must never come back."""
    cycles = report.get("cycles")
    require(isinstance(cycles, list) and bool(cycles), role + ": missing per-cycle evidence")
    require(integer(report, "cyclesRequested", 1) == len(cycles),
            role + ": the requested cycle count differs from the recorded cycles")
    tokens = report.get("connectionTokens")
    require(isinstance(tokens, list) and len(tokens) == len(cycles), role + ": missing connection tokens")
    seen = set()
    for index, cycle in enumerate(cycles):
        where = role + ": cycle " + str(index + 1) + ": "
        require(isinstance(cycle, dict), where + "missing record")
        require(cycle.get("cycle") == index + 1 and cycle.get("generation") == index + 1, where + "wrong cycle number")
        token = integer(cycle, "connectionToken", 1)
        require(token not in seen, where + "reused a retired connection token")
        seen.add(token)
        require(tokens[index] == token, where + "token list disagrees with the cycle record")
        for name in ("sent", "received", "remoteApplied"):
            counts = cycle.get(name)
            require(isinstance(counts, list) and all(type(n) is int for n in counts) and counts == TOTALS,
                    where + "incomplete lane ledger: " + name)
        require(0 < integer(cycle, "maxOutstandingPerLane") <= 16, where + "invalid window bound")
        integer(cycle, "rejectedConnections")
        probes = integer(cycle, "retiredReceiptProbes")
        rejected = integer(cycle, "retiredReceiptsRejected")
        if index == 0:
            require(probes == 0 and rejected == 0, where + "the first cycle replayed or accepted a retired receipt")
        else:
            # Every armed cycle replays the retired cycle's final application receipt once; it has to be
            # refused, and it must be refused without having moved the fresh ledger first.
            require(probes == 1, where + "the armed cycle did not replay the retired receipt exactly once")
            require(rejected == 1, where + "a replayed retired receipt was not counted as refused")
            require(integer(cycle, "retiredReceiptRemoteAppliedAtProbe") == 0,
                    where + "the ledger had already moved when the retired receipt was refused")
        drain_evidence(cycle.get("finishDrain"), where)
        bulk_evidence(cycle, where, role == "host", index + 1)
        require(integer(cycle, "connectionsAfterClose") == 0, where + "a connection survived the cycle cleanup")
        require(cycle.get("listenerClosed") is True, where + "the listener survived the cycle cleanup")
        require(integer(cycle, "eventsQueuedAfterClose") == 0, where + "events survived the cycle cleanup")
        resources = cycle.get("resourcesAfterCycle")
        require(isinstance(resources, dict), where + "missing per-cycle resource evidence")
        for key in ("liveConnections", "livePollGroups", "liveListenSockets", "liveBuffers",
                    "doubleFreeDetected", "foreignFreeCallbacks"):
            require(integer(resources, key) == 0, where + "resource/ownership leak: " + key)
        require(integer(resources, "messagesReceived", 1) == integer(resources, "messagesReleasedAfterReceive", 1),
                where + "receive release mismatch")
        require(integer(resources, "messagesAllocated", 1) == integer(resources, "messagesHandedToRuntime", 1)
                + integer(resources, "messagesReleasedByBridge"), where + "send ownership mismatch")
    # The flat fields describe the last cycle, so the single-cycle checks stay meaningful.
    last = cycles[len(cycles) - 1]
    for name in ("sent", "received", "remoteApplied"):
        require(report.get(name) == last[name], role + ": the top-level ledger is not the last cycle: " + name)
    require(report.get("connectionToken") == last["connectionToken"], role + ": the top-level token is not the last cycle")
    require(report.get("finishDrain") == last["finishDrain"], role + ": the top-level drain is not the last cycle")
    return cycles


def validate_endpoint(report, role, run_id, hashes):
    require(isinstance(report, dict), "report is not an object")
    require(report.get("schema") == 1 and report.get("status") == "PASS"
            and type(report.get("exitCode")) is int and report["exitCode"] == 0,
            role + ": endpoint did not pass")
    require(report.get("live") is True and report.get("cleanupOk") is True,
            role + ": preflight/offline/unclean report cannot pass")
    require(report.get("role") == role and report.get("runId") == run_id, role + ": wrong run/role")
    require(report.get("productVerified") is False, "endpoint overclaims product verification")
    validate_drain(report, role)
    integer(report, "sessionId", 1)
    integer(report, "connectionToken", 1)
    require(0 < integer(report, "maxOutstandingPerLane") <= 16, "invalid window bound")
    # A run either carries per-cycle evidence (the reconnect loop) or predates it; an old report is
    # still re-checkable, but the gap is reported instead of being silently assumed away.
    if "cycles" in report or "cyclesRequested" in report:
        validate_cycles(report, role)
    require(isinstance(report.get("network"), str) and bool(report["network"].strip()), "missing network label")
    for name in ("sent", "received", "remoteApplied"):
        counts = report.get(name)
        require(isinstance(counts, list) and all(type(n) is int for n in counts)
                and counts == TOTALS, role + ": incomplete lane ledger: " + name)
    identity = report.get("identity")
    require(isinstance(identity, dict) and identity.get("schema") == 1
            and identity.get("appId") == 480 and identity.get("role") == role
            and identity.get("runId") == run_id, role + ": invalid identity")
    for name in ("abi", "wireRevision", "bridgeBuild", "virtualPort"):
        integer(identity, name, 1)
    require(identity["virtualPort"] <= 65535, "invalid virtual port")
    for name in ("localId", "remoteId"):
        text = identity.get(name)
        require(isinstance(text, str) and re.fullmatch(r"[0-9]{17}", text), "invalid SteamID")
        value = int(text)
        require(value >> 56 == 1 and (value >> 52) & 15 == 1
                and (value >> 32) & 0xFFFFF == 1 and value & 0xFFFFFFFF != 0, "non-individual SteamID")
    require(identity["localId"] != identity["remoteId"], "same Steam account")
    require(report.get("runtimeSteamId") == identity["localId"] and report.get("runtimeAppId") == 480,
            "runtime identity/AppID mismatch")
    for field, name in (("hostHash", "SteamPairHost.exe"), ("runtimeHash", "steam_api64.dll"),
                        ("bridgeHash", "etgm_steamnet_bridge.dll")):
        require(identity.get(field) == hashes[name], "endpoint build differs from selected package: " + field)
    before = report.get("contextBeforeClose", {})
    after = report.get("contextAfterClose", {})
    require(integer(before, "droppedEvents") == 0, "native event queue overflowed")
    for key in ("contextOpen", "registeredSinks", "queueDepth"):
        require(integer(after, key) == 0, "context cleanup incomplete: " + key)
    resources = report.get("resourcesBeforeContextClose", {})
    for key in ("liveConnections", "livePollGroups", "liveListenSockets", "liveBuffers",
                "doubleFreeDetected", "foreignFreeCallbacks"):
        require(integer(resources, key) == 0, "resource/ownership failure: " + key)
    require(integer(resources, "messagesReceived", 1) == integer(resources, "messagesReleasedAfterReceive", 1),
            "receive release mismatch")
    require(integer(resources, "messagesAllocated", 1) == integer(resources, "messagesHandedToRuntime", 1)
            + integer(resources, "messagesReleasedByBridge"), "send ownership mismatch")
    return identity


def verify(host, join, run_id, hashes):
    cycles = "cycles" in host and "cycles" in join
    require(len(host.get("cycles", [])) == len(join.get("cycles", [])),
            "endpoints ran a different number of reconnect cycles")
    left = validate_endpoint(host, "host", run_id, hashes)
    right = validate_endpoint(join, "join", run_id, hashes)
    require(left["localId"] == right["remoteId"] and left["remoteId"] == right["localId"],
            "endpoints do not name each other")
    for key in ("schema", "appId", "abi", "wireRevision", "bridgeBuild", "virtualPort",
                "runId", "hostHash", "runtimeHash", "bridgeHash"):
        require(left[key] == right[key], "endpoint contract mismatch: " + key)
    scope = "reliable four-lane adapter baseline only"
    if cycles:
        scope = "reliable four-lane adapter baseline with reconnect-cycle, retired-receipt and per-cycle cleanup evidence"
        bulk_enabled = True
        for index in range(len(host["cycles"])):
            host_bulk = host["cycles"][index].get("bulk")
            join_bulk = join["cycles"][index].get("bulk")
            require(isinstance(host_bulk, dict) and isinstance(join_bulk, dict),
                    "cycle " + str(index + 1) + ": missing bulk evidence")
            require(host_bulk.get("enabled") == join_bulk.get("enabled"),
                    "cycle " + str(index + 1) + ": the endpoints disagree on the bulk phase")
            if not host_bulk.get("enabled"):
                bulk_enabled = False
                continue
            require(host_bulk.get("datagrams") == join_bulk.get("datagrams"),
                    "cycle " + str(index + 1) + ": the endpoints ran different bulk plans")
            require(host_bulk.get("bytes") == join_bulk.get("receivedBytes"),
                    "cycle " + str(index + 1) + ": the peer's bulk byte count differs from what was sent")
            require(host_bulk.get("checksum") == join_bulk.get("checksum"),
                    "cycle " + str(index + 1) + ": the peer's bulk payload checksum differs")
        if bulk_enabled:
            scope += ", with a product tracker bulk phase"
    receipt_gated = cycles and all(c["bulk"].get("enabled")
        and c["bulk"].get("bulkEvidenceVersion") == 2 for c in host["cycles"])
    return {
        "schema": 1, "status": "PASS", "runId": run_id, "adapterBaselineVerified": True,
        "cyclesVerified": cycles, "productVerified": False,
        "receiptGatedTrackerVerified": receipt_gated,
        "hostSteamId": left["localId"], "joinSteamId": right["localId"],
        "scope": scope,
        "notVerified": ["gameplay", "unreliable delivery", "four players", "public NAT/SDR", "weak network"]
        + (["tracker/governor bulk phase"] if cycles and not bulk_enabled else [])
        + ([] if cycles else ["reconnect cycles"]),
        "network": {"host": host["network"], "join": join["network"]},
        "route": {"host": host.get("route", "unknown"), "join": join.get("route", "unknown")},
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--host", required=True)
    parser.add_argument("--join", required=True)
    parser.add_argument("--package", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--out", required=True, help="new JSON file; existing evidence is never overwritten")
    args = parser.parse_args()
    try:
        result = verify(read_json(args.host), read_json(args.join), args.run_id, package_hashes(args.package))
        result["reports"] = {"hostSha256": file_hash(args.host), "joinSha256": file_hash(args.join)}
        code = 0
    except (OSError, ValueError, KeyError, TypeError) as error:
        result = {"schema": 1, "status": "FAIL", "runId": args.run_id,
                  "adapterBaselineVerified": False, "productVerified": False, "detail": str(error)}
        code = 1
    try:
        with Path(args.out).open("x", encoding="utf-8") as stream:
            json.dump(result, stream, indent=2, ensure_ascii=True)
            stream.write("\n")
    except OSError as error:
        print("Cannot create new report: " + str(error), file=sys.stderr)
        return 3
    print("STEAM_PAIR_VERIFY " + result["status"] + " " + args.out)
    return code


if __name__ == "__main__":
    sys.exit(main())
