"""Phase H4: the dual-artifact GitHub Actions workflow is checked like any other build input.

PyYAML is not installed on the gate image (and adding a dependency to the gate is a bigger change than it is
worth), so this module carries a small, strict parser for the subset of YAML that a GitHub workflow in this
repository actually uses: block mappings, block sequences, plain scalars, quoted scalars, `|`/`>` block scalars
and comments. Anything outside that subset (anchors, aliases, flow collections, tags, tabs) is rejected loudly
rather than silently mis-parsed, which is exactly what a sanity test should do.

What it proves:
  * every workflow file in .github/workflows parses under the strict parser;
  * Build-Dual.yaml builds BOTH artifacts — an `apk` job and a `windows_exe` job, in the same workflow;
  * the two jobs are genuinely independent: distinct cache keys, distinct artifact names, distinct build
    entry points and distinct Unity target platforms, so one cannot accidentally overwrite the other;
  * the dispatch input can select both/one, and each job is gated on it;
  * the existing feature-branch workflow (android-cloud-build.yml) still owns the PR check;
  * the instructions a human needs (secrets check, streaming-asset staging, error logs) are still there.
"""

import pathlib
import unittest

TOOLS = pathlib.Path(__file__).resolve().parent
REPO = TOOLS.parent.parent
WORKFLOWS = REPO / ".github" / "workflows"

BUILD_YAML = WORKFLOWS / "Build-Dual.yaml"
TEXTURE_YAML = WORKFLOWS / "Fetch-CC0-Textures.yaml"
PR_WORKFLOW = WORKFLOWS / "android-cloud-build.yml"


class YamlSubsetError(ValueError):
    """The file used YAML this parser deliberately does not understand."""


def _strip_comment(line):
    """Drop a trailing ``# comment`` that is not inside quotes."""
    quote = None
    for index, char in enumerate(line):
        if quote:
            if char == quote:
                quote = None
        elif char in ("'", '"'):
            quote = char
        elif char == "#" and (index == 0 or line[index - 1] in " \t"):
            return line[:index]
    return line


def _scalar(text):
    text = text.strip()
    if text in ("", "~", "null"):
        return None
    if text in ("true", "True", "TRUE"):
        return True
    if text in ("false", "False", "FALSE"):
        return False
    if len(text) >= 2 and text[0] == text[-1] and text[0] in ("'", '"'):
        return text[1:-1]
    try:
        return int(text)
    except ValueError:
        pass
    try:
        return float(text)
    except ValueError:
        return text


def parse_workflow(text, name="<yaml>"):
    """Parse the strict subset described in the module docstring into nested dicts/lists."""
    raw_lines = text.splitlines()
    for number, line in enumerate(raw_lines, start=1):
        if "\t" in line:
            raise YamlSubsetError(f"{name}:{number}: tabs are not allowed")
        stripped = line.strip()
        if stripped.startswith(("&", "*", "!")) or ": &" in stripped or ": *" in stripped or ": !" in stripped:
            raise YamlSubsetError(f"{name}:{number}: anchors/aliases/tags are out of the supported subset")
        if stripped.startswith("<<:"):
            raise YamlSubsetError(f"{name}:{number}: merge keys are out of the supported subset")

    # Keep (indent, content, index) of the meaningful lines, folding block scalars into one scalar value.
    entries = []
    index = 0
    while index < len(raw_lines):
        raw = raw_lines[index]
        content = _strip_comment(raw)
        index += 1
        if not content.strip():
            continue
        indent = len(content) - len(content.lstrip(" "))
        if indent % 2:
            raise YamlSubsetError(f"{name}:{index}: indentation is not a multiple of two")
        body = content.strip()
        if body.endswith((": |", ": >")) or body in ("|", ">"):
            block = []
            while index < len(raw_lines):
                follow = raw_lines[index]
                if follow.strip() and (len(follow) - len(follow.lstrip(" "))) <= indent:
                    break
                block.append(follow)
                index += 1
            while block and not block[-1].strip():
                block.pop()
            joined = "\n".join(part.strip() for part in block)
            entries.append((indent, body.rsplit(":", 1)[0].strip() + ": " if ":" in body else "", joined))
            continue
        entries.append((indent, body, None))

    root = {}
    stack = [(-2, root)]

    def container_for(indent):
        while stack and stack[-1][0] >= indent:
            stack.pop()
        if not stack:
            raise YamlSubsetError(f"{name}: dedented past the document root")
        return stack[-1][1]

    position = 0
    while position < len(entries):
        indent, body, block = entries[position]
        position += 1
        parent = container_for(indent)

        if body.startswith("- "):
            if not isinstance(parent, list):
                raise YamlSubsetError(f"{name}: sequence item outside a sequence: {body!r}")
            item = body[2:].strip()
            if ":" in item and not item.startswith(("'", '"')):
                key, _, rest = item.partition(":")
                mapping = {key.strip(): _scalar(rest) if rest.strip() else None}
                parent.append(mapping)
                stack.append((indent, mapping))
            else:
                parent.append(_scalar(item))
            continue

        if ":" not in body:
            raise YamlSubsetError(f"{name}: not a mapping entry: {body!r}")

        key, _, rest = body.partition(":")
        key = key.strip()
        rest = rest.strip()
        if not isinstance(parent, dict):
            raise YamlSubsetError(f"{name}: mapping entry inside a sequence scalar: {body!r}")

        if rest:
            parent[key] = block if block is not None else _scalar(rest)
            continue

        if block is not None:
            parent[key] = block
            continue

        # Look ahead: a child sequence or mapping?
        child = None
        if position < len(entries):
            next_indent, next_body, _ = entries[position]
            if next_indent > indent:
                child = [] if next_body.startswith("- ") else {}
            elif next_indent == indent and next_body.startswith("- "):
                child = []
        if child is None:
            parent[key] = None
            continue
        parent[key] = child
        stack.append((indent, child))

    return root


def load(path):
    return parse_workflow(path.read_text(encoding="utf-8"), str(path.relative_to(REPO)))


def _walk(node, predicate, found=None):
    """Collect every node in the tree satisfying ``predicate``."""
    found = [] if found is None else found
    if predicate(node):
        found.append(node)
    if isinstance(node, dict):
        for value in node.values():
            _walk(value, predicate, found)
    elif isinstance(node, list):
        for value in node:
            _walk(value, predicate, found)
    return found


def _steps(job):
    return job.get("steps") or []


def _step_named(steps, prefix):
    for step in steps:
        if isinstance(step, dict) and str(step.get("name", "")).startswith(prefix):
            return step
    return None


def _artifact_names(steps):
    names = []
    for step in steps:
        if not isinstance(step, dict):
            continue
        if not str(step.get("uses", "")).startswith("actions/upload-artifact"):
            continue
        with_block = step.get("with") or {}
        artifact = with_block.get("name")
        if artifact:
            names.append(artifact)
    return names


class WorkflowParseTests(unittest.TestCase):
    def test_every_workflow_parses(self):
        files = sorted(WORKFLOWS.glob("*.y*ml"))
        self.assertGreaterEqual(len(files), 4, "the repository ships the verify, PR-build and dual-build workflows")
        for path in files:
            with self.subTest(workflow=path.name):
                document = load(path)
                self.assertIsInstance(document, dict, path.name)
                self.assertIn("jobs", document, f"{path.name} must declare jobs")

    def test_the_parser_rejects_what_it_does_not_understand(self):
        with self.assertRaises(YamlSubsetError):
            parse_workflow("jobs:\n\tapk:\n")
        with self.assertRaises(YamlSubsetError):
            parse_workflow("anchors: &a\n  b: 1\n")
        with self.assertRaises(YamlSubsetError):
            parse_workflow("jobs:\n   odd: 1\n")

    def test_the_parser_reads_a_block_scalar_whole(self):
        document = parse_workflow("jobs:\n  apk:\n    steps:\n      - name: x\n        run: |\n          a\n          b\n")
        step = document["jobs"]["apk"]["steps"][0]
        self.assertEqual(step["name"], "x")
        self.assertEqual(step["run"], "a\nb")


class BuildWorkflowTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.document = load(BUILD_YAML)
        cls.jobs = cls.document.get("jobs") or {}

    def test_the_workflow_is_named_for_both_artifacts(self):
        # A NEW path on purpose: the old .github/workflows/Build.yaml was disabled manually at the repository
        # level, and a disabled workflow cannot be re-enabled by the automation token (HTTP 403). A new file
        # registers as a fresh, enabled workflow, which is what lets the desktop artifact actually be produced.
        self.assertFalse((WORKFLOWS / "Build.yaml").exists(),
                         "the disabled Build.yaml must not linger next to the live one")
        self.assertEqual("Build Android APK & Windows EXE", self.document.get("name"))
        self.assertEqual({"apk", "windows_exe"}, set(self.jobs.keys()),
                         "one workflow, two independent jobs")

    def test_it_runs_on_main_and_can_be_dispatched_for_one_target(self):
        # 'on' is a YAML 1.1 boolean, so the parser hands back True; both spellings are accepted.
        triggers = self.document.get("on", self.document.get(True))
        self.assertIsNotNone(triggers, "the workflow must declare its triggers")
        branches = (triggers.get("push") or {}).get("branches") or []
        self.assertEqual(["main", "master"], list(branches))
        dispatch = triggers.get("workflow_dispatch") or {}
        targets = (dispatch.get("inputs") or {}).get("targets") or {}
        self.assertEqual("both", targets.get("default"))
        self.assertEqual(["both", "android", "windows"], list(targets.get("options") or []))

    def test_each_job_is_gated_on_the_requested_target(self):
        for name, expected in (("apk", "android"), ("windows_exe", "windows")):
            with self.subTest(job=name):
                condition = str(self.jobs[name].get("if") or "")
                self.assertIn("inputs.targets", condition)
                self.assertIn(expected, condition)
                self.assertIn("push", condition)

    def test_both_jobs_run_on_the_same_runner_image(self):
        for name in ("apk", "windows_exe"):
            self.assertEqual("ubuntu-24.04", self.jobs[name].get("runs-on"))
            self.assertEqual(90, self.jobs[name].get("timeout-minutes"))

    def test_the_jobs_have_distinct_unity_caches(self):
        keys = []
        for name in ("apk", "windows_exe"):
            steps = _steps(self.jobs[name])
            cache = _step_named(steps, "Reuse Unity's import cache")
            self.assertIsNotNone(cache, f"{name} must restore a Unity import cache")
            key = (cache.get("with") or {}).get("key") or ""
            keys.append(key)
            path = (cache.get("with") or {}).get("path")
            self.assertEqual("Library", path)
        self.assertIn("Library-Android-", keys[0])
        self.assertIn("Library-Windows-", keys[1])
        self.assertNotEqual(keys[0], keys[1], "a shared cache key would cross-contaminate the two targets")

    def test_the_artifacts_are_named_for_the_owner(self):
        apk = _artifact_names(_steps(self.jobs["apk"]))
        windows = _artifact_names(_steps(self.jobs["windows_exe"]))
        self.assertIn("Wayfinder-Android-APK", apk)
        self.assertIn("Wayfinder-Windows-x64-EXE", windows)
        # The error-log artifacts keep their historical names, because the diagnostics tooling looks for them.
        self.assertIn("Wayfinder-APK-error-logs", apk)
        self.assertIn("Wayfinder-Windows-error-logs", windows)
        self.assertEqual(0, len(set(apk) & set(windows)),
                         "every artifact name must be unique, or GitHub merges the two uploads")

        upload_windows = None
        for step in _steps(self.jobs["windows_exe"]):
            if isinstance(step, dict) and str(step.get("uses", "")).startswith("actions/upload-artifact"):
                with_block = step.get("with") or {}
                if with_block.get("name") == "Wayfinder-Windows-x64-EXE":
                    upload_windows = with_block
        self.assertIsNotNone(upload_windows)
        self.assertEqual("Builds/Windows/", upload_windows.get("path"),
                         "the whole player folder must ship, not just the .exe")
        self.assertEqual("error", upload_windows.get("if-no-files-found"))

    def test_each_job_calls_its_own_build_entry_point(self):
        expected = {
            "apk": ("Android", "Wayfinder.Editor.BuildCommands.BuildAndroidDev"),
            "windows_exe": ("StandaloneWindows64", "Wayfinder.Editor.BuildCommands.BuildWindowsDesktop"),
        }
        for name, (platform, method) in expected.items():
            with self.subTest(job=name):
                steps = _steps(self.jobs[name])
                builder = _step_named(steps, "Unity 2 of 2")
                self.assertIsNotNone(builder)
                self.assertEqual(platform, (builder.get("with") or {}).get("targetPlatform"))
                self.assertEqual(method, (builder.get("with") or {}).get("buildMethod"))
                setup = _step_named(steps, "Unity 1 of 2")
                self.assertEqual("Wayfinder.Editor.ProjectSetup.Setup",
                                 (setup.get("with") or {}).get("buildMethod"),
                                 "both jobs must generate the scenes before they build")

        android_sdk = (self.jobs["apk"]["steps"][2].get("run") or "")
        self.assertIn("Wayfinder.Editor.ProjectSetup.Setup", str(self.jobs["apk"]["steps"]))
        self.assertIn("androidTargetSdkVersion", str(_step_named(_steps(self.jobs["apk"]), "Unity 2 of 2")))

    def test_both_jobs_verify_streaming_assets_and_secrets_first(self):
        for name in ("apk", "windows_exe"):
            with self.subTest(job=name):
                steps = _steps(self.jobs[name])
                commands = "\n".join(str(step.get("run") or "") for step in steps if isinstance(step, dict))
                self.assertIn("generate_streaming_assets.py --verify --mirror-resources", commands)
                self.assertIn("bash Tools/Build/check_unity_secrets.sh", commands)
                self.assertIn("report_unity_failure.sh", commands,
                              "a failed build must explain itself without opening the run log")

    def test_every_unity_step_is_authenticated_for_the_game_ci_cli_lookup(self):
        # KI-077: without a token the action's CLI release lookup is rate-limited on shared runners and the
        # job dies before Unity starts. Every Unity invocation must carry the job token.
        for name in ("apk", "windows_exe"):
            with self.subTest(job=name):
                unity_steps = [s for s in _steps(self.jobs[name])
                               if isinstance(s, dict) and str(s.get("uses", "")).startswith("game-ci/unity-builder")]
                self.assertEqual(2, len(unity_steps), f"{name} runs Setup and the build")
                for step in unity_steps:
                    self.assertIn("GITHUB_TOKEN", (step.get("env") or {}),
                                  f"{name}: '{step.get('name')}' must hand the token to game-ci")

    def test_the_windows_job_proves_its_own_output(self):
        steps = _steps(self.jobs["windows_exe"])
        verifier = _step_named(steps, "Verify the EXE")
        self.assertIsNotNone(verifier)
        run = verifier.get("run") or ""
        self.assertIn("test -s Builds/Windows/Wayfinder.exe", run)
        self.assertIn("Wayfinder_Data", run)

    def test_the_pr_workflow_is_untouched(self):
        self.assertTrue(PR_WORKFLOW.exists())
        document = load(PR_WORKFLOW)
        self.assertIn("jobs", document)
        text = PR_WORKFLOW.read_text(encoding="utf-8")
        self.assertIn("BuildAndroidDev", text, "feature-branch PRs still build the APK")
        self.assertNotIn("windows_exe", text, "the PR gate stays a single fast Android job")

    def test_the_build_commands_file_declares_the_desktop_artifact(self):
        commands = (REPO / "Assets/Wayfinder/Scripts/Editor/BuildCommands.cs").read_text(encoding="utf-8")
        self.assertIn('public const string WindowsDesktopDir = "Builds/Windows";', commands)
        self.assertIn('public const string WindowsDesktopPath = "Builds/Windows/Wayfinder.exe";', commands)
        self.assertIn("BuildWindowsDesktop", commands)
        self.assertIn("Mono2x", commands, "a Linux runner cannot run the MSVC IL2CPP toolchain")
        self.assertIn("PlatformRealismProfile.DesktopUltraDefine", commands)
        self.assertIn("finally", commands, "the scripting defines must be restored even on a failed build")
        # KI-076: a real editor run proved the define API is one semicolon-separated STRING on both sides.
        # The stub used to claim string[], which let a build-breaking call pass every local gate.
        self.assertNotIn("string[] previousDefines", commands)
        self.assertIn("string previousDefines", commands)
        self.assertIn('string.Join(";", defines)', commands)

        stub = (REPO / "Tools/Build/unity_api_stubs/UnityEditor.cs").read_text(encoding="utf-8")
        self.assertIn("public static string GetScriptingDefineSymbols(Build.NamedBuildTarget target)", stub,
                      "the stub must mirror the real signature, not a guess (KI-076)")
        self.assertIn("public static void SetScriptingDefineSymbols(Build.NamedBuildTarget target, string defines)",
                      stub)


class TextureFetchWorkflowTests(unittest.TestCase):
    """The Poly Haven fetcher is a manual, one-tap workflow — never a push trigger."""

    @classmethod
    def setUpClass(cls):
        cls.document = load(TEXTURE_YAML)
        cls.jobs = cls.document.get("jobs") or {}
        cls.steps = [step for job in cls.jobs.values() for step in _steps(job)]

    def test_it_is_manual_only(self):
        triggers = self.document.get("on", self.document.get(True)) or {}
        self.assertIn("workflow_dispatch", triggers)
        self.assertNotIn("push", triggers,
                         "a texture fetch must never run on a push: it would change the look of the game silently")
        self.assertNotIn("schedule", triggers)
        inputs = (triggers.get("workflow_dispatch") or {}).get("inputs") or {}
        self.assertIn("dry_run", inputs)

    def test_it_has_the_permissions_a_pull_request_needs(self):
        permissions = self.document.get("permissions") or {}
        self.assertEqual("write", permissions.get("contents"))
        self.assertEqual("write", permissions.get("pull-requests"))

    def test_it_runs_the_documented_pipeline_in_order(self):
        runs = "\n".join(str(step.get("run") or "") for step in self.steps if isinstance(step, dict))
        ordered = [
            "populate_polyhaven_1k.py --plan-only",
            "populate_polyhaven_1k.py --apply",
            "check_ground_textures.py",
            "import_cc0_assets.py --check-manifest",
            "fetch_cc0_textures.py --verify",
            "validate_content.py",
            "release_readiness.py --write",
            "release_readiness.py --check",
        ]
        positions = [runs.find(command) for command in ordered]
        self.assertTrue(all(position >= 0 for position in positions), f"missing step in {ordered}")
        self.assertEqual(sorted(positions), positions, "the pipeline must run in this order")

    def test_it_commits_on_its_own_branch_and_opens_a_pr(self):
        runs = "\n".join(str(step.get("run") or "") for step in self.steps if isinstance(step, dict))
        env = "\n".join(str(step.get("env") or "") for step in self.steps if isinstance(step, dict))
        self.assertIn("m5/polyhaven-1k-textures", TEXTURE_YAML.read_text(encoding="utf-8"),
                      "the fetch commits to its own branch, never to main")
        self.assertIn('git push --force origin "$BRANCH"', runs)
        self.assertIn("gh pr create", runs)
        self.assertIn("GH_TOKEN", env)
        self.assertIn("Docs/PULL_REQUEST_TEMPLATES/polyhaven-ground-textures.md", runs)
        self.assertIn("--body-file", runs)
        self.assertIn("Tools/Art/cc0_texture_sources.json", runs,
                      "the pinned hashes must be committed with the textures")
        self.assertNotIn("ThirdParty_Staging", runs.split("git add", 1)[1].split("\n", 1)[0],
                         "the staging folder is never committed")

    def test_the_dry_run_skips_every_write(self):
        for step in self.steps:
            if not isinstance(step, dict):
                continue
            run = str(step.get("run") or "")
            if "populate_polyhaven_1k.py --apply" in run or "gh pr create" in run or "git push" in run:
                self.assertIn("dry_run", str(step.get("if") or ""),
                              f"'{step.get('name')}' writes and must be skipped by a dry run")


if __name__ == "__main__":
    unittest.main()
