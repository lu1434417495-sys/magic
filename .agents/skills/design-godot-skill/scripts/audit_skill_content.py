#!/usr/bin/env python3
"""Inventory production skill JSON and surface heuristic review candidates."""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import Any, Iterator


REPOSITORY_ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(REPOSITORY_ROOT / "tools"))
from content_json_inventory import content_paths, read_entries


def _effect_types(value: Any) -> Iterator[str]:
    if isinstance(value, dict):
        effect_type = value.get("effect_type")
        if isinstance(effect_type, str):
            yield effect_type
        for child in value.values():
            yield from _effect_types(child)
    elif isinstance(value, list):
        for child in value:
            yield from _effect_types(child)


def inspect(path: Path, entry: dict[str, Any]) -> dict[str, object]:
    profile = entry.get("combat_profile")
    profile = profile if isinstance(profile, dict) else {}
    max_level = entry.get("max_level")
    effective_max_level = max_level if type(max_level) is int else 1
    non_core_max = entry.get("non_core_max_level")
    growth_tier = entry.get("growth_tier", "")
    has_descriptions = _has_config(entry, "level_description_configs")
    has_overrides = _has_config(profile, "level_overrides")
    tags = entry.get("tags")
    tags = [tag for tag in tags if isinstance(tag, str)] if isinstance(tags, list) else []
    candidates = []
    if effective_max_level > 1:
        if not growth_tier:
            candidates.append("multi-level skill has no growth_tier")
        if not has_descriptions:
            candidates.append("multi-level skill has no level_description_configs")
        if not has_overrides:
            candidates.append("multi-level skill has no combat_profile.level_overrides")
        if non_core_max == effective_max_level:
            candidates.append("non_core_max_level equals max_level")

    return {
        "path": str(path),
        "skill_id": entry["skill_id"],
        "display_name": entry.get("display_name", ""),
        "growth_tier": growth_tier,
        "learn_source": entry.get("learn_source", "book"),
        "max_level": max_level,
        "effective_max_level": effective_max_level,
        "non_core_max_level": non_core_max,
        "special_resolution_profile_id": profile.get("special_resolution_profile_id", ""),
        "tags": tags,
        "effect_types": list(_effect_types(profile)),
        "has_level_overrides": has_overrides,
        "has_level_description_configs": has_descriptions,
        "candidates": candidates,
    }


def _has_config(entry: dict[str, Any], field: str) -> bool:
    value = entry.get(field)
    return isinstance(value, dict) and bool(value)


def audit(repo_root: Path) -> dict[str, object]:
    paths = content_paths(repo_root, "skills")
    records = []
    input_errors = []
    for path in paths:
        try:
            entries = read_entries(path, "skills", "skill_id")
        except ValueError as exc:
            input_errors.append(str(exc))
            continue
        records.extend(inspect(path, entry) for entry in entries)

    if not records:
        input_errors.append("no readable skill entries found")
    ids = Counter(record["skill_id"] for record in records)
    duplicate_ids = sorted(skill_id for skill_id, count in ids.items() if count > 1)
    if duplicate_ids:
        input_errors.append(f"duplicate skill IDs: {', '.join(duplicate_ids)}")
    candidate_counts = Counter(
        candidate for record in records for candidate in record["candidates"]
    )
    effect_counts = Counter(
        effect for record in records for effect in record["effect_types"]
    )
    return {
        "repo_root": str(repo_root),
        "summary": {
            "document_count": len(paths),
            "resource_count": len(records),
            "unique_skill_id_count": len(ids),
            "duplicate_skill_ids": duplicate_ids,
            "input_error_count": len(input_errors),
            "candidate_counts": dict(sorted(candidate_counts.items())),
            "effect_type_counts": dict(sorted(effect_counts.items())),
        },
        "input_errors": input_errors,
        "skills": records,
        "notice": (
            "Heuristic JSON inventory only. Confirm candidates against current "
            "content validators, source, and focused tests."
        ),
    }


def run_self_test() -> int:
    with TemporaryDirectory() as temp:
        root = Path(temp)
        directory = root / "data/configs/json/skills"
        directory.mkdir(parents=True)
        sample = {
            "schema": 1,
            "domain": "skills",
            "family": "test",
            "templates": {
                "base": {"tags": ["old"], "combat_profile": {"effect_defs": [{"effect_type": "damage"}]}},
                "derived": {"template": "base", "combat_profile": {"passive_effect_defs": [{"effect_type": "heal"}]}},
            },
            "entries": [{"template": "derived", "skill_id": "sample", "tags": ["new"]}],
        }
        path = directory / "sample.json"
        path.write_text(json.dumps(sample), encoding="utf-8")
        result = audit(root)
        record, = result["skills"]
        assert result["summary"]["input_error_count"] == 0
        assert record["effect_types"] == ["damage", "heal"]
        assert record["tags"] == ["new"]
        assert record["effective_max_level"] == 1
        assert record["learn_source"] == "book"

        sample["domain"] = "quests"
        path.write_text(json.dumps(sample), encoding="utf-8")
        result = audit(root)
        assert result["summary"]["resource_count"] == 0
        assert "expected domain 'skills'" in result["input_errors"][0]

        sample["domain"] = "skills"
        sample["templates"]["base"]["template"] = "derived"
        path.write_text(json.dumps(sample), encoding="utf-8")
        assert "template cycle" in audit(root)["input_errors"][0]
    print("self-test: PASS")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-root", type=Path, default=REPOSITORY_ROOT)
    parser.add_argument("--summary-only", action="store_true", help="Omit per-skill records.")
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
        result.pop("skills")
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 2 if result["input_errors"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
