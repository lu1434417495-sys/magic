"""Design arithmetic only. No gameplay files, runtime formulas, or global baseline edits."""
from pathlib import Path
import json
import math

OUT = Path(__file__).resolve().parent
LEVELS = [
    (4, 70, 1, 40, 160), (4, 60, 1, 40, 160),
    (4, 60, 2, 40, 160), (5, 60, 2, 40, 160),
    (5, 60, 2, 40, 120), (5, 60, 2, 60, 120),
    (5, 55, 2, 60, 120), (7, 55, 2, 60, 120),
]


def case(level, horizon=320, targets=2, budget=180, interval=40,
         first=5, disadvantaged=False, order="cast_first"):
    dice, mp, radius, duration, cooldown = LEVELS[level]
    return {
        "id": f"l{level}_h{horizon}_n{targets}_mp{budget}_t{interval}_phase{first}_existing{int(disadvantaged)}_{order}",
        "basis": "controlled_assumption", "source_sha256": {},
        "assumptions": [
            "Proposed content, not a runtime or calibrated balance result.",
            f"Fixed {targets} actual living enemies in caster-centered 360-degree radius-{radius} area on each cast; no deaths, movement, barriers, reactions or immunity.",
            "50% save success; fair D6 damage times 0.75; ignores integer rounding, mitigation, luck, criticals and equipment.",
            "For soft-control illustration only: independent ordinary hit rate 0.60 to 0.36 on failed-save half of targets; 10 HP on hit.",
            "Affected-event counts are geometric time-window counts, not actual successful fears; effect value uses a 0.5 failure-probability factor.",
            "Enemy attacks every 40 TU. AP denied=0. No counterattack-prevention value is invented.",
            "1 AP available per activation, no regeneration or competing spells. Alternative action=6 HP/AP is an arbitrary probe.",
        ],
        "duration_tu": duration, "cooldown_tu": cooldown,
        "costs": {"ap": 1, "mp": mp, "stamina": 0, "aura": 0},
        "scenario": {
            "horizon_tu": horizon, "caster_interval_tu": interval,
            "ap_per_activation": 1,
            "resource_budget": {"mp": budget, "stamina": 0, "aura": 0},
            "reference_action_damage_hp": 6, "alternative_damage_per_ap": 6,
            "same_tu_order": order,
        },
        "on_cast": {"damage_dealt_hp": targets * dice * 3.5 * 0.75},
        "streams": [{
            "id": "ordinary_attack_opportunities", "count": targets,
            "interval_tu": 40, "first_event_tu": first,
            "marginal_per_event": {"damage_prevented_hp": 0 if disadvantaged else 1.2},
        }],
    }


cases = [case(level, horizon) for level in range(8) for horizon in (80, 160, 320)]
cases += [case(5, targets=1), case(5, budget=60), case(5, interval=30),
          case(5, interval=20), case(5, first=40), case(5, disadvantaged=True),
          case(5, first=0), case(5, first=0, order="threat_first"),
          case(0, horizon=400), case(7, horizon=400),
          case(0, targets=4), case(5, targets=4), case(7, targets=4),
          case(5, budget=110), case(6, budget=110), case(0, interval=30)]
baseline = {
    "schema_version": 1,
    "baseline_version": "banshee-radial-v2-design-assumptions-2026-09-21",
    "reference_turn_tu": 40, "tu_step": 5, "source_sha256": {},
    "calibration": "Uncalibrated authored timing/benefit assumptions only; no runtime-certified baseline or reviewed role anchor.",
}
for filename, data in (("input.json", {"schema_version": 1, "cases": cases}),
                       ("baseline.json", baseline)):
    (OUT / filename).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

curve = [30, 50, 90, 140, 190, 260, 340]
summary = {
    "basis": "design arithmetic, not measured play",
    "mastery_curve": curve,
    "cumulative_mastery": [sum(curve[:i]) for i in range(1, 8)],
    "battles_to_5_and_7": {str(rate): [math.ceil(500/rate), math.ceil(1100/rate)] for rate in (4, 8, 14)},
    "levels": [{"level": i, "dice": f"{d}D6", "mp": mp, "radius": radius,
                "candidate_external_cells": (2*radius+1)**2-1,
                "fear_tu": duration, "cooldown_tu": cooldown,
                "mean_raw_damage": d*3.5, "two_target_expected_damage": d*3.5*.75*2}
               for i, (d, mp, radius, duration, cooldown) in enumerate(LEVELS)],
}
(OUT / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"Wrote {len(cases)} controlled arithmetic cases; mastery gates 500 / 1100.")
