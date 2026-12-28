# Pragmatic.TemplateApi.Eval

Opt-in LLM enrichment evaluation harness. All tests are tagged
`[Trait("category", "eval")]` so they stay out of default runs.

## Run manually

```bash
dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
```

- LM Studio unreachable → LLM-dependent tests **skip** (run stays green).
- LM Studio up (host) → tests run against it.
- Inside this container, point at the host:

  ```bash
  Llm__Endpoint=http://host.docker.internal:1234/v1 \
    dotnet test test/Pragmatic.TemplateApi.Eval/Pragmatic.TemplateApi.Eval.csproj
  ```

Config: `appsettings.json` + env overrides (`Llm__Endpoint`, `Llm__Model`, `Eval__Repetitions`, …).
