#!/usr/bin/env python3
"""Inventory production quest JSON and surface heuristic review candidates."""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import Any


REPOSITORY_ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(REPOSITORY_ROOT / "tools"))
from content_json_inventory import content_paths, read_entries


PROVIDER_CHANNELS = {
    "npc": "npc_offer",
    "service_contract_board": "contract_board",
    "service_bounty_registry": "bounty_registry",
}


def _objects(value: Any) -> list[dict[str, Any]]:
    return [item for item in value if isinstance(item, dict)] if isinstance(value, list) else []


def _strings(value: Any) -> list[str]:
    return [item for item in value if isinstance(item, str)] if isinstance(value, list) else []


def _read_skill_index(
    paths: list[Path], input_errors: list[str]
) -> tuple[dict[str, dict[str, Any]], list[str]]:
    index = {}
    duplicates = set()
    for path in paths:
        try:
            entries = read_entries(path, "skills", "skill_id")
        except ValueError as exc:
            input_errors.append(str(exc))
            continue
        for entry in entries:
            skill_id = entry["skill_id"]
            if skill_id in index:
                duplicates.add(skill_id)
            else:
                index[skill_id] = entry
    duplicate_ids = sorted(duplicates)
    if duplicate_ids:
        input_errors.append(f"duplicate skill IDs: {', '.join(duplicate_ids)}")
    if not index:
        input_errors.append("no readable skill entries found")
    return index, duplicate_ids


def inspect_quest(
    path: Path, entry: dict[str, Any], skills: dict[str, dict[str, Any]]
) -> dict[str, object]:
    provider = entry.get("provider_kind")
    provider = provider if isinstance(provider, str) else ""
    channels = _strings(entry.get("listing_channels"))
    objectives = _objects(entry.get("objectives"))
    objective_types = [
        objective["kind"] for objective in objectives if isinstance(objective.get("kind"), str)
    ]
    review = []
    expected_channel = PROVIDER_CHANNELS.get(provider)
    if expected_channel and expected_channel not in channels:
        review.append(f"provider {provider} does not list expected channel {expected_channel}")
    if not provider:
        review.append("missing provider_kind")

    reward_types = []
    pending_entries = []
    member_ids = []
    for reward in _objects(entry.get("rewards")):
        kind = reward.get("kind")
        if not isinstance(kind, str):
            continue
        reward_types.append(kind)
        if kind != "pending_character_reward":
            continue

        payload = reward.get("payload")
        payload = payload if isinstance(payload, dict) else {}
        member_id = payload.get("member_id")
        if isinstance(member_id, str) and member_id.strip():
            member_ids.append(member_id)
        else:
            review.append("pending_character_reward has no member_id")

        for pending in _objects(payload.get("entries")):
            pending_payload = pending.get("payload")
            pending_payload = pending_payload if isinstance(pending_payload, dict) else {}
            pending_entries.append({
                "entry_type": pending.get("kind", ""),
                "target_id": pending_payload.get("target_id", ""),
                "amount": pending_payload.get("amount"),
            })

    for pending in pending_entries:
        kind = pending["entry_type"]
        if kind not in ("skill_unlock", "skill_mastery"):
            continue
        target_id = pending["target_id"]
        skill = skills.get(target_id) if isinstance(target_id, str) else None
        if skill is None:
            review.append(f"skill reward target not found: {target_id}")
        elif kind == "skill_unlock":
            if skill.get("learn_source") == "internal":
                review.append(f"skill_unlock targets internal skill: {target_id}")
            if not skill.get("growth_tier"):
                review.append(f"skill_unlock target has no growth_tier: {target_id}")

    return {
        "path": str(path),
        "quest_id": entry["quest_id"],
        "provider_kind": provider,
        "provider_interaction_id": entry.get("provider_interaction_id", ""),
        "listing_channels": channels,
        "failure_policy": entry.get("failure_policy", ""),
        "objective_types": objective_types,
        "reward_types": reward_types,
        "member_ids": member_ids,
        "pending_entries": pending_entries,
        "manual_review": review,
    }


def audit(repo_root: Path) -> dict[str, object]:
    paths = content_paths(repo_root, "quests")
    input_errors: list[str] = []
    skills, duplicate_skill_ids = _read_skill_index(content_paths(repo_root, "skills"), input_errors)
    quests = []
    for path in paths:
        try:
            entries = read_entries(path, "quests", "quest_id")
        except ValueError as exc:
            input_errors.append(str(exc))
            continue
        quests.extend(inspect_quest(path, entry, skills) for entry in entries)

    if not quests:
        input_errors.append("no readable quest entries found")
    ids = Counter(quest["quest_id"] for quest in quests)
    duplicate_quest_ids = sorted(quest_id for quest_id, count in ids.items() if count > 1)
    if duplicate_quest_ids:
        input_errors.append(f"duplicate quest IDs: {', '.join(duplicate_quest_ids)}")
    flagged = [quest["quest_id"] for quest in quests if quest["manual_review"]]
    provider_counts = Counter(quest["provider_kind"] for quest in quests)
    objective_counts = Counter(kind for quest in quests for kind in quest["objective_types"])
    reward_counts = Counter(kind for quest in quests for kind in quest["reward_types"])
    return {
        "repo_root": str(repo_root),
        "summary": {
            "document_count": len(paths),
            "quest_count": len(quests),
            "indexed_skill_count": len(skills),
            "duplicate_skill_ids": duplicate_skill_ids,
            "duplicate_quest_ids": duplicate_quest_ids,
            "input_error_count": len(input_errors),
            "provider_counts": dict(sorted(provider_counts.items())),
            "objective_type_counts": dict(sorted(objective_counts.items())),
            "reward_type_counts": dict(sorted(reward_counts.items())),
            "manual_review_count": len(flagged),
            "manual_review_quest_ids": flagged,
        },
        "input_errors": input_errors,
        "quests": quests,
        "notice": (
            "Heuristic JSON inventory only. Confirm candidates against current "
            "content validators, runtime owners, and focused tests."
        ),
    }


def run_self_test() -> int:
    with TemporaryDirectory() as temp:
        root = Path(temp)
        skills = root / "data/configs/json/skills"
        quests = root / "data/configs/json/quests"
        skills.mkdir(parents=True)
        quests.mkdir(parents=True)
        skill_document = {
            "schema": 1,
            "domain": "skills",
            "family": "test",
            "templates": {"base": {"growth_tier": "basic", "learn_source": "internal"}},
            "entries": [{"template": "base", "skill_id": "guard"}],
        }
        quest_document = {
            "schema": 1,
            "domain": "quests",
            "family": "test",
            "templates": {
                "base": {
                    "provider_kind": "npc",
                    "listing_channels": ["npc_offer"],
                    "objectives": [{"kind": "kill_target", "payload": {}}],
                    "rewards": [{
                        "kind": "pending_character_reward",
                        "payload": {
                            "member_id": "hero",
                            "entries": [{
                                "kind": "skill_unlock",
                                "payload": {"target_id": "guard", "amount": 1},
                            }],
                        },
                    }],
                },
            },
            "entries": [{"template": "base", "quest_id": "quest"}],
        }
        skill_path = skills / "skill.json"
        skill_path.write_text(json.dumps(skill_document), encoding="utf-8")
        (quests / "quest.json").write_text(json.dumps(quest_document), encoding="utf-8")
        result = audit(root)
        quest, = result["quests"]
        assert result["summary"]["input_error_count"] == 0
        assert quest["objective_types"] == ["kill_target"]
        assert quest["pending_entries"] == [
            {"entry_type": "skill_unlock", "target_id": "guard", "amount": 1},
        ]
        assert quest["manual_review"] == ["skill_unlock targets internal skill: guard"]

        skill_document["entries"] = []
        skill_path.write_text(json.dumps(skill_document), encoding="utf-8")
        assert audit(root)["input_errors"] == ["no readable skill entries found"]
    print("self-test: PASS")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-root", type=Path, default=REPOSITORY_ROOT)
    parser.add_argument("--summary-only", action="store_true", help="Omit per-quest records.")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()

    if args.self_test:
        return run_self_test()
    try:
        result = audit(args.repo_root.resolve())
    except (OSError, ValueError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2

    if args.summary_only:
        result.pop("quests")
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 2 if result["input_errors"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
