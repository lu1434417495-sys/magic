# Windows export smoke

Run the real Windows Desktop export and all packaged-content cases from the
repository root:

```powershell
python tests/export/run_windows_export_smoke.py
```

The runner requires the Godot 4.6 Mono Windows export templates. It exports to
an isolated system temporary directory, starts the console-wrapper executable
from a different empty working directory, checks the packaged JSON probe and
the production typed engine-asset catalog, rebuilds the packaged world JSON
registry and verifies preset/root/mounted/shared stable-ID closure, verifies
three expected nonzero rejection cases, and deletes the exported binaries when
the run ends.

The success case also resolves the ten flame mage items from the packaged item
registry, checks each item's exact icon ID, requires ten distinct textures, and
validates every configured item icon. The launcher rejects export output that
scans architecture-tool `bin`/`obj` files; `tools/architecture/.gdignore` keeps
those build-only files outside the Godot resource scan.
The preset also excludes `assets/**/*.json`: asset generation prompts and atlas
provenance stay in source control but are not production gameplay JSON or
runtime asset definitions.

The official release template does not expose editor-only `--script` or scene
override flags. The runner therefore writes an untracked `override.cfg` beside
the temporary executable. That file selects the smoke scene and test-only
no-op autoloads without changing the production project settings or lifecycle
owners. The scene asserts those temporary overrides before checking the pack.

Set `MAGIC_GODOT_BIN` only when `godot` is not on `PATH`.

Before export, the launcher independently reads all top-level `.json` files
(case-insensitive extension) in `data/configs/json/items`, `traits`,
`equipment_abilities`, `gear_sets`, and `recipes`. It records each domain's
authored entry count and the SHA-256 of every file's original bytes, and passes
that fixed manifest in `MAGIC_EXPORT_SMOKE_EXPECTED_CONTENT` to all four
exported processes. The packaged probe compares its files and imported counts
with this pre-export source inventory, so missing or changed packaged content
cannot silently redefine the expected result. Invalid JSON, invalid entry shapes,
and missing or empty domains stop the launcher before export. The manifest is
not written into the repository or pack.

Each negative case must emit its `WINDOWS_EXPORT_SMOKE_EXPECTED_REJECTION`
marker as well as exit 1. An unexpected exception emits the failure marker and
does not satisfy the negative case.
