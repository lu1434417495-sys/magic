# Repository Guidelines

## Task Scope and Continuity

- Follow the user's current request and earlier decisions in the same task. “按方案做”, “落地”, and “修复” authorize implementation of the referenced scope; do not restart its design approval cycle.
- For an existing combat skill redesign without implementation approval, inspect current behavior and propose concrete changes first. This boundary concerns gameplay content, not maintenance of Codex `SKILL.md` files. A direct request to fix a defined bug authorizes the fix.
- Review/design-only requests remain review/design-only. If the user subsequently requests fixes, carry the confirmed scope through implementation and verification.
- Resolve routine implementation details from current owners and nearby patterns. Ask only about a material unresolved product choice, conflicting edits, or an action requiring authorization. Continue independent authorized work while awaiting the answer.
- Preserve the active objective when the user asks a side question or corrects one detail. Reuse verified context; reopen dependencies affected by new edits instead of repeating a repository-wide audit.

## Session Work Log

- Use the [session work log](docs/operations/session_log.md) only for sessions that develop maintained project deliverables, such as project code, gameplay content, or production animation and other game assets. Skip logging for temporary operations, ad hoc checks, Q&A, and routine updates to agent guidelines. If a development session ends partially complete, blocked, or cancelled, record the state reached.
- Keep one entry per development session, with the latest entries first. Update the same entry as work progresses across replies in that session. Before resuming logged work, read its latest entry and verify the relevant state against the current worktree. When a new session resumes the same development task, link its entry to the previous one.
- Record the task goal and summarize the work by affected module. Name the concrete files, classes, scenes, configuration keys, or assets involved. Explain what changed and the resulting behavior.
- State the current progress and verification results. Identify what is complete, what remains or is blocked, and the next actionable step when work is pending. Report the checks actually run and their results, and identify any verification still pending. Follow the format in the log and preserve entries from other sessions.

## Model Routing and Delegation

- The user gives standing authorization in this repository to proactively delegate simple, bounded work to lower-cost subagents. When an independent slice can run alongside useful coordinator work, dispatch it without asking again; do not merely suggest delegation or let every worker inherit Astra. Keep trivial or inseparable serial work local, and briefly state a material tooling or dependency limit when it prevents useful delegation.
- In Codex, use `gpt-5.6-luna` low/medium for deterministic extraction, existing-script batch work and evidence summaries. Use `gpt-5.6-terra` medium for established-template changes, bounded parameter/material edits and routine verification, and `gpt-5.6-sol` medium/high for ordinary animation implementation, visual design and substantive local debugging. Reserve `gpt-6-astra` high for unresolved shared contracts, state ownership, reaction/timeline ordering and difficult cross-system failures. On other hosts, use suitable models provided by their subagent tools.
- Pass a compact task card with the relevant sources, approved behavior, exact writable paths, dependency assumptions and required evidence. Select the worker model and reasoning effort explicitly where supported. In Codex, use a fresh or bounded-context fork if model overrides require it. Keep the coordinator model and global configuration as set by the user. Report the worker model actually used and any material fallback.
- The coordinator owns scope, shared-file integration and final acceptance. Assign one active writer per path, coordinate edits before validation, and serialize build/Godot runs against shared outputs. Review the returned diff and evidence without repeating every successful read, test or audit. Escalate ownership ambiguity or two unsuccessful attempts at the same cause instead of extending blind retries.
- For battle animation design, implementation or polish, read [battle-animation-production](.agents/skills/battle-animation-production/SKILL.md). Apply its workflow to the animation part of mixed skill requests; gameplay redesign still follows its own authorization and domain skill.

## Project and Context

This is a Godot 4.6 **C#** project. Scenes live in `scenes/`, code in `scripts/`, art/audio in `assets/`, and production gameplay content in `data/configs/json/`. Entry scenes are under `scenes/main/`; UI is under `scenes/ui/` and `scripts/ui/`; cross-system owners are under `scripts/systems/`; progression and inventory owners are under `scripts/player/`. Tests belong in `tests/<domain>/`.

Before a design plan or code change, read `docs/design/project_context_units.md`. Select the owning context unit and follow actual calls/data into adjacent units only where needed. The index is a loading map; current source, production importers, and runtime behavior decide disputed facts.

Use the most specific repository skill for the task. General Godot references supplement it when engine guidance is needed; they do not replace the project's C# ownership, content pipeline, or directory conventions. Load additional skills/references for a concrete gap, not merely because the same keyword appears.

Keep project skills in `.agents/skills/<name>/`, the shared discovery directory for Codex and Antigravity. Keep each skill's scripts and references with its `SKILL.md`. Explicitly select a skill with `$name` in Codex or `/name` in the Antigravity App and CLI.

Apply `brainstorming-manual` only when the user explicitly requests brainstorming or invokes the skill.

## Improve Project Skills After Use

- Before finishing a task that used a project skill, check whether following it exposed an incorrect instruction, stale path, missing decision rule, or broken helper. Use evidence from the task, such as a user correction confirmed against project rules, a failing command, or a verified mismatch with the current source. Confirm that the gap belongs to the skill itself and could affect future tasks.
- Fix a confirmed gap in the same task. Update the owning skill under `.agents/skills/` with the smallest change that would avoid the problem next time. Edit the instruction, linked reference, or bundled helper that caused the issue. Keep one-off workarounds and task-specific data out of shared skill instructions.
- This standing authorization covers the project's skill files. Honor any read-only or scope restriction that prevents the edit and report the pending fix in that case. Preserve the skill's invocation policy and the task's approval boundaries.
- Verify the updated guidance against the case that exposed the gap. Check changed paths and links, and run a focused check for any modified helper. State which skill changed, what prompted the change, and what was verified. Leave skills alone when no actionable gap surfaced.

## Runtime and Content Contracts

- The design maximum for each profession is **level 20 (rank 20)**. Growth, HP, profession abilities, and full-range balance designs must use levels 1–20; the current production profession configuration also sets `max_rank: 20`. Do not infer completed natural-progression, E2E, or balance validation from that configuration alone. See [the profession level-cap specification](docs/proposals/progression/player_growth_system.md#职业等级上限规范2026-10-10-确认).
- Keep gameplay state in plain typed C# owners, with behavior in services/runtime modules. Godot dictionaries and arrays are boundary projections, not long-lived business state.
- Production gameplay content is strict JSON imported, validated, and projected into immutable definitions in `ContentSnapshot`. Engine asset catalogs remain Godot resources. Resource-shaped gameplay classes and `.tres` fixtures are diagnostic inputs, not production authoring targets.
- For a shared mechanic, follow the affected definition → legality/preview → execution → HUD/text → AI → regression paths. Inspect applicable consumers; do not reopen every subsystem for a numeric or visual-only adjustment.
- Keep mechanics generic and typed. Do not add concrete skill/item/enemy ID branches to shared runtime rules.
- Separate command legality from tactical usefulness and player-visible information. AI may rank a legal action as poor without prohibiting that action for the player.
- Follow neighboring C# naming and formatting. Use GDScript conventions only in remaining `.gd` files. Never manually edit generated `.godot/` or `.uid` files.

## Commands and Shared Worktree

Use direct, single-purpose commands. Prefer `rg`/`rg --files`; discover filenames before using wildcard-like PowerShell paths. Batch independent reads with bounded output. Use a task-specific script for non-trivial orchestration rather than dense shell pipelines or nested quoting.

Inspect relevant dirty and untracked paths before editing. Preserve unrelated work. A dirty worktree alone is not a reason to stop; inspect overlapping hunks and ask only when the intended combined behavior cannot be resolved. Build/Godot processes sharing this checkout's outputs should be serialized.

## Animation, Audio, and Temporary Artifact Placement

Git holds text only. Images, animation frames, audio, video, 3D models, fonts, archives, and other non-text files never enter Git, including accepted production assets; they live on disk at the locations below and are snapshotted daily to `D:\magic\<yyyy-MM-dd>\` by `tools/backup/backup_media.ps1` (Task Scheduler task `magic-media-backup`; snapshot files are hard links, never edit them in place). `.gitignore` and `.githooks/pre-commit` enforce this (enable the hook once per clone with `git config core.hooksPath .githooks`); never bypass them with `git add -f` or `--no-verify`. Because production media is Git-ignored and exists only on disk, never run `git clean -x`/`-X` or other ignored-file cleanup in this checkout. Text resources that reference media (`.tres`, `.tscn`, whitelisted `.import`) and reusable source/tooling stay in Git. Animation production and inspection outputs are disposable by default. This rule applies to all agents, animation skills, generators, preview tools, and capture runners.

| Artifact | Required location | Git policy |
| --- | --- | --- |
| Final effect textures, flipbooks, atlases, and effect resources | `assets/main/battle/effects/<effect-id>/` | Media stays on disk only; commit only text resources and required metadata. |
| Final character animation sprites and attack frames | `assets/main/battle/units/<unit-family>/<animation-id>/`, following the existing unit layout | Frames stay on disk only; commit only text resources; no candidate sheets or inspection images on disk either. |
| Final battle sound effects | New standalone sound sets: `assets/main/battle/audio/<effect-id>/` | Audio stays on disk only. Existing catalog-referenced sound sets beside their effect in `assets/main/battle/effects/<effect-id>/` remain valid; do not duplicate or move them merely for this rule. |
| Final spoken voice/dialogue | New voice assets: `assets/main/audio/voice/<locale>/<speaker-id>/` | Recordings stay on disk only; this is the convention for new voice content, not a claim that voice content already exists. |
| Animation configuration and reusable production tooling | Presets: `data/configs/json/presentation/`; engine asset references: `data/configs/engine_assets/`; reusable generators/processors: `tools/assets/` | Commit maintained source, necessary provenance/licensing, and reproducible settings; keep generated dumps and one-off scratch scripts out. |
| Intermediate production files | `%TEMP%\magic-animation\<task-id>\work\` (outside every repository/worktree) | Never commit. Includes raw generations, rejected variants, trial audio, crops, masks, temporary atlases, transcodes, and scratch scripts. |
| Inspection screenshots and recordings | `%TEMP%\magic-animation\<task-id>\captures\` | Never commit. Includes native/4K screenshots, frame sequences, contact sheets, comparison images, GIF/MP4 previews, and generated HTML galleries. |
| Capture/test logs and transient reports | `%TEMP%\magic-animation\<task-id>\logs\` | Never commit. Record useful commands, exit codes, and conclusions in the task response or a concise review document. |

- Before generation or capture, resolve the absolute task directory and pass it explicitly to the tool/runner. Use a unique task ID and per-worker subdirectories. For example, point `MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR` at the external `captures` directory. Never use the repository root, `assets/`, `docs/reviews/evidence/`, `tests/`, or `tools/` as a temporary output destination.
- The native preview's existing `user://animation_preview/` screenshots are also temporary: track the exact files created by this task, inspect them, then remove them. Do not clear the entire user-data directory or touch saves. If a tool cannot write outside the checkout, use only `.tmp/animation/<task-id>/` and verify its files are ignored with `git check-ignore` before generating output.
- Inspect the required native evidence before deleting it. After inspection and integration, delete this task's intermediate files, bulk screenshots, frame sequences, trial recordings, galleries, and logs; completion, cancellation, or failure must not leave an abandoned task directory. Preserve only final media explicitly requested as a deliverable, in a named directory outside the repository, and remove its temporary sources. Do not retain captures by default merely because they support a review or are Git-ignored; do not report deleted files as available evidence links.
- Cleanup must resolve and check exact owned paths before deletion. Remove only this task's outputs; do not recursively clean shared capture roots, other active tasks, existing production assets, or unrelated worktree files. Previously tracked artifacts require a separate scoped cleanup with reference checks; adding an ignore rule does not remove them from Git.
- Shared `.gitignore` rules exclude every non-text type globally; `.git/info/exclude` alone is not a repository convention, and `.gdignore` does not protect Git. Never hide the entire `assets/` tree, because its text resources stay tracked. Before delivery, check the relevant tracked diff and untracked files (`git status --short --untracked-files=all` and `git ls-files --others --exclude-standard`) and remove any newly generated temporary output from the change set. A reviewed, maintained test fixture is source only when explicitly needed by the regression and must be text; a screenshot does not become a fixture merely by moving it under `tests/`.

## Build and Verification

Build after C# or C# test changes **before** running Godot, so the runner uses the changed assembly:

```powershell
dotnet build magic.csproj
godot --headless --script tests/<domain>/run_<behavior>_regression.cs
```

Discover actual runners in `tests/`. For a domain sweep:

```powershell
python tests/run_regression_suite.py --pattern tests/<domain>
```

For an explicitly requested complete routine suite or release validation, build first, save the runner log, and run:

```powershell
python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file <log-path>
```

- Choose tests for the behavior changed. For a meaningful bug, prefer a regression that fails on the old behavior. Cosmetic/documentation edits do not automatically need new tests or a full suite.
- Once relevant checks pass, repeat or broaden them only for new edits, failures, unresolved risk, or an explicit full-suite request. “全量测试” means the complete routine suite, with causal diagnosis of failures.
- Routine regressions exclude battle simulation, balance, benchmarks, and application E2E. Run those through their dedicated workflows only when requested or required by the feature's explicit acceptance criteria.
- Report runner completion and exit status. Distinguish assertion failure, build/import failure, expected negative-test diagnostics, lifecycle failure, and timeout. Partial runs and a printed PASS before abnormal exit are not full success.
- Keep focused tests, full-suite results, instrumented coverage, native visual checks, and remote CI as separate evidence. Historical results do not verify the current dirty checkout.

For visual work, run the relevant native scene and inspect the changed state. “实际效果” requires the production rendering path; “4K” requires native 3840×2160 verification. Inspect motion across windup/contact/recovery when applicable. Use screenshots/recordings that show the requested distance, direction, scale, and occlusion. State any tool limitation precisely; do not substitute a mockup, headless test, or state assertion for visual acceptance.

Run the game from the project root with `godot --path . scenes/main/login_screen.tscn`.

## Documentation and Delivery

`docs/design/` contains code-verified current implementation documents. Put unimplemented or mixed plans in `docs/proposals/`, content authoring in `docs/content/`, point-in-time audits in `docs/reviews/`, exploration in `docs/discussions/`, and superseded material in `docs/archive/`.

- Project-related, non-temporary deliverables must be stored inside this repository. This includes design HTML, interactive calculators, diagrams, reports, authored data, and their maintained source/generation scripts. Place them in the appropriate `docs/`, `data/`, `tools/`, or production asset directory; a design HTML remains a project document even when created through a visualization tool.
- Do not store the authoritative or only copy of a project deliverable in a user-profile `.codex/` directory, `.codex/visualizations/`, the repository's `.codex/` tooling directory, an app cache, or a temporary directory. Tool/skill default output paths do not override this rule. Before delivery, ensure the persistent files and dependencies are in the project and link to that project path; use repository-relative links between project documents so changing Windows accounts or moving the checkout does not break them.
- Preserve maintained text artifacts through normal Git review and explicit-path commits when requested; do not ignore them as transient output. Production media still follows the on-disk asset locations and text-only Git policy above. Disposable captures, logs, and intermediate files still follow the temporary artifact and cleanup rules.

Update `docs/design/project_context_units.md` only when runtime relationships, ownership boundaries, or recommended read sets change. Put field details and test inventories in the relevant detail document, not the index.

When committing is requested, use Conventional Commit subjects and explicit paths/hunks grouped by behavior. Never use broad `git add -A` in a shared worktree. Include required untracked dependencies; exclude transient output and local saves. PRs describe the problem, resulting behavior, relevant validation, visual evidence when applicable, and save/serialization impacts.

## Compatibility Policy

Do not add compatibility logic, legacy aliases, fallback migrations, or old payload/schema support without user confirmation. First identify the concrete old data/caller and the breakage compatibility would avoid. Existing approval for that exact compatibility scope remains valid. Strict validation and defaults belonging to the current schema are not automatically legacy compatibility; verify the owner before raising a compatibility question.
