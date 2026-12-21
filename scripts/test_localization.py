"""Run with python -m unittest discover -s scripts (no game or network required)."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from localize_upstream import load_overlay, process_dir


OVERLAYS = Path(__file__).resolve().parents[1] / "localization" / "overlays"


class LocalizationTests(unittest.TestCase):
    def test_siege_column(self):
        path = OVERLAYS / "Conquerors" / "zh-CN.json"
        old = load_overlay(path, {"summary.siege": "Back 3 reserved for siege"})
        new = load_overlay(path, {"summary.siege": "Back {0} reserved for siege"})
        self.assertIn("3", old["summary.siege"])
        self.assertNotIn("{0}", old["summary.siege"])
        self.assertIn("{0}", new["summary.siege"])

    def test_loot_currency_depends_on_english_resource(self):
        path = OVERLAYS / "LootTracker" / "zh-CN.json"
        for unit, expected in [("ex", "崇高石"), ("chaos", "混沌石")]:
            with self.subTest(unit=unit):
                en = {"lt.notify_min": f"Min value to notify ({unit})"}
                self.assertIn(expected, load_overlay(path, en)["lt.notify_min"])

    def test_format_arguments_can_move_but_must_match(self):
        with TemporaryDirectory() as tmp:
            en, zh = (Path(tmp) / f"{lang}.json" for lang in ("en-US", "zh-CN"))
            en.write_text(json.dumps({"k": "{0}: {1:F2}"}), encoding="utf-8")
            zh.write_text(json.dumps({"k": "{1:F2}（{0}）"}), encoding="utf-8")
            self.assertEqual(process_dir("Test", tmp, None, {}, write=False)["coveragePercent"], 100)
            for bad in ["{0}", "{0}: {1:F1}", "{0}: {1:F2} {0}"]:
                with self.subTest(bad=bad), self.assertRaisesRegex(ValueError, "Test.k"):
                    zh.write_text(json.dumps({"k": bad}), encoding="utf-8")
                    process_dir("Test", tmp, None, {}, write=False)
