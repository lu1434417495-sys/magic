"""Controlled arithmetic for the v17 proposal; not a battle-runtime simulator.

Run from any directory: python tools/design/assess_practice_combat.py
Validates the embedded data in the project proposal HTML by default; --html can
select a different HTML candidate.
No production data is modified. All cost windows are [0, H).
"""

import argparse
import json
import math
from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[2]
PROPOSAL = ROOT / "docs/proposals/progression/practice_combat_v17.json"
DEFAULT_HTML = ROOT / "docs/proposals/progression/cultivation-soft-threshold/index.html"


def baseline(level, kind="aura"):
    assert 1 <= level <= 20
    n = level - 1
    return (80 + 60 * n + 35 * n * n) if kind == "aura" else (100 + 80 * n + 50 * n * n)


def scaled(value, level, kind="aura"):
    divisor = 80 if kind == "aura" else 100
    return (value * baseline(level, kind) + divisor - 1) // divisor


def prices(method, level, mastery=5):
    profile = method["activation"]
    return (scaled(profile["open_base_by_level"][mastery], level),
            scaled(profile["upkeep_base_by_level"][mastery], level),
            profile["interval_tu_by_level"][mastery])


def cost(opening, upkeep, interval, horizon):
    assert horizon > 0
    return opening + ((horizon - 1) // interval) * upkeep


def failure_at(opening, upkeep, interval, pool):
    return 0 if pool < opening else (1 + (pool - opening) // upkeep) * interval


def event_probe(opening, upkeep, interval, pool, horizon):
    """Explicit debit ledger independent of the closed-form budget."""
    paid = 0
    for when, amount in [(0, opening)] + [(t, upkeep) for t in range(interval, horizon, interval)]:
        if amount > pool:
            return paid, when
        pool -= amount
        paid += amount
    return paid, None


def mastery_steps(tier, focused):
    # Costs are per-level; quarter points avoid 1.25-tier rounding.
    costs = [100, 250, 550, 1000, 1600]
    multiplier_quarters = [4, 5, 6, 8][tier]
    total, steps = 0, []
    for level_cost in costs:
        total += level_cost * multiplier_quarters
        step = 0
        while True:
            focus_count = 1 + (step - 3) // 15 if focused and step >= 3 else 0
            if (8 * step + 240 * focus_count) * 4 >= total:
                steps.append(step)
                break
            step += 1
    return steps


def validate(data):
    assert data["status"] == "controlled_assumption" and data["production_ready"] is False
    methods = data["methods"]
    assert len(methods) == 16 and len({m["id"] for m in methods}) == 16
    specs = [s for m in methods for s in m["specialties"]]
    assert len(specs) == 40 and len({s["id"] for s in specs}) == 40
    unlocks = [[0], [0, 3], [0, 2, 5], [0, 1, 3, 5]]
    for method in methods:
        assert [s["unlockLevel"] for s in method["specialties"]] == unlocks[method["tier"]]
        for spec in method["specialties"]:
            assert len(spec["values"]) == 6
            assert all(v is None for v in spec["values"][:spec["unlockLevel"]])
            assert all(v is not None for v in spec["values"][spec["unlockLevel"]:])
            assert spec["stackGroup"] != "unresolved" and spec["unit"] != "unresolved"
    aura = [m for m in methods if m["kind"] == "aura"]
    assert len(aura) == 8
    checks = 0
    for method in aura:
        for level in (1, 5, 10, 15, 20):
            for mastery in range(6):
                opening, upkeep, interval = prices(method, level, mastery)
                assert opening >= upkeep > 0 and interval > 0 and interval % 5 == 0
                for horizon in (interval, interval + 1, 80, 160, 320):
                    for pool in (0, opening - 1, opening, opening + upkeep, 100, 300, 1000, 1000000):
                        paid, failed = event_probe(opening, upkeep, interval, pool, horizon)
                        expected_failure = failure_at(opening, upkeep, interval, pool)
                        assert failed == (expected_failure if expected_failure < horizon else None)
                        if failed is None:
                            assert paid == cost(opening, upkeep, interval, horizon)
                        checks += 1
                # Splitting uninterrupted coverage cannot make reset cheaper.
                for horizon in (80, 160, 320):
                    for split in range(5, horizon, 5):
                        assert (cost(opening, upkeep, interval, split)
                                + cost(opening, upkeep, interval, horizon - split)
                                >= cost(opening, upkeep, interval, horizon))
    assert mastery_steps(0, False) == [13, 44, 113, 238, 438]
    assert mastery_steps(3, True) == [3, 28, 75, 153, 288]
    return checks


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--html",
        type=Path,
        default=DEFAULT_HTML,
        help=f"HTML proposal to validate (default: {DEFAULT_HTML})",
    )
    args = parser.parse_args()
    data = json.loads(PROPOSAL.read_text(encoding="utf-8"))
    checks = validate(data)
    try:
        html = args.html.read_text(encoding="utf-8")
    except FileNotFoundError:
        raise SystemExit(f"ERROR: required proposal HTML not found: {args.html}")
    match = re.search(r'<script[^>]*id="combatV17Data"[^>]*>(.*?)</script>', html, re.S)
    assert match and json.loads(match.group(1)) == data, "HTML candidate differs from proposal"
    print(f"PASS: 16 methods / 40 specialties / 8 profiles; {checks} debit-ledger probes; no balance claim.")
    aura = [m for m in data["methods"] if m["kind"] == "aura"]
    print("\nL1 prices and [0,H) gross costs; costs exclude weapon skills, recovery and interruptions:")
    for m in aura:
        a, u, i = prices(m, 1)
        horizons = [cost(a, u, i, h) for h in (80, 160, 320)]
        failures = [failure_at(a, u, i, b) for b in (100, 300, 1000)]
        print(f"{m['name']}: {a}/{u}/{i}; 80,160,320={horizons}; fail@100,300,1000={failures}")
    print("\nL5/10/20: identical pool within a level, B=ceil(1.25*C_Aura); 320TU gross cost:")
    for level in (5, 10, 20):
        pool = math.ceil(1.25 * baseline(level))
        print(f"L{level}, B={pool}: " + "; ".join(
            f"{m['name']}={cost(*prices(m, level), 320)}" for m in aura))
    print("\nHuman mastery cumulative steps (natural / focused on THIS track):")
    for tier in range(4):
        print(f"tier{tier}: {mastery_steps(tier, False)} / {mastery_steps(tier, True)}")


if __name__ == "__main__":
    main()
