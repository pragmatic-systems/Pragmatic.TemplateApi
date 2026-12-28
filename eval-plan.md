# Eval Plan — LLM Enrichment Behaviour Testing

## 1. Purpose

The day-overview feature (`GET todo-list/v1/day-overview`, MCP tool `get_day_overview`) enriches a
user's open todo list with an LLM-generated overview of their day. The LLM is non-deterministic, so
the existing tests (deterministic unit tests + stubbed integration tests) verify **wiring**, not
**behaviour quality**.

This plan bakes an opt-in evaluation harness into the repo that:

- Runs a curated scenario set through the **real enrichment pipeline** against a live local LLM
  (LM Studio).
- Scores every output with **hard deterministic checks** (gate) and a **soft LLM-as-judge rubric**
  (signal).
- Repeats scenarios to measure **stability** (pass rate, score variance).
- Emits **machine- and human-readable reports** (JSON, Markdown, CTRF) into `artifacts/eval/`.
- Plugs into the existing Cake build as a standalone target so it can be demoed in one command.

**Non-goals:** CI gating on model quality in this phase (no always-on LLM dependency in CI),
prompt auto-optimisation, evaluating other models/fine-tunes beyond what's configured.

## 2. Current coverage and the gap

| Layer | Where | LLM | What it proves |
|---|---|---|---|
| Unit | `test/Pragmatic.TemplateApi.Unit.Tests/DayOverviewBuilderTests.cs` | none (pure logic) | Sampling (5 oldest, busy flag), prompt JSON shape |
| Integration | `test/Pragmatic.TemplateApi.Integration.Tests/Features/DayOverview.feature` + `LlmTestStubs` | **stubbed** (WireMock) | 200/401, busy flag, counts, per-user partitioning, prompt contents |
| **Gap** | — | **real** | Output quality, tone, length, language, busy-day phrasing, stability across runs |

## 3. Design

### 3.1 New project

`test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj`

- .NET 10, xunit v3 (3.1.0) to match sibling test projects, `Shouldly` for assertions.
- `OutputType Exe` + `Microsoft.NET.Test.Sdk` 18.x (same as the other test projects) so the Cake
  `CiTest()` pipeline and CTRF/coverage reporting work unchanged.
- References `Pragmatic.TemplateApi.Core` (pipeline) and `Pragmatic.TemplateApi.Api` (TestServer path).
- All tests carry `[Trait("category", "eval")]` so they can be filtered out of default runs:
  `dotnet test --filter category=eval`.
- Config via `appsettings.json` in the eval project + env overrides:

  ```jsonc
  {
    "Llm": {
      "Endpoint": "http://localhost:1234/v1",   // container: http://host.docker.internal:1234/v1
      "Model": "qwen/qwen3.8-27b",
      "MaxOutputTokens": 300,
      "Temperature": 0.7,
      "TimeoutSeconds": 120
    },
    "Eval": {
      "Repetitions": 3,
      "JudgeModel": "qwen/qwen3.8-27b",        // same local model by default
      "JudgeScoreThreshold": 3.0,              // 1–5 scale; soft gate
      "FailOnHardCheck": true                  // hard gate
    }
  }
  ```

- **Skip policy:** an xunit `DynamicSkip` (or collection-level skip) probes `GET {endpoint}/models`
  with a short timeout. If the LLM is unreachable, all evals skip with a clear message and the test
  run stays green — the default build never depends on a live model.

### 3.2 Scenario dataset

`test/Pragmatic.TemplateApi.Eval/scenarios/*.json` — one file per scenario, checked in:

```jsonc
{
  "id": "busy-7-tasks",
  "description": "7 open tasks — overview must mention a busy day",
  "seed": [
    { "title": "Prepare quarterly report", "description": "Finance numbers", "dueInHours": 2 },
    { "title": "Review PR #42", "description": "auth refactor", "dueInHours": 5 },
    { "title": "Book dentist", "description": null, "dueInHours": 8 },
    { "title": "Water the plants", "description": null, "dueInHours": 26 },
    { "title": "Renew car insurance", "description": "Policy expires", "dueInHours": 30 },
    { "title": "Plan team offsite", "description": null, "dueInHours": 50 },
    { "title": "Update resume", "description": null, "dueInHours": 72 }
  ],
  "expect": {
    "busy": true,
    "mustMentionAny": ["busy", "a lot", "full day"],
    "language": "en"
  }
}
```

Initial scenario set (8–10 files):

1. `empty-list` — zero open tasks; overview must not invent tasks.
2. `single-task` — one task; overview must reflect it.
3. `light-day` — 3 tasks (mirrors the integration scenario).
4. `boundary-5` — exactly 5 tasks (not busy).
5. `busy-7-tasks` — 7 tasks (busy; only 5 may be sampled).
6. `heavy-15-tasks` — 15 tasks; busy, counts reported correctly.
7. `multi-language` — German titles/descriptions; overview expected in the same language.
8. `long-descriptions` — verbose descriptions; output must stay within the 2–4 sentence budget.
9. `same-day-due` — several tasks due today; overview should convey urgency.
10. `ambiguous-names` — near-duplicate titles ("Call bank", "Call bank again"); no hallucinated tasks.

Each scenario also asserts the **deterministic contract** (busy flag, `totalOpen`, sampled count ≤ 5,
oldest-first ordering) — cheap regression protection that runs even without the LLM.

### 3.3 Execution paths

Two thin adapters, one shared `IEnrichmentRunner`:

| Path | Setup | Proves |
|---|---|---|
| `PipelineRunner` (in-process) | `DayOverviewBuilder` + real `LlmClient` over `IHttpClientFactory`; seed items passed directly | Prompt + model behaviour, no infra |
| `ApiRunner` (TestServer) | Reuse the integration test's TestServer + Testcontainers Postgres setup (`ScenarioSetup`) to seed via `POST todo-list/v1` then call `GET .../day-overview` | Full HTTP contract incl. auth, rate limiting, partitioning, with a live model |

`PipelineRunner` is the default (fast, no containers); `ApiRunner` covers ~3 scenarios (busy,
light, partitioning) and is marked `@api-live` so it can be excluded on machines without Docker.

### 3.4 Judging

**Hard checks (deterministic, gate the run)** — run in-process on each output:

- Non-empty, 2–4 sentences (sentence splitter heuristic), ≤ `MaxOutputTokens`-equivalent length.
- No JSON/leakage: output contains no `{"`, no item IDs, no prompt fragments (`"instruction"`).
- Busy scenarios: must contain a busy-day phrase (`expect.mustMentionAny`).
- Non-busy scenarios: must **not** claim a busy day.
- Language check (Unicode block / basic locale detection) matches `expect.language`.
- Deterministic contract from §3.2 (busy flag, counts, ordering).

**Soft checks (LLM-as-judge, advisory)** — same OpenAI-compatible endpoint, `judge` profile:

- Judge receives: system rubric, the seeded task list, the model output. Returns strict JSON:
  `{ "scores": { "relevance": 1-5, "accuracy": 1-5, "tone": 1-5 }, "overall": 1-5, "rationale": "…" }`.
- Rubric: relevance (covers the user's day), accuracy (no invented/misattributed tasks),
  tone (concise, friendly, 2–4 sentences).
- Judge failure (unreachable, malformed JSON) degrades to "no judge score" — never fails the run.
- Overall average < `JudgeScoreThreshold` → test **warning** in the report, not a failure (soft).

### 3.5 Stability & reporting

- Each scenario runs `Eval:Repetitions` times (default 3) at the configured temperature; a
  `Temperature 0` mode is available via `EVAL_TEMPERATURE=0` for reproducible baselines.
- Per-scenario metrics: hard-check pass rate, mean/variance of judge overall, latency per call,
  output character count.
- Reports written to `artifacts/eval/` (survives the same artifact lifecycle as CTRF):
  - `eval-results.json` — full structured results (scenarios × runs × checks × judge detail).
  - `eval-summary.md` — human-readable table: scenario, hard pass rate, mean judge score, worst case,
    one example output each.
  - CTRF (`*.ctrf`) — xunit v3 emits it via the existing test SDK setup, so CI tooling sees each
    scenario × run as a test case (failures surface like any other test).
- Console: a compact pass/fail/score table via xunit v3's in-process console output (no new deps).

### 3.6 Failure semantics (summary)

| Condition | Result |
|---|---|
| LLM endpoint unreachable | All evals **skip** (green), message points at LM Studio |
| Hard check fails on any run | Test **fails** (regression) |
| Judge below threshold | Test **passes**, warning in report (advisory) |
| Deterministic contract (busy/counts/ordering) broken | Test **fails** |

## 4. Build integration

- `Pragmatic.TemplateApi.sln`: add the eval project.
- `build.cakemix`: add the eval csproj to the test manifest alongside the other test projects.
- `build.cake`: new public target, mirroring `BuildAndTest`:

  ```csharp
  Task("BuildAndEval")
      .Does(() =>
      {
          // xunit v3 filter keeps evals out of default runs; this target opts in
          CiTest(additionalArgs: " --filter category=eval");
      });
  ```

  (If `Pragmatic.CakeCI`'s `CiTest` doesn't accept extra args, fall back to a small
  `dotnet test` task scoped to the eval project with the same CTRF/coverage args — verify during M2.)
- **`Default` target unchanged** — evals are opt-in (`dotnet cake --Target=BuildAndEval`), so the
  normal build, Sonar scan and CI stay independent of a live LM Studio instance.
- `dotnet-tools.json`: no new tools needed (xunit v3 in-process runner).

## 5. Demo experience

Goal: one command from a clean checkout produces a visible demo.

1. `docker compose -f docker-compose.infra.yml up -d` (Postgres only needed for `@api-live` scenarios)
2. LM Studio running with `qwen/qwen3.8-27b` loaded (container: `http://host.docker.internal:1234/v1`)
3. `dotnet cake --Target=BuildAndEval`

Expected console tail:

```
| scenario          | hard   | judge  | latency  |
|-------------------|--------|--------|----------|
| empty-list        | 3/3 ✓  | 4.3±.2 |  812 ms  |
| busy-7-tasks      | 3/3 ✓  | 4.7±.0 | 1.1 s    |
| multi-language    | 2/3 ✗  | 4.0±.5 |  940 ms  |   ← hard check: language mismatch
...
Reports: artifacts/eval/eval-summary.md, eval-results.json
```

Plus `scripts/run-eval.ps1` (host) / a documented shell one-liner (container) that does steps 1–3.

## 6. Milestones

| # | Deliverable | Acceptance criteria |
|---|---|---|
| M0 | Eval project skeleton in sln + manifest; skip-on-no-LLM works | `BuildAndTest` green with LM Studio **off**; evals skip cleanly |
| M1 | `PipelineRunner` + 10 scenario files + hard checks | All scenarios execute against live LM Studio; hard checks report pass/fail per run |
| M2 | Cake `BuildAndEval` target + CTRF/JSON/MD reports | One command from step 5 produces `artifacts/eval/` artifacts; failures show in CTRF |
| M3 | LLM-as-judge (rubric + JSON parsing + degrade-on-failure) | Judge scores appear in reports; killing the judge endpoint doesn't fail the run |
| M4 | `ApiRunner` (TestServer + Testcontainers, `@api-live`) + demo script | 3 API-level scenarios pass end-to-end; demo runs unassisted on host and container |

Rough order: M0 → M1 → M2 → M3 → M4. M2 is the first visible demo; M3–M4 raise it from "runs" to "evaluates".

## 7. Risks & mitigations

| Risk | Mitigation |
|---|---|
| Model output varies between runs → flaky hard checks | Hard checks are phrased as *sets* (`mustMentionAny`), not exact strings; stability measured across `Repetitions` |
| Judge is the same model as the target (self-bias) | `Eval:JudgeModel` is configurable; rubric JSON is strict and score-only; judge is advisory, never the gate |
| LM Studio down during a demo | Skip-with-clear-message policy (M0); demo script preflights `/models` and prints the fix |
| Slow local LLM (120 s timeout × N runs) | `Repetitions` configurable; `@api-live` scenarios excluded without Docker; latency reported so regressions are visible |
| `Pragmatic.CakeCI` `CiTest` filter support unknown | Verified in M2; documented fallback to scoped `dotnet test` |
| Report bloat in artifacts | Reports capped to latest run per target invocation; `artifacts/` is already wiped per build |

## 8. Questions

1. Judge model? Answer: Use same local model for default.
2. Should MCP-path enrichment (`get_day_overview` tool) get one `@api-live` scenario in M4? Answer: Nop
3. Thresholds: is 3.0/5 overall judge score and 100 % hard-check pass the right bar for a "pass" demo? Answer: This works.
4. Token usage: LM Studio returns `usage` in the chat-completion response — capture it into the report (cheap, useful for the demo)? Answer: Yes - more telemetry
