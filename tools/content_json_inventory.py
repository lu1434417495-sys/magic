"""Read authored content envelopes for lightweight repository inventories."""

from __future__ import annotations

import json
from pathlib import Path
from typing import Any


ROOT_MEMBERS = {"schema", "domain", "family", "templates", "entries"}


def content_paths(repo_root: Path, domain: str) -> list[Path]:
    directory = repo_root / "data" / "configs" / "json" / domain
    if not directory.is_dir():
        raise ValueError(f"{domain} JSON directory not found: {directory}")
    paths = sorted(
        path for path in directory.iterdir()
        if path.is_file() and path.suffix.lower() == ".json"
    )
    if not paths:
        raise ValueError(f"no {domain} JSON files found: {directory}")
    return paths


def merge(parent: dict[str, Any], child: dict[str, Any], root: bool = True) -> dict[str, Any]:
    """Merge objects as the importer does. Arrays and scalar values replace."""
    result = dict(parent)
    for key, value in child.items():
        if root and key == "template":
            continue
        inherited = result.get(key)
        if isinstance(inherited, dict) and isinstance(value, dict):
            value = merge(inherited, value, root=False)
        result[key] = value
    return result


def read_entries(path: Path, domain: str, id_field: str) -> list[dict[str, Any]]:
    """Resolve file-local templates for review without validating the domain DTOs."""
    try:
        document = json.loads(
            path.read_text(encoding="utf-8"),
            object_pairs_hook=_unique_members,
            parse_constant=_invalid_constant,
        )
        return _resolve_entries(document, domain, id_field)
    except (OSError, ValueError, RecursionError) as exc:
        raise ValueError(f"{path}: {exc}") from exc


def _unique_members(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON member {key!r}")
        result[key] = value
    return result


def _invalid_constant(token: str) -> None:
    raise ValueError(f"invalid JSON literal {token!r}")


def _resolve_entries(document: Any, domain: str, id_field: str) -> list[dict[str, Any]]:
    if not isinstance(document, dict):
        raise ValueError("document must be a JSON object")
    if type(document.get("schema")) is not int or document["schema"] != 1:
        raise ValueError("expected integer schema 1")
    if document.get("domain") != domain:
        raise ValueError(f"expected domain {domain!r}")
    family = document.get("family")
    if not isinstance(family, str) or not family.strip():
        raise ValueError("family must be a non-empty string")
    unknown = document.keys() - ROOT_MEMBERS
    if unknown:
        raise ValueError(f"unknown root members: {', '.join(sorted(unknown))}")

    templates = document.get("templates")
    if not isinstance(templates, dict):
        raise ValueError("templates must be an object")
    entries = document.get("entries")
    if not isinstance(entries, list):
        raise ValueError("entries must be an array")

    resolved = {}

    def resolve(template_id: str, chain: tuple[str, ...]) -> dict[str, Any]:
        if template_id in resolved:
            return resolved[template_id]
        if template_id in chain:
            raise ValueError(f"template cycle: {' -> '.join((*chain, template_id))}")
        if template_id not in templates:
            raise ValueError(f"unknown file-local template {template_id!r}")
        template = templates[template_id]
        if not isinstance(template, dict):
            raise ValueError(f"template {template_id!r} must be an object")
        parent = base_for(template, f"template {template_id!r}", (*chain, template_id))
        resolved[template_id] = merge(parent, template)
        return resolved[template_id]

    def base_for(source: dict[str, Any], label: str, chain: tuple[str, ...]) -> dict[str, Any]:
        if "template" not in source:
            return {}
        reference = source["template"]
        if not isinstance(reference, str) or not reference.strip():
            raise ValueError(f"{label}.template must be a non-empty string")
        return resolve(reference, chain)

    for template_id in templates:
        resolve(template_id, ())

    result = []
    for index, entry in enumerate(entries):
        label = f"entries[{index}]"
        if not isinstance(entry, dict):
            raise ValueError(f"{label} must be an object")
        identity = entry.get(id_field)
        if not isinstance(identity, str) or not identity.strip():
            raise ValueError(f"{label}.{id_field} must be a non-empty string")
        result.append(merge(base_for(entry, label, ()), entry))
    return result
