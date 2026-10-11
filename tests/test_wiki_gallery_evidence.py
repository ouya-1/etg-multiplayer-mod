"""Offline negative controls for saved Wiki evidence, with disposable fixtures only."""
import base64
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1] / "tools/audit_wiki_gallery_evidence.py"
SPEC = importlib.util.spec_from_file_location("wiki_evidence", TOOL)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class GalleryEvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.collection = self.root / "collection"
        (self.collection / "raw").mkdir(parents=True)
        (self.collection / "thumbs").mkdir()
        self.url = "https://enterthegungeon.wiki.gg/wiki/Test/Gallery"
        self.urls = self.root / "urls.txt"
        self.urls.write_text(self.url + "\n", encoding="utf-8")
        self.page = dict(url=self.url, title="Test/Gallery", state="success", http_status="200", blocked_page=False, raw_html="raw/Test.html")
        self.assets = [dict(page_url=self.url, original_file_name="Test.png", caption="Idle", media_type="png", applicability_guess="etg_ingame(likely)", evidence_level="url_text_only_unverified")]
        png = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+iUX0AAAAASUVORK5CYII=")
        (self.collection / "thumbs/Test.png").write_bytes(png)
        self.thumbs = [dict(saved_as="thumbs/Test.png", page_url=self.url, original_file_name="Test.png", bytes=len(png), http_status="200")]
        self.html = '<html><title>Test/Gallery - Wiki</title><ul><li class="gallerybox"><a class="image" href="/wiki/File:Test.png"><img src="/images/Test.png"></a><div class="gallerytext">Idle</div></li></ul></html>'
        self.set_html(self.html)

    def set_html(self, text, count=1):
        data = text.encode("utf-8")
        (self.collection / "raw/Test.html").write_bytes(data)
        self.page.update(raw_sha256=hashlib.sha256(data).hexdigest(), size_download=str(len(data)), image_count=count)

    def run_audit(self):
        (self.collection / "pages.json").write_text(json.dumps({"pages": [self.page]}), encoding="utf-8")
        (self.collection / "assets.jsonl").write_text("\n".join(json.dumps(a) for a in self.assets), encoding="utf-8")
        (self.collection / "thumbs-manifest.json").write_text(json.dumps({"items": self.thumbs}), encoding="utf-8")
        return MODULE.audit(self.urls, self.collection)

    def assert_failure(self, code):
        report = self.run_audit()
        self.assertEqual(report["status"], "FAIL")
        self.assertTrue(any(item.startswith(code) for item in report["failures"]), report["failures"])
        return report

    def test_valid_inventory_is_not_visual_or_product_acceptance(self):
        report = self.run_audit()
        self.assertEqual(report["status"], "VERIFIED_SAVED_INVENTORY")
        self.assertEqual(report["asset_rows"], report["html_gallery_items"])
        self.assertFalse(report["visualReviewCompleted"])
        self.assertFalse(report["productCoverageVerified"])
        self.assertFalse(report["nativeUnityExecution"])
        self.assertFalse(report["networkRequests"])
        self.assertTrue(any("FINAL_MANIFEST_MISSING" in x for x in report["warnings"]))

    def test_input_url_missing_from_report(self):
        self.urls.write_text(self.url + "\n" + self.url.replace("Test", "Missing") + "\n", encoding="utf-8")
        self.assert_failure("PAGE_INPUT_MULTISET_MISMATCH")

    def test_duplicate_input_not_silently_deduplicated(self):
        self.urls.write_text((self.url + "\n") * 2, encoding="utf-8")
        self.assert_failure("DUPLICATE_INPUT_URL")

    def test_raw_hash_mismatch_is_failure(self):
        self.page["raw_sha256"] = "0" * 64
        self.assert_failure("RAW_HASH_MISMATCH")

    def test_raw_size_mismatch_is_failure(self):
        self.page["size_download"] = "1"
        self.assert_failure("RAW_SIZE_MISMATCH")

    def test_http_200_challenge_not_a_gallery(self):
        self.set_html("<html><title>Blocked - wiki.gg</title>Verify you are human</html>", 0)
        self.assets = []
        self.thumbs = []
        self.assert_failure("SUCCESS_WITHOUT_GALLERY")

    def test_403_receipt_not_upgraded_to_success(self):
        self.page["http_status"] = "403"
        self.assert_failure("SUCCESS_WITHOUT_GALLERY")

    def test_truthful_blocked_page_is_partial_not_full_coverage(self):
        self.page.update(state="blocked", http_status="403", blocked_page=True)
        self.assets = []
        self.thumbs = []
        report = self.run_audit()
        self.assertEqual(report["status"], "VERIFIED_PARTIAL_INVENTORY")
        self.assertEqual(report["successful_page_count"], 0)

    def test_omitted_gallery_row_detected(self):
        self.assets = []
        self.assert_failure("ASSET_HTML_MULTISET_MISMATCH")

    def test_invented_gallery_row_detected(self):
        self.assets.append(dict(self.assets[0], original_file_name="Invented.png"))
        self.assert_failure("ASSET_HTML_MULTISET_MISMATCH")

    def test_legitimate_page_duplicates_remain_counted(self):
        self.set_html(self.html.replace("</ul>", self.html.split("<ul>")[1].split("</ul>")[0] + "</ul>"), 2)
        self.assets.append(dict(self.assets[0]))
        report = self.run_audit()
        self.assertEqual(report["status"], "VERIFIED_SAVED_INVENTORY")
        self.assertEqual(report["duplicate_rows_preserved"][0]["count"], 2)
        self.assets.pop()
        self.assert_failure("ASSET_HTML_MULTISET_MISMATCH")

    def test_caption_file_link_not_counted_as_primary_image(self):
        self.set_html(self.html.replace("Idle</div>", 'Idle <a href="/wiki/File:Other.png">reference</a></div>'))
        self.assertEqual(self.run_audit()["status"], "VERIFIED_SAVED_INVENTORY")

    def test_unclosed_gallery_rejected(self):
        self.set_html(self.html.replace("</li>", ""))
        self.assert_failure("HTML_INVENTORY_ERROR")

    def test_path_escape_is_not_read(self):
        for name in ("../secret.txt", "/secret.txt", "C:/secret.txt", "raw\\Test.html", "raw/Test.html:stream"):
            with self.subTest(name=name):
                with self.assertRaisesRegex(ValueError, "UNSAFE_COLLECTION_PATH"):
                    MODULE.safe_file(self.collection, name)
        self.page["raw_html"] = "../secret.txt"
        self.assert_failure("PAGE_AUDIT_ERROR")

    def test_unsupported_visual_claim_is_rejected(self):
        self.assets[0]["evidence_level"] = "visually_verified"
        self.assert_failure("UNSUPPORTED_COLLECTOR_EVIDENCE_LEVEL")

    def test_wrong_thumbnail_bytes_rejected(self):
        self.thumbs[0]["bytes"] += 1
        self.assert_failure("THUMBNAIL_RECEIPT_MISMATCH")

    def test_html_disguised_as_thumbnail_rejected(self):
        data = b"<html>Blocked - wiki.gg</html>"
        (self.collection / "thumbs/Test.png").write_bytes(data)
        self.thumbs[0]["bytes"] = len(data)
        self.assert_failure("THUMBNAIL_NOT_IMAGE")

    def test_thumbnail_not_in_gallery_rejected(self):
        self.thumbs[0]["original_file_name"] = "Other.png"
        self.assert_failure("UNCITED_THUMBNAIL")

    def test_url_component_encoding_is_normalized_once_on_both_sources(self):
        self.set_html(self.html.replace("File:Test.png", "File:Test%26More.png"))
        self.assets[0]["original_file_name"] = "Test%26More.png"
        self.thumbs[0]["original_file_name"] = "Test%26More.png"
        report = self.run_audit()
        self.assertEqual(report["status"], "VERIFIED_SAVED_INVENTORY")
        self.assertEqual(report["filename_percent_encoded_rows"], 1)
        self.assets[0]["original_file_name"] = "Test&More.png"
        self.assertEqual(self.run_audit()["status"], "VERIFIED_SAVED_INVENTORY")

    def test_double_encoded_percent_is_not_decoded_twice(self):
        self.set_html(self.html.replace("File:Test.png", "File:Test%2526More.png"))
        self.assets[0]["original_file_name"] = "Test%26More.png"
        self.thumbs = []
        self.assert_failure("ASSET_HTML_MULTISET_MISMATCH")
        self.assets[0]["original_file_name"] = "Test%2526More.png"
        self.assertEqual(self.run_audit()["status"], "VERIFIED_SAVED_INVENTORY")

    def test_filename_case_is_not_folded(self):
        self.assets[0]["original_file_name"] = "test.png"
        self.assert_failure("ASSET_HTML_MULTISET_MISMATCH")

    def test_empty_caption_percentage_is_arithmetic_not_copied_claim(self):
        self.assets[0]["caption"] = "  "
        report = self.run_audit()
        self.assertEqual(report["empty_captions"], 1)
        self.assertEqual(report["empty_caption_percent"], 100.0)


if __name__ == "__main__":
    unittest.main()
