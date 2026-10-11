"""Offline command/guard tests only; never start Steam or a Windows Sandbox."""
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[2] / "native" / "steamnet_bridge" / "tools"
sys.path.insert(0, str(TOOLS))
import prepare_pair_jobs
import run_sandbox_pair

HOST = str(76561197960265728 + 111)
GUEST = str(76561197960265728 + 222)
HASHES = {name: "0" * 64 for name in ("SteamPairHost.exe", "steam_api64.dll", "steam_appid.txt",
                                    "etgm_steamnet_bridge.dll", "etgm_steamnet_bridge.dll.build.txt")}


class SandboxCommands(unittest.TestCase):
    def build(self, host=HOST, guest=GUEST, **kwargs):
        with patch.object(prepare_pair_jobs, "package_hashes", return_value=HASHES):
            return run_sandbox_pair.commands(TOOLS, host, guest, "sandbox-test",
                                             Path(r"C:\Evidence With Spaces\host"), **kwargs)

    def test_default_is_preflight(self):
        host, guest = self.build()
        self.assertNotIn("--live", host["argv"])
        self.assertNotIn("--live", guest["arguments"])
        self.assertEqual(guest["executable"], r"C:\EtgmPair\SteamPairHost.exe")
        self.assertEqual(guest["timeoutSeconds"], 120)

    def test_roles_and_identities_reversed(self):
        host, guest = self.build(live=True)
        self.assertEqual(host["argv"][host["argv"].index("--local-id") + 1], HOST)
        self.assertIn("--role join", guest["arguments"])
        self.assertIn("--local-id " + GUEST, guest["arguments"])
        self.assertIn("--remote-id " + HOST, guest["arguments"])
        self.assertIn("--live", guest["arguments"])

    def test_reports_stay_in_distinct_local_and_shared_roots(self):
        host, guest = self.build()
        self.assertIn('"C:\\Evidence With Spaces\\host"', host["arguments"])
        self.assertIn(r"C:\EtgmOutput\sandbox-test\join", guest["arguments"])
        self.assertNotIn("Evidence With Spaces", guest["arguments"])

    def test_topology_does_not_claim_nas(self):
        host, guest = self.build()
        self.assertIn("same-PC Windows host", host["argv"])
        self.assertIn("same-PC Windows Sandbox default switch", guest["arguments"])
        self.assertNotIn("user-mode NAT", guest["arguments"])

    def test_cycles_bulk_and_timeout_match(self):
        host, guest = self.build(live=True, timeout=120, cycles=5, bulk_datagrams=48)
        for flag, value in (("--timeout-seconds", "120"), ("--cycles", "5"), ("--bulk-datagrams", "48")):
            self.assertEqual(host["argv"][host["argv"].index(flag) + 1], value)
            self.assertIn(flag + " " + value, guest["arguments"])
        self.assertEqual(guest["timeoutSeconds"], 150)

    def test_same_account_rejected(self):
        with self.assertRaisesRegex(ValueError, "distinct"):
            self.build(guest=HOST)

    def test_invalid_identity_rejected(self):
        with self.assertRaises(ValueError):
            self.build(guest="not-a-login-name")

    def test_existing_parameter_limits_remain(self):
        for kwargs in ({"cycles": 0}, {"cycles": 6}, {"bulk_datagrams": 257}, {"timeout": 4}):
            with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                self.build(**kwargs)

    def test_missing_manifest_fails_before_launch(self):
        with patch.object(prepare_pair_jobs, "package_hashes", side_effect=ValueError("bad package")):
            with self.assertRaisesRegex(ValueError, "bad package"):
                run_sandbox_pair.commands(TOOLS, HOST, GUEST, "sandbox-test", Path("host"))

    def test_outside_evidence_root_rejected(self):
        with self.assertRaisesRegex(ValueError, "outside"):
            run_sandbox_pair.run(TOOLS, "ad181fcf-c8e3-46cb-bc41-cd3c889a2fc6", "sandbox-test")


if __name__ == "__main__":
    unittest.main()
