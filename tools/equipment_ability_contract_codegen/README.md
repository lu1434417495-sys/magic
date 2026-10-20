# Equipment ability contract generator

`equipment_ability_contract.json` is the only registration source for equipment-ability
condition/action kinds, wire facts, execution lanes, the closed authoring vocabulary (triggers,
timings, condition-group modes, fact query kinds/subjects/aggregations/value kinds), payload field
copies, `[JsonSerializable]` roots and explicit-null schema paths. `generate_equipment_ability_contract.py` (Python 3.9+, standard library only) renders
committed C# from it into two fixed directories:

| Directory | Generated files |
| --- | --- |
| `scripts/systems/content/equipment_abilities/generated/` | kind enums and `EquipmentAbilityKindWire` tables, support contract tables, `EquipmentAbilityClosedVocabulary`, payload kind catalog, DTO↔ImportModel routing and payload field copies, the `EquipmentAbilityJsonSerializerContext` declaration, nullability paths |
| `scripts/player/progression/equipment_abilities/generated/` | trigger-timing and handler spec tables, ImportModel→Definition routing and payload field copies, ImportModel→business validator routing |

Generated code only routes to named hand-written methods (`FromDto`, `ToDto`, `ProjectPayload`,
the validators named in the manifest) and copies payload fields through a closed set of field
codecs. Payload types, nested-type conversions, business validators and runtime handlers stay
hand-written. Do not hand-edit generated files and do not put other files in the two directories:
the check reports them as drift.

## Payload field copies

A condition or action entry with a `fields` list gets generated `FromDto`, `ToDto` and
`ProjectPayload` methods (it must then use the default conversion entry points); an entry without
`fields` keeps hand-written conversions behind its named entry points. Each field's `name` is the
JSON property, the ImportModel member and the JSON pointer token; the DTO and Definition member is
its PascalCase form. `codec` picks the three expressions:

| Codec | DTO → ImportModel | ImportModel → DTO | ImportModel → Definition |
| --- | --- | --- | --- |
| `value` | copy | copy | copy |
| `text` | `?? "<default>"` (`default`, empty unless set) | copy | copy |
| `string_names` | `MapStringNames` | `MapStringNamesToText` | `CopyStringNames` |
| `object` | null-preserving nested `FromDto` with the field's pointer | null-preserving nested `ToDto` | `project` method |
| `object_list` | `Map` of nested `FromDto` with indexed pointers | `Map` of nested `ToDto` | `project` method |
| `named` | `from_dto` method | `to_dto` method | `project` method |

Modifiers: `to_dto_coalesce` (`text`) writes `?? ""` back to the DTO; `project_coalesce`
(`value`/`text`) projects `?? ""`; `project_min` (`value`) projects `Math.Max(x, n)`; `project`
(`value`/`text`) wraps the projected value in a named hand-written conversion. A member that does
not fit these rules stays in a hand-written conversion, and the whole kind then keeps hand-written
conversions. The JSON content regression compares every listed field set with the DTO's JSON
properties, the ImportModel's members and the Definition's init properties, so a member added to
a type but not to the manifest fails instead of being dropped.

## Commands

Run from the repository root:

```powershell
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --write
python -m unittest discover -s tests/tooling -p 'test_equipment_ability_contract_codegen.py'
```

`--write` validates the whole manifest and renders every output before it touches the disk, then
replaces changed files one by one (temporary file + atomic rename) and deletes only stale files
that carry this tool's header. `--check` never writes. `--repo-root <path>` points both modes at
another root; the manifest and output paths are always resolved relative to it.

Exit codes: `0` up to date or written; `1` drift — a generated file is missing, differs, is stale,
an unmanaged file sits in a generated directory, or a `symbolOverrides` entry in
`tools/architecture/layer_rules.json` does not match the manifest's `runtime_visible_types`;
`2` invalid manifest or a tool/IO failure. Errors use MSBuild's canonical
`origin : error EACGnnn : message` format.

Output is deterministic: UTF-8 without BOM, LF, one trailing newline, entries in the manifest's
explicit `order`, nullability paths de-duplicated and sorted. The two-line header records the
generator version, manifest schema version and the SHA-256 of the manifest bytes (line endings
normalized to LF); it holds no timestamp or machine path.

## Build integration: Python is a build prerequisite

`EquipmentAbilityContractCodegen.targets` is imported by `magic.csproj` and by
`tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj`. Before `CoreCompile` it
runs `--check` against the repository root resolved from the targets file's own location, on
every build without timestamp skipping. This is a deliberate decision: every `dotnet build` of
either project — including C# builds the Godot editor triggers — now needs Python. Only IDE
design-time builds (`DesignTimeBuild=true`) skip the check.

When `python` on `PATH` is not the interpreter to use, pass an executable path (spaces are fine):

```powershell
dotnet build magic.csproj -p:MagicEquipmentAbilityContractPython="C:\Program Files\Python314\python.exe"
```

## Analyzer coverage

Roslyn treats `*.Generated.cs` files as generated code, and the architecture analyzer skips
generated code. Each generated directory therefore holds a generated `.editorconfig` with
`generated_code = false`, so `MAGICARCH` layer rules apply to the generated partials exactly as to
their hand-written halves. Each generated partial lives in the same layer as its hand-written part
(see `tools/architecture/layer_rules.json`). Runtime-visible generated types (the kind enums and
`EquipmentAbilityKindWire`) need `T:` entries in `symbolOverrides` mapped to `content_definition`;
the generator checks that set but never edits `layer_rules.json`.

## Adding an action kind

1. Write the DTO, ImportModel and Definition types and the business validator. List the payload
   members in `fields`; only members no codec covers need a named hand-written conversion
   (or, if that is impractical, hand-write all three conversions and omit `fields`).
2. Add the action to `actions` with the next `order`, its type names, validator entry point and
   arguments, consumer support, state access, fatal-success flag and `fields`; add it to every
   lane in `lanes` whose runtime owner dispatches it; add any explicit-null payload fields to
   `nullability.action_payload_rules`.
3. Run `--write`, build, implement the runtime handler, and regenerate the tracked schema with the
   existing schema exporter.

A new trigger or timing goes into `vocabulary.triggers`/`timings` with its enum name (the enum
and the projection's `TryParseTrigger`/`TryParseTiming` stay hand-written) and needs at least one
lane; the trigger-timing table is generated from the lanes.
