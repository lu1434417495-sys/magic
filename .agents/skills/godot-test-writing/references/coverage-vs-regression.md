# Coverage Versus Regression

## Evidence Classes

- A focused runner PASS proves the selected assertions passed in that process.
- A domain sweep PASS proves the discovered selected runners passed.
- Application E2E proves the declared production-main-scene journey.
- A Cobertura or equivalent report measures instrumented line/branch execution for its source state.
- A historical or sibling-worktree report is not current dirty-worktree coverage.

Do not turn test counts or runner pass rates into source coverage percentages.

## Behavior and Variant Coverage

For “all traits/features tested”, enumerate the requested behaviors from current content and consumers, then map each to the actual assertion. Use a compact matrix: behavior/variant, production consumer, positive assertion, relevant negative or boundary assertion, last executed evidence and remaining gap.

- A tag, marker, definition or projected field proves that data exists; it does not prove the roll, damage, movement, reward or reset behavior consumes it.
- Follow closed race/subrace or effect variants through their applicable branches. For an exclusive benefit, include a nearby non-benefiting variant as a control; shared fixture logic does not establish that every variant was exercised.
- Assert turn-limited or growth behavior at the relevant boundary, such as next-turn reset or a maturation threshold, rather than only initial values.
- Keep implementation status separate from test status: code may be landed with missing behavioral evidence, and tests may exist without being run on the current source.
- Check changed dependencies before invalidating prior runs. A dirty checkout alone does not invalidate every behavior assertion; preserve still-applicable evidence and rerun affected rows. Exact-source instrumented coverage has the stricter provenance requirements below.

Reuse existing assertions before adding tests. Report uncovered rows explicitly; a count of passing runners is not a count of verified features. A behavior-coverage question does not automatically require instrumented percentages, a full routine suite or a native UI journey.

## When Line or Branch Coverage Is Requested

1. Search the current checkout for coverage scripts, runsettings, workflow commands, and reports.
2. Search Git history and sibling worktrees before claiming no coverage path exists.
3. Record checkout, HEAD, dirty state, instrumented source, report hash/path, filters, covered count, and valid count.
4. Re-instrument current dirty source before giving a current number.
5. Check current production callers before classifying a zero-coverage file as a test gap.

Use `battle-performance-evidence` for battle-specific performance or Cobertura provenance analysis.

## Test Selection

Coverage can reveal an unexecuted surface, but the regression should still be placed at the narrowest layer that protects the observable contract. Do not add a broad E2E test merely to raise a percentage.
