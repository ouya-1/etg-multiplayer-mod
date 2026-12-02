import argparse
from collections import Counter
from pathlib import Path
import re


RUNS = ("20261128-1", "20261129-1", "20261130-1", "20261130-2", "20261201-1")
TIMESTAMP = re.compile(rb"^(?:\xef\xbb\xbf)?(\d\d):(\d\d):(\d\d)\.(\d{3}) ")
COMBAT_HEADER = b"PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
COMBAT_DETAIL = re.compile(rb"PROFILE   combat-part=(\w+) n=(\d+) total=(\d+\.\d+)ms max=(\d+\.\d+)ms peakFrame=(\d+)(\r?\n?)$")
QUIET = {
    "snapshot": (b"[diag] tag=",),
    "environment": (b"Environment state id=", b"[env-vis trap] tag=", b"[env-vis pathing] tag="),
    "damage-credit": (b"Damage credit sent:", b"Damage credit received:", b"Damage credit applied", b"Damage credit recorded:"),
    "companions": (b"COMPANION: local=",),
    "boss": (b"BOSS-SEND-SET n=", b"BOSS-SEND-NOBAR id=", b"BOSS-BAR-HOST id=", b"BOSS-ANIM id=",
             b"BOSS-ROOM-MATCH id=", b"BOSS-HOST-ROOM id=", b"BOSS-LOOP frames=", b"TREADNAUGHT-VISUAL tx=",
             b"boss music host send state=", b"boss music client frame state=", b"DOORLORD-TX seq="),
    "enemy": (b"ENEMY-HEALTH key=", b"FORM-CLIENT tc=", b"[enemy-form] tx id=", b"[enemy-form] rx id=",
              b"replica silhouette id=", b"replica weapon stack id=", b"snap rx #", b"enemy tick: driving",
              b"Enemy laser sync tx=", b"Native explosion sync observed="),
    "party": (b"REMOTE-GUN slot=", b"Heart storage state rev=", b"LOCAL flip-> ", b"[shots-make] send:",
              b"[shots-make] recv:", b"[shots-end] slot="),
    "hud": (b"HUD-PING role=", b"PING-RECV table=", b"PING-PUBLISH table=", b"DROP-INFO win=", b"PICKUP-HIGHLIGHT win="),
    "goop": (b"Goop request: cut=",),
    "impact-audio": (b"[impact-audio] captured=",),
}
GROUP_BY_PREFIX = {prefix: group for group, prefixes in QUIET.items() for prefix in prefixes}
OPTIONAL_PREFIXES = tuple(GROUP_BY_PREFIX)
PUBLICATION = re.compile(rb"^Environment publish id=-?\d+ kind=\d+ (?:destroyed=|triggered[ (]|flamePipeBurst |brazierAction=|mineSwitch |fuseStatus=)")
EMPTY_GOOP = re.compile(rb"^Goop baseline \d+ open for \d+ peer\(s\): 0 cells in ")
LOCKED_DOOR = re.compile(rb"^DOOR: key=-?\d+ locked=1 .*? state=0 .*?(?<!\w)txn=0(?: |$)")
SPIKES = (b"BURST-PLUGIN frame=", b"STALL-OURS frame=")
PROTECTED = (b"PROFILE ", b"ALLOC-ATTR role=", b"SLOW PACKET ", b"RECV-SLOW ", b"FLOOR-NATIVE-ERROR ")
MIMIC_IDLE = re.compile(rb" rejected=0 .* views=0 resources=0 ambiguous=0 pending=0 .* geometryRejected=0 assemblyExpired=0$")
REPLICA_IDLE = re.compile(rb" client=0 tracked=0 views=0 .* unresolved=0 applied=0 .* failed=0 .*?/none:0/skipped:.*?/fail:0/exc:0 ")
QUAD_CLIENT = re.compile(rb"^PAST-QUAD-DIAG local=(\d+) disabled=\1 ")
VARIABLE = re.compile(rb"(?<![A-Za-z])[-+]?(?:0x[0-9a-fA-F]+|\d+)(?:\.\d+)?")
STATS_FIELD = re.compile(rb":([A-Za-z]+)(\d+)(?=[: ]|$)")
STAT_FAULTS = (b"strej", b"pktrej", b"mismatch", b"snaprej", b"drift", b"collectFail", b"nonFinite", b"resend")
METER_FAULTS = (b"mtrej", b"readFail", b"vfxMissing")
GEN_SUMMARY = re.compile(rb"^GEN-DIAG (end=\w+ floor=\d+) .* closed=ready .* distinct=\d+ seq=[0-9A-Fa-f]+ layout=(?!00000000 )[0-9A-Fa-f]+ ")
GEN_DETAIL = re.compile(rb"^GEN-READS (end=\w+ floor=\d+) #\d+ ")
DEATH_TOTAL = re.compile(rb"^STATS-DEATH (floor=\d+ native=-?\d+ participant=[a-f\d]+) totalCredited=True room=(.+)$")
DEATH_ROOM = re.compile(rb"^STATS-ROOM-DEATH (floor=\d+ native=-?\d+) observed=True (participant=[a-f\d]+) room=(.+) boss=False$")
GUN_HANDOFF = re.compile(rb"^REMOTE-GUN-LOOP slot=\d+ vfx deferred to captured replay ")
GOOP_DETAIL = re.compile(rb"^Goop baseline \d+ install frame \d+:([\d.,]+)ms .* gc=0$")
LINK_STATE = re.compile(rb"^LINK tag=\S+ (?:link|status|state)=([^ ]+) peers=(\d+)(?:\s|$)")
DRAGUN_FIELDS = re.compile(rb" (actorMissing|wrongActor|resourceMissing|unresolved|roomMiss|threw|dropped)=(\d+)\b")
DRAGUN_ORDER = (b"actorMissing", b"wrongActor", b"resourceMissing", b"unresolved", b"roomMiss", b"threw", b"dropped")


def ordinary_deaths(path):
    paired = set()
    previous = None
    with path.open("rb") as log:
        for index, line in enumerate(log):
            if b" STATS-DEATH " not in line and previous is None:
                continue
            timestamp = TIMESTAMP.match(line)
            text = line[timestamp.end():].rstrip(b"\r\n") if timestamp else b""
            room = DEATH_ROOM.match(text)
            if previous and room and (room[1] + b" " + room[2], room[3]) == previous:
                paired.update((index - 1, index))
            death = DEATH_TOTAL.match(text)
            previous = death.groups() if death else None
    return paired


def quiet_window(text, millis, state):
    if text.startswith(b"stats st="):
        fields = {key: int(value) for key, value in STATS_FIELD.findall(text)}
        if not all(key in fields for key in STAT_FAULTS + METER_FAULTS + (b"strev", b"mtrev", b"stealthSlots")):
            return None
        signature = (fields[b"strev"], fields[b"mtrev"], fields[b"stealthSlots"],
                     sum(fields[key] for key in STAT_FAULTS), sum(fields[key] for key in METER_FAULTS))
        last_signature, repeat_at = state.get("stats", (None, 0))
        if signature == last_signature and millis < repeat_at:
            return "stats-window"
        state["stats"] = (signature, millis + 60_000)
    elif text.startswith(b"AUDIO-HOOK role="):
        if b" calls=0 " in text:
            if millis < state.get("audio", 0):
                return "audio-idle-window"
            state["audio"] = millis + 120_000
        else:
            state["audio"] = millis
    elif text.startswith(b"GEN-DIAG end="):
        summary = GEN_SUMMARY.match(text)
        state["gen"] = summary[1] if summary else None
    elif text.startswith(b"GEN-READS end="):
        detail = GEN_DETAIL.match(text)
        if detail and detail[1] == state.get("gen"):
            return "generation-success-detail"
    elif GUN_HANDOFF.match(text):
        return "gun-vfx-handoff-detail"
    elif text.startswith(b"replica hand outline id=") and b" created=1 " in text:
        return "replica-outline-success-detail"
    elif text.startswith(b"Goop baseline "):
        sample = GOOP_DETAIL.match(text)
        if sample and float(sample[1].replace(b",", b".")) < 5:
            return "goop-install-detail"
    return None


def status_sample(message):
    if message.startswith(b"Mimic beam sync "):
        return "mimic-repeat", bool(MIMIC_IDLE.search(message))
    if message.startswith(b"replica visuals: "):
        return "replica-repeat", bool(REPLICA_IDLE.search(message))
    if message.startswith(b"PAST-QUAD-DIAG "):
        return "quad-repeat", message.startswith(b"PAST-QUAD-DIAG host=") or bool(QUAD_CLIENT.match(message))
    return None, False


def main():
    parser = argparse.ArgumentParser(description="Measure historical ETGM logs and project default-mode log volume offline.")
    parser.add_argument("root", type=Path)
    parser.add_argument("--prior", action="store_true", help="Replay 2bfa8a48 without the quiet-windows changes.")
    args = parser.parse_args()
    total_rows = total_bytes = total_skipped = total_saved = 0
    prior_rows = prior_bytes = exact_rows = exact_bytes = 0
    quiet_rows = quiet_bytes = 0
    link_kept_rows = link_kept_bytes = dragun_kept_rows = dragun_kept_bytes = 0
    related_rows, related_bytes, protected_rows = Counter(), Counter(), Counter()
    remaining_rows, remaining_bytes, repeat_bytes = Counter(), Counter(), Counter()
    for run in RUNS:
        paths = sorted((args.root / run).rglob("etgm_pid*.log"))
        if not paths:
            parser.error(f"no process logs: {run}")
        rows = size = skipped = saved = process_seconds = spike_seconds = busy_rows = other_rows = 0
        for path in paths:
            last_burst_ms = last_link_ms = None
            link_state, dragun_faults = None, (0,) * len(DRAGUN_ORDER)
            previous_ms, day_ms = 0, 0
            density, spikes = Counter(), set()
            seen, status, quiet = set(), {}, {}
            paired_deaths = ordinary_deaths(path) if not args.prior else set()
            previous_detail = -2
            with path.open("rb") as file:
                for index, line in enumerate(file):
                    rows += 1
                    size += len(line)
                    timestamp = TIMESTAMP.match(line)
                    if timestamp is None:
                        remaining_rows["(continuation/untimestamped)"] += 1
                        remaining_bytes["(continuation/untimestamped)"] += len(line)
                        continue
                    hour, minute, second, millis = map(int, timestamp.groups())
                    millis += ((hour * 60 + minute) * 60 + second) * 1000
                    if previous_ms - millis > 43_200_000:
                        day_ms += 86_400_000
                    previous_ms = millis
                    millis += day_ms
                    second = millis // 1000
                    message = line[timestamp.end():]
                    if not args.prior and message.startswith(b"GEN-DIAG end=") and GEN_SUMMARY.match(message):
                        saved -= len(b" detail=omitted")
                        related_bytes["generation-success-detail"] -= len(b" detail=omitted")
                    density[second] += 1
                    if message.startswith(SPIKES):
                        spikes.add(second)
                        density[second] -= 1
                    if message.startswith(PROTECTED):
                        prefix = next(prefix for prefix in PROTECTED if message.startswith(prefix))
                        protected_rows[prefix.decode().strip()] += 1
                    if not args.prior and message.startswith(b"PROFILE   combat-part="):
                        detail = COMBAT_DETAIL.fullmatch(message)
                        if detail:
                            first = index != previous_detail + 1
                            previous_detail = index
                            packed = len(b",".join(detail.groups()[:5])) + 1
                            if first:
                                packed += timestamp.end() + len(COMBAT_HEADER) + len(detail[6])
                            saved += len(line) - packed
                            skipped += int(not first)
                            related_bytes["combat-window-packed"] += len(line) - packed
                            related_rows["combat-window-packed"] += int(not first)
                    group = None
                    if message.startswith(OPTIONAL_PREFIXES):
                        group = next(group for prefix, group in GROUP_BY_PREFIX.items() if message.startswith(prefix))
                    elif PUBLICATION.match(message) or (message.startswith(b"Environment target id=") and b" found=True" in message):
                        group = "environment"
                    elif EMPTY_GOOP.match(message):
                        group = "goop"
                    elif LOCKED_DOOR.match(message):
                        group = "door-locked-snapshot"
                    elif message.startswith(SPIKES[0]):
                        if last_burst_ms is not None and millis - last_burst_ms < 10_000:
                            group = "burst-resample"
                        else:
                            last_burst_ms = millis
                    elif message.startswith(b"LINK tag="):
                        snapshot = LINK_STATE.match(message)
                        if last_link_ms is None or millis - last_link_ms >= 30_000:
                            last_link_ms = millis
                        elif args.prior or (snapshot and snapshot.groups() == link_state):
                            group = "link-resample"
                        elif snapshot:
                            link_kept_rows += 1
                            link_kept_bytes += len(line)
                            last_link_ms = millis
                        link_state = snapshot.groups() if snapshot else None
                    elif args.prior and message.startswith(b"dragun-intro apply ok="):
                        group = "boss"
                    elif message.startswith(b"dragun-intro apply ok="):
                        counters = dict(DRAGUN_FIELDS.findall(message))
                        if all(key in counters for key in DRAGUN_ORDER if key != b"unresolved"):
                            faults = tuple(int(counters.get(key, 0)) for key in DRAGUN_ORDER)
                            if faults == dragun_faults:
                                group = "dragun-idle-or-unchanged"
                            else:
                                dragun_kept_rows += 1
                                dragun_kept_bytes += len(line)
                            dragun_faults = faults
                    if group is not None:
                        prior_rows += 1
                        prior_bytes += len(line)
                    else:
                        text = message.rstrip(b"\r\n")
                        prefix = next((prefix for prefix in PROTECTED if text.startswith(prefix)), None)
                        if prefix is None:
                            prefix = VARIABLE.sub(b"#", b" ".join(text.split(None, 3)[:3])).split(b"=", 1)[0]
                        family = prefix.decode("utf-8", errors="replace").strip()
                        remaining_rows[family] += 1
                        remaining_bytes[family] += len(line)
                        if text in seen:
                            exact_rows += 1
                            exact_bytes += len(line)
                            repeat_bytes[family] += len(line)
                        else:
                            seen.add(text)
                        if text.startswith((b"Session START.", b"FLOOR-FINGERPRINT end=")):
                            status.pop("mimic-repeat", None)
                            status.pop("quad-repeat", None)
                            if args.prior:
                                status.pop("replica-repeat", None)
                            quiet.pop("stats", None)
                        channel, eligible = status_sample(text)
                        if channel is not None:
                            last_text, repeat_at = status.get(channel, (None, 0))
                            if eligible and last_text == text and millis < repeat_at:
                                group = channel
                            else:
                                status[channel] = (text if eligible else None, millis + 120_000)
                        if group is None and not args.prior:
                            group = "credited-death-detail" if index in paired_deaths else quiet_window(text, millis, quiet)
                            if group is not None:
                                quiet_rows += 1
                                quiet_bytes += len(line)
                    if group is not None:
                        skipped += 1
                        saved += len(line)
                        related_rows[group] += 1
                        related_bytes[group] += len(line)
            process_seconds += len(density)
            spike_seconds += len(spikes)
            busy_rows += sum(density[second] for second in spikes)
            other_rows += sum(count for second, count in density.items() if second not in spikes)
        total_rows += rows
        total_bytes += size
        total_skipped += skipped
        total_saved += saved
        busy_mean = busy_rows / max(1, spike_seconds)
        other_mean = other_rows / max(1, process_seconds - spike_seconds)
        print(f"{run} files={len(paths)} observedRows={rows} observedBytes={size}"
              f" projectedRows={rows - skipped} (-{skipped / rows:.2%}) projectedBytes={size - saved} (-{saved / size:.2%})"
              f" spikeSeconds={spike_seconds} otherLogsPerLoggedSecond={busy_mean:.1f}/{other_mean:.1f}")
    print("HISTORICAL_ESTIMATE onlyArchivedRows=true newDiagnosticsAfterFreedRateLimit=unobservable")
    print(f"TOTAL observedRows={total_rows} observedBytes={total_bytes}"
          f" projectedRows={total_rows - total_skipped} (-{total_skipped / total_rows:.2%})"
          f" projectedBytes={total_bytes - total_saved} (-{total_saved / total_bytes:.2%})")
    print(f"INCREMENT rows={total_skipped - prior_rows} bytes={total_saved - prior_bytes}"
          f" bytePercentagePoints={(total_saved - prior_bytes) * 100 / total_bytes:.4f}")
    print(f"QUIET_WINDOWS_INCREMENT rows={quiet_rows} bytes={quiet_bytes}"
          f" bytePercentagePoints={quiet_bytes * 100 / total_bytes:.4f}")
    print(f"RESTORED linkStateOrPeersRows={link_kept_rows} linkBytes={link_kept_bytes}"
          f" dragunFailureChangesRows={dragun_kept_rows} dragunBytes={dragun_kept_bytes}")
    print(f"EXACT_DUPLICATE_UPPER_BOUND rows={exact_rows} bytes={exact_bytes}"
          f" bytePercentagePoints={exact_bytes * 100 / total_bytes:.2f}"
          " includesProtectedAndRecurringTransitions=true")
    for family, size in remaining_bytes.most_common(15):
        print(f"BASELINE_RESIDUAL family={family!r} rows={remaining_rows[family]} bytes={size} exactRepeatBytes={repeat_bytes[family]}")
    for group, reduction in related_bytes.most_common():
        print(f"SOURCE {group} skippedRows={related_rows[group]} skippedBytes={reduction}")
    print(f"PROTECTED {dict(protected_rows)}")


if __name__ == "__main__":
    main()
