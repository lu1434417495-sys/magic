### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
MAGICARCH001 | Architecture | Error | Reports a forbidden semantic dependency.
MAGICARCH002 | Architecture | Error | Reports a partial type declared across multiple layers.
MAGICARCH003 | Architecture | Error | Reports a compiled source file with no architecture layer mapping.
MAGICARCH004 | Architecture | Error | Reports a direct BattleState or BattleDetachedPreviewState reference in battle AI code outside _sanitized_bridge/ and BattleAiMutation*.cs.
MAGICARCH100 | Architecture | Info | Reports an opt-in cross-layer semantic dependency inventory entry.
MAGICARCH900 | Architecture | Error | Reports invalid or missing analyzer configuration.
