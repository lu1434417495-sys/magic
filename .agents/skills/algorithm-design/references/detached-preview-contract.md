# Detached Preview and Copy-on-Write Contracts

Use when designing or reviewing a change to detached state, read views or branching. These are checks for the proposed contract, not a claim that copy-on-write is already implemented. Resolve current owners and callers before choosing a storage strategy.

## Map the Complete Lifetime

For each affected state family, identify the reader/handle, writer, fork, cleanup owner, derived cache and escaping result. Start from current `BattleDetachedPreviewState`, `BattleStateReadView`, `BattleState` and their actual callers; include player previews, AI, nested equipment reactions and status advancement only where reached.

| Boundary | Contract to establish |
| --- | --- |
| Logical reads | Object lookup, IDs, count, existence, enumeration and projections all observe base + overrides - removals. Isolation alone does not prove query completeness. |
| Retained handles | A view held before the first write must resolve the current branch value, or have explicit invalidation/reacquisition semantics. A readonly wrapper around a mutable object does not establish this. |
| Writes and aliases | First mutation owns a detached object and mutable children. Preserve same-ID override precedence and source-equals-target behavior. |
| Replace/remove/clear | Cleanup releases only branch-owned objects; never clear lists or dispose objects borrowed from the base or another branch. |
| Fork/re-detach | Child state captures the fork point and remains isolated from later parent and sibling writes. Define behavior at every construction entry, including nested previews. |
| Derived data | Cells/columns, edges, barriers and other affected projections read the same logical branch, with explicit invalidation and cleanup ownership. |
| Escaping results | Freeze or detach values at the output boundary; no handle may outlive a borrowed mutable base without a defined lifetime contract. |

Preserve the caller's visibility contract: a preview constructed without a base does not silently gain access to the live battle. A full-copy operation over a preview must read its merged state without turning all borrowed source objects into writable copies.

## Branch Semantics and Landing Order

- Inspect all constructors, overloads, full-copy helpers, internal unqualified calls and direct container projections. A lexical search is an inventory seed, not proof of call-graph completeness.
- Land dependent read/write/fork changes as a coherent slice. Each intermediate usable state must preserve isolation; do not leave re-detach borrowing a parent that still mutates.
- Compare branch equivalence using all state observable by subsequent effects, including absence/removal distinctions. If the old signature merged non-equivalent states, classify the corrected split separately from behavior-preserving optimization.
- Preserve branch-specific probability, ordering and fallback origin. A currently unreachable fallback is not proof that its helper is side-effect-free for arbitrary input.

## Focused Verification

Select fixtures for affected boundaries: retain a view then mutate; fork then mutate parent/child; replace or delete borrowed nested state; preview an already detached state; enumerate IDs/counts after additions/removals; return results then dispose the working scope. Compare nested raw state as well as keys.

For a copy-scaling claim, hold one preview's work constant and vary map size and unrelated units separately. Measure initialization, resolution, fork/merge and final projection so work cannot simply move out of initialization. Use [performance investigation](../../battle-performance-evidence/references/performance-investigation.md) for measurement provenance; a design review need only specify the experiment unless execution was requested.
