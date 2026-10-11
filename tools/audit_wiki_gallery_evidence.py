"""Offline, independent verification of an OMP Wiki collection (never executes it).

A verified saved HTML/gallery inventory is NOT Unity coverage or visual approval.
Only the optional contact sheets decode images; a human must review those separately.
"""
from __future__ import annotations

import argparse
from collections import Counter
from datetime import datetime, timezone
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path, PurePosixPath
import textwrap
from urllib.parse import unquote


class GalleryHTML(HTMLParser):
    """Independent inventory: primary image links inside gallerybox list items."""

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.items = []
        self.errors = []
        self.title = ""
        self._title = False
        self._li_depth = 0
        self._item_depth = 0
        self._item = None

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "title":
            self._title = True
        if tag == "li":
            self._li_depth += 1
            if "gallerybox" in attrs.get("class", "").split():
                if self._item is not None:
                    self.errors.append("nested gallerybox")
                self._item = []
                self._item_depth = self._li_depth
        if tag == "a" and self._item is not None and "image" in attrs.get("class", "").split():
            href = attrs.get("href", "")
            if href.startswith("/wiki/File:"):
                self._item.append(href[len("/wiki/File:"):])
            else:
                self.errors.append("gallery primary image has no local File link")

    def handle_endtag(self, tag):
        if tag == "title":
            self._title = False
        if tag == "li":
            if self._item is not None and self._li_depth == self._item_depth:
                if len(self._item) != 1:
                    self.errors.append("gallerybox must have exactly one primary image")
                self.items.extend(self._item)
                self._item = None
            self._li_depth -= 1

    def handle_data(self, data):
        if self._title:
            self.title += data

    def finish(self):
        self.close()
        if self._item is not None:
            self.errors.append("unclosed gallerybox")


def safe_file(root: Path, name: str) -> Path:
    """Do not let untrusted collection metadata read outside its own tree."""
    if not isinstance(name, str) or not name or "\\" in name or ":" in name:
        raise ValueError("UNSAFE_COLLECTION_PATH")
    relative = PurePosixPath(name)
    if relative.is_absolute() or ".." in relative.parts:
        raise ValueError("UNSAFE_COLLECTION_PATH")
    target = (root / relative).resolve()
    if not target.is_relative_to(root.resolve()) or not target.is_file():
        raise ValueError("MISSING_OR_EXTERNAL_COLLECTION_FILE: " + name)
    return target


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def file_key(name: str) -> str:
    # Both source links and collector names are URL components. Decode ONCE,
    # preserving case and a literal percent sequence encoded as %25.
    return unquote(name, errors="strict")


def audit(url_file: Path, collection: Path) -> dict:
    """Reparse saved HTML and cross-check every row/thumbnail without network I/O."""
    failures, warnings, files = [], [], {}

    def load_bytes(name):
        data = safe_file(collection, name).read_bytes()
        files[name] = {"path": name, "bytes": len(data), "sha256": digest(data)}
        return data

    def load_json(name):
        return json.loads(load_bytes(name).decode("utf-8-sig"))

    urls_bytes = url_file.read_bytes()
    urls = [s.strip() for s in urls_bytes.decode("utf-8-sig").splitlines() if s.strip()]
    if len(urls) != len(set(urls)):
        failures.append("DUPLICATE_INPUT_URL")
    pages = load_json("pages.json")["pages"]
    assets = [json.loads(line) for line in load_bytes("assets.jsonl").decode("utf-8-sig").splitlines() if line.strip()]
    if Counter(urls) != Counter(p["url"] for p in pages):
        failures.append("PAGE_INPUT_MULTISET_MISMATCH")
    html_inventory = Counter()
    page_rows = []
    success = 0
    for page in pages:
        url = page["url"]
        recorded = {"url": url, "title": page.get("title"), "state": page.get("state"), "html_gallery_items": 0}
        page_rows.append(recorded)
        if page.get("state") != "success":
            warnings.append("PAGE_NOT_SUCCESS: " + url)
            continue
        try:
            data = load_bytes(page["raw_html"])
            if digest(data) != page.get("raw_sha256"):
                failures.append("RAW_HASH_MISMATCH: " + url)
            if len(data) != int(page["size_download"]):
                failures.append("RAW_SIZE_MISMATCH: " + url)
            parser = GalleryHTML()
            parser.feed(data.decode("utf-8"))
            parser.finish()
            if (str(page.get("http_status")) != "200" or page.get("blocked_page") is not False or
                    "Blocked - wiki.gg" in parser.title or "/Gallery" not in parser.title or not parser.items):
                failures.append("SUCCESS_WITHOUT_GALLERY: " + url)
            for error in parser.errors:
                failures.append("HTML_INVENTORY_ERROR: " + url + ": " + error)
            if len(parser.items) != page.get("image_count"):
                failures.append("PAGE_IMAGE_COUNT_MISMATCH: " + url)
            html_inventory.update((url, file_key(name)) for name in parser.items)
            recorded["html_gallery_items"] = len(parser.items)
            recorded["raw_sha256"] = digest(data)
            success += 1
        except (OSError, ValueError, KeyError, TypeError) as exc:
            failures.append("PAGE_AUDIT_ERROR: " + url + ": " + str(exc))
    row_inventory = Counter((row["page_url"], file_key(row["original_file_name"])) for row in assets)
    missing = html_inventory - row_inventory
    extra = row_inventory - html_inventory
    if missing or extra:
        failures.append("ASSET_HTML_MULTISET_MISMATCH")
    if any(row.get("evidence_level") != "url_text_only_unverified" for row in assets):
        failures.append("UNSUPPORTED_COLLECTOR_EVIDENCE_LEVEL")
    thumbs = load_json("thumbs-manifest.json").get("items", [])
    media = []
    seen_thumbs = set()
    for index, item in enumerate(thumbs, 1):
        try:
            name = item["saved_as"]
            if name in seen_thumbs:
                failures.append("DUPLICATE_THUMBNAIL_PATH: " + name)
            seen_thumbs.add(name)
            data = load_bytes(name)
            if (item["page_url"], file_key(item["original_file_name"])) not in row_inventory:
                failures.append("UNCITED_THUMBNAIL: " + name)
            if len(data) != item.get("bytes") or str(item.get("http_status")) != "200":
                failures.append("THUMBNAIL_RECEIPT_MISMATCH: " + name)
            magic_ok = data.startswith((b"GIF87a", b"GIF89a", b"\x89PNG\r\n\x1a\n", b"\xff\xd8\xff"))
            if not magic_ok:
                failures.append("THUMBNAIL_NOT_IMAGE: " + name)
            media.append(dict(item, review_id=f"I{index:02d}", sha256=digest(data), visual_review="pending-main-review"))
        except (OSError, ValueError, KeyError, TypeError) as exc:
            failures.append("THUMBNAIL_AUDIT_ERROR: " + str(exc))
    for name in ("started.json", "progress.json", "summary.md", "collect_gallery.py", "make_manifest.py", "report-manifest.json"):
        if (collection / name).is_file():
            load_bytes(name)  # Freeze as evidence, never execute collector scripts.
        elif name == "report-manifest.json":
            warnings.append("COLLECTOR_FINAL_MANIFEST_MISSING; independent manifest is not an OMP completion receipt")
    no_caption = sum(not str(row.get("caption") or "").strip() for row in assets)
    return {
        "status": "FAIL" if failures else ("VERIFIED_SAVED_INVENTORY" if success == len(urls) else "VERIFIED_PARTIAL_INVENTORY"),
        "failures": failures, "warnings": warnings,
        "input_url_count": len(urls), "successful_page_count": success, "asset_rows": len(assets),
        "distinct_image_files": len({file_key(row["original_file_name"]) for row in assets}),
        "filename_percent_encoded_rows": sum(row["original_file_name"] != file_key(row["original_file_name"]) for row in assets),
        "filename_canonicalization": "URL percent decoding exactly once on BOTH sources; case preserved; originals unchanged",
        "html_gallery_items": sum(html_inventory.values()), "thumbnail_count": len(media),
        "empty_captions": no_caption, "empty_caption_percent": 100 * no_caption / len(assets) if assets else None,
        "media_types": dict(Counter(row.get("media_type", "unknown") for row in assets)),
        "collector_applicability_guesses": dict(Counter(row.get("applicability_guess", "unknown") for row in assets)),
        "missing_rows": [{"page_url": key[0], "file": key[1], "count": count} for key, count in missing.items()],
        "extra_rows": [{"page_url": key[0], "file": key[1], "count": count} for key, count in extra.items()],
        "duplicate_rows_preserved": [{"page_url": key[0], "file": key[1], "count": count} for key, count in html_inventory.items() if count > 1],
        "pages": page_rows, "media": media, "files": sorted(files.values(), key=lambda row: row["path"]),
        "input_file": {"path": url_file.name, "bytes": len(urls_bytes), "sha256": digest(urls_bytes)},
        "nativeUnityExecution": False, "networkRequests": False, "steamExecution": False,
        "visualReviewCompleted": False, "productCoverageVerified": False,
    }


def render_contact_sheets(collection: Path, media: list[dict], out: Path) -> list[dict]:
    from PIL import Image, ImageDraw, ImageFont
    Image.MAX_IMAGE_PIXELS = 40_000_000
    font = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 13)
    sheets = []
    for group in range(0, len(media), 10):
        canvas = Image.new("RGB", (816, 1350), "#eeeeee")
        draw = ImageDraw.Draw(canvas)
        draw.text((10, 5), "WIKI ASSET SAMPLES: first/middle/last GIF frames, NOT runtime evidence", font=font, fill="black")
        for slot, item in enumerate(media[group:group + 10]):
            x, y = (slot % 2) * 408 + 8, (slot // 2) * 264 + 26
            label = item["review_id"] + " " + item["original_file_name"]
            for line_index, line in enumerate(textwrap.wrap(label, 47)):
                draw.text((x, y + 15 * line_index), line, font=font, fill="black")
            with Image.open(safe_file(collection, item["saved_as"])) as image:
                count = getattr(image, "n_frames", 1)
                indices = sorted({0, count // 2, count - 1})
                item["decoded_size"] = list(image.size)
                item["source_frame_count"] = count
                item["sampled_frame_indices"] = indices
                for frame_slot, frame_index in enumerate(indices):
                    image.seek(frame_index)
                    frame = image.convert("RGBA")
                    frame.thumbnail((122, 170), Image.Resampling.NEAREST)
                    fx, fy = x + frame_slot * 132, y + 52
                    for bx in range(0, 124, 8):
                        for by in range(0, 174, 8):
                            shade = "#cccccc" if (bx // 8 + by // 8) % 2 else "#ffffff"
                            draw.rectangle((fx + bx, fy + by, fx + min(bx + 7, 123), fy + min(by + 7, 173)), fill=shade)
                    canvas.paste(frame, (fx + (124 - frame.width) // 2, fy + (174 - frame.height) // 2), frame)
                    draw.text((fx, fy + 177), f"frame {frame_index}/{count}", font=font, fill="black")
        path = out / f"contact-sheet-{group // 10 + 1:02d}.png"
        canvas.save(path)
        sheets.append({"path": path.name, "sha256": digest(path.read_bytes())})
    return sheets


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--urls", type=Path, required=True)
    parser.add_argument("--collection", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--render-contact-sheets", action="store_true")
    parser.add_argument("--collector-termination", choices=("unknown", "completed", "deadline-exceeded"), default="unknown")
    args = parser.parse_args()
    collection, out = args.collection.resolve(), args.out.resolve()
    if out.is_relative_to(collection) or collection.is_relative_to(out):
        parser.error("output must not contain or be inside the collector directory")
    out.mkdir(parents=True, exist_ok=False)
    report = audit(args.urls, collection)
    report["utc"] = datetime.now(timezone.utc).isoformat()
    report["collector_termination_observed"] = args.collector_termination
    frozen = out / "frozen-collection"
    for entry in report["files"]:
        data = safe_file(collection, entry["path"]).read_bytes()
        if digest(data) != entry["sha256"]:
            report["failures"].append("INPUT_CHANGED_DURING_SNAPSHOT: " + entry["path"])
            continue
        target = frozen / entry["path"]
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    url_data = args.urls.read_bytes()
    if digest(url_data) != report["input_file"]["sha256"]:
        report["failures"].append("INPUT_URLS_CHANGED_DURING_SNAPSHOT")
    (out / "user-gallery-urls.txt").write_bytes(url_data)
    report["tool_sha256"] = digest(Path(__file__).read_bytes())
    (out / Path(__file__).name).write_bytes(Path(__file__).read_bytes())
    if args.render_contact_sheets and not report["failures"]:
        report["contact_sheets"] = render_contact_sheets(frozen, report["media"], out)
    if report["failures"]:
        report["status"] = "FAIL"
    (out / "inventory-audit.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({key: report[key] for key in ("status", "input_url_count", "successful_page_count", "asset_rows", "html_gallery_items", "thumbnail_count", "empty_caption_percent", "failures", "warnings")}, ensure_ascii=False, indent=2))
    print(out)
    return 1 if report["failures"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
