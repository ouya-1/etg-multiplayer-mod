"""Offline API retry regression tests; no NAS or stored credentials are used."""

import importlib.util
import io
import json
from pathlib import Path
import unittest
from unittest import mock
import urllib.error


WORKSPACE = Path(__file__).resolve().parent.parent
SPEC = importlib.util.spec_from_file_location(
    "gitea_api", str(WORKSPACE / "tools" / "gitea_api.py"))
api = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(api)

PATH = "repos/admin/etg-multiplayer-mod/issues"
CREDENTIAL_PAIR = ("offline-user", "offline-secret")


class CallTests(unittest.TestCase):
    def setUp(self):
        self.opener = mock.Mock()
        opener_patch = mock.patch.object(
            api.urllib.request, "build_opener", return_value=self.opener)
        self.build_opener = opener_patch.start()
        self.addCleanup(opener_patch.stop)
        sleep_patch = mock.patch.object(api.time, "sleep")
        self.sleep = sleep_patch.start()
        self.addCleanup(sleep_patch.stop)

    def test_post_side_effect_is_not_replayed_after_lost_response(self):
        errors = (
            urllib.error.HTTPError(
                "http://offline.invalid/", 504, "Gateway Timeout", {},
                io.BytesIO(b"reply lost")),
            urllib.error.URLError("reply lost"),
        )
        for error in errors:
            with self.subTest(error=type(error).__name__):
                self.opener.reset_mock()
                self.sleep.reset_mock()
                writes = []

                def write_then_fail(request, data, timeout):
                    writes.append(json.loads(data.decode("utf-8")))
                    raise error

                self.opener.open.side_effect = write_then_fail
                body = {"title": "offline issue"}
                with self.assertRaisesRegex(api.ApiError, "写入结果不确定，请回读确认"):
                    api.call("POST", PATH, CREDENTIAL_PAIR, body)
                self.assertEqual(writes, [body])
                self.opener.open.assert_called_once()
                self.sleep.assert_not_called()

    def test_write_methods_do_not_retry_http_or_url_errors(self):
        for method in ("POST", "PATCH", "PUT", "DELETE"):
            for code in (404, 429, 500, 502, 503, 504, None):
                with self.subTest(method=method, code=code):
                    self.opener.reset_mock()
                    self.build_opener.reset_mock()
                    self.sleep.reset_mock()
                    error = (urllib.error.HTTPError(
                        "http://offline.invalid/", code, "HTTP failure", {},
                        io.BytesIO(b"upstream unavailable")) if code is not None
                        else urllib.error.URLError("upstream unavailable"))
                    self.opener.open.side_effect = error
                    with self.assertRaises(api.ApiError) as raised:
                        api.call(method, PATH, CREDENTIAL_PAIR, attempts=8)
                    self.assertIn("写入结果不确定，请回读确认", str(raised.exception))
                    self.assertIn("upstream unavailable", str(raised.exception))
                    if code is not None:
                        self.assertIn("HTTP {}".format(code), str(raised.exception))
                    self.opener.open.assert_called_once()
                    self.build_opener.assert_called_once()
                    self.sleep.assert_not_called()

    def test_get_retries_http_or_url_error_then_returns_json(self):
        for code in (404, 429, 500, 502, 503, 504, None):
            with self.subTest(code=code):
                self.opener.reset_mock()
                self.sleep.reset_mock()
                error = (urllib.error.HTTPError(
                    "http://offline.invalid/", code, "HTTP failure", {},
                    io.BytesIO(b"upstream unavailable")) if code is not None
                    else urllib.error.URLError("upstream unavailable"))
                self.opener.open.side_effect = [error, io.BytesIO(b'{"number": 744}')]
                self.assertEqual(api.call("GET", PATH, CREDENTIAL_PAIR), {"number": 744})
                self.assertEqual(self.opener.open.call_count, 2)
                self.sleep.assert_called_once_with(1.5)

    def test_get_retains_default_five_attempt_budget(self):
        self.opener.open.side_effect = urllib.error.URLError("offline failure")
        with self.assertRaisesRegex(api.ApiError, "offline failure") as raised:
            api.call("GET", PATH, CREDENTIAL_PAIR)
        self.assertNotIn("写入结果不确定", str(raised.exception))
        self.assertEqual(self.opener.open.call_count, 5)
        self.assertEqual(self.sleep.call_args_list,
                         [mock.call(1.5), mock.call(3.0), mock.call(4.5), mock.call(6.0)])

    def test_get_does_not_retry_http_501(self):
        self.opener.open.side_effect = urllib.error.HTTPError(
            "http://offline.invalid/", 501, "Not Implemented", {},
            io.BytesIO(b"unsupported"))
        with self.assertRaisesRegex(api.ApiError, "HTTP 501: unsupported") as raised:
            api.call("GET", PATH, CREDENTIAL_PAIR)
        self.assertNotIn("写入结果不确定", str(raised.exception))
        self.opener.open.assert_called_once()
        self.sleep.assert_not_called()

    def test_successful_json_and_empty_responses(self):
        for method in ("GET", "POST", "PATCH", "PUT", "DELETE"):
            for payload, expected in ((b'{"number": 744}', {"number": 744}), (b"", None)):
                with self.subTest(method=method, payload=payload):
                    self.opener.reset_mock()
                    self.sleep.reset_mock()
                    self.opener.open.return_value = io.BytesIO(payload)
                    body = None if method == "GET" else {"title": "离线回归"}
                    self.assertEqual(api.call(method, PATH, CREDENTIAL_PAIR, body), expected)
                    self.opener.open.assert_called_once()
                    request = self.opener.open.call_args[0][0]
                    self.assertEqual(request.get_method(), method)
                    sent_data = self.opener.open.call_args[1]["data"]
                    if body is None:
                        self.assertIsNone(sent_data)
                    else:
                        self.assertEqual(json.loads(sent_data.decode("utf-8")), body)
                    self.sleep.assert_not_called()


if __name__ == "__main__":
    unittest.main()
