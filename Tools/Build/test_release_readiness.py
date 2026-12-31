#!/usr/bin/env python3
"""Unit tests for Tools/Build/release_readiness.py.

The runbook shipped claiming 614 headless tests when `main` had 621, and "7 CC0 clips" when eight had been
imported. The tool exists so those numbers are generated, and these tests pin the two behaviours that make
it safe: it only ever rewrites rows it owns, and it reports drift instead of silently passing.
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import release_readiness as rr


DOC = """# Release Readiness

| Surface | State | Command |
|---|---|---|
| Headless C# (EditMode) | **1 / 1** | headless_cs |
| Localization | **2 EN / 2 ES** keys, identical keys and `{n}` placeholders | validate_content |
| A row this tool does not own | keep me exactly | hand-written |

```bash
python3 Tools/Build/headless_cs.py all                  # compile + 1 EditMode tests
```
"""


class RewriteTests(unittest.TestCase):
    def test_rewrites_only_the_rows_it_owns(self):
        rows = {"Headless C# (EditMode)": "**621 / 621**",
                "Localization": "**220 EN / 220 ES** keys, identical keys and `{n}` placeholders"}
        out = rr.rewrite(DOC, rows, headless=621)
        self.assertIn("| Headless C# (EditMode) | **621 / 621** | headless_cs |", out)
        self.assertIn("| Localization | **220 EN / 220 ES** keys", out)
        self.assertIn("| A row this tool does not own | keep me exactly | hand-written |", out)
        self.assertIn("# compile + 621 EditMode tests", out)

    def test_leaves_the_document_untouched_when_nothing_changed(self):
        rows = {"Headless C# (EditMode)": "**1 / 1**",
                "Localization": "**2 EN / 2 ES** keys, identical keys and `{n}` placeholders"}
        self.assertEqual(DOC, rr.rewrite(DOC, rows, headless=1))

    def test_a_headless_count_of_zero_is_not_silently_skipped(self):
        # None means "no report"; 0 would mean "a report that ran nothing" and must still be written.
        rows = {"Headless C# (EditMode)": "**0 / 0**"}
        self.assertIn("**0 / 0**", rr.rewrite(DOC, rows, headless=0))


class DiffTests(unittest.TestCase):
    def test_reports_a_stale_number_with_both_sides(self):
        rows = {"Headless C# (EditMode)": "**621 / 621**"}
        stale = rr.diff(DOC, rows, headless=621)
        self.assertEqual(2, len(stale), stale)
        self.assertIn("**1 / 1**", stale[0])
        self.assertIn("**621 / 621**", stale[0])
        self.assertIn("doc says 1 tests", stale[1])

    def test_a_clean_document_reports_nothing(self):
        rows = {"Headless C# (EditMode)": "**1 / 1**",
                "Localization": "**2 EN / 2 ES** keys, identical keys and `{n}` placeholders"}
        self.assertEqual([], rr.diff(DOC, rows, headless=1))

    def test_a_document_without_the_comment_block_is_not_a_crash(self):
        rows = {"Headless C# (EditMode)": "**1 / 1**"}
        self.assertEqual([], rr.diff(DOC.split("```")[0], rows, headless=1))


class NumberFormattingTests(unittest.TestCase):
    def test_thousands_are_spaced_not_commaed(self):
        self.assertEqual("19 881", rr.group_thousands(19881))
        self.assertEqual("900", rr.group_thousands(900))
        self.assertEqual("1 000 000", rr.group_thousands(1000000))

    def test_rows_are_rendered_from_counts_not_memory(self):
        rows = rr.build_rows(headless=621, python=228)
        self.assertIn("**621 / 621**", rows["Headless C# (EditMode)"])
        self.assertIn("**228 / 228**", rows["Python tooling (importers, pipeline, CI diagnostics)"])
        # The gate count comes from run_all_checks' own STEPS table, so adding a gate updates the doc.
        self.assertRegex(rows["CI gates"], r"^\*\*\d+ / \d+\*\*")
        self.assertNotIn("0 / 0", rows["CI gates"], "the gate count must never be read as zero")
        self.assertIn("triangles", rows["Streaming models (Phase E1)"])
        self.assertIn(".ogg", rows["Audio slots"])

    def test_unknown_sources_are_omitted_rather_than_guessed(self):
        rows = rr.build_rows(headless=None, python=None)
        self.assertNotIn("Headless C# (EditMode)", rows)
        self.assertNotIn("Python tooling (importers, pipeline, CI diagnostics)", rows)


class RepositoryTests(unittest.TestCase):
    def test_the_committed_runbook_matches_this_repository(self):
        """The real check, without the headless count (which needs a test run this suite does not do)."""
        with open(rr.DOC, encoding="utf-8") as handle:
            text = handle.read()
        rows = rr.build_rows(headless=rr.headless_count(), python=None)
        rows.pop("Headless C# (EditMode)", None)
        self.assertEqual([], rr.diff(text, rows, headless=None))

    def test_the_tables_are_not_empty(self):
        en, es = rr.loc_counts()
        self.assertGreater(en, 100)
        self.assertEqual(en, es, "English and Spanish must ship the same key count")
        total, cc0, procedural, triangles = rr.streaming_counts()
        self.assertEqual(total, cc0 + procedural)
        self.assertGreater(triangles, 1000)


if __name__ == "__main__":
    unittest.main()
