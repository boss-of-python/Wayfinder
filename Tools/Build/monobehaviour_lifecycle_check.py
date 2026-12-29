#!/usr/bin/env python3
"""
Static gate: no Unity engine objects in MonoBehaviour/ScriptableObject field initializers.

WHY THIS EXISTS
---------------
The first real Unity cloud build of the LEVEL 1–3 visual work (PR #44, run
52521005882) reported:

    UnityException: CreateImpl is not allowed to be called from a MonoBehaviour
    constructor (or instance field initializer), call it in Awake or Start instead.
    Called from MonoBehaviour 'VolumetricConeView' on game object 'VisualFidelityAvenue'.

`VolumetricConeView` declared `readonly MaterialPropertyBlock _properties =
new MaterialPropertyBlock();`. Adding the component runs the field initializer
inside the MonoBehaviour constructor, Unity refuses to create the native object,
logs the exception and leaves the field null — so every LEVEL 7 cone draw then
threw a NullReferenceException per frame. Nothing in the headless suite, the
syntax check or the Roslyn type check can see this: it is a Unity lifecycle
rule, not a type error.

WHAT IT CHECKS
--------------
For every C# file under Assets/, find classes whose base list mentions
MonoBehaviour or ScriptableObject, then flag *field-level* declarations
(directly in the class body, i.e. not inside a method) that initialise one of
the native-backed types Unity refuses to create there: Material, Mesh,
MaterialPropertyBlock, Texture2D/Texture3D, RenderTexture, ComputeBuffer,
GraphicsBuffer. `static` fields are allowed (they run on first use, not in the
constructor), and so are locals inside Awake/Start/any method.

WHAT IT DOES NOT PROVE
----------------------
It is a line scanner, not a C# parser: a field initializer hidden behind a
factory call (`= MakeBlock()`) is not detected, and neither is an engine object
created in a MonoBehaviour's explicit constructor. It catches the pattern that
actually shipped a broken build.

USAGE
-----
  python3 Tools/Build/monobehaviour_lifecycle_check.py            # exit 1 on findings
  python3 Tools/Build/monobehaviour_lifecycle_check.py --verbose  # list every scanned class
"""

from __future__ import annotations

import argparse
import os
import re
import sys
from dataclasses import dataclass

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
ASSETS = os.path.join(ROOT, "Assets")

# Native-backed types Unity will not create from a constructor / field initializer.
FORBIDDEN_TYPES = (
    "Material",
    "Mesh",
    "MaterialPropertyBlock",
    "Texture2D",
    "Texture3D",
    "Cubemap",
    "RenderTexture",
    "ComputeBuffer",
    "GraphicsBuffer",
)

NEW_RE = re.compile(r"=\s*new\s+(" + "|".join(FORBIDDEN_TYPES) + r")\b")
CLASS_RE = re.compile(r"\bclass\s+([A-Za-z_]\w*)\s*(?::\s*([^{]+?))?\s*(\{)?\s*$")
UNITY_BASE_RE = re.compile(r"\b(MonoBehaviour|ScriptableObject)\b")


@dataclass(frozen=True)
class Violation:
    path: str
    line: int
    class_name: str
    text: str

    def render(self) -> str:
        return f"{self.path}:{self.line}: [{self.class_name}] {self.text}"


def scan_source(text: str, path: str = "<memory>") -> list[Violation]:
    """Field-level native-object initializers inside Unity component classes."""
    findings: list[Violation] = []
    depth = 0
    body_depth = None  # brace depth of the class body currently being scanned
    pending = False  # class seen, waiting for its opening brace
    class_name = ""

    for number, raw in enumerate(text.splitlines(), start=1):
        line = raw.split("//", 1)[0]

        if pending:
            # Class declaration whose opening brace sits on a later line.
            if "{" in line:
                pending = False
                body_depth = depth + 1
        elif body_depth is None:
            match = CLASS_RE.search(line)
            if match and match.group(2) and UNITY_BASE_RE.search(match.group(2)):
                class_name = match.group(1)
                if match.group(3):
                    body_depth = depth + 1
                else:
                    pending = True
        elif depth == body_depth:
            stripped = line.strip()
            if stripped and "static" not in stripped and NEW_RE.search(stripped):
                # Expression-bodied members and lambdas (`Type Name() => …`, `void
                # F() { … }` shorthand) run at call time, not in the constructor.
                declarator = stripped.split("=", 1)[0]
                is_member_signature = "=>" in stripped or "(" in declarator
                if not is_member_signature:
                    findings.append(Violation(path, number, class_name, stripped))

        depth += line.count("{") - line.count("}")
        if body_depth is not None and not pending and depth < body_depth:
            body_depth = None
            class_name = ""

    return findings


def scan_tree(root: str = ASSETS) -> list[Violation]:
    findings: list[Violation] = []
    for dirpath, _, files in os.walk(root):
        for name in sorted(files):
            if not name.endswith(".cs"):
                continue
            path = os.path.join(dirpath, name)
            with open(path, encoding="utf-8") as handle:
                findings.extend(scan_source(handle.read(), os.path.relpath(path, ROOT)))
    return findings


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verbose", action="store_true", help="print the scan summary")
    args = parser.parse_args(argv)

    findings = scan_tree()
    if args.verbose:
        print(f"monobehaviour-lifecycle: scanned {ASSETS}")
    if not findings:
        print("monobehaviour-lifecycle: OK — no engine objects created in component field initializers")
        return 0

    print("monobehaviour-lifecycle: FAILED — create these in Awake/Start instead:", file=sys.stderr)
    for finding in findings:
        print("  " + finding.render(), file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
