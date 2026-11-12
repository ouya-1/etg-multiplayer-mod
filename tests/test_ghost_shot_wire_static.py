from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]


def source(name):
    return (ROOT / "src" / name).read_text(encoding="utf-8-sig")


def flat(text):
    return re.sub(r"\s+", " ", text)


def method(text, name):
    found = re.search(
        r"(?m)^[ \t]*(?:public|private|internal) (?:static )?[^\n]*\b"
        + re.escape(name) + r"\s*\(", text)
    assert found, f"method missing: {name}"
    opening = text.find("{", found.end())
    assert opening >= 0, f"method body missing: {name}"
    depth = 0
    for cursor in range(opening, len(text)):
        if text[cursor] == "{":
            depth += 1
        elif text[cursor] == "}":
            depth -= 1
            if depth == 0:
                return text[opening + 1:cursor]
    raise AssertionError(f"unbalanced method body: {name}")


def constant(text, name, kind):
    pattern = r"\bconst " + kind + r" " + re.escape(name)
    if kind == "float":
        found = re.search(pattern + r"\s*=\s*([0-9.]+)f\s*;", text)
        assert found, f"missing const float {name}"
        return float(found.group(1))
    found = re.search(pattern + r"\s*=\s*(0x[0-9A-Fa-f]+|[0-9]+)\s*;", text)
    assert found, f"missing const {kind} {name}"
    return int(found.group(1), 0)


def expect(body, snippets, label):
    normalized = flat(body)
    for snippet in snippets:
        assert flat(snippet) in normalized, f"{label}: {snippet}"


def wire_contract(files):
    wire = files["GhostShotWire"]
    revision = constant(files["Protocol"], "Revision", "byte")
    assert 0 < revision <= 255
    assert "public const byte MsgGhostShotIntent = 0xE2;" in wire
    assert "public const byte MsgGhostShotState = 0xE3;" in wire
    assert "public const byte MsgGhostShotEnd = 0xE4;" in wire
    assert not re.search(r"\b(?:IntentMessage|StateMessage|EndMessage)\b", wire)
    assert constant(wire, "IntentSize", "int") == 20
    assert constant(wire, "StateHeaderSize", "int") == 12
    assert constant(wire, "StateRecordSize", "int") == 32
    assert constant(wire, "EndSize", "int") == 28
    assert constant(wire, "MaxStateRecords", "int") == 32
    assert constant(wire, "MaxAge", "float") == 1.5
    assert 12 + 32 * 32 <= 1164
    expect(method(wire, "WriteHeader"), (
        "Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);",
        "data[4] = message;", "data[5] = revision;",
        "Array.Copy(BitConverter.GetBytes(count), 0, data, 6, 2);",
    ), "header offsets")
    expect(method(wire, "BuildIntent"), (
        "WriteHeader(data, MsgGhostShotIntent, revision, 0);",
        "BitConverter.GetBytes(intent.Episode), 0, data, 8, 4",
        "BitConverter.GetBytes(intent.RequestSequence), 0, data, 12, 4",
        "BitConverter.GetBytes(intent.Angle), 0, data, 16, 4",
    ), "intent build offsets")
    expect(method(wire, "ReadIntent"), (
        "BitConverter.ToInt32(data, 8)", "BitConverter.ToUInt32(data, 12)",
        "BitConverter.ToSingle(data, 16)",
    ), "intent read offsets")
    build_state = method(wire, "BuildState")
    assert "frames == null" not in build_state
    assert "MaxStateRecords" not in build_state
    expect(build_state, (
        "new byte[StateHeaderSize + StateRecordSize * frames.Count]",
        "WriteHeader(data, MsgGhostShotState, revision, (ushort)frames.Count);",
        "BitConverter.GetBytes(sampleSequence), 0, data, 8, 4",
        "int at = StateHeaderSize + StateRecordSize * frameAt;",
        "BitConverter.GetBytes(frame.Id), 0, data, at, 4", "data[at + 4] = (byte)frame.Slot;",
        "BitConverter.GetBytes(frame.Episode), 0, data, at + 8, 4",
        "BitConverter.GetBytes(frame.RequestSequence), 0, data, at + 12, 4",
        "BitConverter.GetBytes(frame.X), 0, data, at + 16, 4",
        "BitConverter.GetBytes(frame.Y), 0, data, at + 20, 4",
        "BitConverter.GetBytes(frame.Angle), 0, data, at + 24, 4",
        "BitConverter.GetBytes(frame.Age), 0, data, at + 28, 4",
    ), "state build offsets")
    expect(method(wire, "ReadStateFrame"), (
        "int at = StateHeaderSize + StateRecordSize * index;",
        "BitConverter.ToUInt32(data, at)", "frame.Slot = data[at + 4];",
        "BitConverter.ToInt32(data, at + 8)", "BitConverter.ToUInt32(data, at + 12)",
        "BitConverter.ToSingle(data, at + 16)", "BitConverter.ToSingle(data, at + 20)",
        "BitConverter.ToSingle(data, at + 24)", "BitConverter.ToSingle(data, at + 28)",
    ), "state read offsets")
    expect(method(wire, "BuildEnd"), (
        "WriteHeader(data, MsgGhostShotEnd, revision, 0);",
        "BitConverter.GetBytes(terminal.SampleSequence), 0, data, 8, 4",
        "BitConverter.GetBytes(terminal.Id), 0, data, 12, 4",
        "data[16] = terminal.Outcome;", "data[17] = (byte)terminal.Slot;",
        "BitConverter.GetBytes(terminal.X), 0, data, 20, 4",
        "BitConverter.GetBytes(terminal.Y), 0, data, 24, 4",
    ), "end build offsets")
    expect(method(wire, "ReadEnd"), (
        "BitConverter.ToUInt32(data, 8)", "BitConverter.ToUInt32(data, 12)",
        "terminal.Outcome = data[16];", "terminal.Slot = data[17];",
        "BitConverter.ToSingle(data, 20)", "BitConverter.ToSingle(data, 24)",
    ), "end read offsets")
    expect(method(wire, "ValidateShape"), (
        "data.Length < 8", "BitConverter.ToUInt32(data, 0) != WireProtocol.Magic", "data[5] != revision",
        "case MsgGhostShotIntent:", "data.Length == IntentSize", "case MsgGhostShotState:",
        "int count = BitConverter.ToUInt16(data, 6);",
        "data.Length != StateHeaderSize + StateRecordSize * count",
        "BitConverter.ToUInt32(data, at) == 0", "data[at + 4] > 3",
        "data[at + 5] != 0 || data[at + 6] != 0 || data[at + 7] != 0",
        "BitConverter.ToInt32(data, at + 8) <= 0", "BitConverter.ToUInt32(data, at + 12) == 0",
        "BitConverter.ToSingle(data, at + 16)", "BitConverter.ToSingle(data, at + 20)",
        "BitConverter.ToSingle(data, at + 24)", "float age = BitConverter.ToSingle(data, at + 28);",
        "age > MaxAge", "case MsgGhostShotEnd:", "data.Length == EndSize",
        "BitConverter.ToUInt32(data, 12) > 0", "data[16] >= Hit && data[16] <= Cleared",
        "data[17] <= 3 && data[18] == 0 && data[19] == 0",
        "BitConverter.ToSingle(data, 20)", "BitConverter.ToSingle(data, 24)",
    ), "shape validation")


def integration_contract(files):
    mod, world, policy = files["Mod"], files["World"], files["TransportPolicy"]
    update = flat(method(mod, "Update"))
    ticks = ("TickCoopLifecycle(dt);", "TickGhostShots(dt);", "TickCoopPastDuel();",
             "TickNumberTwo();", "TickRemoteTargets(dt);")
    for tick in ticks:
        assert update.count(tick) == 1, f"current tick missing or duplicated: {tick}"
    assert [update.index(tick) for tick in ticks] == sorted(update.index(tick) for tick in ticks)
    expect(mod, (
        "else if (type == GhostShotWire.MsgGhostShotState) { if (IsClient) HandleGhostShotState(data); }",
        "else if (type == GhostShotWire.MsgGhostShotEnd) { if (IsClient) HandleGhostShotEnd(data); }",
    ), "mod tick and dispatch")
    expect(method(mod, "IsCompletePacket"), (
        "case GhostShotWire.MsgGhostShotIntent:", "case GhostShotWire.MsgGhostShotState:",
        "case GhostShotWire.MsgGhostShotEnd:", "return GhostShotWire.ValidateShape(data, ProtocolRevision);",
    ), "completeness")
    for message in ("MsgGhostShotIntent", "MsgGhostShotState", "MsgGhostShotEnd"):
        assert "type == GhostShotWire." + message in flat(method(mod, "IsBudgetExemptDatagram"))
        assert "type == GhostShotWire." + message in flat(method(world, "IsWorldPayload"))
    hook = method(mod, "HealthHaverDamageHook")
    expect(hook, (
        "if (inst.IsGhostDamage(__instance, sourceName)) return;",
        "inst.RecordDamageCause(__instance, damageTypes, damageCategory);",
    ), "damage hook")
    assert flat(hook).index("IsGhostDamage") < flat(hook).index("RecordDamageCause")
    expect(method(world, "HandleClientWorldPacket"), (
        "else if (packet[4] == GhostShotWire.MsgGhostShotIntent)",
        "AcceptGhostShotIntent(connection.assignedSlot, GhostShotWire.ReadIntent(packet));",
    ), "host intent chain")
    expect(policy, (
        'Row(0xE2, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGhostShotIntent")',
        'Row(0xE3, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGhostShotState")',
        'Row(0xE4, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGhostShotEnd")',
    ), "transport policy")


CHECKS = (wire_contract, integration_contract)


if __name__ == "__main__":
    files = {name: source(f"EtgMultiplayer{name}.cs") for name in ("GhostShotWire", "Protocol", "Mod", "World", "TransportPolicy")}
    for check in CHECKS:
        check(files)
    mutations = (
        ("GhostShotWire", "MsgGhostShotIntent = 0xE2", "MsgGhostShotIntent = 0xD8"),
        ("GhostShotWire", "MaxStateRecords = 32", "MaxStateRecords = 64"),
        ("GhostShotWire", "BitConverter.ToInt32(data, at + 8)", "BitConverter.ToInt32(data, at + 7)"),
        ("GhostShotWire", "BitConverter.ToSingle(data, at + 28)", "BitConverter.ToSingle(data, at + 27)"),
        ("GhostShotWire", "data[at + 4] > 3", "data[at + 4] > 4"),
        ("GhostShotWire", "age > MaxAge", "age > 2f"),
        ("Mod", "TickCoopLifecycle(dt);\n            TickGhostShots(dt);",
         "TickGhostShots(dt);\n            TickCoopLifecycle(dt);"),
        ("Mod", "if (inst.IsGhostDamage(__instance, sourceName)) return;", ""),
        ("World", "AcceptGhostShotIntent(connection.assignedSlot, GhostShotWire.ReadIntent(packet));",
         "AcceptGhostShotIntent(packet[5], GhostShotWire.ReadIntent(packet));"),
        ("World", "|| type == GhostShotWire.MsgGhostShotState\n", ""),
        ("TransportPolicy", 'DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGhostShotState"',
         'DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGhostShotState"'),
    )
    for name, before, after in mutations:
        assert before in files[name], f"mutation target absent: {before}"
        changed = dict(files)
        changed[name] = changed[name].replace(before, after, 1)
        try:
            for check in CHECKS:
                check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {before}")
    print(f"PASS ghost-shot actual-source contracts={len(CHECKS)}; mutation controls={len(mutations)}; no compiler/native execution")
