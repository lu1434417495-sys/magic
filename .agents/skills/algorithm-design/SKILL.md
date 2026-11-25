---
name: algorithm-design
description: Design algorithms, state ownership, and implementation slices for this Godot C# repository when the user requests a design or a change has a material unresolved algorithm or ownership choice. Routine fixes with a known approach do not need a separate design phase.
---

# Algorithm Design

Produce a concrete design grounded in current owners. For an implementation request, do the design needed to choose a correct edit, then implement within the existing authorization. For a design-only request, deliver the proposal.

## Working Method

1. Read `docs/design/project_context_units.md`, choose the relevant unit, then inspect the owning code/data and nearby tests. Reuse context already verified in this task. Read the originating prompt only if the request references it.
2. Define the requested behavior and the invariants that constrain it. Trace callers, reachable branches, state ownership, and the user-visible result before raising a decision. A dead branch or unused helper is not an established production contract.
3. Compare alternatives only when a real tradeoff remains. One well-supported approach is enough for a localized fix; do not invent two extra options. For substantive alternatives, explain ownership, complexity, failure mode, and affected consumers.
4. Choose the smallest durable slice. Prefer plain typed C# state, enums for closed domains, and narrow request/result interfaces. Reuse existing services and preserve synchronous ordering where it is part of the contract; do not introduce an event bus or generic framework without a concrete need.
5. Check relevant constraints: algorithm ordering/tie-breaking, hot-path cost, mutation/copying, scene boundary, persistence, preview/execution/AI parity. Apply the repository compatibility policy only when an actual old format or caller needs support.
6. Identify implementation files and the narrowest meaningful verification. Update the context index only if ownership or read sets change.

## Deliverable

Scale the response to the decision: current behavior with source evidence, recommended change and rationale, affected owners, verification, and any unresolved product choice. Use a proposal document under `docs/proposals/` for a substantial plan; a small fix needs no fixed multi-section packet.

- Read [repo-architecture.md](references/repo-architecture.md) when ownership remains unclear after inspecting current code.
- Read [detached-preview-contract.md](references/detached-preview-contract.md) when designing copy-on-write, borrowed read views, or preview forks; cover the lifetime of readers, writers, cleanup and returned results together.
- Read [progression-contracts.md](references/progression-contracts.md) for race, age or attribute-growth designs that cross creation, progression and saves. Keep production behavior, approved proposal and missing entry points distinct.
- Read [delivery-campaign.md](references/delivery-campaign.md) when coordinating multi-agent implementation authorized by the user or the repository's standing delegation rules; a single bounded worker does not require a campaign.
