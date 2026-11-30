# Magic

Godot 4.6 C# game project. The entry scene is
[`scenes/main/login_screen.tscn`](scenes/main/login_screen.tscn). Project configuration
is in [`project.godot`](project.godot).

## Repository layout

- `scenes/`: Godot scenes.
- `scripts/`: C# runtime owners. Cross-system behavior belongs under
  `scripts/systems/`; UI owners belong under `scripts/ui/`.
- `data/configs/json/`: strict JSON production gameplay content, loaded and
  projected into immutable definitions.
- `data/configs/engine_assets/`: Godot engine-asset catalog resources.
- `assets/`: on-disk art and audio assets.
- `tests/`: focused headless, runtime, tooling, export, and opt-in E2E checks.
- `tools/`: maintained repository tooling; see [`tools/README.md`](tools/README.md).

## Working conventions

- Read [`AGENTS.md`](AGENTS.md) and
  [`docs/design/project_context_units.md`](docs/design/project_context_units.md)
  before changing project behavior.
- Author production gameplay content as strict JSON. Resource files cover
  engine assets and diagnostic or test fixtures.
- Do not edit `.godot/` or `.uid` files manually.

## Verification

Build C# changes before running a Godot regression.

```powershell
dotnet build magic.csproj
godot --headless --script tests/<domain>/run_<behavior>_regression.cs
```

See [`tests/e2e/README.md`](tests/e2e/README.md) for the separate opt-in E2E
workflow.
