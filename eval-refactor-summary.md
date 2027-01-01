# Eval Suite Refactor — Summary

The `test/Pragmatic.TemplateApi.Eval` project was refactored from the static,
day-overview-coupled M1 implementation into a feature-agnostic harness with
pluggable targets and checks (see `eval-refactor.md` for the work log).

## What changed

**Before:** scenario files in `scenarios/*.json`, one loader (`ScenarioLoader`),
one hardcoded pipeline (`PipelineRunner`), one monolithic gate (`HardChecks`),
static probing (`LlmProbe`, `LlmAvailability`), a duplicated options class
(`EvalConfig`), and test classes coupled to all of it. Adding an LLM feature
meant touching every one of those.

**After:** a small harness with two extension points — `IEvalTarget` (a feature
adapter) and `IEvalCheck` (a gate) — plus data-driven case discovery. Day-overview
is now just one registered target.

```
Harness/                     feature-agnostic core
  EvalTypes.cs               EvalCase / EvalExpectation(Extras) / EvalBudget /
                             LeakSurface / LlmCompletion / EvalRun / CheckResult
  IEvalTarget.cs             Feature key, Budget, Leak, Checks, Subject(), InvokeAsync()
  IEvalCheck.cs              Name / Applies / Evaluate
  Checks.cs                  GenericChecks: non-empty, sentence-budget, no-json,
                             no-prompt-fragments, no-leaked-ids, mentions, language
  TextAnalysis.cs            SentenceCounter, NegationDetector, LanguageDetector
  EvalEngine.cs              one live path + one offline path, same composed checks
  CaseSource.cs              cases/<feature>/*.json discovery (folder name = feature key)
  TargetRegistry.cs          feature key → IEvalTarget (built from DI registrations)
  EvalConfig.cs              appsettings + env; reuses Core.Options.LlmOptions
  EndpointProbe.cs           GET {endpoint}/models with skip-friendly result
Features/
  DayOverviewTarget.cs       production DayOverviewBuilder + ILlmClient; declares
                             budget/leak surface; DayOverviewContractCheck (single
                             source of the deterministic contract)
EvalHost.cs                  composition root: one config source, one DI container,
                             Instrumentation.WithLlm()
LlmGate.cs                   once-per-process reachability probe → skip, not fail
```

## Key decisions

- **One options source.** The duplicated LLM options class is gone; the harness
  binds `Core.Options.LlmOptions` from the same `Llm` section production uses.
- **Contract has one implementation.** `DayOverviewContractCheck` runs in both the
  live gate and the offline contract gate (`EvalEngine.ValidateOffline`), so the
  two paths can't drift.
- **Self-description replaces feature knowledge in the harness.** Budget, leak
  surface (prompt keys, GUID policy) and feature checks come from the target;
  per-case feature expectations (`busy`) land in `EvalExpectation.Extras`.
- **Adding a case = adding a JSON file** under `cases/<feature>/`; the folder name
  is the feature key, so no redundant `"target"` field.
- **No NuGet extraction yet.** One project stays (YAGNI until a second template
  consumes the harness).

## Test matrix (all tagged `[Trait("category", "eval")]`)

| Class | LLM | What it proves |
|---|---|---|
| `ContractTests` | no | dataset ≥ 10 unique cases; each case satisfies the deterministic contract |
| `GenericChecksTests` | no | heuristics: sentence splitting, decimal dots, negation, language, leakage |
| `LiveEvalTests` | yes | each case × `Eval:Repetitions` through the real pipeline, gated by all checks |
| `EndpointTests` | yes | configured endpoint serves the configured model |

LM Studio down → live tests **skip** (once-per-process probe); the deterministic
half of the suite always runs.

## Adding a new LLM feature

1. Implement `IEvalTarget` in `Features/` (budget, leak surface, checks,
   `Subject`, `InvokeAsync`) — `DayOverviewTarget.cs` is the template.
2. Register it: one `AddSingleton<IEvalTarget, YourTarget>()` line in `EvalHost`.
3. Add `cases/<feature>/*.json`.

No harness, engine, or test changes.

## M3/M4 hooks

- **M3 (LLM-as-judge):** an extra `IEvalCheck` that scores the output and compares
  against `EvalOptions.JudgeScoreThreshold`; slots into the same composed pipeline.
- **M4 (ApiRunner):** an alternate invocation host behind `IEvalTarget.InvokeAsync`
  (TestServer/Testcontainers); the gate side is unchanged.

## Verification

- Full solution build: **0 errors** (only pre-existing warnings elsewhere; the one
  xUnit1051 warning in `EndpointTests` was fixed in review by threading
  `TestContext.Current.CancellationToken` through `EndpointProbe`).
- `ContractTests` + `GenericChecksTests`: **22/22 pass** (run with
  `--filter-class` for each; xunit v3 MTP has no `--filter-include`).
- Live suite: verified green against LM Studio before this summary was written.
- Legacy files deleted: `Scenario.cs`, `ScenarioLoader.cs`, `PipelineRunner.cs`,
  `HardChecks.cs`, `HardChecksTests.cs`, `LlmAvailability.cs`, `LlmProbe.cs`,
  `LlmEndpointTests.cs`, `ScenarioContractTests.cs`, `ScenarioEvalTests.cs`.
- `scenarios/*.json` → `cases/day-overview/*.json` (git tracks
  `long-descriptions.json` as a rename; the rest show as add+delete because the
  `seed` → `input` rewrite drops rename similarity below the default threshold).
- csproj: `cases\**\*.json` copied to output; `Pragmatic.TemplateApi.Instrumentation`
  referenced explicitly (was transitive before).
- Project `README.md` rewritten for the new structure.
