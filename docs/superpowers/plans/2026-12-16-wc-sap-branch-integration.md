# WC-SAP Branch Integration Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to execute this plan task-by-task after approval.

**Goal:** Integrate the teammate's WC→SAP relationship, retrieval, deterministic impact composition, and narration work into `compare-ai-runtime` while preserving all work already on that branch.

**Architecture:** Keep `compare-ai-runtime` as the destination because it contains the user's later multi-application and UI work. Create a temporary integration branch/worktree from its current tip, merge through teammate commit `e6bd0052a959b3702b01c2e2a768351e3d57b0ea` (which includes `25cd65c7d2cce5915a87bf4a4b117538cc06e26d`), validate there, then fast-forward `compare-ai-runtime` to the validated merge. Do not merge `dd0ded9512319279843d8d49a07dc1a805ebe5c4`, which changes Windchill federated-search timeout behavior outside the agreed WC→SAP scope. Resolve shared files semantically, retaining both branches' behavior instead of choosing one side wholesale.

**Tech Stack:** Git, C#/.NET 10, TypeScript/Vitest, Python tests.

**Spec:** [WC→SAP depth-2 impact-analysis handoff](../../../OrchestrationPlatform/docs/handoffs/lattice-wc-sap-depth2-impact-analysis-handover%20(1).md)

## Global Constraints

- Preserve all existing `compare-ai-runtime` commits and the current untracked `OrchestrationPlatform/docs/handoffs/` files.
- Preserve the existing Codebeamer, Configit, SAP, and broad-answer paths while integrating WC→SAP behavior.
- Keep deterministic facts, exact values, source references, and citations authoritative; narration may only add a supported interpretation.
- Do not infer direct Material/change relationships or causality from snapshot co-occurrence, dates, or shared investigation membership.
- Retain ambiguity and missing evidence explicitly; missing facts must not erase a resolved relationship.
- Do not include teammate commit `dd0ded9`'s federated-search timeout changes in this WC→SAP integration.
- Do not merge machine/generated artifacts as product changes: `SAP-BOM-Extractor/dev_jco_rfc.trc`, `configit_extractor/__pycache__/config.cpython-313.pyc`, or `node_modules/.package-lock.json`. Review the root `package-lock.json` name-only change separately; no root `package.json` was changed with it.
- Never copy, print, or commit Azure credentials. Live narration remains independently blocked by the known HTTP 401 until credentials/configuration are corrected.

## Review Focus

- Multi-application retrieval and summary composition must retain Codebeamer, Configit, SAP, and Windchill facts where requested; cover with current multi-application answer and retrieval tests.
- WC→SAP selection must honor accepted-evidence precedence and preserve ambiguity rather than selecting by cross-application ID equality; cover with resolver precedence and ambiguity tests.
- Missing SAP facts must not erase an already-resolved Material; cover with relationship-context and partial-fact tests.
- Narration failure must retain deterministic WC→SAP evidence, sources, and citations; cover with provider-failure/fallback tests.
- Existing pair routes must not regress during shared planner, context, prompt, or frontend-routing conflict resolution; run their focused regression filters after integration.

---

## Inspection Findings

- Destination branch: `compare-ai-runtime` at `5351758b5220f5ba7d2bb93f36a70132c682a678`, matching `origin/compare-ai-runtime`.
- Teammate branch: `lattice-wc-sap-development` at `dd0ded9512319279843d8d49a07dc1a805ebe5c4`, matching the remote tip at inspection.
- Common ancestor: `9f3405b61b531e2d25a8589b1af99dca3a25829e`.
- The destination has 14 unique commits; the teammate branch has 3. The selected WC→SAP cutoff has two teammate commits and 140 changed paths since the common ancestor.
- A simulated merge through the selected cutoff predicts 27 content conflicts: 26 source/test/documentation paths and the RFC trace artifact. High-risk conflicts include `ImpactAnswerService.cs`, `factual-evidence-service.ts`, question planning/interpreting, context compilation, relationship/catalog contracts, and their tests.
- The target branch includes unrelated tooling/dependency artifacts. The separate final commit changes federated-search timeout behavior and is intentionally excluded.
- The isolated inspection worktree is `C:\wcsap`, clean and checked out at the teammate branch tip. The original checkout remains on `compare-ai-runtime`; its only worktree change is the untracked handoff folder.
- No reliable test baseline has been established in the isolated worktree: Vitest is missing there, and the .NET `--no-restore` command emitted no test results while the expected assets file was absent. Restore dependencies in the isolated integration workspace before relying on test outcomes.

## Files and Components to Reconcile

- Runtime contracts and scope: `Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`, `Evidence/EngineeringFactEvidence.cs`, `Requests/QuestionInterpretation.cs`, `QuestionWorkloadPlan.cs`, and `FactEvidencePlan.cs`.
- Runtime planner/context/narration: `ImpactAnswerService.cs`, `ContextCompiler.cs`, `WindchillSapRelationshipContextBuilder.cs`, `ApplicationAnswerPackBuilder.cs`, `QuestionInterpreter.cs`, `QuestionWorkloadPlanner.cs`, `FactFieldNeedResolver.cs`, `ConversationTurnInterpreter.cs`, `ScopePlanner.cs`, `WindchillSapRelationshipCatalogProvider.cs`, and `PromptAssembler.cs`.
- Frontend evidence and routing: `factual-evidence-service.ts`, `structured-fact-projection.ts`, `windchill-sap-material-resolver.ts`, the WC→SAP relationship catalog JSON/TypeScript, `impact-evidence-service.ts`, and `engineering-impact-runtime-routing.ts`.
- Tests: retain and combine both sides' assertions in the corresponding runtime, contract, resolver, routing, and evidence tests.
- Documentation/configuration: reconcile the WC→SAP relationship guide and relevant setup docs; retain useful `.gitignore` coverage for the Windchill extractor virtual environment. Exclude the root package-lock name-only change unless a corresponding manifest change is identified.

## Merge Tasks

### Task 1: Prepare a recoverable integration baseline

**Files:** No source files.

- [ ] Confirm `compare-ai-runtime` is still at `5351758b5220f5ba7d2bb93f36a70132c682a678` and the untracked handoff folder is untouched.
- [ ] Create a local backup ref for the destination commit before merging.
- [ ] Confirm the selected source commit is `e6bd0052a959b3702b01c2e2a768351e3d57b0ea`, not teammate branch tip `dd0ded9512319279843d8d49a07dc1a805ebe5c4`.
- [ ] Create an external isolated integration worktree and branch at the destination commit; keep the original `Platform` checkout and `C:\wcsap` pristine.

### Task 2: Merge the WC→SAP implementation commits

**Files:** All source/test/documentation paths changed by teammate commits `25cd65c` and `e6bd005`; no machine-generated artifacts.

- [ ] Start a non-fast-forward merge of `e6bd0052a959b3702b01c2e2a768351e3d57b0ea` into the isolated integration branch.
- [ ] Resolve the 26 substantive content conflicts by combining behaviors and tests. Do not accept `ours` or `theirs` for a shared file wholesale.
- [ ] Preserve the additive all-application evidence and SAP summary logic already on `compare-ai-runtime`, while integrating WC→SAP resolver, depth-2 evidence, and narration behavior from the selected source commits.
- [ ] Keep `dd0ded9`'s timeout change out of the result.
- [ ] Resolve the RFC trace and generated-file conflicts without importing those artifacts as application changes.
- [ ] After validation, fast-forward `compare-ai-runtime` to the integration branch; keep the backup ref until the result is accepted.

### Task 3: Validate merged runtime and existing pipelines

**Files:** No additional implementation unless a merge-resolution defect is exposed.

- [ ] Restore .NET dependencies in the integration checkout, then build `Orchestration.API`.
- [ ] Run focused runtime tests for `ImpactAnswerServiceTests`, `QuestionInterpreterTests`, `QuestionPlanningTests`, `ContextCompilerTests`, `WindchillSapRelationshipContextBuilderTests`, and `WindchillSapRelationshipCatalogTests`.
- [ ] Run focused API tests for `ImpactAnswer` and PLM Brain relationship/fact adapters.
- [ ] Restore frontend dependencies from the existing lockfile, then run resolver, structured-fact-projection, runtime-routing, and impact-evidence tests.
- [ ] Run existing Codebeamer and Configit pair-pipeline regressions to verify that shared planner/context changes did not alter those routes.
- [ ] Run Python tests for changed Windchill-extractor behavior only if review confirms those changes are part of the selected WC→SAP implementation.
- [ ] Review the final diff against both parents; confirm the destination's 14 commits remain ancestors, the two selected teammate commits are included, and `dd0ded9` is not included.
- [ ] Report any remaining pre-existing test failures explicitly; do not claim live narration works until a provider request succeeds.

### Task 4: Live verification after credentials are repaired

**Files:** No source files unless the live trace identifies a code defect.

- [ ] Verify the API process loaded the newly built assembly and record PID/start time without recording credentials.
- [ ] Replay a narrow relationship/fact question and a broad WC→SAP impact question against the accepted investigation snapshot.
- [ ] Confirm resolution method/target, deterministic facts and citations, narration model response or safe partial fallback, and no unsupported causal claim.
- [ ] Measure the full UI response separately from provider latency. A live Azure 401 is a configuration blocker, not evidence that retrieval or composition failed.

## Merge Acceptance

- `compare-ai-runtime` remains the integration destination and retains every commit that was on it before the merge; the original checkout is untouched until validation completes.
- The result contains WC→SAP commits `25cd65c` and `e6bd005` but excludes `dd0ded9`.
- Existing multi-application and Codebeamer/Configit pair regressions pass alongside the focused WC→SAP tests.
- Deterministic facts, provenance, citations, ambiguity, and partial-answer behavior remain intact when narration succeeds or fails.
- No credentials, trace dumps, Python bytecode, or `node_modules` internals are newly integrated as source changes.
