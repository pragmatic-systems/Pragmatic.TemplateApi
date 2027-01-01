# Pragmatic.TemplateApi.Eval

Opt-in LLM enrichment evaluation harness. Feature-agnostic: a feature plugs in by
implementing `IEvalTarget` (budget, leak surface, contract checks), registering it
in `EvalHost`, and dropping case files into `cases/<feature>/`. All tests are tagged
`[Trait("category", "eval")]` so they stay out of default runs.

## Structure

- `Harness/` — the feature-agnostic core:
  - `EvalTypes` — `EvalCase`, `EvalExpectation` (feature fields land in `Extras`),
    `EvalBudget`, `LeakSurface`, `EvalRun`, `CheckResult`, `EvalContext`
  - `IEvalTarget` / `IEvalCheck` — the two extension points
  - `GenericChecks` — shared gates: non-empty, sentence budget, no JSON leakage,
    no prompt fragments, no leaked GUIDs, required/forbidden mentions, language
  - `TextAnalysis` — `SentenceCounter`, `NegationDetector`, `LanguageDetector`
  - `EvalEngine` — composes target checks + generic checks; one live path
    (invoke + gate) and one offline path (contract gate, no LLM), both running
    the same feature checks
  - `CaseSource` — discovers `cases/<feature>/*.json` (folder name = feature key)
  - `TargetRegistry` — feature key → registered target (from DI)
  - `EndpointProbe`, `EvalConfig` (reuses `Core.Options.LlmOptions`)
- `Features/DayOverviewTarget` — the day-overview target: production
  `DayOverviewBuilder` selection/prompt + production `ILlmClient`; declares its
  budget, leak surface and the deterministic `DayOverviewContractCheck`
  (busy flag, open count, sampled count ≤ 5, oldest-first). This file is the
  template for plugging in a new LLM feature.
- `EvalHost` — composition root: one config source (`appsettings.json` + env
  overrides), one DI container, `Instrumentation.WithLlm()` for the LLM wiring.

## What runs (M1)

- **Case dataset** — `cases/day-overview/*.json` (10 cases: empty, single, light,
  boundary-5, busy-7, heavy-15, multi-language (de), long-descriptions,
  same-day-due, ambiguous-names). Each declares seed todo items (`input`) and
  expectations (`busy`, `mustMentionAny`, `mustNotMentionAny`, `language`).
- **`ContractTests`** — deterministic contract per case via
  `DayOverviewContractCheck`. Runs **without** an LLM.
- **`LiveEvalTests`** — each case runs `Eval:Repetitions` times (default 3)
  through the real pipeline; the generic checks plus the target's contract check
  gate every run. A check failing on **any** run fails the test (unless
  `Eval__FailOnHardCheck=false`, which downgrades it to a warning).
- **`EndpointTests`** — the configured endpoint serves the configured model.
- **`GenericChecksTests`** — heuristics (sentence splitting, negation,
  language, leakage) exercised directly, no LLM.

## Not implemented yet (M2–M4)

M3 LLM-as-judge and M4 `ApiRunner` are shaped to slot in as an extra `IEvalCheck`
and an alternate target host respectively — no code yet. Cake `BuildAndEval`
target + `artifacts/eval/` reports (JSON/MD) and the demo script are also
deferred. See `eval-plan.md`.

## Run manually

```bash
dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
```

- LM Studio unreachable → LLM-dependent tests **skip** (run stays green);
  contract, heuristic and dataset tests still run.
- LM Studio up (host) → live tests run against it.
- Inside this container, point at the host:

  ```bash
  Llm__Endpoint=http://host.docker.internal:1234/v1 \
    dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
  ```

Config: `appsettings.json` + env overrides (`Llm__Endpoint`, `Llm__Model`,
`Llm__Temperature`, `Eval__Repetitions`, `Eval__FailOnHardCheck`, …).
`Llm__Temperature=0` gives a reproducible baseline.
