# Pragmatic.TemplateApi.Eval

Opt-in LLM enrichment evaluation harness. All tests are tagged
`[Trait("category", "eval")]` so they stay out of default runs.

## What runs (M1)

- **Scenario dataset** — `scenarios/*.json`, one file per scenario (10 scenarios:
  empty, single, light, boundary-5, busy-7, heavy-15, multi-language (de),
  long-descriptions, same-day-due, ambiguous-names). Each declares a seed todo
  list and expectations (`busy`, `mustMentionAny`, `mustNotMentionAny`, `language`).
- **`ScenarioContractTests`** — deterministic contract per scenario (busy flag,
  `totalOpen`, sampled count ≤ 5, oldest-first ordering). Runs **without** an LLM.
- **`ScenarioEvalTests`** — each scenario runs `Eval:Repetitions` times (default 3)
  through the real pipeline (`DayOverviewBuilder` + production `LlmClient`), then
  deterministic hard checks gate the run:
  - non-empty, 2–4 sentences (sentence-splitter heuristic)
  - no JSON leakage (`{"`), no prompt keys (`instruction`, `openTaskCount`, `isBusy`)
  - no item GUIDs in the output
  - `mustMentionAny` / `mustNotMentionAny` phrase sets
  - language (basic en/de detector)
  - the deterministic contract above
  A hard check failing on **any** run fails the test (unless `Eval__FailOnHardCheck=false`,
  which downgrades it to a warning).

## Run manually

```bash
dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
```

- LM Studio unreachable → LLM-dependent tests **skip** (run stays green); contract tests still run.
- LM Studio up (host) → tests run against it.
- Inside this container, point at the host:

  ```bash
  Llm__Endpoint=http://host.docker.internal:1234/v1 \
    dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
  ```

Config: `appsettings.json` + env overrides (`Llm__Endpoint`, `Llm__Model`, `Llm__Temperature`,
`Eval__Repetitions`, `Eval__FailOnHardCheck`, …).
`Llm__Temperature=0` gives a reproducible baseline.

## Not implemented yet (M2–M4)

Cake `BuildAndEval` target + `artifacts/eval/` reports (JSON/MD), LLM-as-judge,
`ApiRunner` (TestServer + Testcontainers, `@api-live`), demo script. See `eval-plan.md`.
