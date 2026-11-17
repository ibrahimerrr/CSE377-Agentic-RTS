import json
from pathlib import Path
from typing import Any, Dict, List, Tuple

SCHEMA_PATH = Path(__file__).resolve().parent / "schemas" / "action_plan.schema.json"

ALLOWED_ACTION_TYPES = {"TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "ALL_OUT_ATTACK"}
ALLOWED_UNIT_TYPES = {"Worker", "Spearman", "Archer", "Cavalry", "Swordsman", "HeavyKnight"}
ALLOWED_BUILDING_TYPES = {"TownCenter", "Barracks", "ArcheryRange", "Stable"}
ALLOWED_TECH_TYPES = {"Age2", "IronWeapons", "Fletching", "ScaleArmor"}
ALLOWED_ZONES = {"SouthBase", "NorthGate", "CenterPlain", "NorthBase", "WestForest", "EastGoldMine"}

AllowedTopKeys = {"summary", "confidence", "actions"}
AllowedActionKeys = {
    "action_type", "unit_type", "building_type", "tech_type",
    "count", "target_zone", "reason"
}

UNIT_COSTS = {
    "Worker": {"wood": 0, "food": 50, "gold": 0, "trained_at": "TownCenter", "requires_age_2": False},
    "Spearman": {"wood": 20, "food": 60, "gold": 0, "trained_at": "Barracks", "requires_age_2": False},
    "Archer": {"wood": 45, "food": 0, "gold": 35, "trained_at": "ArcheryRange", "requires_age_2": False},
    "Cavalry": {"wood": 0, "food": 80, "gold": 45, "trained_at": "Stable", "requires_age_2": True},
    "Swordsman": {"wood": 0, "food": 65, "gold": 30, "trained_at": "Barracks", "requires_age_2": False},
    "HeavyKnight": {"wood": 0, "food": 100, "gold": 75, "trained_at": "Stable", "requires_age_2": True},
}

BUILDING_COSTS = {
    "TownCenter": {"wood": 300, "food": 0, "gold": 100, "requires_age_2": False, "pop_bonus": 15},
    "Barracks": {"wood": 150, "food": 0, "gold": 0, "requires_age_2": False, "pop_bonus": 5},
    "ArcheryRange": {"wood": 150, "food": 0, "gold": 50, "requires_age_2": False, "pop_bonus": 5},
    "Stable": {"wood": 175, "food": 0, "gold": 75, "requires_age_2": True, "pop_bonus": 5},
}

TECH_COSTS = {
    "Age2": {"wood": 0, "food": 250, "gold": 120, "required_building": "TownCenter", "requires_age_2": False},
    "IronWeapons": {"wood": 0, "food": 100, "gold": 80, "required_building": "Barracks", "requires_age_2": False},
    "Fletching": {"wood": 80, "food": 0, "gold": 70, "required_building": "ArcheryRange", "requires_age_2": False},
    "ScaleArmor": {"wood": 0, "food": 100, "gold": 90, "required_building": "Barracks", "requires_age_2": True},
}


def validate_action_plan_schema(plan: Any) -> Tuple[bool, List[str]]:
    errors: List[str] = []
    if not isinstance(plan, dict):
        return False, ["Root ActionPlan must be a JSON object."]

    extra_top = set(plan.keys()) - AllowedTopKeys
    if extra_top:
        errors.append(f"Additional top-level properties not allowed: {sorted(extra_top)}")

    for req in ("summary", "confidence", "actions"):
        if req not in plan:
            errors.append(f"Missing required top-level field: '{req}'")

    summary = plan.get("summary")
    if not isinstance(summary, str) or len(summary.strip()) < 5 or len(summary) > 500:
        errors.append("'summary' must be a string between 5 and 500 characters.")

    confidence = plan.get("confidence")
    if not isinstance(confidence, (int, float)) or isinstance(confidence, bool) or not (0.0 <= float(confidence) <= 1.0):
        errors.append("'confidence' must be a number between 0.0 and 1.0.")

    actions = plan.get("actions")
    if not isinstance(actions, list):
        errors.append("'actions' must be an array.")
        return False, errors

    if len(actions) > 5:
        errors.append(f"'actions' exceeds maxItems (5): got {len(actions)}.")

    for i, action in enumerate(actions):
        if not isinstance(action, dict):
            errors.append(f"actions[{i}] must be an object.")
            continue

        extra_act = set(action.keys()) - AllowedActionKeys
        if extra_act:
            errors.append(f"actions[{i}] has disallowed properties: {sorted(extra_act)}")

        act_type = action.get("action_type")
        if act_type not in ALLOWED_ACTION_TYPES:
            errors.append(f"actions[{i}].action_type '{act_type}' is not in {sorted(ALLOWED_ACTION_TYPES)}.")

        reason = action.get("reason")
        if not isinstance(reason, str) or len(reason.strip()) < 3 or len(reason) > 240:
            errors.append(f"actions[{i}].reason must be a string between 3 and 240 characters.")

        if "count" in action and action["count"] is not None:
            cnt = action["count"]
            if not isinstance(cnt, int) or isinstance(cnt, bool) or cnt < 1 or cnt > 20:
                errors.append(f"actions[{i}].count ({cnt}) must be an integer in [1, 20].")

        if act_type == "TRAIN_UNIT":
            u_type = action.get("unit_type")
            if u_type not in ALLOWED_UNIT_TYPES:
                errors.append(f"actions[{i}] TRAIN_UNIT requires valid unit_type in {sorted(ALLOWED_UNIT_TYPES)}, got '{u_type}'.")
            if "count" not in action or not isinstance(action.get("count"), int):
                errors.append(f"actions[{i}] TRAIN_UNIT requires integer 'count' in [1, 20].")

        elif act_type == "BUILD":
            b_type = action.get("building_type")
            if b_type not in ALLOWED_BUILDING_TYPES:
                errors.append(f"actions[{i}] BUILD requires valid building_type in {sorted(ALLOWED_BUILDING_TYPES)}, got '{b_type}'.")

        elif act_type == "RESEARCH":
            t_type = action.get("tech_type")
            if t_type not in ALLOWED_TECH_TYPES:
                errors.append(f"actions[{i}] RESEARCH requires valid tech_type in {sorted(ALLOWED_TECH_TYPES)}, got '{t_type}'.")

        elif act_type == "MOVE_GROUP":
            zone = action.get("target_zone")
            if zone not in ALLOWED_ZONES:
                errors.append(f"actions[{i}] MOVE_GROUP requires valid target_zone in {sorted(ALLOWED_ZONES)}, got '{zone}'.")

    return len(errors) == 0, errors


def validate_action_plan_against_snapshot(plan: Dict[str, Any], snapshot: Dict[str, Any]) -> Tuple[bool, List[str]]:
    schema_ok, errors = validate_action_plan_schema(plan)
    if not schema_ok:
        return False, errors

    res = snapshot.get("resources", {})
    avail_wood = int(res.get("wood", 0))
    avail_food = int(res.get("food", 0))
    avail_gold = int(res.get("gold", 0))
    curr_pop = int(res.get("population", 0))
    max_pop = int(res.get("population_cap", 15))

    owned_buildings = {b.get("building_type") for b in snapshot.get("own_buildings", [])}
    unlocked_techs = set(snapshot.get("unlocked_technologies", []))
    current_age = int(snapshot.get("current_age", 1))
    has_age_2 = current_age >= 2 or "Age2" in unlocked_techs

    sim_wood, sim_food, sim_gold = avail_wood, avail_food, avail_gold
    sim_pop = curr_pop
    sim_max_pop = max_pop
    sim_buildings = set(owned_buildings)
    sim_techs = set(unlocked_techs)
    sim_age2 = has_age_2

    for i, action in enumerate(plan.get("actions", [])):
        act_type = action["action_type"]

        if act_type == "TRAIN_UNIT":
            u_type = action["unit_type"]
            count = int(action["count"])
            meta = UNIT_COSTS[u_type]

            if meta["requires_age_2"] and not sim_age2:
                errors.append(f"actions[{i}]: {u_type} requires Age2.")

            req_b = meta["trained_at"]
            if req_b not in sim_buildings:
                errors.append(f"actions[{i}]: Required building '{req_b}' for {u_type} is missing.")

            if sim_pop + count > sim_max_pop:
                errors.append(f"actions[{i}]: Population cap exceeded ({sim_pop + count}/{sim_max_pop}).")

            w_cost = meta["wood"] * count
            f_cost = meta["food"] * count
            g_cost = meta["gold"] * count
            if sim_wood < w_cost or sim_food < f_cost or sim_gold < g_cost:
                errors.append(
                    f"actions[{i}]: Insufficient resources for {count}x {u_type} "
                    f"(Need {w_cost}W {f_cost}F {g_cost}G; Have {sim_wood}W {sim_food}F {sim_gold}G)."
                )
            else:
                sim_wood -= w_cost
                sim_food -= f_cost
                sim_gold -= g_cost
                sim_pop += count

        elif act_type == "BUILD":
            b_type = action["building_type"]
            meta = BUILDING_COSTS[b_type]
            if meta["requires_age_2"] and not sim_age2:
                errors.append(f"actions[{i}]: Building {b_type} requires Age2.")

            w_cost, f_cost, g_cost = meta["wood"], meta["food"], meta["gold"]
            if sim_wood < w_cost or sim_food < f_cost or sim_gold < g_cost:
                errors.append(
                    f"actions[{i}]: Insufficient resources to build {b_type} "
                    f"(Need {w_cost}W {f_cost}F {g_cost}G; Have {sim_wood}W {sim_food}F {sim_gold}G)."
                )
            else:
                sim_wood -= w_cost
                sim_food -= f_cost
                sim_gold -= g_cost
                sim_buildings.add(b_type)
                sim_max_pop += meta["pop_bonus"]

        elif act_type == "RESEARCH":
            t_type = action["tech_type"]
            meta = TECH_COSTS[t_type]
            if t_type in sim_techs:
                errors.append(f"actions[{i}]: Technology {t_type} is already researched.")
            if meta["requires_age_2"] and not sim_age2:
                errors.append(f"actions[{i}]: Technology {t_type} requires Age2.")
            if meta["required_building"] not in sim_buildings:
                errors.append(f"actions[{i}]: Technology {t_type} requires building {meta['required_building']}.")

            w_cost, f_cost, g_cost = meta["wood"], meta["food"], meta["gold"]
            if sim_wood < w_cost or sim_food < f_cost or sim_gold < g_cost:
                errors.append(
                    f"actions[{i}]: Insufficient resources for {t_type} "
                    f"(Need {w_cost}W {f_cost}F {g_cost}G; Have {sim_wood}W {sim_food}F {sim_gold}G)."
                )
            else:
                sim_wood -= w_cost
                sim_food -= f_cost
                sim_gold -= g_cost
                sim_techs.add(t_type)
                if t_type == "Age2":
                    sim_age2 = True

    return len(errors) == 0, errors
