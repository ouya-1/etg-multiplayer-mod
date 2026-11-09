"""Native method spans: elapsed time and net-used endpoints, not allocated bytes."""

import argparse
import csv
import json
from pathlib import Path


METHODS = ["PumpReceive", "UdpTransport.Receive", "TickSession", "NativeEnemyQuarantine.Suppress",
           "ReleaseNativeQuarantineObstacles", "TickEnemyGhosts"]
PACKET_METHODS = ["HandlePacket", "HandleWorldEnvelope", "HandleEnemySnap", "HandleProjectileSnapshot"]
PROJECTILE_METHODS = ["TickProjectileSync", "TickProjectileReflectionTransport", "RefreshResourceTelemetry"]


def summarize_spans(rows, cycles, frequency):
    milliseconds = lambda ticks: ticks * 1000 / frequency
    deltas = [span["usedEnd"] - span["usedStart"] for span in rows]
    widths = [milliseconds(span["endTicks"] - span["startTicks"]) for span in rows]
    overlap = [span for span in rows if any(begin < span["endTicks"] and end > span["startTicks"] for begin, end in cycles)]
    return {"calls": len(rows), "signedNetUsedBytes": sum(deltas),
        "positiveNetUsedBytes": sum(max(delta, 0) for delta in deltas),
        "negativeCalls": sum(delta < 0 for delta in deltas), "faultCalls": sum(span["fault"] != 0 for span in rows),
        "positiveNetKiBPerFrame": sum(max(delta, 0) for delta in deltas) / 3000 / 1024,
        "positiveNetKiBPerCall": sum(max(delta, 0) for delta in deltas) / len(rows) / 1024 if rows else 0,
        "totalMs": sum(widths), "meanMsPerCall": sum(widths) / len(rows) if rows else 0,
        "maxMs": max(widths, default=0), "collectorOverlapCalls": len(overlap),
        "heapReadBracketMs": sum(milliseconds(span["startTicks"] - span["sampleStartTicks"]
            + span["sampleEndTicks"] - span["endTicks"]) for span in rows),
        "threads": sorted({span["thread"] for span in rows})}


def analyze_role(source, role):
    status = json.loads((source / "native-gc-status.json").read_text(encoding="utf-8-sig"))
    if status["status"] != "RECORDED" or not status.get("methodNetRequested"):
        return {"status": "UNCOVERED(native-method-net-not-recorded)"}
    if status["methodSpans"] != status["methodSpansWritten"]:
        raise ValueError("UNCOVERED(native-method-span-truncation)")
    names = METHODS + PACKET_METHODS if status.get("packetNetRequested") else METHODS
    if status.get("projectileNetRequested"):
        names += PROJECTILE_METHODS
    if status.get("audioValidateRequested"):
        names += ["AuthoredAudioDeliveryInbox.Receive" if status.get("audioInboxRequested") else "AuthoredAudioDeliveryWire.Validate"]
    with (source / "native-method-net.tsv").open(encoding="utf-8-sig", newline="") as stream:
        spans = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]
    if len(spans) != status["methodSpansWritten"]:
        raise ValueError("UNCOVERED(native-method-span-count)")
    packet_types = status.get("packetTypesRequested", False)
    if packet_types and any("messageType" not in span or "packetBytes" not in span for span in spans):
        raise ValueError("UNCOVERED(native-packet-type-columns)")
    if packet_types and any(not -1 <= span["messageType"] <= 255 or span["packetBytes"] < 0 for span in spans):
        raise ValueError("INVALID(native-packet-type-label)")
    receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["frames"] != 3120:
        raise ValueError("UNCOVERED(native-method-window)")
    frequency = status["clockFrequency"]
    if frequency <= 0 or any(not span["sampleStartTicks"] <= span["startTicks"] <= span["endTicks"] <= span["sampleEndTicks"]
                             or not 0 <= span["scope"] < len(names) for span in spans):
        raise ValueError("INVALID(native-method-span-clock-or-scope)")
    first = receipt["firstFrame"] + 120
    selected = [span for span in spans if first <= span["frame"] <= receipt["lastFrame"]]
    with (source / "native-gc-events.tsv").open(encoding="utf-8-sig", newline="") as stream:
        events = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]
    if status["gcEvents"] != status["gcWritten"] or len(events) != status["gcWritten"]:
        raise ValueError("UNCOVERED(native-method-gc-events)")
    cycles = []
    start = None
    for event in sorted(events, key=lambda row: row["ticks"]):
        if event["kind"] == 0:
            if start is not None:
                raise ValueError("UNCOVERED(native-method-gc-cycle)")
            start = event["ticks"]
        elif event["kind"] == 5 and start is not None:
            cycles.append((start, event["ticks"]))
            start = None
        elif start is None:
            raise ValueError("UNCOVERED(native-method-gc-cycle)")
    if start is not None:
        raise ValueError("UNCOVERED(native-method-gc-cycle)")
    methods = []
    for slot, name in enumerate(names):
        rows = [span for span in selected if span["scope"] == slot]
        methods.append({"name": name, "recordingCalls": sum(span["scope"] == slot for span in spans),
            "outermostOnly": name == "TickProjectileReflectionTransport", **summarize_spans(rows, cycles, frequency)})
        if packet_types and slot in (6, 7, 13):
            groups = {}
            for span in rows:
                groups.setdefault(span["messageType"], []).append(span)
            methods[-1]["packetTypes"] = [{"messageType": message_type,
                "status": "OBSERVED(header-label)" if message_type >= 0 else "UNCOVERED(packet-header)",
                "inputPacketBytes": sum(span["packetBytes"] for span in grouped),
                **summarize_spans(grouped, cycles, frequency)} for message_type, grouped in sorted(groups.items())]
    return {"status": "OBSERVED(method-net-used-spans)", "role": role, "firstFrame": first,
        "lastFrame": receipt["lastFrame"], "retainedFrames": 3000, "recordedSpans": len(spans),
        "retainedSpans": len(selected), "methods": methods,
        "packetNetRequested": status.get("packetNetRequested", False),
        "packetTypesRequested": packet_types,
        "projectileNetRequested": status.get("projectileNetRequested", False),
        "limits": ["Each method span is inclusive; parent/child spans including packet dispatch must not be summed or subtracted as an exclusive allocation ledger.",
            "Used endpoints include collector quantization, reclaim and other threads; positive parts are not actual allocated bytes.",
            "Elapsed span excludes only native heap-read bracketing, not Harmony/interop or nested observer overhead.",
            "Collector overlap indicates where a collection occurred, not which method accumulated the triggering allocation.",
            "Calls include empty returns and throttled entries; per-call and per-frame denominators are separate.",
            "Packet-type partitions are input header labels, not validated acceptance, network physical bytes or allocated bytes; parent/child byte counts must not be summed.",
            "Reflection transport counts only outermost calls, whose inclusive span contains actual recursive grant-dispatch work.",
            "Source method frame labels do not imply same-tick host/client pairing or complete engine attribution."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    result = {"productAcceptance": False,
              "roles": {role: analyze_role(arguments.directory / role, role) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
