"""Local mock checks only; never import credentials or contact NAS."""
import base64
import json
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "native" / "steamnet_bridge" / "tools"))
from inspect_steam_guest import INSPECT_SCRIPT, PS7_CANDIDATES, inspect


class GuestMock:
    def __init__(self, available=True, exec_enabled=True):
        self.available = available
        self.exec_enabled = exec_enabled
        self.calls = []
        self.commands = []

    def __call__(self, request):
        self.calls.append(request["execute"])
        command = request["execute"]
        if command == "guest-ping":
            return {}
        if command == "guest-info":
            return {"version": "mock-only", "supported_commands": [
                {"name": name, "enabled": self.exec_enabled}
                for name in ("guest-exec", "guest-exec-status")]}
        if command == "guest-exec":
            self.commands.append(request["arguments"])
            if not self.available:
                raise RuntimeError("mock: file not found")
            self.latest = request["arguments"]["arg"]
            return {"pid": 123}
        if command == "guest-exec-status":
            output = "7" if "-Command" in self.latest else json.dumps({"psVersion": "7.6.5", "managementSessionId": 0})
            return {"exited": True, "exitcode": 0, "out-data": base64.b64encode(output.encode()).decode()}
        raise AssertionError("unexpected QGA operation: " + command)


class InspectTests(unittest.TestCase):
    def test_readonly_ps7_inspection(self):
        fake = GuestMock()
        result = inspect(fake)
        self.assertEqual(result["status"], "INSPECTED")
        self.assertFalse(result["steamInitialized"])
        self.assertFalse(result["networkTestRun"])
        self.assertTrue(all(c["path"] in PS7_CANDIDATES for c in fake.commands))
        self.assertTrue(all("-NoProfile" in c["arg"] for c in fake.commands))

    def test_missing_ps7_never_falls_back(self):
        fake = GuestMock(available=False)
        result = inspect(fake)
        self.assertEqual(result["status"], "BLOCKED")
        self.assertEqual(len(fake.commands), len(PS7_CANDIDATES))
        self.assertTrue(all("powershell.exe" not in c["path"].lower() for c in fake.commands))

    def test_disabled_exec_is_blocked_without_launch(self):
        fake = GuestMock(exec_enabled=False)
        self.assertEqual(inspect(fake)["status"], "BLOCKED")
        self.assertEqual(fake.commands, [])

    def test_script_does_not_install_start_or_modify(self):
        for forbidden in ("Start-Process", "Start-Service", "Register-ScheduledTask", "Set-",
                          "Remove-Item", "Move-Item", "Copy-Item", "steam.exe", "OwnerAuth"):
            self.assertNotIn(forbidden, INSPECT_SCRIPT)


if __name__ == "__main__":
    unittest.main()
