# Owner/device checklist — what only a phone can answer

Everything in this repository is verified on a Linux box without Unity: 397 headless C# tests, a
12-assembly Unity API type-check against hand-written stubs, seven Python gates, and (in the cloud)
a real Unity 6000.3.26f1 compile of all 12 assemblies that produces `Wayfinder-dev.apk`.

**None of that is a device result.** No frame rate, thermal reading, screenshot, touch feel or audio
impression exists for this project, and this document is the list of things that can only be closed
by a person holding a phone. It is written so that a single sitting produces evidence that can be
recorded honestly — including "it looked wrong".

Prerequisites: an APK from a green run of `.github/workflows/android-dev-build.yml` (or a local
Unity build), the phone, and about an hour. Nothing here needs root, USB debugging, or a paid service.

---

## 0. Before you install

| Check | How | Record |
|---|---|---|
| APK identity | `sha256sum Wayfinder-dev.apk` on the machine that built it | hash, run URL |
| Editor version | run page → "Unity 6000.3.26f1" (or the pinned patch) | version string |
| Build kind | the workflow builds **development, unsigned** | "dev build, not release" |

Write the hash down. Every observation below belongs to *that* APK; an older one answers a
different question.

## 1. Install and first launch

- [ ] Copy the APK to the phone with an owner-controlled method, tap-install, then revoke the
      temporary "install unknown apps" permission.
- [ ] Launch. The title screen must appear within a few seconds, in landscape.
- [ ] `adb logcat -s Unity` (USB debugging on) or an on-screen log viewer: record the first
      20 lines. Expected: no `[Wayfinder] Campaign content failed to load`, no
      `Shader … not found` warnings about `Wayfinder/`, no `MissingReferenceException`.
- [ ] Record: Android version, device model, RAM variant, screen size/DPI.

If content fails to load, stop here — the message names the missing file, and everything past this
point would be testing a broken build.

## 2. LEVEL 0 parity (the baseline contract)

LEVEL 0 is the untouched look from before the visual ladder, and it must be pixel-identical to what
it always was. The settings screen walks the quality tier; the visual driver maps it to the ladder.

- [ ] Set the quality tier to its lowest setting, enter the slice, drive the same short loop twice.
- [ ] Capture two screenshots ~5 s apart in the same spot.
- [ ] Compare against the desktop reference capture in `Docs/evidence/` (same camera pose, same
      time of day). Differences are a bug, not an improvement: write down what moved.

## 3. LEVEL ladder, one step at a time

For each step below, raise the tier **one notch**, return to the same spot, and capture one
screenshot. Do not skip ahead: the point is to know which notch introduced a problem.

| Notch | What should appear | Common failure to look for |
|---|---|---|
| 1 | instanced props/scatter, denser roadside detail | props missing entirely (a stripped instanced shader) |
| 2 | PBR surfaces: mortar lines, gravel grain, tile scale | smeared/giant texture scale |
| 3 | procedural skybox, sun direction clean at low angle | flat sky, or the sky lighting the scene wrongly |
| 4 | ambient occlusion in crevices | AO in the wrong place (screen-space fog + depth) |
| 5 | wet ground darkening and sheen after rain | surface that never dries, or a mirror-like road |
| 6 | shadows with soft contact under the vehicle | shadow acne, peter-panning |
| 7 | volumetric cones around lamps at dusk | missing cones (KI-060 class of bug) |
| 8 | rain streaks, puddle ripples, wheel spray | streaks drawn but ground never ripples (KI-063 class) |
| 9 | split-tone grading, filmic contrast | crushed blacks or banding |

- [ ] Every notch: screenshot + a one-line verdict ("as expected" / "what I saw instead").
- [ ] **Notch 2 with a real texture set installed (Phase G2):** the eight ground materials either all
      swap to the 1K files or all stay on the generated maps — a half-swapped set means a slot name is
      wrong. At notch 0/1 the picture must be **unchanged** from before the files were added; if it moved,
      the LEVEL gate is broken and that is a blocker, not a note.
- [ ] With a real set installed: look for a visible seam every `TileWorldSizeMeters` (1.2–2.0 m) and for
      normal-map lighting that fights the sun direction (a flipped green channel looks like lit-from-below).
- [ ] Note the tier at which the frame pacing first becomes visibly rough — **describe** it
      ("stutters when turning"), never convert it into an FPS number.

### 3a. The Phase E1 mesh set (60 models, only a phone can judge them)

Every one of the 60 models is deterministic geometry generated in-repo. What no headless test can
answer is whether they *look* right, so each biome needs one drive-through with the camera stopped:

- [ ] City: ruined mid-rise, water tower, gas canopy, billboard, bus shelter, gantry, sedan wreck and
      jersey barriers visible above the scatter — and none of them sunk into or floating over the road.
- [ ] Forest: birch and deadwood stand beside the pine silhouette; a ranger cabin, timber dock and
      fallen-log bridge sit on their lowest plane, not half a metre under the ground.
- [ ] Canyon: sandstone arch and mesa spire read as rock, mine portal and trestle are not floating on
      the cliff grade, signposts are upright.
- [ ] Wetlands: stilt shack, boardwalk, beached boat, sluice gate and reeds sit in/over the water
      edge correctly.
- [ ] Highlands: radar dome, alpine shelter, avalanche shed, ski-lift pylon and snow pines; check the
      snow-pine colour against the terrain material.
- [ ] Vehicles: wheel arch flares follow the wheels, roof-rack detail is not inside the cab, and the
      wheels still look centred on their axles.
- [ ] Note the coarse triangle count of the densest biome (Canyon and City scatter the most) and
      whether driving through it changes frame pacing — again, describe it, do not invent an FPS.

### 3b. Terrain relief and re-authored content (Phase E2, KI-068)

The mainland now has biome relief, and every authored road/lane/POI height was re-derived on the real
runtime surface. What to look for, driving one loop per biome:

- [ ] Roads still feel *exactly* as they did: the corridor is graded flat, so no bump, step or lip should
      appear on any authored surface, including the Q07 canyon bridge approach.
- [ ] Forest: rolling hills with creek hollows, not a flat blanket. Highlands: the Frontier Observatory
      summit should read as a summit from a distance.
- [ ] Canyon: mesas should look flat-topped from above and like ramps from beside — if any face looks
      vertical or the truck cannot climb them at all, note where.
- [ ] Wetlands: still flat and braided. If it reads hilly, that is a bug, not a feature.
- [ ] Every garage, camp, landmark, cache and contract socket sits on the ground (KI-068 re-authoring):
      nothing floating, nothing buried. Name the id of any that does not.
- [ ] Note whether the relief changes frame pacing at any visual tier — describe it, never quantify it.

### 3c. Micro-places and visible rebuilding (Phase E2 part 2)

- [ ] Visit all nine: Downtown Plaza, Collapsed Interchange, Old Logging Camp, Fire-Lookout Ridge,
      Sandstone Arch Crossing, Abandoned Mine Quarry, Stilt Fishing Village, Alpine Cable-Car Outpost,
      Frontier Observatory Summit. Each should read as a *place* (several props, one silhouette family),
      not as one lonely model.
- [ ] Nothing in a micro-place may stand in the road, inside a garage apron, or tilted into a hillside.
- [ ] Repair the Q07 bridge: its barriers should disappear and the intact span appear on the next chunk
      build — once, not every frame.
- [ ] Activate a regional relay: its beacon lights immediately; activate all five and confirm all beacons
      stay lit after a save/reload (the state must come back with the save).
- [ ] Clear a rockfall shortcut: the boulders disappear; the bridge flag alone must not clear it.
- [ ] If a beacon does not glow at distance, say so — that is a real-material question, not a code one.

### 3d. The Meridian Silence: radio logs and field events (Phase E3)

- [ ] Accept a mission at the garage: a radio banner should appear within a second, name the voice and
      the log title, and fade on its own after 6 s (9 s for long logs). Tapping it dismisses it early.
- [ ] Open Journal (new button, left column above WINCH): every log you have heard is listed newest
      first with its voice. It must never be empty after the opening mission.
- [ ] Save, quit, relaunch, continue: the journal keeps its entries and **no banner replays** — a heard
      log must never be shown twice.
- [ ] Turn on high contrast (§5): the banner plate should become solid black with white text.
- [ ] Set UI scale to 150 % (§5): the journal and banner text should grow with it and stay inside the
      plate — clipping is a real bug, report it with a screenshot.
- [ ] Field events: the journal lists what the current biome is offering today. Note the titles you see
      and whether they change after a day of play (the rotation is seeded by day + biome + progress).
- [ ] Complete a supply-drone or winch event if you can reach one: its bonus should bank once, and
      resolving it again (reloading and retrying) must **not** pay twice.
- [ ] Run one Frontier Trial: tap start, drive at least 200 m (the button tells you how much further you
      owe), then tap again. Your time, and a later personal best, appear in the journal; the bonus is paid
      only on the first completed run.
- [ ] Tap start and immediately tap again while parked: it must refuse ("drive N m more"), bank nothing, and
      save no best time.
- [ ] Start a trial, then return to the garage (or trigger a rescue): the timer must be gone on the next
      expedition, not still counting.
- [ ] Nothing here may ask for an account, a network connection or a purchase — the whole layer is local
      content.

### 3e. Field events in the world, road grip, captions (Phase E4)

Field events are no longer journal-only: the rig must physically reach a prop. Five winch obstacles, four
hazard surges and four supply drones are placed across the island; each biome offers two.

- [ ] Drive to a supply drone (a blue-grey pod with a solar mast) or a creek gauge. Within ~22 m a button
      appears above the drive panel: **Recover drone** / **Read gauge**. Driving away hides it again.
- [ ] Tap it: the event resolves exactly once, the journal records it, and the button disappears. It must not
      reappear after a reload.
- [ ] Reach a winch obstacle (a fallen log bridge across the track). With **no winch module** researched the
      button shows **Winch required** and is greyed out — that is correct, not a bug. Fit the winch and it
      becomes **Winch obstacle** and pays out.
- [ ] Open the map: field events appear as blue rings named "Field event". Inside ~45 m of one you get the
      true point; further out only a search area is drawn — the map must not become a GPS.
- [ ] Road grip (A3): in Meridian Ruins drive along the tarmac, then across the shoulder onto broken
      asphalt while braking and turning. The rig must feel noticeably less planted off the road. Repeat in
      Frostline (ploughed snow vs scree) and the Wetlands (gravel track vs shallow mud — mud must still be
      the worst surface; a hazard always beats the road override).
- [ ] Subtitles (Settings, default **on**): the tide toggle row moved to the right column; the new
      **Subtitles & captions** row sits on the left. With it on, attaching and releasing the winch and
      approaching a hazard surge each show a short banner. With it off, no caption banners appear — the
      radio logs still live in the Journal, and nothing is lost.
- [ ] Switch the language to Spanish (if shipped) and confirm the caption and event buttons read as Spanish,
      not English and not a raw key.

### 3f. Tactile driving: drivetrain, winch cable, haptics (Phase F1, KI-071)

Three pills live on the right edge above the minimap: **4H**, **4L** and **DIFF**. Each shows its state, and
each is a single tap. 4L and DIFF are researched parts, so on a fresh save they are greyed out — that is
correct, not a bug.

- [ ] Tap **4H** on a gravel or mud track: the rig should pull noticeably harder on loose ground than on the
      tarmac right next to it. Fuel should visibly drop faster (+8 %). 4H must do **nothing** for speed on
      sealed road — if it does, that is a bug.
- [ ] Research low range (tier 07), tap **4L**: top speed should be capped around 24 km/h and the rig should
      crawl up a steep climb more easily. Point it down a long Frostline descent with the throttle released:
      it should hold back harder than 4L-off, without feeling like a brake pedal.
- [ ] Research the diff lock (tier 13), engage 4H + **DIFF**: steering should feel wider and lazier, and the
      rig should climb out of a cross-axle rut that defeated it before. Watch the fuel: another +6 %.
- [ ] Settings → **Auto drivetrain** on (the shipped default): get deliberately bogged in deep mud at walking
      pace and wait ~1.5 s. 4H should engage by itself. Turn the setting off and it must not.
- [ ] Attach the winch: a cable should appear from the bumper to the anchor, **hanging in a loop when slack**
      and pulling straight as the line loads. Above ~80 % tension it should warm from steel grey to amber.
      Release the winch and the cable must vanish instantly — never a stale line across the map.
- [ ] Settings → **Haptics**: on (default) you should feel a short thud on a hard landing, a slow ratchet tick
      while the winch line is loaded, and a slow double-tap warning when water or mud reaches the intake. It
      must **never** buzz continuously, and pausing or opening the map must stop it. With haptics off, silence.
- [ ] Note the exact moments haptics felt wrong (too strong, too frequent) — the amplitudes are untuned
      guesses and this is the feedback that tunes them.

---

### 3g. Compass ribbon, steering modes, edge warnings, onboarding (Phase F2)

- [ ] The compass strip sits top-centre-right while driving. Turn in a full circle: the **N/E/S/W** ticks
      should sweep past, and the objective tick should stay on the marker's true bearing. Nothing should
      wrap the wrong way across north (drive 359° → 1° and watch for a jump).
- [ ] A relay or field event more than ~260 m away must **not** appear on the ribbon; an objective should
      appear at any distance, with "300 m" / "1.2 km" reading honestly as you close in.
- [ ] Settings → **Steering**: cycle Buttons → Virtual wheel → Tilt. The two steer buttons swap for the
      drag pad in wheel mode; the pad must return to centre when you lift your thumb, and must never latch.
      Tilt should steer from device roll with a dead zone you can rest your hands in — with no accelerometer
      it must fall back to buttons and say nothing about it.
- [ ] **Cruise**: tap it, and the rig should hold a steady partial throttle up a climb. It must cancel the
      instant you touch the brake, pause, or stall in water — never leave the throttle held while you are
      not looking.
- [ ] Edge warnings: run the tank below 20 % (amber rim), wade past ~75 % of the safe depth (blue rim), and
      damage the chassis past 70 % (red rim). The rim is thin and never blocks a touch. With
      **Reduce camera motion** on, the rim must be **still** — if it pulses, that is a bug.
- [ ] First ten minutes of a fresh save: the six hints should appear one at a time, in the order you meet
      each moment, as a single line of text. They must never repeat after a reload, and a save that already
      has a completed mission must show none of them.

### 3h. Living world: tyre tracks, mud, rig parts, wind, spawn pacing (Phase F3)

All of this needs the fidelity ladder at LEVEL 2 or above (the digit keys in a development build). At LEVEL 0
every item must be **invisible** — that is the parity contract, and any visible change at LEVEL 0 is a bug worth
a screenshot.

- [ ] Drive a long arc through deep mud or sand: two thin tracks should trail behind, aligned with the wheels and
      following the ground, not floating. They should fade out oldest-first, never flicker or z-fight. On tarmac,
      rock and ice there must be **no** tracks at all.
- [ ] Watch the rig get dirty over a few minutes off-road: forest loam is brown, canyon is dusty red, the
      highlands leave a frosted pale film. Cross a river (or park in a garage) and it should wash off in seconds.
- [ ] Fit a snorkel, a roof rack, a winch and the light bar: the parts should appear on the truck. Load cargo and
      up to four crates should appear on the rack — and **no crates** without a rack. Complete a relic set and a
      badge should appear on the door.
- [ ] Trees and props should sway gently at the crown while their bases stay pinned. At LEVEL 1 and LEVEL 0 the
      foliage must be perfectly still.
- [ ] Drive fast across a chunk boundary repeatedly: props should appear over two to four frames rather than all
      at once. The frame-time graph should show a smaller spike than before, with no popping props in front of
      you and no props left behind by a chunk that unloaded.

### 3i. Driving feel and touch pedals (device hotfix: coasting, 2H, pedals)

- [ ] Accelerate to ~40 km/h on packed dirt, release Gas, touch nothing: the truck must slow down and stop on
      its own in roughly six to nine seconds. It must not glide, and it must not stop like it hit a wall.
- [ ] Do the same on asphalt (a little longer glide), gravel (shorter), and in deep mud (much shorter).
- [ ] Release Gas going downhill with 4L engaged: engine braking should be noticeably stronger than on the flat,
      and on an uphill climb it must not bite at all. A camber (side-slope) must not trigger it either.
- [ ] From a crawl, release everything: the rig should settle to a crisp stop, not creep forward for metres.
- [ ] Put the drivetrain in 2H and climb a loose slope: only the rear wheels should spin. Switch to 4H and the
      front should pull too.
- [ ] Hold Gas, slide your thumb a centimetre off the pedal and keep holding: throttle must stay applied. Lift
      the finger, background the app, or open the map: throttle must drop immediately, every time.
- [ ] Fit a set of researched mud tires and drive into mud: grip should clearly beat all-terrains (the unlock
      used to be discarded before it reached the physics).

### 3j. At-Risk haul, medals, Atlas, photo mode, hardcore (Phase F4)

- [ ] Start an expedition, complete a contract, and look at the HUD: an "At risk: N Salvage" line should appear
      and grow as escrow and cargo do. Bank at a camp and it should disappear.
- [ ] Finish a Frontier Trial slowly, then again quickly: the first completion pays Salvage exactly once, and a
      faster run should add a Silver or Gold medal next to the personal best in the Journal — never more Salvage.
- [ ] Open the Journal during an expedition: the right-hand column should show Atlas percentages for the five
      biomes. Discover a landmark or drive a new road and the number should move on the next open.
- [ ] Pause → Photo: the world should freeze, the driving HUD should disappear, and the camera should orbit with
      the arrow buttons and zoom in/out. Cycle the time-of-day button: the light changes. Exit: the light goes
      back exactly as it was, and the clock has not moved (check the day/night tint or a trial timer before and
      after — the timer must be identical).
- [ ] Background the app while in photo mode: the camera must not stay in photo framing on return.
- [ ] On the title screen, turn Hardcore ON and start a new save: fuel should drain noticeably faster, hub fast
      travel should refuse with a message, and nights should be darker. Load an older save: everything normal.

## 4. Audio (seven CC0 clips, ten placeholders, KI-065)

Ten of the 17 slots are synthesised by `ProceduralAudio` and seven are real CC0 1.0 clips (Phase M5);
nobody has heard any of them. Expect "functional", not "good" — especially where a real clip meets a
synth neighbour. The mixing rules are unit-tested; the sound is not.

Phase G1 added the door for real audio: drop a CC0 `.ogg`/`.wav` named after a slot (see
`Assets/Wayfinder/Resources/Audio/README.txt`) and that slot plays the file instead of the synth, with
no code change. **Phase M5 filled seven of the 17 slots** with CC0 1.0 clips (see that README for the
table): `engine_idle`, `engine_load`, `tire_asphalt`, `impact_thud`, `ui_click`, `ui_confirm` and
`relay_chime`. The other ten — gravel and mud tyre loops, the winch, the contract chime, the five biome
beds, rain — are still synthesised, so the mix you hear is deliberately half real and half synth: a
volume or timbre jump between a new clip and its synth neighbour is expected, and worth writing down
rather than "fixing" by ear. Three of the seven (`engine_idle`, `engine_load`, `tire_asphalt`) are
**loops**, so the first thing to listen for is a *seam* — a real loop clicks at the join, where the
synth never did.

- [ ] Idle → accelerate → release: engine pitch follows rpm, no clicks or dropouts.
- [ ] Drive over two different surfaces: the tyre tone changes character between them.
- [ ] Drop off a ledge or hit a dip hard: an impact click, not a bang repeated every frame.
- [ ] Attach the winch and pull: ratchet clicks accelerate with tension, then stop.
- [ ] Stand still in the forest, then in the desert: the ambience bed changes.
- [ ] Rain on: a rain bed fades in with the weather, and fades out again.
- [ ] Settings → each bus to 0 % then back: **Master 0 must silence everything**, including the
      one-shots. If a click still fires at master 0, that is a real bug — record it.
- [ ] Settings → audio bus rows cycle 0 / 25 / 50 / 75 / 100 % and persist across a relaunch.
- [ ] If a real clip has been imported (seven are, since M5): loop it for a full minute. Any click at the loop point, any
      volume jump between the clip and its neighbours, or any silence after returning from the hub is
      worth recording — and remember a `Resources` clip must **never** be destroyed on teardown, so the
      last round trip back into the slice must still have sound.

## 5. Accessibility (KI-064 — labels are not spoken yet)

The 48 dp hit areas, contrast maths and labels are real and unit-tested. **Phase G3 added a speaking bridge,
not a navigable one:** the game can *announce* a sentence (low fuel, engine damage, contract complete, relay
restored, trial complete) onto Android's decor view, which TalkBack reads out; it still cannot expose the
controls as swipe-navigable nodes, and iOS stays silent until a native plugin exists. Do not record "screen
reader support" — record exactly which sentence you heard, and whether swiping to a button worked (it should
not).

- [ ] UI scale 100 → 125 → 150 %: nothing overlaps or clips off-screen; the layout still fits.
- [ ] High contrast on: text and boundaries stay legible; nothing becomes invisible.
- [ ] Interact mode Hold vs Single Tap: both reach the same object; hold never latches.
- [ ] Left-handed layout: the important buttons swap sides and stay reachable.
- [ ] Reduced camera motion: the camera transitions stop swinging.
- [ ] Tap a small button deliberately at its *corner*: the 48 dp hit area should still take it.
- [ ] Turn TalkBack on and tap through the map and settings: **expected result is still silence** — those
      screens only carry labels, not announcements.
- [ ] Turn TalkBack on, then drive until fuel drops under 15 %: expect **one** announcement ("fuel is low"),
      not one per second. Refuel past 25 % and drop under 15 % again: it should speak again.
- [ ] Bottle a hard landing until engine condition drops under 30 %: one "engine damage" announcement.
- [ ] Finish a contract and restore a relay with TalkBack on: one sentence each, and no queue of repeats
      afterwards (the 1.5 s dedupe and 0.4 s floor are what to listen for).

## 6. Localization (English + Spanish shipped; KI-066 narrowed to "no third language yet")

Two full tables ship (`loc_en.json`, `loc_es.json`, 221 keys each, identical keys and `{n}`
placeholders — `validate_content.py` fails on any drift). Switch language in Settings and walk the
title screen, the Journal and the map again: the new slot cards and the expedition certificate are the
two surfaces that quote the most text at once.

- [ ] Switch to Spanish in Settings: the title screen, the slot cards (`Ranura 1 · Scout S1 · Bosque`,
      `Tiempo de juego 12h 34m`) and the certificate (`Certificado de expedición`) all read in Spanish.
- [ ] The map header reads like `Forest · 37% mapped` (region · percent), not a raw key.
- [ ] Set a route: `Route to …: 2.4 km by road, driven before (solid)` variants appear, and a
      straight-line estimate says `(dashed)`.
- [ ] Select a marker: the panel describes it, no `map.`-prefixed keys anywhere on screen.
- [ ] Delete the table from a scratch build (optional): every string must fall back to English —
      identical wording, not a key. This is the test that proves `Loc` degrades safely.

## 7. Lifecycle, pause and controls (regression guard)

- [ ] Hold throttle + steer simultaneously; release one finger; nothing keeps actuating.
- [ ] Notification shade down/up, app switch away/back: still paused until Resume.
- [ ] Rotate through allowed landscape orientations: no cutouts over the controls.
- [ ] Kill the app mid-drive and relaunch: the save loads, no duplicate rewards, no lost state.

## 8. Offline, thermal and battery

- [ ] Airplane mode on for the whole session: the game must be identical. Record any request the
      app makes (there should be none).
- [ ] 15–20 minutes of continuous driving: describe heat ("back noticeably warm after 12 min"),
      battery drop in %, and whether pacing degrades over time.

## 9. What to send back

For each section, the useful artifact is a short, specific note plus a screenshot. This template
keeps it honest:

```
APK sha256:   <hash>          Build run: <URL>
Device:       <model>, Android <version>, <RAM>
Section:      <3 · LEVEL ladder, notch 8>
Expected:     rain streaks + puddle ripples + wheel spray
Observed:     streaks and spray ok; puddles flat, no ripples
Screenshot:   level8-puddles.png
Repro:        drive the wetland track at dusk while raining, stop in a puddle
Logs:         [paste any Unity warning lines]
```

"Not tested" is a valid, useful result. **Do not** convert an impression into a number: no FPS
figures from feel, no "60 fps locked", no "looks like the reference" without both images side by
side. Each of those has bitten this project before (KI-057, KI-058).

## 10. When something fails

- Content/save faults: the on-screen `ContentError`/toast names the file or reason — copy it verbatim.
- Rendering faults: check the Developer Console for `[Wayfinder]` lines; a missing shader names
  itself, and `Wayfinder/` names are pinned in `RuntimeShaderCatalog`, so a miss there is a real
  build bug (KI-060).
- Audio faults: `[Wayfinder][audio]` logs each state change with the reason.
- Accessibility faults: the control's GameObject is named `A11y <control-id> · <label>`, so UI
  inspection shows exactly which control was hit and what it was labelled.
