#!/usr/bin/env python3
"""Wayfinder content validation (headless).

**This file is the authoritative content validator.** It runs in CI on every push. The in-editor
mirror lives in `Assets/Wayfinder/Scripts/Editor/ContentImporter.cs` (class `ContentValidators`,
inside that file — there is no `Editor/ContentValidators.cs`; an earlier version of this docstring
pointed at one, and the drift went unnoticed because nothing checked the path (DEF-016)). Keep the
two in step: the Python side is what gates a merge.

Exit code 0 = pass, 1 = validation errors.

Checks (§16.6, CONTENT-01, UPG-01, QUEST-01, ITEM-01, PROD-01):
  * exact release-scope content counts and per-biome splits
  * unique stable IDs everywhere
  * upgrade table: sequential tiers, exact incremental costs, Σ = 32,200, story gates exist
  * mission table: Q01–Q20, rewards match §9.2 exactly, prerequisite chain acyclic
  * recipe inputs exist; §10.4's crafted-good rule (sell < input purchase value, fee excluded)
    and QA case 17 (sell <= inputs + fee), so crafting+resale can never create currency.
    Note: the runtime tables are hardcoded in C# (ItemCatalog, CraftingService.Recipes) and
    CampaignContent loads neither file, so EconomyArbitrageTests pins this file to the code.
  * cache payouts inside authored bands; contract rewards follow §9.3 formula
  * surface table matches §4.4 exactly; vehicle table matches §4.2/§10.1
  * Packages/manifest.json contains no ad / IAP / analytics / tracking SDK (PROD-01)
  * visual_materials.json (LEVEL 2 PBR catalog): prompt-3 sheet rules —
    reflectance ceilings, real feature sizes, snapped-metalness authoring,
    whole features per tile, exactly one hero vehicle material
  * vertical_slice.json (§21.3): 1024 m area, 6 landmarks, 12 caches, Q01–Q04, 1 garage,
    2 camp sockets, tiers 1–6; every id resolves, every site lies inside the area, every slice
    mission objective has a reachable site, and the slice economy affords tiers 1–6 plus a
    crafted second camp kit without mapping income (mirrors CampaignFieldTests/CampaignSessionTests)
"""

import hashlib
import math

import json
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(__file__), "..", "..")
CONTENT = os.path.join(ROOT, "Assets", "Wayfinder", "Content")

errors = []
warnings = []


def err(msg):
    errors.append(msg)


def warn(msg):
    warnings.append(msg)


def load(name):
    with open(os.path.join(CONTENT, name), encoding="utf-8") as f:
        return json.load(f)


MISSION_REWARDS = {
    "Q01": 150, "Q02": 200, "Q03": 300, "Q04": 500, "Q05": 300,
    "Q06": 400, "Q07": 500, "Q08": 700, "Q09": 400, "Q10": 500,
    "Q11": 650, "Q12": 850, "Q13": 500, "Q14": 650, "Q15": 800,
    "Q16": 1000, "Q17": 650, "Q18": 800, "Q19": 1000, "Q20": 1500,
}

UPGRADE_COSTS = [200, 300, 450, 550, 700, 850, 1000, 1150, 1300, 1450,
                 1600, 1750, 1900, 2100, 2300, 2500, 2700, 2900, 3100, 3400]

UPGRADE_GATES = ["Q01", "Q02", "Q02", "Q03", "Q04", "Q04", "Q05", "Q06", "Q07", "Q08",
                 "Q09", "Q10", "Q11", "Q12", "Q13", "Q14", "Q15", "Q16", "Q17", "Q19"]

# §10.2 equipment slots: named slots hold one module each, utility holds two, and "none" is a
# research unlock (a tire set) rather than a module that competes for a slot.
UPGRADE_SLOTS = ["tires", "utility", "winch", "cargoRack", "suspension", "tank", "utility", "none",
                 "sensor", "engineTune", "cargoRack", "intake", "differential", "suspension", "winch",
                 "tank", "cargoRack", "none", "sensor", "engineTune"]

# Spelled exactly as Wayfinder.Simulation.EquipmentSlots spells them (utility is one kind, two slots).
MODULE_SLOT_NAMES = {"tires", "suspension", "engineTune", "tank", "intake", "differential", "cargoRack",
                     "sensor", "winch", "utility", "none"}

SURFACE_TABLE = {  # §4.4
    "intact_asphalt": (1.00, 0.75, 0.015),
    "broken_asphalt": (0.90, 0.75, 0.025),
    "packed_dirt": (0.82, 0.72, 0.035),
    "gravel": (0.70, 0.85, 0.045),
    "grass": (0.65, 0.65, 0.050),
    "rock": (0.90, 0.65, 0.030),
    "shallow_mud": (0.48, 0.80, 0.110),
    "deep_mud": (0.30, 0.80, 0.200),
    "sand": (0.50, 1.00, 0.100),
    "packed_snow": (0.38, 0.85, 0.070),
    "ice": (0.12, 1.00, 0.010),
}

BANNED_PACKAGE_TOKENS = [
    "advert", "admob", "ironsource", "applovin", "unity.ads", "unity.monetization",
    "iap", "inapp", "purchasing", "analytics", "tracking", "firebase", "amplitude",
    "mixpanel", "appsflyer", "adjust.", "kochava", "multiplayer", "netcode", "narrative",
]


def check_counts():
    landmarks = load("landmarks.json")
    caches = load("caches.json")
    missions = load("missions.json")
    contracts = load("contracts.json")
    upgrades = load("upgrades.json")
    vehicles = load("vehicles.json")
    items = load("items.json")
    camps = load("camps.json")
    garages = load("garages.json")
    relics = load("relics.json")
    recipes = load("recipes.json")
    surfaces = load("surfaces.json")
    biomes = load("biomes.json")
    streaming_assets = load("streaming_assets.json")

    def count(label, actual, expected):
        if actual != expected:
            err(f"{label}: expected {expected}, found {actual}")

    count("landmarks total", len(landmarks), 100)
    count("caches total", len(caches), 200)
    count("missions total", len(missions), 20)
    count("authored contracts", len([c for c in contracts if c.get("oneTime")]), 30)
    count("repeatable templates", len([c for c in contracts if not c.get("oneTime")]), 5)
    count("upgrades", len(upgrades), 20)
    count("vehicles", len(vehicles), 4)
    count("camps", len(camps), 10)
    count("garages", len(garages), 5)
    count("relics", len(relics), 25)
    count("recipes", len(recipes), 4)
    count("surfaces", len(surfaces), 11)
    count("biomes", len(biomes), 5)
    count("streaming_assets", len(streaming_assets), 60)

    for biome in ("forest", "canyon", "city", "wetlands", "highlands"):
        count(f"landmarks.{biome}", len([l for l in landmarks if l["biome"] == biome]), 20)
        count(f"caches.{biome}", len([c for c in caches if c["biome"] == biome]), 40)
        count(f"contracts.{biome}", len([c for c in contracts if c.get("biome") == biome]), 6)
        count(f"camps.{biome}", len([c for c in camps if c["biome"] == biome]), 2)
        kinds = {}
        for c in caches:
            if c["biome"] == biome:
                kinds[c["kind"]] = kinds.get(c["kind"], 0) + 1
        count(f"caches.{biome}.small", kinds.get("small", 0), 20)
        count(f"caches.{biome}.standard", kinds.get("standard", 0), 15)
        count(f"caches.{biome}.remote", kinds.get("remote", 0), 5)

    # Unique IDs everywhere
    all_ids = []
    for collection, key in [(landmarks, "id"), (caches, "id"), (missions, "id"),
                            (contracts, "id"), (upgrades, "id"), (vehicles, "id"),
                            (items, "id"), (camps, "id"), (garages, "id"),
                            (relics, "id"), (recipes, "id"), (surfaces, "id"),
                            (biomes, "id"), (streaming_assets, "id")]:
        for entry in collection:
            all_ids.append(entry[key])
    seen = set()
    for i in all_ids:
        if i in seen:
            err(f"duplicate id: {i}")
        seen.add(i)
    if len(all_ids) != len(set(all_ids)):
        pass  # already reported


def check_upgrades():
    upgrades = load("upgrades.json")
    missions = {m["displayCode"] for m in load("missions.json")}
    total = 0
    for i, u in enumerate(upgrades, start=1):
        if u["tier"] != i:
            err(f"upgrade {u['id']}: tier {u['tier']} out of sequence (expected {i})")
        if u["costSalvage"] != UPGRADE_COSTS[i - 1]:
            err(f"upgrade {u['id']}: cost {u['costSalvage']} != table value {UPGRADE_COSTS[i-1]}")
        total += u["costSalvage"]
        if u["requiredMission"] not in missions:
            err(f"upgrade {u['id']}: story gate '{u['requiredMission']}' does not exist")
        if u["requiredMission"] != UPGRADE_GATES[i - 1]:
            err(f"upgrade {u['id']}: gate {u['requiredMission']} != table value {UPGRADE_GATES[i-1]}")
        # §10.2: every tier belongs to exactly one slot, spelled the way the code spells it.
        if u.get("moduleSlot") != UPGRADE_SLOTS[i - 1]:
            err(f"upgrade {u['id']}: moduleSlot {u.get('moduleSlot')!r} != table value "
                f"{UPGRADE_SLOTS[i-1]!r}")
        if i > 1 and u["prerequisites"] != [upgrades[i - 2]["id"]]:
            err(f"upgrade {u['id']}: prerequisite must be previous tier (sequential tree)")

    # Slot vocabulary, the two utility slots, and one unlock per specialized tire set — without all
    # three a tire set is unreachable in every save (the rock set was, before this batch).
    counts = {}
    flags = set()
    for u in upgrades:
        slot = u.get("moduleSlot")
        if slot not in MODULE_SLOT_NAMES:
            err(f"upgrade {u['id']}: moduleSlot {slot!r} is not a §10.2 slot")
        counts[slot] = counts.get(slot, 0) + 1
        for e in u["effects"]:
            flags.add(e["stat"])
    if counts.get("utility", 0) != 2:
        err(f"§10.2 provides two utility slots but {counts.get('utility', 0)} tiers use one")
    for flag in ("mudTires", "rockTires", "snowTires"):
        if flag not in flags:
            err(f"no tier sets '{flag}', so that tire set can never be mounted (§10.2)")

    if total != 32200:
        err(f"upgrade total cost {total} != 32200 (§11.2)")


def check_missions():
    missions = load("missions.json")
    by_code = {m["displayCode"]: m for m in missions}
    for code, reward in MISSION_REWARDS.items():
        m = by_code.get(code)
        if m is None:
            err(f"mission {code} missing")
            continue
        if m["reward"]["salvage"] != reward:
            err(f"mission {code}: reward {m['reward']['salvage']} != table value {reward}")
        if m["reward"]["rewardKey"] != f"reward.story.{code}":
            err(f"mission {code}: reward key must be 'reward.story.{code}'")
        if not m["id"].startswith("mission."):
            err(f"mission {code}: id must be canonical 'mission.{code}'")
    # Prerequisite chain: Q(n) requires Q(n-1); no cycles possible in this linear chain,
    # verify the chain explicitly.
    for n in range(2, 21):
        code = f"Q{n:02d}"
        m = by_code.get(code)
        if m and m["prerequisites"] != [f"mission.Q{n-1:02d}"]:
            err(f"mission {code}: prerequisites must be [mission.Q{n-1:02d}]")
    # Objective vocabulary is typed (§17.1)
    allowed = {"DiscoverLandmark", "VisitVolume", "CollectQuestItem", "DeliverQuestItem",
               "RevealMapPercent", "ActivateRelay", "EstablishCamp", "InspectObject",
               "TraverseCheckpoints", "ReturnToHub"}
    for m in missions:
        for obj in m["objectives"]:
            if obj["type"] not in allowed:
                err(f"mission {m['displayCode']}: non-typed objective '{obj['type']}'")


def check_items_recipes():
    items = {i["id"]: i for i in load("items.json")}
    recipes = load("recipes.json")
    for r in recipes:
        out = r["output"]
        if out["itemId"] not in items:
            err(f"recipe {r['id']}: unknown output item")
            continue
        material_value = 0
        for inp in r["inputs"]:
            if inp["itemId"] not in items:
                err(f"recipe {r['id']}: unknown input item {inp['itemId']}")
                continue
            material_value += items[inp["itemId"]]["purchasePriceSalvage"] * inp["quantity"]
        fee = r.get("salvageFee", 0)
        sell_value = int(items[out["itemId"]]["purchasePriceSalvage"] * 0.40) * out["quantity"]
        # §10.4: "Crafted consumables sell for less than their total input purchase value." The fee is
        # not part of that sentence, so the strict rule is checked on materials alone...
        if sell_value >= material_value:
            err(f"recipe {r['id']}: §10.4 — sell value {sell_value} must be below the input purchase "
                f"value {material_value} (the crafting fee does not count toward it)")
        # ...and QA case 17 ("crafting/reselling must never create currency") on materials + fee.
        if sell_value > material_value + fee:
            err(f"recipe {r['id']}: arbitrage — sell value {sell_value} > inputs + fee {material_value + fee}")
    for iid, item in items.items():
        if item["unitMassKg"] < 0:
            err(f"item {iid}: negative mass")
        if item["maxStack"] < 1:
            err(f"item {iid}: invalid stack size")
        if item["protectedLedger"] and item["sellable"]:
            err(f"item {iid}: protected ledger items cannot be sellable")


def check_caches_contracts():
    bands = {"small": (60, 100), "standard": (120, 180), "remote": (200, 300)}
    for c in load("caches.json"):
        low, high = bands[c["kind"]]
        if not (low <= c["salvageUnits"] <= high):
            err(f"cache {c['id']}: payout {c['salvageUnits']} outside {c['kind']} band {low}-{high}")
        if not c.get("oneTime"):
            err(f"cache {c['id']} must be one-time")

    sites = {s["id"]: s for s in load("sites.json")}
    garages = load("garages.json")
    base = {"Triangulate": 250, "GentleDelivery": 300, "HiddenVista": 300,
            "InfrastructureCheck": 300, "FieldSample": 350, "OldRoute": 400}
    region_index = {"forest": 0, "canyon": 1, "city": 2, "wetlands": 3, "highlands": 4}
    for c in load("contracts.json"):
        if not c.get("oneTime"):
            continue
        expected = base[c["pattern"]] + 100 * c["regionIndex"]
        if c["pattern"] == "GentleDelivery":
            expected += 100
        if c["rewardSalvage"] != expected:
            err(f"contract {c['id']}: reward {c['rewardSalvage']} != formula {expected}")
        if c["regionIndex"] != region_index[c["biome"]]:
            err(f"contract {c['id']}: wrong region index")
        for tid in c.get("targets", []):
            site = sites.get(tid)
            if site is None:
                err(f"contract {c['id']}: target {tid} is not placed in sites.json")
            elif site.get("biome") != c["biome"]:
                err(f"contract {c['id']}: target {tid} biome {site.get('biome')} != {c['biome']}")

    for r in load("relics.json"):
        p = r.get("positionHint")
        if not p or not (0.0 <= p["x"] < 6144.0 and 0.0 <= p["z"] < 6144.0):
            err(f"relic {r['id']}: missing or out-of-bounds positionHint")
            continue
        for g in garages:
            gp = g["positionHint"]
            if math.hypot(p["x"] - gp["x"], p["z"] - gp["z"]) < 40.0:
                err(f"relic {r['id']}: within 40 m of garage {g['id']}")


def check_surfaces_vehicles():
    for s in load("surfaces.json"):
        expected = SURFACE_TABLE.get(s["id"])
        if expected is None:
            err(f"surface {s['id']}: not in §4.4 table")
            continue
        g, w, c = expected
        if abs(s["dryGrip"] - g) > 1e-6 or abs(s["wetMultiplier"] - w) > 1e-6 or abs(s["rollingResistance"] - c) > 1e-6:
            err(f"surface {s['id']}: coefficients ({s['dryGrip']},{s['wetMultiplier']},{s['rollingResistance']}) "
                f"!= §4.4 ({g},{w},{c})")

    vehicles = {v["id"]: v for v in load("vehicles.json")}
    scout = vehicles.get("vehicle.scout.s1")
    if scout:
        for key, expected in [("dryMassKg", 1350), ("payloadKg", 120), ("fuelCapacityLiters", 24),
                              ("peakTorqueNm", 240), ("cargoSlots", 12), ("wheelbaseM", 2.65),
                              ("trackM", 1.58), ("wheelRadiusM", 0.36), ("groundClearanceM", 0.24),
                              ("comHeightM", 0.62), ("finalDrive", 4.10), ("governedSpeedKph", 70),
                              ("suspensionTravelM", 0.28), ("antiRollCouplingNm", 4000)]:
            if abs(scout[key] - expected) > 1e-6:
                err(f"scout {key}: {scout[key]} != §4.2 value {expected}")
        if scout["forwardGears"] != [3.60, 2.10, 1.35, 1.00]:
            err("scout gear ratios != §4.2")
        if scout["torqueCurve"] != [[800, 110], [1500, 190], [2500, 240], [3500, 225], [4500, 185], [5200, 140]]:
            err("scout torque curve != §4.3")
    for vid, mass, payload, tank, torque, speed in [
            ("vehicle.mule.m2", 1800, 260, 34, 290, 55),
            ("vehicle.lynx.l3", 1100, 90, 22, 225, 75),
            ("vehicle.atlas.a4", 1650, 180, 38, 320, 65)]:
        v = vehicles.get(vid)
        if v is None:
            err(f"vehicle {vid} missing")
            continue
        for key, expected in [("dryMassKg", mass), ("payloadKg", payload),
                              ("fuelCapacityLiters", tank), ("peakTorqueNm", torque),
                              ("governedSpeedKph", speed)]:
            if abs(v[key] - expected) > 1e-6:
                err(f"{vid} {key}: {v[key]} != §10.1 value {expected}")


SLICE_OBJECTIVE_SITES = {
    "DiscoverLandmark": lambda sl, t, n: t in [l["id"] for l in sl["landmarks"]],
    "InspectObject": lambda sl, t, n: t in [i["id"] for i in sl.get("inspectTargets", [])],
    "TraverseCheckpoints": lambda sl, t, n: any(r["id"] == t and len(r["checkpoints"]) >= n
                                                for r in sl.get("checkpointRoutes", [])),
    "EstablishCamp": lambda sl, t, n: t in [c["id"] for c in sl.get("campSockets", [])],
    "ActivateRelay": lambda sl, t, n: t in [r["id"] for r in sl.get("relays", [])],
    "CollectQuestItem": lambda sl, t, n: t == "salvage_bundle" or t in [q["itemId"] for q in sl.get("questItemSites", [])],
    "ReturnToHub": lambda sl, t, n: t == sl["garage"]["id"],
}


def check_vertical_slice():
    """§21.3 vertical-slice manifest — the C# twin is CampaignFieldTests.SliceManifest_MatchesBlueprintScope."""
    sl = load("vertical_slice.json")
    landmarks = {l["id"]: l for l in load("landmarks.json")}
    caches = {c["id"]: c for c in load("caches.json")}
    camps = {c["id"]: c for c in load("camps.json")}
    garages = {g["id"]: g for g in load("garages.json")}
    missions = {m["displayCode"]: m for m in load("missions.json")}
    upgrades = sorted(load("upgrades.json"), key=lambda u: u["tier"])
    recipes = {r["id"]: r for r in load("recipes.json")}

    area = sl["area"]
    size = area["sizeMeters"]

    def inside(p, what):
        if not (area["minX"] <= p["x"] < area["minX"] + size and area["minZ"] <= p["z"] < area["minZ"] + size):
            err(f"slice: {what} at ({p['x']}, {p['z']}) lies outside the {size} m area")

    def dist(a, b):
        return math.hypot(a["x"] - b["x"], a["z"] - b["z"])

    if size != 1024:
        err(f"slice: area must be 1024 m (found {size})")
    if len(sl["landmarks"]) != 6:
        err(f"slice: expected 6 landmarks, found {len(sl['landmarks'])}")
    if len(sl["caches"]) != 12 or len(set(sl["caches"])) != 12:
        err(f"slice: expected 12 distinct caches, found {len(sl['caches'])}")
    if len(sl.get("campSockets", [])) != 2:
        err("slice: expected 2 camp sockets")
    if sl["missions"] != ["Q01", "Q02", "Q03", "Q04"]:
        err(f"slice: missions must be Q01–Q04 (found {sl['missions']})")
    if sl.get("researchTierCount") != 6:
        err("slice: researchTierCount must be 6")

    garage = sl["garage"]
    if garage["id"] not in garages:
        err(f"slice: unknown garage {garage['id']}")
    inside(garage["spawn"], "garage spawn")
    if dist(garage["spawn"], garage["arrivalCenter"]) > garage["arrivalRadiusMeters"]:
        err("slice: garage spawn must lie inside the arrival volume")

    for l in sl["landmarks"]:
        if l["id"] not in landmarks:
            err(f"slice: unknown landmark {l['id']}")
            continue
        inside(landmarks[l["id"]]["positionHint"], l["id"])
    positions = []
    for cid in sl["caches"]:
        if cid not in caches:
            err(f"slice: unknown cache {cid}")
            continue
        p = caches[cid]["positionHint"]
        inside(p, cid)
        if dist(p, garage["arrivalCenter"]) < 60:
            err(f"slice: {cid} sits inside the garage yard (< 60 m from the arrival centre)")
        for other_id, other in positions:
            if dist(p, other) < 10:
                err(f"slice: {cid} and {other_id} are closer than 10 m")
        positions.append((cid, p))
    for c in sl.get("campSockets", []):
        if c["id"] not in camps:
            err(f"slice: unknown camp socket {c['id']}")
        inside(c["position"], c["id"])
    for key in ("inspectTargets", "questItemSites", "relays"):
        for site in sl.get(key, []):
            inside(site["position"], site["id"])
    for route in sl.get("checkpointRoutes", []):
        for i, cp in enumerate(route["checkpoints"]):
            inside(cp, f"{route['id']}[{i}]")
    for feature in sl.get("greyboxFeatures", []):
        inside(feature["center"], f"greybox {feature['kind']}")

    for code in sl["missions"]:
        m = missions.get(code)
        if m is None:
            err(f"slice: unknown mission {code}")
            continue
        for o in m["objectives"]:
            check = SLICE_OBJECTIVE_SITES.get(o["type"])
            if check is None or not check(sl, o["targetId"], o["count"]):
                err(f"slice: {code} objective {o['type']} {o['targetId']} has no reachable site")

    tiers = upgrades[:sl.get("researchTierCount", 0)]
    for t in tiers:
        gate = t.get("requiredMission") or ""
        if gate and gate not in sl["missions"]:
            err(f"slice: tier {t['tier']} gated by {gate}, which is not in the slice")

    # Economy: affordable WITHOUT mapping income (mapping only adds margin).
    income = sum(caches[c]["salvageUnits"] for c in sl["caches"] if c in caches)
    income += sum(landmarks[l["id"]].get("discoveryRewardSalvage", 120) for l in sl["landmarks"] if l["id"] in landmarks)
    income += sum(missions[c]["reward"]["salvage"] for c in sl["missions"] if c in missions)
    camp_kit = recipes["recipe.camp_kit"]
    spend = sum(t["costSalvage"] for t in tiers) + camp_kit.get("salvageFee", 0)
    if income < spend:
        err(f"slice economy dead-end: income {income} < tiers 1–6 + camp kit {spend}")
    materials = {}
    for cid in sl["caches"]:
        for m in caches.get(cid, {}).get("materials", []):
            materials[m["itemId"]] = materials.get(m["itemId"], 0) + m["quantity"]
    for inp in camp_kit["inputs"]:
        if materials.get(inp["itemId"], 0) < inp["quantity"]:
            err(f"slice: second camp kit needs {inp['quantity']} {inp['itemId']}, caches give {materials.get(inp['itemId'], 0)}")
    print(f"vertical slice: income without mapping {income} vs spend {spend} (margin {income - spend}); "
          f"materials {materials}")


def check_dependency_scan():
    """PROD-01: no ad/IAP/analytics/tracking/multiplayer dependency may appear."""
    manifest_path = os.path.join(ROOT, "Packages", "manifest.json")
    with open(manifest_path, encoding="utf-8") as f:
        text = f.read().lower()
    for token in BANNED_PACKAGE_TOKENS:
        if token in text:
            err(f"PROD-01 violation: banned token '{token}' found in Packages/manifest.json")
    # Also scan C# sources for hidden network/telemetry endpoints.
    script_root = os.path.join(ROOT, "Assets", "Wayfinder", "Scripts")
    suspicious = re.compile(r"https?://(?!docs\.unity3d\.com|unity\.com|github\.com)[^\s\"']+")
    for dirpath, _, files in os.walk(script_root):
        for name in files:
            if not name.endswith(".cs"):
                continue
            with open(os.path.join(dirpath, name), encoding="utf-8") as f:
                for i, line in enumerate(f, 1):
                    for match in suspicious.findall(line):
                        err(f"PROD-01: external URL '{match}' in {name}:{i} — remote endpoints are forbidden")


def check_objective_reachability():
    """Every mission objective target must resolve to content the game can place (DEF-003/DEF-016).

    Missions Q05-Q20 were authored against sites (`relay.canyon`, `junction.city.01`, …) that no
    catalog defined, and nothing checked, so 16 of 20 missions were uncompletable while the status
    document claimed M4 complete. Those sites now live in `sites.json`; this rule is what stops the
    next mission from being authored the same way.
    """
    known = set()
    for name in ("landmarks.json", "caches.json", "garages.json", "camps.json", "items.json",
                 "sites.json", "contracts.json"):
        for row in load(name):
            if row.get("id"):
                known.add(row["id"])

    slice_ = load("vertical_slice.json")
    for key in ("campSockets", "inspectTargets", "questItemSites", "relays", "checkpointRoutes", "landmarks"):
        for row in slice_.get(key, []):
            if row.get("id"):
                known.add(row["id"])
    for cache_id in slice_.get("caches", []):
        known.add(cache_id)

    for mission in load("missions.json"):
        code = mission.get("displayCode", mission.get("id"))
        for objective in mission.get("objectives", []):
            target = objective.get("targetId")
            kind = objective.get("type")
            # RevealMapPercent carries a percentage, not a place.
            if not target or kind == "RevealMapPercent" or target == "map":
                continue
            if target not in known:
                err(f"mission {code}: objective {kind} targets '{target}', which no catalog defines")

    # Every site outside the slice must be placeable: inside the world and with a usable radius.
    for site in load("sites.json"):
        pos = site.get("positionHint") or site.get("position") or {}
        x, z = pos.get("x"), pos.get("z")
        if x is None or z is None:
            err(f"site {site['id']}: no position")
            continue
        if not (0 <= x < 6144 and 0 <= z < 6144):
            err(f"site {site['id']}: position ({x}, {z}) is outside the 6144 m world")
        if (site.get("radiusMeters") or 0) <= 0:
            err(f"site {site['id']}: radiusMeters must be positive")
        if site.get("kind") == "route":
            checkpoints = site.get("checkpoints") or []
            if len(checkpoints) < 2:
                err(f"site {site['id']}: a checkpoint route needs at least two checkpoints")
        if site.get("kind") not in ("inspect", "relay", "questItem", "delivery", "visit", "route", "campSocket"):
            err(f"site {site['id']}: unknown kind '{site.get('kind')}'")


REQUIRED_STREAMING_ASSET_IDS = [
    "veh.scout.s1.chassis",
    "veh.scout.s1.wheel",
    "env.hub.home_garage",
    "env.hub.field_camp",
    "env.landmark.watchtower",
    "env.prop.relay_tower",
    "env.prop.salvage_cache",
    "env.prop.creek_gauge",
    "env.tree.forest_pine",
    "env.rock.granite_outcrop",
    "veh.mule.m2.chassis",
    "veh.lynx.l3.chassis",
    "veh.atlas.a4.chassis",
    "env.landmark.bridge_span",
    "env.landmark.city_overpass",
    "env.prop.fuel_depot_tank",
    "env.prop.winch_anchor_bollard",
    "env.prop.trail_cairn_marker",
    "env.tree.wetland_cypress",
    "env.rock.canyon_hoodoo",
    "veh.mule.m2.wheel",
    "veh.lynx.l3.wheel",
    "veh.atlas.a4.wheel",
    "env.hub.outpost_garage",
    "env.landmark.highland_observatory",
    "env.landmark.wetland_pump_station",
    "env.prop.solar_beacon_pod",
    "env.prop.cargo_pallet_stack",
    "env.tree.highland_larch",
    "env.rock.basalt_column_cluster",
    "env.city.ruined_midrise",
    "env.city.gas_station_canopy",
    "env.city.rusted_sedan_wreck",
    "env.city.highway_gantry",
    "env.city.bus_shelter",
    "env.city.concrete_barrier",
    "env.city.water_tower",
    "env.city.collapsed_billboard",
    "env.tree.forest_birch",
    "env.tree.forest_deadwood",
    "env.forest.ranger_cabin",
    "env.forest.fallen_log_bridge",
    "env.forest.timber_dock",
    "env.rock.mossy_cluster",
    "env.canyon.sandstone_arch",
    "env.canyon.mesa_spire",
    "env.canyon.mine_portal",
    "env.canyon.wooden_trestle",
    "env.canyon.drill_rig",
    "env.canyon.route_signpost",
    "env.wetlands.stilt_shack",
    "env.wetlands.raised_boardwalk",
    "env.wetlands.beached_boat",
    "env.wetlands.sluice_gate",
    "env.wetlands.reed_cluster",
    "env.highlands.alpine_shelter",
    "env.highlands.weather_radar_dome",
    "env.highlands.avalanche_shed",
    "env.highlands.ski_lift_pylon",
    "env.tree.snow_pine",
]


def check_streaming_assets():
    streaming_assets = load("streaming_assets.json")
    by_id = {entry["id"]: entry for entry in streaming_assets}
    for req_id in REQUIRED_STREAMING_ASSET_IDS:
        if req_id not in by_id:
            err(f"streaming_assets: missing required 3D streaming asset '{req_id}'")

    streaming_root = os.path.join(ROOT, "Assets", "StreamingAssets")
    for entry in streaming_assets:
        aid = entry["id"]
        if not entry.get("required"):
            err(f"streaming_asset {aid}: must have required=true")
        if entry.get("format") != "obj":
            err(f"streaming_asset {aid}: unsupported format '{entry.get('format')}' (expected 'obj')")
        # Phase G1 meshes are generated in-project; Phase M5 may replace one with an imported CC0
        # mesh, which is only legal when the row also carries the exact URL and pack it came from.
        license_value = entry.get("license")
        if license_value not in ("Project-owned generated", "CC0 1.0"):
            err(f"streaming_asset {aid}: invalid license '{license_value}'")
        elif license_value == "CC0 1.0":
            if not str(entry.get("sourceUrl", "")).startswith(("http://", "https://")):
                err(f"streaming_asset {aid}: a CC0 1.0 mesh needs its exact download URL as sourceUrl")
            if not str(entry.get("packName", "")).strip():
                err(f"streaming_asset {aid}: a CC0 1.0 mesh must name its pack in packName")
        rel_path = entry.get("relativePath", "")
        if not rel_path or ".." in rel_path or rel_path.startswith("/"):
            err(f"streaming_asset {aid}: unsafe relativePath '{rel_path}'")
            continue
        full_path = os.path.join(streaming_root, rel_path)
        if not os.path.isfile(full_path):
            err(f"streaming_asset {aid}: missing file on disk at '{rel_path}'")
            continue
        with open(full_path, "rb") as f:
            raw_bytes = f.read()
        if b"\r\n" in raw_bytes:
            err(f"streaming_asset {aid}: file '{rel_path}' contains CRLF line endings; LF required for deterministic SHA-256")
        actual_sha = hashlib.sha256(raw_bytes).hexdigest()
        if actual_sha != entry.get("sha256"):
            err(f"streaming_asset {aid}: sha256 mismatch (expected {entry.get('sha256')}, got {actual_sha})")

        text = raw_bytes.decode("utf-8")
        verts, uvs, norms, tris = [], [], [], []
        for line in text.splitlines():
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split()
            tag = parts[0]
            if tag == "v":
                verts.append((float(parts[1]), float(parts[2]), float(parts[3])))
            elif tag == "vt":
                uvs.append((float(parts[1]), float(parts[2])))
            elif tag == "vn":
                norms.append((float(parts[1]), float(parts[2]), float(parts[3])))
            elif tag == "f":
                corners = []
                for tok in parts[1:]:
                    sub = tok.split("/")
                    vi = int(sub[0])
                    ti = int(sub[1]) if len(sub) > 1 and sub[1] else 0
                    ni = int(sub[2]) if len(sub) > 2 and sub[2] else 0
                    corners.append((vi, ti, ni))
                for i in range(1, len(corners) - 1):
                    tris.append((corners[0], corners[i], corners[i + 1]))

        if len(verts) != entry.get("vertexCount"):
            err(f"streaming_asset {aid}: vertexCount mismatch ({len(verts)} != {entry.get('vertexCount')})")
        if len(uvs) != entry.get("uvCount"):
            err(f"streaming_asset {aid}: uvCount mismatch ({len(uvs)} != {entry.get('uvCount')})")
        if len(norms) != entry.get("normalCount"):
            err(f"streaming_asset {aid}: normalCount mismatch ({len(norms)} != {entry.get('normalCount')})")
        if len(tris) != entry.get("triangleCount"):
            err(f"streaming_asset {aid}: triangleCount mismatch ({len(tris)} != {entry.get('triangleCount')})")
        max_lod0 = entry.get("maxTrianglesLod0", 0)
        if max_lod0 <= 0 or len(tris) > max_lod0:
            err(f"streaming_asset {aid}: triangleCount {len(tris)} exceeds §14.2 LOD0 cap {max_lod0}")

        if verts:
            min_y = min(v[1] for v in verts)
            max_y = max(v[1] for v in verts)
            pivot = entry.get("pivotConvention")
            if pivot == "ground_datum_y0" and abs(min_y) > 0.05:
                err(f"streaming_asset {aid}: ground_datum_y0 requires min_y near 0, got {min_y}")
            elif pivot == "axle_center" and abs(min_y + max_y) > 0.05:
                err(f"streaming_asset {aid}: axle_center requires symmetric Y bounds, got [{min_y}, {max_y}]")



def check_visual_materials():
    """LEVEL 2 PBR catalog (visual_materials.json, Docs/VISUAL_FIDELITY_LEVELS.md).

    Mirrors PbrCatalog.Validate() in C# and the numeric rules of prompt 3:
    real feature sizes (brick 21 cm, paving ~40 cm), linear reflectance at or
    below 0.8 (asphalt 0.05-0.1, concrete ~0.3), metalness authored as 0 or 1
    (the C# generator snaps anything else), whole features per tile, exactly
    one hero-vehicle material. VisualFidelityTests pins this file to the C#
    catalog field-for-field, so neither side can drift alone.
    """
    materials = load("visual_materials.json")
    if not isinstance(materials, list) or len(materials) != 14:
        err(f"visual_materials: expected 14 materials, found {len(materials) if isinstance(materials, list) else type(materials).__name__}")
        return
    by_id = {}
    for m in materials:
        mid = m.get("id")
        if mid in by_id:
            err(f"visual_material {mid}: duplicate id")
        by_id[mid] = m
        albedo = m.get("albedoLinear") or []
        if len(albedo) != 3 or any((not isinstance(v, (int, float))) or v < 0 or v > 0.8 for v in albedo):
            err(f"visual_material {mid}: albedoLinear must be 3 linear reflectances in [0, 0.8] (prompt 3)")
        if m.get("metalnessInput") not in (0, 0.0, 1, 1.0):
            err(f"visual_material {mid}: metalnessInput must be authored as 0 or 1 (it is snapped in C#, never blended)")
        for key in ("roughnessDry", "roughnessWet"):
            v = m.get(key)
            if not isinstance(v, (int, float)) or v < 0 or v > 1:
                err(f"visual_material {mid}: {key} must be in [0, 1]")
        feature = m.get("featureSizeMeters") or 0
        tile = m.get("tileWorldSizeMeters") or 0
        if feature <= 0 or tile < feature:
            err(f"visual_material {mid}: tileWorldSizeMeters must cover at least one positive feature")
        elif abs(tile / feature - round(tile / feature)) > 0.02:
            err(f"visual_material {mid}: features per tile must be whole ({tile / feature}) so tiling cannot crawl")

    def mean_albedo(mid):
        vals = by_id.get(mid, {}).get("albedoLinear") or [0, 0, 0]
        return sum(vals) / 3.0

    if not (0.05 <= mean_albedo("asphalt_broken") <= 0.1):
        err("visual_material asphalt_broken: mean reflectance must be 0.05..0.1 (prompt 3)")
    if not (0.25 <= mean_albedo("concrete_paving") <= 0.35):
        err("visual_material concrete_paving: mean reflectance must be ~0.3 (prompt 3)")
    brick = by_id.get("brick_wall", {}).get("featureSizeMeters", 0)
    if abs(brick - 0.21) > 0.01:
        err(f"visual_material brick_wall: brick length must be ~0.21 m (found {brick})")
    paving = by_id.get("concrete_paving", {}).get("featureSizeMeters", 0)
    if abs(paving - 0.40) > 0.02:
        err(f"visual_material concrete_paving: paving size must be ~0.40 m (found {paving})")
    heroes = [m.get("id") for m in materials if m.get("heroVehicleMaterial")]
    if heroes != ["vehicle_paint_hero"]:
        err(f"visual_materials: exactly one hero vehicle material required (found {heroes})")
    for surface in ("dirt_trail", "gravel", "granite_rock", "mud_wetland", "sand_dune", "snow_packed", "ice_surface"):
        if surface not in by_id:
            err(f"visual_material {surface}: Wayfinder terrain surface missing from the PBR catalog")


LOC_KEYS_IN_CODE = re.compile(r'Loc\.(?:Get|Format)\(\s*"([a-z0-9_]+(?:\.[a-z0-9_]+)+)"')
LOC_PLACEHOLDER = re.compile(r"\{(\d+)")
LOC_FILE = re.compile(r"^loc_([a-z]{2}(?:-[A-Za-z]{2,4})?)\.json$")


def load_loc_table(path, label, duplicates):
    def pairs_hook(pairs):
        seen = set()
        for key, _ in pairs:
            if key in seen:
                duplicates.append((label, key))
            seen.add(key)
        return dict(pairs)

    with open(path, encoding="utf-8") as f:
        try:
            table = json.load(f, object_pairs_hook=pairs_hook)
        except json.JSONDecodeError as exc:
            err(f"{label}: invalid JSON ({exc})")
            return None
    if not isinstance(table, dict):
        err(f"{label}: must be a flat JSON object of key -> string")
        return None
    return table


def check_localization():
    """Shipped string tables (loc_*.json, ISS-032 / REM-010).

    Mirrors LocalizationTable.Parse() in C#: a flat object of key -> string, keys
    case-sensitive and unique, `_`-prefixed metadata skipped. Beyond the English table
    this enforces the two rules a translation must never break — the same key set, and
    the same {n} placeholders — plus the reverse direction: every key the code asks Loc
    for, and every key the accessibility catalog names, must exist in English.
    """
    files = sorted(f for f in os.listdir(CONTENT) if LOC_FILE.match(f))
    if "loc_en.json" not in files:
        err("loc_en.json: English string table missing (Phase D localization)")
        return

    duplicates = []
    tables = {}
    for name in files:
        label = name
        table = load_loc_table(os.path.join(CONTENT, name), label, duplicates)
        if table is None:
            continue
        code = LOC_FILE.match(name).group(1)
        tables[code] = {k: v for k, v in table.items() if not k.startswith("_")}
        for key, value in tables[code].items():
            if not isinstance(value, str):
                err(f"{label}: '{key}' must be a string (found {type(value).__name__})")
            elif not value.strip():
                err(f"{label}: '{key}' is empty")
            elif "." not in key:
                err(f"{label}: '{key}' is not namespaced (expected area.name)")
    for label, key in duplicates:
        err(f"{label}: duplicate key '{key}' (one key must win deterministically)")
    if "en" not in tables:
        err("loc_en.json: the English table must parse (it is the fallback every other table degrades to)")
        return

    english = tables["en"]
    if "language.name" not in english:
        err("loc_en.json: the table must name itself ('language.name') for the settings picker")
    for code, table in sorted(tables.items()):
        if code == "en":
            continue
        missing = sorted(set(english) - set(table))
        extra = sorted(set(table) - set(english))
        if missing:
            err(f"loc_{code}.json: missing {len(missing)} key(s) the English table has: {missing[:6]}")
        if extra:
            err(f"loc_{code}.json: {len(extra)} key(s) English does not have: {extra[:6]}")
        if "language.name" not in table:
            err(f"loc_{code}.json: missing 'language.name' (the picker shows the code instead)")
        # A dropped or renumbered {n} turns a formatted line into a bare brace on screen.
        for key, value in table.items():
            if not isinstance(value, str) or key not in english or not isinstance(english[key], str):
                continue
            want = sorted(set(LOC_PLACEHOLDER.findall(english[key])))
            got = sorted(set(LOC_PLACEHOLDER.findall(value)))
            if want != got:
                err(f"loc_{code}.json: '{key}' placeholders {got or '[]'} must match English {want or '[]'}")

    for code, table in sorted(tables.items()):
        for key, value in table.items():
            indexes = [int(i) for i in LOC_PLACEHOLDER.findall(value)]
            if indexes and sorted(set(indexes)) != list(range(len(set(indexes)))):
                err(f"loc_{code}.json: '{key}' placeholders must be consecutive from {{0}} (found {sorted(set(indexes))})")

    used = {"language.name"}   # read by Loc.DisplayName for the settings picker
    # The accessibility catalog names its keys as data (AccessibleControls.All), so the
    # Loc.Get/Format scan below cannot see them; read them from the catalog file itself.
    catalog = os.path.join(ROOT, "Assets", "Wayfinder", "Scripts", "Core", "AccessibilityRules.cs")
    if os.path.exists(catalog):
        with open(catalog, encoding="utf-8") as f:
            # new Entry("control.id", "a11y.label.key"[, "hint.key"]) — only the label and
            # hint arguments are localization keys; the first is the control id.
            entries = re.findall(r'new Entry\(\s*"([^"]*)"\s*,\s*"([^"]*)"(?:\s*,\s*"([^"]*)")?', f.read())
        for _control, label_key, hint_key in entries:
            for key in (label_key, hint_key):
                if not key:
                    continue
                used.add(key)
                if key not in english:
                    err(f"localization: '{key}' is named by the a11y catalog but absent from loc_en.json")

    for base, _, files_walked in os.walk(os.path.join(ROOT, "Assets", "Wayfinder", "Scripts")):
        for name in files_walked:
            if not name.endswith(".cs"):
                continue
            with open(os.path.join(base, name), encoding="utf-8") as f:
                text = f.read()
            for key in LOC_KEYS_IN_CODE.findall(text):
                used.add(key)
                if key not in english:
                    err(f"localization: '{key}' is requested by code but absent from loc_en.json")

    for key in sorted(set(english) - used):
        warn(f"localization: '{key}' is defined but never requested by code")


def check_story_and_events():
    """Phase E3: the optional story layer and field events (absent = older build, not an error)."""
    if not os.path.exists(os.path.join(CONTENT, "story_logs.json")):
        warn("story_logs.json is absent — the build ships no story logs (Phase E3)")
        return
    story = load("story_logs.json")
    logs = story.get("logs", story) if isinstance(story, dict) else story
    if len(logs) != 30:
        err(f"story_logs: expected 30 logs, found {len(logs)}")

    missions = {m["displayCode"] for m in load("missions.json")}
    relays = {s["id"] for s in load("sites.json") if s.get("kind") == "relay"}
    biome_sets = {r["biome"] for r in load("relics.json")}
    voices, trigger_types, seen, triggers = set(), set(), set(), set()
    for log in logs:
        lid = log.get("id", "")
        if not lid:
            err("story_logs: a log has no id")
            continue
        if lid in seen:
            err(f"story_logs: duplicate id '{lid}'")
        seen.add(lid)
        voices.add(log.get("speaker"))
        for field in ("title", "text"):
            if not str(log.get(field, "")).strip():
                err(f"story_logs: '{lid}' has an empty {field}")
        trig = log.get("trigger") or {}
        ttype, target = trig.get("type"), trig.get("targetId")
        trigger_types.add(ttype)
        # One moment may carry two voices (a radio exchange), but never the same voice twice.
        moment = (ttype, target, log.get("speaker"))
        if moment in triggers:
            err(f"story_logs: '{lid}' repeats {moment[2]}'s log for {ttype}:{target}")
        triggers.add(moment)
        if ttype in ("missionAccepted", "missionCompleted"):
            if target not in missions:
                err(f"story_logs: '{lid}' triggers on unknown mission '{target}'")
        elif ttype == "relayActivated":
            if target not in relays:
                err(f"story_logs: '{lid}' triggers on unknown relay '{target}'")
        elif ttype == "relicSetCompleted":
            if target not in biome_sets:
                err(f"story_logs: '{lid}' triggers on unknown relic set '{target}'")
        else:
            err(f"story_logs: '{lid}' has unknown trigger type '{ttype}'")

    if len(voices) != 4:
        err(f"story_logs: expected 4 voices, found {len(voices)}")
    if trigger_types != {"missionAccepted", "missionCompleted", "relayActivated", "relicSetCompleted"}:
        err(f"story_logs: trigger types are {sorted(trigger_types)}")

    if not os.path.exists(os.path.join(CONTENT, "world_events.json")):
        warn("world_events.json is absent — the build ships no field events (Phase E3)")
        return
    events_doc = load("world_events.json")
    events = events_doc.get("events", events_doc) if isinstance(events_doc, dict) else events_doc
    if not (15 <= len(events) <= 20):
        err(f"world_events: expected 15–20 events, found {len(events)}")

    biomes = {r["biome"] for r in load("relics.json")}
    kinds = {"frontierTrial", "winchObstacle", "hazardSurge", "supplyDrone"}
    existing_keys = {r["rewardKey"] for r in load("relics.json") if r.get("rewardKey")}
    for s in load("sites.json"):
        if s.get("rewardKey"):
            existing_keys.add(s["rewardKey"])
    ids, keys, trials = set(), set(), {}
    for ev in events:
        eid = ev.get("id", "")
        if not eid:
            err("world_events: an event has no id")
            continue
        if eid in ids:
            err(f"world_events: duplicate id '{eid}'")
        ids.add(eid)
        key = ev.get("rewardKey")
        if key != f"reward.event.{eid}":
            err(f"world_events: '{eid}' reward key should be 'reward.event.{eid}', found '{key}'")
        if key in keys or key in existing_keys:
            err(f"world_events: reward key '{key}' collides with another unlock")
        keys.add(key)
        if ev.get("type") not in kinds:
            err(f"world_events: '{eid}' has unknown type '{ev.get('type')}'")
        if ev.get("biome") not in biomes:
            err(f"world_events: '{eid}' has unknown biome '{ev.get('biome')}'")
        if ev.get("type") == "frontierTrial":
            trials[ev.get("biome")] = trials.get(ev.get("biome"), 0) + 1
            if float(ev.get("parSeconds", 0)) <= 0:
                err(f"world_events: trial '{eid}' needs a positive par time")
        reward = int(ev.get("rewardSalvage", 0))
        if not (0 < reward <= 100):
            err(f"world_events: '{eid}' bonus {reward} outside 1–100 (events stay optional extras)")
        if float(ev.get("durationSeconds", 0)) <= 0:
            err(f"world_events: '{eid}' needs a positive duration")
        for field in ("title", "text"):
            if not str(ev.get(field, "")).strip():
                err(f"world_events: '{eid}' has an empty {field}")
    for biome in sorted(biomes):
        if trials.get(biome, 0) != 1:
            err(f"world_events: '{biome}' needs exactly one Frontier Trial, found {trials.get(biome, 0)}")

    # Phase E4 (KI-069): every non-trial event is placed in the world, inside its own biome, clear of every
    # garage apron (>= 40 m, §6.4) and next to an authored site of the same biome so it is reachable.
    garages = [g["positionHint"] for g in load("garages.json")]
    biome_sites = {}
    for site in load("sites.json"):
        biome_sites.setdefault(site["biome"], []).append(site["positionHint"])
    for ev in events:
        if ev.get("type") == "frontierTrial":
            continue
        eid = ev.get("id", "?")
        pos = ev.get("position")
        if not isinstance(pos, dict) or "x" not in pos or "z" not in pos:
            err(f"world_events: non-trial event '{eid}' must author position {{x, z}} (KI-069)")
            continue
        x, z = float(pos["x"]), float(pos["z"])
        if not (0 <= x < 6144 and 0 <= z < 6144):
            err(f"world_events: '{eid}' position ({x}, {z}) is outside the 6144 m world")
        for g in garages:
            d = ((x - g["x"]) ** 2 + (z - g["z"]) ** 2) ** 0.5
            if d < 40:
                err(f"world_events: '{eid}' is {d:.1f} m from a garage apron (needs >= 40 m, §6.4)")
        anchors = biome_sites.get(ev.get("biome"), [])
        nearest = min(
            (((x - a["x"]) ** 2 + (z - a["z"]) ** 2) ** 0.5 for a in anchors),
            default=float("inf"))
        if nearest > 120:
            err(f"world_events: '{eid}' is {nearest:.0f} m from any '{ev.get('biome')}' site — "
                "events must be reachable beside authored, drivable ground")


def main():
    check_counts()
    check_objective_reachability()
    check_upgrades()
    check_missions()
    check_items_recipes()
    check_caches_contracts()
    check_surfaces_vehicles()
    check_vertical_slice()
    check_streaming_assets()
    check_dependency_scan()
    check_visual_materials()
    check_localization()
    check_story_and_events()

    print(f"validate_content: {len(errors)} error(s), {len(warnings)} warning(s)")
    for e in errors:
        print("  ERROR:", e)
    for w in warnings:
        print("  warn: ", w)
    if not errors:
        print("CONTENT VALIDATION PASSED")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
