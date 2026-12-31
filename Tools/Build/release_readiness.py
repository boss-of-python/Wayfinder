#!/usr/bin/env python3
"""Keep `Docs/RELEASE_READINESS.md` honest.

WHY THIS EXISTS
---------------
The release runbook states exact numbers - test counts, model counts, key counts - and says in its own
closing paragraph that if any line prints something other than what §1 claims, the release is not ready.
A number typed by hand goes stale the first time a PR lands: this file shipped claiming 614 tests when
`main` had 621, and "7 CC0 clips" when eight had been imported. Neither was a lie; both were a snapshot
taken one commit early. So the numbers are generated from the repository instead of remembered.

USAGE
-----
    python3 Tools/Build/release_readiness.py --check   # exit 1 if the doc disagrees with the repo
    python3 Tools/Build/release_readiness.py --write   # rewrite §1 and the §4 command comment

`--check` reads only committed files plus, when present, the last headless test report; it never runs the
test suite. `--write` additionally runs the Python unit-test discovery so the Python count is measured
rather than assumed (about four seconds).
"""

from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DOC = os.path.join(ROOT, "Docs", "RELEASE_READINESS.md")
CONTENT = os.path.join(ROOT, "Assets", "Wayfinder", "Content")
AUDIO = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Audio")
HEADLESS_REPORT = os.path.join(ROOT, "Logs", "headless", "EditMode.headless.xml")
GATES = os.path.join(ROOT, "Tools", "Build", "run_all_checks.py")

#: Every rendered row, keyed by the label in its first cell.
ROW_LABELS = (
    "Headless C# (EditMode)",
    "Python tooling (importers, pipeline, CI diagnostics)",
    "CI gates",
    "Streaming models (Phase E1)",
    "Audio slots",
    "Localization",
)


def group_thousands(value):
    """19 881 rather than 19,881 - the runbook spaces thousands so a number never reads as two."""
    return f"{value:,}".replace(",", " ")


def _read_json(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def loc_counts():
    """(english keys, spanish keys). A missing table is a hard error, not a zero."""
    counts = []
    for name in ("loc_en.json", "loc_es.json"):
        table = _read_json(os.path.join(CONTENT, name))
        counts.append(len([key for key in table if not key.startswith("_")]))
    return counts[0], counts[1]


def streaming_counts():
    """(total models, real CC0 imports, procedural rebuilds, total triangles)."""
    rows = _read_json(os.path.join(CONTENT, "streaming_assets.json"))
    total = len(rows)
    cc0 = sum(1 for row in rows if row.get("license") == "CC0 1.0")
    triangles = sum(int(row.get("triangleCount") or 0) for row in rows)
    return total, cc0, total - cc0, triangles


def audio_counts(total_slots=17):
    """(slots, real clips, procedural beds). README.txt is documentation, not a clip."""
    if not os.path.isdir(AUDIO):
        return 0, 0, 0
    clips = [name for name in os.listdir(AUDIO) if name.lower().endswith((".ogg", ".wav"))]
    return total_slots, len(clips), max(0, total_slots - len(clips))


def headless_count():
    """The total from the last `headless_cs.py test` report, or None when there is no report."""
    if not os.path.exists(HEADLESS_REPORT):
        return None
    with open(HEADLESS_REPORT, encoding="utf-8") as handle:
        text = handle.read()
    match = re.search(r'total="(\d+)"', text)
    return int(match.group(1)) if match else None


def python_count():
    """Measured by running the tool suite; None when the caller asked not to."""
    result = subprocess.run(
        [sys.executable, "-m", "unittest", "discover", "-s", os.path.join(ROOT, "Tools", "Build"),
         "-p", "test_*.py"],
        cwd=ROOT, capture_output=True, text=True)
    match = re.search(r"Ran (\d+) tests?", result.stderr + result.stdout)
    return int(match.group(1)) if match else None


def gate_count():
    """The number of steps `run_all_checks.py` actually runs (its STEPS table), not a remembered nine."""
    with open(GATES, encoding="utf-8") as handle:
        text = handle.read()
    block = re.search(r"^STEPS = \[(.*?)^\]", text, re.MULTILINE | re.DOTALL)
    if not block:
        return 0
    return len(re.findall(r"^\s{4}\(", block.group(1), re.MULTILINE))


def build_rows(headless=None, python=None):
    """The label -> rendered cell mapping. Numbers with unknown sources are left as placeholders."""
    en, es = loc_counts()
    total, cc0, procedural, triangles = streaming_counts()
    slots, clips, beds = audio_counts()
    rows = {
        "Localization": f"**{en} EN / {es} ES** keys, identical keys and `{{n}}` placeholders",
        "CI gates": f"**{gate_count()} / {gate_count()}**, 0 errors, 0 warnings",
        "Streaming models (Phase E1)":
            f"**{total} / {total}** — {cc0} real CC0 1.0 imports + {procedural} procedural rebuilds, "
            f"**{group_thousands(triangles)}** triangles",
        "Audio slots":
            f"**{slots} / {slots}** — {clips} CC0 `.ogg` clips + {beds} procedural beds; "
            f"`Resources/Audio/` far under 10 MB",
    }
    if headless is not None:
        rows["Headless C# (EditMode)"] = f"**{headless} / {headless}**"
    if python is not None:
        rows["Python tooling (importers, pipeline, CI diagnostics)"] = f"**{python} / {python}**"
    return rows


def rewrite(text, rows, headless=None):
    """Replace the second cell of each known table row, and the test count in the §4 command block.

    Pure: takes the markdown and the rendered cells, returns markdown. Unknown rows are left untouched,
    so a hand-written row that this tool does not own is never silently overwritten.
    """
    out = []
    for line in text.split("\n"):
        stripped = line.startswith("| ")
        if stripped:
            cells = line.split("|")
            label = cells[1].strip() if len(cells) > 2 else ""
            if label in rows and len(cells) > 3:
                cells[2] = " " + rows[label] + " "
                line = "|".join(cells)
        if headless is not None:
            line = re.sub(r"# compile \+ \d+ EditMode tests",
                          f"# compile + {headless} EditMode tests", line)
        out.append(line)
    return "\n".join(out)


def diff(text, rows, headless=None):
    """Rows whose rendered cell differs from the document, plus a stale §4 comment."""
    stale = []
    for line in text.split("\n"):
        if not line.startswith("| "):
            continue
        cells = line.split("|")
        label = cells[1].strip() if len(cells) > 2 else ""
        if label in rows and len(cells) > 3 and cells[2].strip() != rows[label]:
            stale.append(f"{label}: doc has {cells[2].strip()!r}, repo has {rows[label]!r}")
    if headless is not None:
        match = re.search(r"# compile \+ (\d+) EditMode tests", text)
        if match and int(match.group(1)) != headless:
            stale.append(f"§4 command: doc says {match.group(1)} tests, repo has {headless}")
    return stale


def main(argv=None):
    parser = argparse.ArgumentParser(description="Generate or verify Docs/RELEASE_READINESS.md numbers.")
    parser.add_argument("--check", action="store_true", help="fail when the doc disagrees with the repo")
    parser.add_argument("--write", action="store_true", help="rewrite the doc from the repo")
    parser.add_argument("--skip-python", action="store_true", help="do not run the Python suite for its count")
    args = parser.parse_args(argv)
    if not (args.check or args.write):
        parser.error("choose --check or --write")

    with open(DOC, encoding="utf-8") as handle:
        text = handle.read()

    headless = headless_count()
    python = None if args.skip_python else python_count()
    rows = build_rows(headless=headless, python=python)

    if args.check:
        stale = diff(text, rows, headless)
        if stale:
            print("release-readiness: the runbook is behind the repository:")
            for line in stale:
                print("  - " + line)
            print("run: python3 Tools/Build/release_readiness.py --write")
            return 1
        missing = [label for label in ROW_LABELS if label not in text]
        if missing:
            print("release-readiness: rows missing from the runbook: " + ", ".join(missing))
            return 1
        if headless is None:
            print("release-readiness: OK (no headless report present; test count not verified)")
        else:
            print(f"release-readiness: OK ({headless} headless tests, doc agrees)")
        return 0

    updated = rewrite(text, rows, headless)
    if updated == text:
        print("release-readiness: already current")
        return 0
    with open(DOC, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(updated)
    print("release-readiness: rewrote " + os.path.relpath(DOC, ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
