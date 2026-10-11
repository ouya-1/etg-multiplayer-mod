"""Verify frozen player-shot product paths and compiled faults, not native execution."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

PROJECT = Path(__file__).resolve().parents[1]
PWSH = Path(r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe")
SOURCES = (
    "EtgMultiplayerPlayerShots.cs", "EtgMultiplayerProjectiles.cs", "EtgMultiplayerWorld.cs",
    "EtgMultiplayerMod.cs", "EtgMultiplayerIdentity.cs", "EtgMultiplayerSession.cs",
    "EtgMultiplayerProtocol.cs", "EtgMultiplayerCombat.cs", "EtgMultiplayerBlanks.cs",
    "EtgMultiplayerReliableStream.cs",
)
LEASE = "EtgMultiplayerPlayerShotLease.cs"
SUPPORT = ("test_player_shot_lease.ps1", "PlayerShotLeaseTests.cs")
SPAN_VERIFIER = PROJECT / "tests/verify_player_shot_spans.ps1"
CHANGED = {
    "EtgMultiplayerPlayerShots.cs", "EtgMultiplayerMod.cs", "EtgMultiplayerIdentity.cs",
    "EtgMultiplayerSession.cs", "EtgMultiplayerProtocol.cs",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def identity(path):
    return {"path": str(path.resolve()), "sha256": digest(path)}


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def shell(script, args, log, expected=0):
    command = [str(PWSH), "-NoProfile", "-File", str(script), *map(str, args)]
    with log.open("wb") as stream:
        result = subprocess.run(command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT)
    require(result.returncode == expected, f"Command failed ({result.returncode}): {log}")
    return {"command": command, "exit": result.returncode, "log": identity(log)}


def verify_compilation(directory, result, name, has_lease, identity_probe=False, has_identity=False):
    names = ["PlayerShotProductPaths.cs", "EtgMultiplayerProtocol.cs",
             "EtgMultiplayerReliableStream.cs", "PlayerShotLeaseTests.cs"]
    if has_lease:
        names.append(LEASE)
    if identity_probe:
        names.append("IdentityAnnouncementTests.cs")
        if has_identity:
            names.append("EtgMultiplayerIdentityAnnouncements.cs")
    # Preserve the runner's WINDIR spelling; no other argument is normalized.
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    exe = directory / "PlayerShotLeaseTests.exe"
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", f"/out:{exe}",
               *(str(directory / filename) for filename in names)]
    defines = (["PLAYER_SHOT_LEASE"] if has_lease else [])
    if identity_probe:
        defines.append("IDENTITY_ANNOUNCEMENT_PROBE")
        if has_identity:
            defines.append("IDENTITY_ANNOUNCEMENT_WIRE")
    if defines:
        command.append("/define:" + ";".join(defines))
    require(result["compileCommand"] == command, f"{name}: exact compiler command")
    compiler_identity = {"path": str(compiler), "sha256": digest(compiler)}
    require(result["compiler"] == compiler_identity, f"{name}: compiler identity")
    require(result["compiledInputs"] == [identity(directory / filename) for filename in names],
            f"{name}: compiled input identities")
    require(result["executable"] == identity(exe), f"{name}: executable identity")
    return compiler_identity


def read_run(directory, out, name, failure, source, has_lease, identity_probe=False,
             has_identity=False, checks=61):
    result = load(directory / "result.json")
    manifest = load(directory / "inputs.json")
    support = SUPPORT + (("IdentityAnnouncementTests.cs",) if identity_probe else ())
    names = set(SOURCES + support + ((LEASE,) if has_lease else ())
                + (("EtgMultiplayerIdentityAnnouncements.cs",) if has_identity else ()))
    require(len(manifest) == len(names) and {Path(row["snapshot"]).name for row in manifest} == names,
            f"{name}: frozen input set")
    for row in manifest:
        path = Path(row["snapshot"])
        original = (PROJECT / "tests" if path.name in support else source) / path.name
        require(path.parent == directory and Path(row["source"]) == original
                and digest(path) == row["sha256"] == digest(original), f"{name}: input identity {path}")
    require(result["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
            and result["compileExit"] == 0 and result["testExit"] == int(failure)
            and result["expectedFailure"] is failure and result["hasLease"] is has_lease
            and Path(result["source"]) == source and Path(result["out"]) == directory
            and result["nativeUnityExecution"] is False and result["harmonyExecution"] is False,
            f"{name}: run status and boundary")
    if identity_probe:
        require(result["identityProbe"] is True and result["hasIdentity"] is has_identity,
                f"{name}: explicit identity fixture variant")
    protocol = (directory / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
    revisions = re.findall(r"public const byte Revision = (\d+);", protocol)
    revision = 129 if has_identity else (128 if has_lease else 127)
    require(revisions == [str(revision)], f"{name}: explicit wire revision")
    compiler = verify_compilation(directory, result, name, has_lease, identity_probe, has_identity)
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in cases if line.startswith("FAIL ")]
    prefix = "IDENTITY-ANNOUNCEMENT" if identity_probe else "PLAYER-SHOT-LEASE"
    summary = [line for line in lines if line.startswith(prefix + " ")]
    require(len(cases) == result["checks"] == checks and len({line[5:] for line in cases}) == checks,
            f"{name}: complete unique {checks} checks")
    require(summary == result["summary"] == [f"{prefix} checks={checks} failures={len(failures)}"],
            f"{name}: exact summary")
    require(failures == result["failures"] and bool(failures) is failure, f"{name}: counterexamples")
    span_path = out / (name + "-spans.json")
    span_args = ["-Run", directory, "-Out", span_path] + (["-IdentityProbe"] if identity_probe else [])
    receipt = shell(SPAN_VERIFIER, span_args, out / (name + "-spans.log"))
    spans = load(span_path)
    require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
            and spans["contractVersion"] == (2 if identity_probe else 1)
            and spans["memberCount"] == len(spans["members"]),
            f"{name}: exact source projection")
    require(spans["verifier"] == identity(SPAN_VERIFIER)
            and digest(SPAN_VERIFIER) == digest(out / SPAN_VERIFIER.name), f"{name}: frozen verifier")
    require(spans["manifest"] == identity(directory / "spans.json")
            and spans["generated"] == identity(directory / "PlayerShotProductPaths.cs"),
            f"{name}: extraction identities")
    expected_parser = [PROJECT / "tools/sync_audit/bin/Debug/net8.0" / filename for filename in
                       ("Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll")]
    require(spans["parser"] == [identity(path) for path in expected_parser], f"{name}: exact parser inputs")
    return {
        "result": identity(directory / "result.json"), "manifest": identity(directory / "inputs.json"),
        "log": identity(directory / "test.log"), "compileLog": identity(directory / "compile.log"),
        "executable": result["executable"], "spans": identity(span_path), "spanReceipt": receipt,
        "compiler": compiler, "parser": spans["parser"], "checks": len(cases), "failures": failures,
        "caseNames": [line[5:] for line in cases], "inputs": {filename: digest(directory / filename) for filename in names},
    }


def verify_whole_build(directory, source_before, after, out, *, expected_count=282,
                       baseline_count=281, added=LEASE, changed=CHANGED, tested=SOURCES + (LEASE,)):
    result = load(directory / "result.json")
    require(result["compileExit"] == 0 and result["nativeRuntime"] is False, "whole build: offline compile status")
    sources = result["sources"]
    current = set((PROJECT / "src").glob("*.cs"))
    require(len(sources) == len(current) == expected_count
            and {Path(row["path"]) for row in sources} == current, "whole build: complete current source set")
    managed = PROJECT.parent / "EtG_Data/Managed"
    core = PROJECT.parent / "BepInEx/core"
    refs = [managed / name for name in (
        "mscorlib.dll", "System.dll", "System.Core.dll", "Assembly-CSharp.dll",
        "Assembly-CSharp-firstpass.dll", "PlayMaker.dll", "UnityEngine.dll",
        "UnityEngine.CoreModule.dll", "UnityEngine.ImageConversionModule.dll",
        "UnityEngine.PhysicsModule.dll", "UnityEngine.Physics2DModule.dll",
        "UnityEngine.IMGUIModule.dll", "UnityEngine.ParticleSystemModule.dll",
        "UnityEngine.TextRenderingModule.dll", "UnityEngine.JSONSerializeModule.dll",
    )] + [core / "BepInEx.dll", core / "0Harmony.dll"]
    require([Path(row["path"]) for row in result["references"]] == refs, "whole build: genuine API reference set")
    compiler = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe")
    artifact = directory / "EtgMultiplayerMod.dll"
    response = directory / "compile.rsp"
    require(result["command"] == [str(compiler), "-noconfig", "@" + str(response)],
            "whole build: exact compiler command")
    require(Path(result["compiler"]["path"]) == compiler
            and Path(result["artifact"]["path"]) == artifact
            and Path(result["response"]["path"]) == response
            and Path(result["runner"]["path"]) == PROJECT / "tools/sync_implementation.ps1"
            and Path(result["log"]["path"]) == directory / "compile.log", "whole build: descriptor paths")
    descriptors = [result[key] for key in ("compiler", "artifact", "response", "runner", "log")]
    for row in sources + result["references"] + descriptors:
        path = Path(row["path"])
        require(digest(path) == row["sha256"] and path.stat().st_size == row["size"],
                f"whole build: input/output identity {path}")
    arguments = ["-nologo", "-utf8output", "-codepage:65001", "-langversion:5", "-optimize+",
                 "-nostdlib+", "-target:library", "-out:" + str(artifact)]
    arguments += ["-r:" + str(path) for path in refs] + [row["path"] for row in sources]
    require(response.read_text(encoding="utf-8-sig").splitlines() == ['"' + arg + '"' for arg in arguments],
            "whole build: exact response file")
    before_names = {path.name for path in source_before.glob("*.cs")}
    additions = set() if added is None else {added}
    require(len(before_names) == baseline_count and not (before_names & additions)
            and {path.name for path in current} == before_names | additions,
            "whole build: original baseline plus exact declared additions")
    differences = {path.name for path in current if path.name in before_names
                   and digest(path) != digest(source_before / path.name)}
    require(differences == changed, "whole build: exact edited source surface")
    for name in tested:
        require(digest(PROJECT / "src" / name) == after["inputs"][name], f"whole build: tested product source {name}")
    freeze = out / "full-source"
    freeze.mkdir()
    snapshots = []
    for row in sources:
        path = Path(row["path"])
        destination = freeze / path.name
        shutil.copy2(path, destination)
        require(digest(destination) == row["sha256"], f"whole build: frozen source {path}")
        snapshots.append({"source": row, "snapshot": identity(destination)})
    write_json(freeze / "inputs.json", snapshots)
    return {"result": identity(directory / "result.json"), "artifact": result["artifact"],
            "response": result["response"], "compiler": result["compiler"], "references": result["references"],
            "sourceCount": len(sources), "editedSources": sorted(differences), "addedSource": added,
            "sourceFreeze": identity(freeze / "inputs.json")}


SHOTS = "EtgMultiplayerPlayerShots.cs"
MUTANTS = (
    ("relay-origin", SHOTS, "RelayPlayerShotPacket", "epoch, session, binding);",
     "epoch, session, LocalOriginBinding());", "relay preserves originating lease rather than host origin"),
    ("registered-lease", LEASE, None, "&& ReferenceEquals(current, lease) && PlayerShotOwnerContextCurrent(lease);",
     "&& PlayerShotOwnerContextCurrent(lease);", "owner-local retirement stops old batch without retiring replacement lease"),
    ("context-lifetime", LEASE, None, "|| !ReferenceEquals(lease.lifetime, playerShotLifetime)\n", "",
     "same metadata clear cannot rebind an admitted packet after retirement callback"),
    ("context-wire", LEASE, None, "|| lease.session != wireSessionId || lease.epoch != sessionEpoch",
     "|| lease.epoch != sessionEpoch", "render retires stale wire lease"),
    ("context-epoch", LEASE, None, "|| lease.session != wireSessionId || lease.epoch != sessionEpoch",
     "|| lease.session != wireSessionId", "render retires stale epoch lease"),
    ("context-floor", LEASE, None, "|| lease.floor != (IsClient ? myFloor : hostFloorCounter)\n", "",
     "render retires stale floor lease"),
    ("context-owner", LEASE, None, "ReferenceEquals(lease.owner, owner)", "true", "render retires stale owner lease"),
    ("context-binding", LEASE, None, "owner.originBinding == lease.binding", "true", "render retires stale binding lease"),
    ("context-recovery", LEASE, None,
     "(IsClient ? !ClientRecoveryBlocked : !owner.recoveryRequired && !owner.transportRecoveryPending)", "true",
     "render retires stale recovery lease"),
    ("context-host", LEASE, None, "(IsClient && !lease.host.Equals(manualPeer))", "false", "render retires stale host lease"),
    ("admitted-origin", LEASE, None, "currentEnvelopeBinding != binding || owner == null", "owner == null",
     "client rejects outer-origin before mutation"),
    ("retired-end-latch", LEASE, None,
     "endedTeammateShots.RemoveWhere(delegate(ulong key) { return (int)(key >> 32) == slot; });", "",
     "departed owner's end does not block new seat owner id reuse"),
    ("retire-before-detach", LEASE, None,
     """List<KeyValuePair<ulong, PlayerShot>> retiring =
                new List<KeyValuePair<ulong, PlayerShot>>(teammateShots);
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                {
                    teammateShots.Remove(pair.Key);
                    teammateShotsEnded++;
                }
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                    DestroyPlayerShotVisual(pair.Value);""",
     """foreach (KeyValuePair<ulong, PlayerShot> pair in
                new List<KeyValuePair<ulong, PlayerShot>>(teammateShots))
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                    DestroyTeammateShot(pair.Key, pair.Value);""",
     "owner retirement detaches every old shot before native callbacks can replace another id"),
    ("stale-render-retirement", SHOTS, "TickTeammateShot",
     """if (!teammateShots.TryGetValue(key, out current) || !ReferenceEquals(current, shot)) return;
            if (!PlayerShotOwnerCurrent(shot.ownerLease))""", "if (!PlayerShotRenderCurrent(key, shot))",
     "stale render snapshot cannot retire replacement in same owner lease"),
    ("origin-retirement", "EtgMultiplayerIdentity.cs", "ReleasePeerOrigin", "RetirePlayerShotPeer(peer);", "",
     "connection origin release retires only departing owner"),
    ("roster-retirement", "EtgMultiplayerSession.cs", "RemoveRemotePlayer", "RetirePlayerShotPeer(removed);", "",
     "roster departure retires only exact owner's visuals immediately"),
    ("frame-batch-lease", SHOTS, "HandlePlayerShots", "if (!PlayerShotOwnerCurrent(lease)) return false;", "",
     "frame batch stops after casing callback retires its lease"),
    ("end-batch-lease", SHOTS, "HandlePlayerShotEnds", "if (!PlayerShotOwnerCurrent(lease)) return false;", "",
     "end batch stops after destruction callback retires its lease"),
    ("send-after-retirement", SHOTS, "RelayPlayerShotPacket", "if (!PlayerShotOwnerCurrent(lease)) return;", "",
     "relay stops remaining recipients after lease retirement during send"),
    ("live-fanout", SHOTS, "RelayPlayerShotPacket", "new List<Peer>(peers.Values)", "peers.Values",
     "relay does not send old fanout to replacement recipient or invalidate iteration"),
    ("fanout-identity", SHOTS, "RelayPlayerShotPacket", "&& ReferenceEquals(recipient, current)", "",
     "relay does not send old fanout to replacement recipient or invalidate iteration"),
    ("end-retag", LEASE, None, "if (packet == null || !ReferenceEquals(expected, localPlayerShotOwner)) return null;",
     "if (packet == null) return null;", "old pending end cannot be retagged into a floor changed by frame send"),
    ("admission-retag", LEASE, None, "owner = owner, session = session,", "owner = owner, session = wireSessionId,",
     "retirement callback cannot retag admitted packet into changed wire session"),
    ("clear-lifetime", SHOTS, "ClearPlayerShotState", "playerShotLifetime = new object();", "",
     "same metadata clear cannot rebind an admitted packet after retirement callback"),
)


def mutate(path, member, old, new, spans):
    raw = path.read_bytes()
    encoded = raw.decode("utf-8-sig").encode("utf-16-le")
    start, length = 0, len(encoded) // 2
    if member:
        rows = [row for row in spans["members"] if row["member"] == member
                and Path(row["source"]["path"]).name == path.name and row["kind"] == "member"]
        require(len(rows) == 1, f"Mutation member is not unique: {path.name} {member}")
        start, length = rows[0]["start"], rows[0]["length"]
    original = encoded[start * 2:(start + length) * 2].decode("utf-16-le")
    normalized = original.replace("\r\n", "\n")
    require(normalized.count(old) == 1, f"Mutation anchor is not unique: {path.name} {member} {old}")
    replaced = normalized.replace(old, new)
    if "\r\n" in original:
        replaced = replaced.replace("\n", "\r\n")
    encoded = encoded[:start * 2] + replaced.encode("utf-16-le") + encoded[(start + length) * 2:]
    path.write_bytes((b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b"") + encoded.decode("utf-16-le").encode("utf-8"))
    return {"member": member, "old": old, "new": new, "start": start, "length": length,
            "mutatedSpanLineEndings": "CRLF" if "\r\n" in original else "LF"}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    parser.add_argument("--source-before", type=Path, required=True)
    parser.add_argument("--build", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    before, after, source_before, build, out = (path.resolve() for path in
        (args.before, args.after, args.source_before, args.build, args.out))
    out.mkdir()
    for path in (Path(__file__), SPAN_VERIFIER):
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "harmonyExecution": False,
        "mutations": [], "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()),
        "python": identity(Path(sys.executable)), "powershell": identity(PWSH), "windir": os.environ["WINDIR"],
        "before": str(before), "after": str(after), "sourceBefore": str(source_before),
        "build": str(build), "out": str(out)},
    }
    try:
        left = read_run(before, out, "before", True, source_before, False)
        right = read_run(after, out, "after", False, PROJECT / "src", True)
        result["before"], result["after"] = left, right
        require(left["caseNames"] == right["caseNames"] and left["compiler"] == right["compiler"],
                "Before/after case order and compiler contract")
        require(len(left["failures"]) == 45, "Original baseline counterexample count")
        require({name for name in SOURCES + SUPPORT if left["inputs"][name] != right["inputs"][name]} == CHANGED,
                "Before/after exact source changes with identical fixture and runner")
        result["wholeBuild"] = verify_whole_build(build, source_before, right, out)
        require(result["wholeBuild"]["compiler"]["sha256"] == right["compiler"]["sha256"],
                "Whole build and product fixture compiler binary")
        spans = load(after / "spans.json")
        for name, filename, member, old, new, counterexample in MUTANTS:
            source = out / ("source-" + name)
            source.mkdir()
            for item in SOURCES + (LEASE,):
                shutil.copy2(after / item, source / item)
            change = mutate(source / filename, member, old, new, spans)
            run = out / ("mutant-" + name)
            receipt = shell(PROJECT / "tests/test_player_shot_lease.ps1",
                            ["-Source", source, "-Out", run, "-ExpectFailure"], out / (name + ".log"))
            reviewed = read_run(run, out, name, True, source, True)
            require(reviewed["caseNames"] == right["caseNames"] and reviewed["compiler"] == right["compiler"],
                    f"{name}: same cases and compiler")
            require({item for item in right["inputs"] if reviewed["inputs"][item] != right["inputs"][item]} == {filename},
                    f"{name}: exact isolated source mutation")
            require("FAIL " + counterexample in reviewed["failures"], f"{name}: intended product counterexample")
            result["mutations"].append({"name": name, "source": identity(source / filename),
                                        "change": change, "receipt": receipt, "review": reviewed})
            print("MUTATION REJECTED " + name, flush=True)
        require(digest(Path(__file__)) == digest(out / Path(__file__).name), "Frozen review identity")
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
        print("PLAYER_SHOT_LEASE_REVIEW " + str(out), flush=True)
    except Exception as error:
        result["failure"] = repr(error)
        raise
    finally:
        write_json(out / "result.json", result)


if __name__ == "__main__":
    main()
