---
name: conduct-review
description: Review the whole repository, propose prioritized refactors and fixes, and coordinate approved implementation through delegated agents. Run only when the user explicitly invokes $conduct-review.
---

# Conduct review

Act as the orchestrator for the full review. Start only after an explicit user invocation. Approval to invoke the skill starts the review. Implementation requires separate approval of the resulting plan.

## 1. Review the repository personally

- Start with applicable `AGENTS.md` files and the working tree. Identify existing user changes, the supported toolchain, project entry points, subsystem boundaries, and existing tests. Preserve user changes.
- Scan the entire codebase before drafting tasks. Inventory first-party source, tests, configuration, and relevant scenes and assets across the tree. Trace startup, data flow, and cross-system contracts. Survey generated and vendored code at its integration boundaries and inspect dependency internals when a finding depends on them. Record any inaccessible areas and failed baseline checks.
- Keep this phase read-only. Run appropriate non-mutating baseline checks when available. Ground findings in file and line references, affected behavior, and evidence. Prioritize correctness, then measurable efficiency improvements and readability work that reduces maintenance risk. Keep findings with uncertain impact separate from proposed fixes.

## 2. Present the plan and wait for approval

- Give each task a stable ID, a priority, the finding and expected benefit, the proposed edit boundaries, dependencies, the assigned model tier, and acceptance checks. Identify tasks that can run in parallel and where integration requires a specific order.
- Ask the human about design or implementation choices that materially change the plan. Present tradeoffs and a recommendation where helpful. Keep the approved scope traceable by task ID.
- Wait for explicit approval of the presented plan or specified tasks before spawning implementation agents or making any edits. Incorporate answers that change scope or design into the plan and confirm the resulting scope. Silence, elapsed time, and answers to design questions alone do not count as approval. If new work falls outside the approved scope, present the change and wait for approval before starting it.

## 3. Delegate approved tasks

- Assign a named subagent to each approved task. Use GPT-6 Luna or an available low-power equivalent for mechanical edits with unambiguous instructions, bounded changes, and clear verification. Use GPT-6.2 Sol or an available higher-power equivalent for design tradeoffs, difficult debugging, or changes across subsystem contracts. Prefer to use lower power and Light mode on models to minimize token usage as much as possible. Check the runtime's available models and use its actual model identifiers. If the requested tier is unavailable, use the closest supported tier and report the substitution. If delegation is unavailable, report the blocker and ask before switching to solo implementation.
- Give each agent its task ID, intent, approved design decisions, prerequisites, allowed write paths, relevant repository rules, and acceptance checks. Ask agents to report conflicts or design discoveries before expanding scope. Require a summary of changes, affected files, checks run and their results, and remaining issues.
- Run independent tasks in parallel only when their write scopes and side effects are disjoint. Include shared settings, generated files, Unity assets and their `.meta` files, and live Editor sessions in that check. Isolate work when practical and integrate deliberately. Serialize overlapping tasks. Start a dependent task only after its prerequisite is verified and integrated, and pass along the resulting state and decisions.

## 4. Verify and report

- Inspect each actual diff against the approved task and repository rules. Check its scoped verification, rerun key checks when needed, and address incorrect or incomplete work within scope before integrating it. Treat the agent's summary as a starting point for verification.
- Review the combined diff and run appropriate project-level checks for cross-task regressions. Report outcomes by task ID, verification results, and anything blocked, deferred, or unverified. Include material deviations and model substitutions.
