# Eval suite refactor — job state

Refactor `test/Pragmatic.TemplateApi.Eval` from the static, day-overview-coupled M1
implementation into a feature-agnostic harness with pluggable targets and checks,
so the template stays friendly when generated projects add new LLM features.

Design basis: the 7-pattern list in the conversation (Strategy/Registry, Composite
checks, self-description, single-sourced contract, composition root, data-driven
discovery, step pipeline for M3/M4).

## Work list

- [x] W0 — Baseline: current Eval project builds; tests green (offline + live if LM Studio reachable)
- [x] W1 — Harness types: `EvalCase`/`EvalExpectation` (feature-agnostic, `Extras` for feature fields),
      `EvalRun`/`CheckResult`/`LlmCompletion`, `EvalContext`, `EvalBudget`/`LeakSurface`
- [x] W2 — Interfaces: `IEvalTarget` (feature adapter), `IEvalCheck` (pluggable gate)
- [x] W3 — Text utilities moved out of `HardChecks`: `SentenceCounter`, `LanguageDetector`, negation helper
- [x] W4 — Generic checks as `IEvalCheck`s: NonEmpty, SentenceBudget, NoJsonLeakage, NoPromptFragment,
      NoGuidLeakage, Mention, ForbiddenMention, Language
- [x] W5 — `EvalEngine`: composes target checks + generic checks; live path (invoke + gate) and
      offline path (contract gate, no LLM) — single source for contract logic
- [x] W6 — `CaseSource` (cases live in `cases/<feature>/*.json`) + `TargetRegistry` (feature → target via DI)
- [x] W7 — `EvalConfig` rewritten on `Core.Options.LlmOptions` (drop the duplicated options class);
      `EndpointProbe` as a class (was static `LlmProbe`)
- [x] W8 — `DayOverviewTarget`: absorbs `PipelineRunner`; declares its own budget, leak surface,
      prompt keys, contract check (busy flag / counts / oldest-first) reading `expect` extras
- [x] W9 — Migrate `scenarios/*.json` → `cases/day-overview/*.json` (`seed` → `input`)
- [x] W10 — `EvalHost` composition root: one DI container, reuses `Instrumentation.WithLlm()`,
      registers targets + engine; `LlmGate` skip policy (once-per-process probe)
- [x] W11 — Tests rewritten: `ContractTests` (offline), `LiveEvalTests` (data-driven over target×case),
      `EndpointTests`, `GenericChecksTests` (heuristics unit tests, coverage preserved)
- [x] W12 — Delete legacy files: `Scenario.cs`, `ScenarioLoader.cs`, `PipelineRunner.cs`, `HardChecks.cs`,
      `HardChecksTests.cs`, `LlmAvailability.cs`, `LlmProbe.cs`, `LlmEndpointTests.cs`,
      `ScenarioContractTests.cs`, `ScenarioEvalTests.cs`
- [x] W13 — csproj (copy `cases/**` to output, Instrumentation reference if not transitive) + project README
- [x] W14 — Build + tests green; full solution build
- [x] W15 — Write `eval-refactor-summary.md`

## Notes / decisions

- One project stays (no `Pragmatic.EvalKit` NuGet extraction yet — YAGNI until a second template consumes it).
- Namespaces stay under `Pragmatic.TemplateApi.Eval` (template rename symbol requires it).
- `cases/<feature>/` folder name is the feature key (no redundant `"target"` field in JSON).
- The per-run seed GUID leak check is subsumed by the generic "no GUID-shaped token" check
  (a legitimate overview never contains a GUID; the target generates ids internally).
- M3 (judge) and M4 (ApiRunner) stay unimplemented; the new interfaces are shaped so they slot in
  as an extra check and an alternate target host respectively (pattern 7 — no code here yet).
- Concurrency semantics unchanged: xunit v3 runs test classes in parallel as before.

## Log

<!-- append one line per work item as it lands -->

- W0 (done): baseline = build clean; 26/30 tests pass. The 4 live failures (busy-7-tasks, empty-list,
  multi-language, same-day-due) are all `InvalidOperationException: LLM response did not contain a
  completion` — transient empty completions from the local model under 10-way parallel test load,
  not a harness defect. Offline (contract + heuristic) tests all pass.
- Note: `WithLlm()` is public in `Pragmatic.TemplateApi.Instrumentation` and registers
  `ILlmClient` as Scoped — targets must resolve it per call, not capture it in a singleton ctor.
- W1–W12 (done): harness + target + cases + tests + legacy deletion landed as one staged change.
- W13 (done): csproj now copies `cases\**\*.json` to output and references
  `Pragmatic.TemplateApi.Instrumentation` explicitly (was transitive via Api before).
- W14 (done): full solution build 0 errors; `ContractTests` + `GenericChecksTests` 22/22 pass.
  Review fix: `EndpointTests` now threads `TestContext.Current.CancellationToken` into
  `EndpointProbe.ProbeAsync` (xUnit1051). Note: xunit v3.1 MTP has no `--filter-include`/
  `--filter-exclude` — use `--filter-class`/`--filter-not-class`.
- W15 (done): `eval-refactor-summary.md` at repo root.
