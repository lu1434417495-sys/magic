---
name: brainstorming-manual
description: Explore approaches or draft a design/spec when the user explicitly requests brainstorming. Keep it out of routine fixes, implementation and review; transition out when the user asks to build the chosen approach.
---

# Brainstorming Manual

This remains an explicitly invoked design workflow. Preserve its invocation policy.

Read the available context before asking questions. In this repository, use `docs/design/project_context_units.md` to locate current owners and tests; do not treat the project as a blank slate.

Frame the decision and constraints, compare viable alternatives where a real tradeoff exists, and recommend one with reasons. Do not manufacture a fixed number of options or run a long intake interview when the context already answers the question.

For design-only work, stop at the requested design. Write a spec only when requested or needed for a substantial reviewable proposal, under `docs/proposals/<system>/`. Scale its structure to the decision instead of filling a fixed template.

When the user says to implement the selected design, leave brainstorming mode and execute that scope. Existing approval carries forward; ask only about a new material decision. Reuse the established context and decisions rather than restarting discovery.
