# The first ten minutes — Wayfinder's tutorial

Phase F3. This is the guided first run: six moments that teach the loop in under ten minutes (§2.3),
shown as one line in the HUD and spoken once through the caption channel. It is the goal-shaped
counterpart to the Phase F2 hints, which teach a *control* at the moment a player happens to meet it.

## The contract

* **Nothing is gated.** No step blocks a control, pauses the game, or locks a menu. A step completes
  because the world proves it happened — drive far enough, open the map, engage 4H/4L, attach the winch,
  bank Salvage, turn in a job.
* **Nothing is re-taught.** Progress is persisted one flag per completed step
  (`tutorial.step.0` … `tutorial.step.5`) inside the save's existing `TutorialFlags` set, so there is no
  save-schema bump and no migration: a reload continues the tour where it stopped, and an older save that
  has already done everything sees it end on the first tick instead of starting again.
* **Nothing walks backwards.** The step count is derived by reading flags from the first missing index, and
  `TutorialPlan.NextStepIndex` only ever skips forward, so a corrupt or hand-edited save can at worst
  re-teach one step.
* **It retires itself.** Turning in the first contract (Q01) clears `tutorial.active` (`FinishTutorial()`),
  which is the §5.6 rule: the tutorial is over when the loop has been completed once. The completed-step
  flags stay, so the save still records what was taught.

## The six steps

| # | Step | Completes when | Line |
|---|---|---|---|
| 1 | `GetMoving` | 40 m driven (same moment as the first hint) | Drive forward — the ridge marker starts your map. |
| 2 | `OpenTheMap` | the map has been opened once | Open the map (M) to see the ground you have covered. |
| 3 | `EngageFourByFour` | 4H or 4L engaged | Loose ground: switch to 4H, or 4L on a climb. |
| 4 | `WinchOut` | the winch has been attached to an anchor | Stuck? Attach the winch to an anchor and reel out. |
| 5 | `BankSalvage` | at least one unit of Salvage banked | Bank your loose Salvage at the garage before it is lost. |
| 6 | `TurnInTheFirstJob` | any mission completed | Turn in your first job at the garage board. |

A player who banks Salvage before touching the map does not get told to un-bank it: the map step is simply
already satisfied and disappears. That is the whole "skip what already happened" rule in one sentence.

## Where it lives

| Piece | File | Notes |
|---|---|---|
| The plan (engine-free) | `Scripts/Campaign/TutorialPlan.cs` | steps, signals, satisfaction, ordering, the eight localized lines |
| The progress (persisted) | `Scripts/Campaign/CampaignSession.Tutorial.cs` | `TutorialStepsCompleted`, `AdvanceTutorial`, `MarkTutorialStepComplete`, `FinishTutorial` |
| The HUD line | `Scripts/Campaign/CampaignViewModels.cs` (`HudModel.TutorialLine`) | built outside the driver so the wording is testable |
| The driver tick | `Scripts/Presentation/VerticalSliceDriver.cs` (`TickTutorial`) | twice a second, toast + caption on a real change |
| The strings | `Content/loc_en.json`, `Content/loc_es.json` | `tutorial.header`, `tutorial.done`, `tutorial.step.*` |
| The tests | `Tests/EditMode/TutorialPlanTests.cs` | 8 tests: ordering, clamping, persistence, retirement, localization |

## Playing it

1. Start a new save. The HUD's last line reads **Tutorial 1/6 · Drive forward …**
2. Drive ~40 m toward the ridge marker. The line advances and a toast repeats it.
3. Press **M** to open the map.
4. On loose ground, tap **4H** (or **4L** on a climb).
5. Get stuck on purpose, attach the winch to an anchor and reel out.
6. Return to the garage, bank the loose Salvage, and turn in **Q01 First Tracks**.
7. The tour closes with *Tutorial complete — the map is yours.* and never returns on that save.

## What is not verified

The lines have never been read by a player, the HUD block is now five lines tall on a phone, and no
localization pass has been done by a Spanish speaker (the values are authored, not machine-translated).
KI-065 / KI-050 territory: text length on a real screen and the reading order through a screen reader are
still device work.
