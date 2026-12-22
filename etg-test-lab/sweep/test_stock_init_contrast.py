"""Compare native grant evidence; standalone/legacy/mismatched documents are inconclusive."""
import copy
import json
import math
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

IDS = [35, 752, 753, 754]
UNKNOWN, DEFECT, TRIGGER, BAD = ("INCONCLUSIVE", "VANILLA_PROTOTYPE_DEFECT",
                                "MOD_TRIGGERED", "FIXTURE_INVALID")
STOCK, MOD = "fixture_without_multiplayer", "fixture_with_multiplayer"
PROTOCOL = "pilot-fresh/native-AddGunToInventory(prefab,true)/v2"
UUID = r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}"

def unique(pairs):
    d = {}
    for k, v in pairs:
        if k in d:
            raise ValueError("duplicate key: " + k)
        d[k] = v
    return d

def decode(text):
    return json.loads(text, object_pairs_hook=unique,
                      parse_constant=lambda x: (_ for _ in ()).throw(ValueError(x)))

def present(s):
    return type(s) is str and bool(s.strip())

def mvid(s):
    return present(s) and re.fullmatch(UUID, s) and int(s.replace("-", ""), 16) != 0

def coord(s):
    try:
        return type(s) is str and math.isfinite(float(s))
    except (ValueError, OverflowError):
        return False

def attach(x):
    if not {"frameAttachRecords", "attachPoints", "primaryHand"} <= x.keys():
        return False
    r, names, hand = x["frameAttachRecords"], x["attachPoints"], x["primaryHand"]
    # Retain null/empty in raw evidence; neither supplies actual per-frame records.
    return (type(names) is list and type(r) is list and bool(r) and any(isinstance(i, dict) for i in r)
            and len(r) == len(names)
            and all((n is None and item is None) or
                    (isinstance(item, dict) and "name" in item and item["name"] == n
                     and (n is None or present(n)) and all(coord(item.get(k)) for k in ("x", "y")))
                    for n, item in zip(names, r))
            and hand is ("PrimaryHand" in names))

def row(x):
    if not isinstance(x, dict) or not attach(x):
        return False
    if not (type(x.get("id")) is int and x["id"] in IDS and
            x.get("role") == ("positive_control" if x["id"] == 35 else "excluded_prototype")
            and type(x.get("player")) is int and x["player"] != 0 and present(x.get("state"))
            and present(x.get("collection")) and type(x.get("frame")) is int and x["frame"] >= 0
            and type(x.get("ok")) is bool):
        return False
    fields = ("exceptionType", "exceptionMessage", "exception", "stack")
    if not all(k in x for k in fields):
        return False
    if x["ok"]:
        return all(x[k] is None for k in fields)
    return all(x[k] is None for k in fields) or all(present(x[k]) for k in fields)

def native_failure(x):
    if x["ok"] or x["exceptionType"] != "System.NullReferenceException":
        return False
    stack = x["stack"].replace("\r\n", "\n").strip()
    body = x["exception"].replace("\r\n", "\n").strip()
    msg = x["exceptionMessage"].strip()
    if not msg or body != x["exceptionType"] + ": " + msg + "\n" + x["stack"].replace("\r\n", "\n").rstrip():
        return False
    lines = [line.strip() for line in stack.splitlines()]
    if len(lines) < 4 or re.search(r"\bstack(?:[\s_-]*trace)?[\s:_-]+truncated\b|\btruncated[\s:_-]+stack\b", stack, re.I):
        return False
    methods = ("Gun.Initialize", "GunInventory.CreateGunForAdd", "GunInventory.AddGunToInventory")
    frame = lambda m, tail=r"(?:\s+.*)?": r"(?:at\s+)?" + re.escape(m) + r"\s*\([^\r\n()]*\)" + tail
    location = r"(?:\s+\[0x[0-9a-fA-F]{5,8}\])?(?:\s+in\s+[^\r\n]+?:(?:line\s+)?[0-9]+|\s+\(at\s+[^\r\n]+:[0-9]+\))?"
    # The final catch-site frame is externally observable proof that the chain wasn't cut at AddGun.
    return (all(re.fullmatch(frame(m), s) for m, s in zip(methods, lines))
            and re.fullmatch(frame("GunInitControl.Tick", location), lines[-1]) is not None
            and all(re.fullmatch(r"(?:at\s+)?[\w.<>+:\x60]+\s*\([^\r\n()]*\)(?:\s+.*)?", s) for s in lines))

def headers(d, mode):
    return (isinstance(d, dict) and type(d.get("schema")) is int and d["schema"] == 2
            and d.get("mode") == mode and d.get("protocol") == PROTOCOL
            and mvid(d.get("gameMvid")) and present(d.get("unityVersion"))
            and "modMvid" in d and (d["modMvid"] is None if mode == STOCK else mvid(d["modMvid"]))
            and type(d.get("cases")) is list)

def full(d):
    xs = d["cases"]
    return (len(xs) == 4 and all(row(x) for x in xs) and [x["id"] for x in xs] == IDS
            and len({x["player"] for x in xs}) == 4 and len({x["state"] for x in xs}) == 1)

def classify(stock, mod=None):
    if not headers(stock, STOCK):
        return UNKNOWN
    if stock["cases"] and row(stock["cases"][0]) and stock["cases"][0]["id"] == 35 and not stock["cases"][0]["ok"]:
        return BAD
    if not (headers(mod, MOD) and full(stock) and full(mod)):
        return UNKNOWN
    a, b = stock["cases"], mod["cases"]
    if not b[0]["ok"]:
        return BAD
    if (any(stock[k] != mod[k] for k in ("gameMvid", "unityVersion", "protocol"))
            or any(any(x[k] != y[k] for k in ("state", "collection", "frame", "frameAttachRecords"))
                   for x, y in zip(a, b)) or not all(native_failure(x) for x in b[1:])):
        return UNKNOWN
    if all(x["ok"] for x in a[1:]):
        return TRIGGER
    if all(native_failure(x) and x["exceptionMessage"] == y["exceptionMessage"] for x, y in zip(a[1:], b[1:])):
        return DEFECT
    return UNKNOWN

class ContrastTests(unittest.TestCase):
    def setUp(self):
        self.a = dict(schema=2, mode=STOCK, protocol=PROTOCOL, gameMvid="12345678-1234-1234-1234-123456789abc",
                      unityVersion="2017.4.test", modMvid=None, cases=[])
        for i in IDS:
            self.a["cases"].append(dict(id=i, role="positive_control" if i == 35 else "excluded_prototype",
                player=i+10, state="Pilot:89:89:-1", collection="test", frame=i, attachPoints=["PrimaryHand"],
                frameAttachRecords=[dict(name="PrimaryHand", x="0.5", y="0")], primaryHand=True,
                ok=True, exceptionType=None, exceptionMessage=None, exception=None, stack=None))
        self.b = copy.deepcopy(self.a)
        self.b.update(mode=MOD, modMvid="98765432-1234-1234-1234-123456789abc")
        for x in self.b["cases"][1:]:
            self.failgun(x)

    @staticmethod
    def failgun(x):
        s = "  at Gun.Initialize (GameActor p)\n  at GunInventory.CreateGunForAdd (Gun g)\n  at GunInventory.AddGunToInventory (Gun g, bool q)\n  at GunInitControl.Tick (GameManager gm)"
        x.update(ok=False, exceptionType="System.NullReferenceException", exceptionMessage="sample",
                 exception="System.NullReferenceException: sample\n"+s, stack=s)

    def test_mod_absent(self):
        self.assertEqual(classify(self.a), UNKNOWN)
        for x in self.a["cases"][1:]:
            self.failgun(x)
        self.assertEqual(classify(self.a), UNKNOWN)

    def test_cli_stock_only(self):
        p = subprocess.run([sys.executable, "-S", "-B", __file__, "-"], input=json.dumps(self.a),
                           text=True, capture_output=True)
        self.assertEqual((p.returncode, p.stdout.strip(), p.stderr), (2, UNKNOWN, ""))

    def test_matched(self):
        self.assertEqual(classify(self.a, self.b), TRIGGER)
        for x in self.a["cases"][1:]:
            self.failgun(x)
        self.assertEqual(classify(self.a, self.b), DEFECT)

    def test_truncated(self):
        for x in self.a["cases"][1:]:
            self.failgun(x)
            x["stack"] = x["stack"].rsplit("\n", 1)[0]
            x["exception"] = x["exception"].rsplit("\n", 1)[0]
        self.assertEqual(classify(self.a, self.b), UNKNOWN)

    def assert_cli_partial_tail(self, bad):
        good = " [0x0002a] in <filename unknown>:0"
        for x in self.a["cases"][1:] + self.b["cases"][1:]:
            self.failgun(x)
            for k in ("stack", "exception"):
                x[k] += good
        self.assertEqual(classify(self.a, self.b), DEFECT)
        for k in ("stack", "exception"):
            x = self.a["cases"][1]
            x[k] = x[k][:-len(good)] + bad
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as tmp:
            mod = Path(tmp) / "matched.json"
            mod.write_text(json.dumps(self.b), encoding="utf-8")
            p = subprocess.run([sys.executable, "-S", "-B", __file__, "-", str(mod)],
                               input=json.dumps(self.a), text=True, capture_output=True)
        self.assertEqual((p.returncode, p.stdout, p.stderr), (2, UNKNOWN + "\n", ""))

    def test_cli_explicit_stack_truncated(self):
        self.assert_cli_partial_tail(" [0x0002a] in <filename unknown>:0 [stack truncated]")

    def test_cli_truncated_final_il_offset(self):
        self.assert_cli_partial_tail(" [0x0002")

    def test_complete_final_locations(self):
        x = copy.deepcopy(self.b["cases"][1])
        for suffix in ("", " [0x0002a]", " [0x0002a] in <filename unknown>:0",
                       r" in C:\fixture (old)\Gun.cs:line 42", " (at Assets/Scripts/Gun.cs:42)"):
            with self.subTest(suffix=suffix):
                self.failgun(x)
                for k in ("stack", "exception"):
                    x[k] += suffix
                self.assertTrue(native_failure(x))

    def test_missing_records(self):
        for x in self.a["cases"][1:]:
            self.failgun(x)
            del x["frameAttachRecords"]
        self.assertEqual(classify(self.a, self.b), UNKNOWN)

    def test_null_empty_frame_tables(self):
        for names, records in ((None, None), ([], []), ([None], [None])):
            a = copy.deepcopy(self.a)
            for x in a["cases"][1:]:
                self.failgun(x)
                x.update(attachPoints=names, frameAttachRecords=records, primaryHand=False)
            self.assertEqual(classify(a, self.b), UNKNOWN)

    def test_control_unsuccessful_without_exception(self):
        self.a["cases"][0]["ok"] = False
        self.assertEqual(classify(self.a, self.b), BAD)

    def test_missing_exception_body(self):
        for x in self.a["cases"][1:]:
            self.failgun(x)
            x["exception"] = x["stack"]
        self.assertEqual(classify(self.a, self.b), UNKNOWN)

    def test_role_version_grant(self):
        for k, v in (("mode", STOCK), ("gameMvid", self.b["modMvid"]), ("protocol", "scan"),
                     ("modMvid", None), ("unityVersion", "different")):
            self.assertEqual(classify(self.a, dict(self.b, **{k:v})), UNKNOWN)
        for k, v in (("id", 35), ("role", "positive_control"), ("player", 45), ("state", "other"),
                     ("frame", True), ("ok", "true"), ("primaryHand", False), ("frameAttachRecords", [])):
            b = copy.deepcopy(self.b)
            b["cases"][1][k] = v
            self.assertEqual(classify(self.a, b), UNKNOWN, k)

    def test_bad_control_mixed(self):
        self.failgun(self.a["cases"][1])
        self.assertEqual(classify(self.a, self.b), UNKNOWN)
        self.failgun(self.a["cases"][0])
        self.assertEqual(classify(self.a, self.b), BAD)

    def test_json(self):
        for raw in ('{"a":1,"a":1}', '{', '{"x":NaN}'):
            with self.assertRaises(ValueError):
                decode(raw)

    def test_real_runner_path_guard(self):
        src = Path(__file__).resolve().parents[1] / "live/stock-control/run_gun_init_control.ps1"
        # Import only the actual function definitions via AST; NEVER execute the runner.
        cmd = r"""
$ErrorActionPreference='Stop'
$t=$null; $e=$null
$a=[Management.Automation.Language.Parser]::ParseFile($env:GUARD_SCRIPT,[ref]$t,[ref]$e)
if($e.Count){throw 'parse failed'}
foreach($n in 'PhysicalPath','LocalPath','Inside','AssertSeparate') {
 $f=$a.Find({param($i) $i -is [Management.Automation.Language.FunctionDefinitionAst] -and $i.Name -eq $n},$true)
 if(!$f){throw $n}; . ([scriptblock]::Create($f.Extent.Text))
}
$p=(Get-Item .).FullName
foreach($bad in ($p+'\'),($p+'/'),($p.ToUpperInvariant()),(Join-Path $p 'etg-test-lab')) {
 try {AssertSeparate $p $bad} catch {if($_.Exception.Message -like 'TEMP must*'){continue};throw}
 throw "allowed overlap $bad"
}
if(Inside ($p+'-suffix') $p){throw 'sibling prefix rejected'}
"""
        import os
        p = subprocess.run(["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", cmd],
                           env=dict(os.environ, GUARD_SCRIPT=str(src)), capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout+p.stderr)

if __name__ == "__main__":
    if len(sys.argv) == 1:
        unittest.main()
    if len(sys.argv) not in (2, 3):
        raise SystemExit("expected STOCK.json [MATCHED_MOD.json]")
    try:
        result = classify(*(decode(sys.stdin.read() if p == "-" else Path(p).read_text(encoding="utf-8-sig")) for p in sys.argv[1:]))
    except (ValueError, OSError) as e:
        print("INCONCLUSIVE:", e)
        raise SystemExit(2)
    print(result)
    if result == DEFECT:
        print("Forced instrumented grant only; not pure stock play or proof of the exact null.")
    raise SystemExit(0 if result in (DEFECT, TRIGGER) else 2)
