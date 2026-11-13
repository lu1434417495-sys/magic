# Content JSON offline validation CLI

This standalone .NET tool validates authoring files without loading Godot, starting the game, or
building `ContentSnapshot`. It runs the registered domain's existing pipeline exactly once:

```text
document load -> file-local template merge -> strict typed DTO parse -> domain-local validation
```

Build and run from the repository root:

```powershell
dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
dotnet .tmp/content_json_validation/bin/Debug/net8.0/Magic.ContentJsonValidation.Cli.dll --domain items --input data/configs/json/items --format json
dotnet .tmp/content_json_validation/bin/Debug/net8.0/Magic.ContentJsonValidation.Cli.dll --domain equipment_abilities --input path/to/generated/equipment_abilities --format ndjson
```

Building the CLI requires Python 3.9+: like `magic.csproj`, the project imports
`tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets`, which checks the
generated equipment-ability contract before compiling (see that directory's README).

`--input` accepts one host-filesystem `.json` file or a directory whose direct `.json` children
form the selected domain. `res://` and `user://` are intentionally rejected because this process
does not host Godot. `--format` accepts `json` or `ndjson`.

Exit codes are stable: `0` means valid, `1` means content diagnostics were produced, and `2` means
the CLI/domain/input boundary failed. Every outcome uses protocol
`magic.content_json.validation/v1`; no environment-dependent stack trace is written to stdout.

The catalog contains the registered production domains (plus the test-only schema fixture): skills, inventory
and progression, enemy/encounter, barrier and battle-special profiles, quest/recruitment/contingency,
BattleSim, and world content. Each registration links the same
strict DTO parser, plain import mapper, nullability policy, and domain-local validator used by the
runtime authoring boundary. The CLI does not reflectively discover DTOs, perform cross-domain
checks, resolve engine assets, run BattleSim, or build a runtime snapshot.

All registered production domains are JSON direct-load domains. Their offline success proves
schema and domain-local validity only; publication and generated-content admission must still run
the repository's cross-domain and simulation gates.

The skills domain runs the complete production local validator and canonical immutable-value
projector, including mastery curves, growth/practice rules, combat profiles, cast variants,
passive effects and nested effects. The standalone build compiles those same sources with the
ordinal CLR `ContentValidationName` value adapter; it does not load Godot or construct native
collections. No local combat validator is skipped under `CONTENT_JSON_OFFLINE`.

One engine-specific gate remains: Godot `Expression.Parse` for `{=...}` description expressions
is performed only by production. Both hosts check template/configuration structure, expression
token boundaries, quotes and balanced delimiters; standalone success does not prove acceptance
by Godot's full expression grammar. Spell-reaction skill references and other catalog/asset
references remain production batch/cross-domain checks.

Tooling tests accept `MAGIC_CONTENT_JSON_CLI_ARTIFACTS` as an absolute external build directory
to isolate their CLI `bin/` and `obj/` from concurrent work.
