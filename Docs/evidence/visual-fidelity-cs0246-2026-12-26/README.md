# CS0246 Volume errors — cloud run 51942543479 (2026-12-26)

First real-Unity compilation of the D-050 visual-fidelity ladder, on `main`
after PR #34 merged. Workflow: **Android APK (free cloud build)**,
run [51942543479](https://github.com/boss-of-python/Wayfinder/actions/runs/51942543479);
job "Build Wayfinder-dev.apk" (160596143845) failed at
*Unity 1 of 2: Setup Project* — the editor aborted batchmode before
`-executeMethod`, because Presentation had script compiler errors.

The "Explain the Unity result" job (160599380011) downloaded the 563,758-byte
job log and annotated exactly three compiler errors (quoted in KI-056):

- `CS0246 'VolumeProfile' could not be found`
- `CS0246 'Volume' could not be found`
- `CS0246 'VolumeParameter<>' could not be found`

Cause: those types live in `Unity.RenderPipelines.Core.Runtime`; the
Presentation asmdef referenced only `Unity.RenderPipelines.Universal.Runtime`,
and Unity asmdef references are not transitive. Fix: direct Core.Runtime
reference + stub types moved into a Core.Runtime stub assembly so
`unity_type_check.py` enforces it locally (KI-056).

Note: the Editor assembly sits downstream of Presentation and had not
compiled in this run, so this evidence neither clears nor condemns the
Editor-side files — the next dispatch is the test (KI-050).
