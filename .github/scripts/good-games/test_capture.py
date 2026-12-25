"""Checks what can be checked without a Mac. Run: python3 .github/scripts/good-games/test_capture.py"""
import json
import re
import sqlite3
import subprocess
import tempfile
import unittest
from pathlib import Path

import capture

ROOT = Path(__file__).resolve().parents[3]


def runtime(version, *names):
    return {"version": version, "identifier": "com.apple.CoreSimulator.SimRuntime.iOS-" + version.replace(".", "-"), "isAvailable": True,
            "supportedDeviceTypes": [{"name": n, "identifier": n} for n in names]}


class CaptureTests(unittest.TestCase):
    def test_newest_model_on_the_matching_runtime_comes_first(self):
        found = capture.pick("iphone", [runtime("27.2", "iPhone 18 Pro Max"), runtime("27.0", "iPhone 17 Pro Max", "iPhone 18 Pro Max", "iPhone 18 Pro")], "27.0")
        self.assertEqual([("27.0", "iPhone 18 Pro Max"), ("27.0", "iPhone 17 Pro Max"), ("27.2", "iPhone 18 Pro Max")],
                         [(r["version"], d["name"]) for r, d in found])

    def test_another_size_is_never_a_substitute(self):
        self.assertEqual([], capture.pick("ipad-13", [runtime("27.2", "iPad Air 11-inch (M4)", "iPad mini (A17 Pro)", "iPhone 18 Pro Max")], "27.2"))
        self.assertEqual(1, len(capture.pick("ipad-13", [runtime("27.2", "iPad Air 13-inch (M4)")], "27.2")))

    def test_the_tour_captures_exactly_the_listed_screens(self):
        listed = [s["id"] for s in json.loads((ROOT / capture.LIST).read_text(encoding="utf-8"))["screens"]]
        self.assertEqual(listed, re.findall(r'self\.shoot\("([^"]+)"', Path(capture.__file__).read_text(encoding="utf-8")))
        self.assertTrue(1 <= len(listed) <= 10)

    def test_headlines_fit_on_one_line(self):
        # The Mac's system font is wider than the ones here: 28 characters were already too many on an iPhone.
        for s in json.loads((ROOT / capture.LIST).read_text(encoding="utf-8"))["screens"]:
            self.assertLessEqual(len(s["headline"]), 26, s["headline"])

    def test_seed_and_render(self):
        tool = ["dotnet", "run", "--project", str(ROOT / "tools/StoreScreenshots"), "--"]
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
            folder = Path(folder)
            subprocess.run([*tool, "seed", str(folder / "family.db")], check=True)
            db = sqlite3.connect(folder / "family.db")
            self.assertEqual(4, db.execute("SELECT count(*) FROM profiles").fetchone()[0])
            db.close()

            screens = json.loads((ROOT / capture.LIST).read_text(encoding="utf-8"))["screens"]
            (folder / "raw").mkdir()
            for size in [(1320, 2868), (2064, 2752)]:
                for s in screens:
                    (folder / "raw" / f"{s['id']}.png").write_bytes(blank_png(*size))
                subprocess.run([*tool, "render", str(ROOT / capture.LIST), str(folder / "raw"), str(folder / "store")], check=True)
                for s in screens:
                    self.assertEqual((*size, False), capture.png_info(folder / "store" / f"{s['id']}.png"))


def blank_png(width, height):
    import struct
    import zlib

    def part(name, data):
        return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data))
    pixels = (b"\0" + b"\xee\xf0\xf8" * width) * height
    return b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)) + part(b"IDAT", zlib.compress(pixels, 1)) + part(b"IEND", b"")


if __name__ == "__main__":
    unittest.main()
