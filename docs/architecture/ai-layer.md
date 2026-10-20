# AI layer

## Component flow

```mermaid
flowchart LR
    Stage[Agent stage] --> PromptBuilder[Prompt builder]
    PromptBuilder --> Client[ILlmClient]
    Client --> Adapter[Infrastructure adapter]
    Adapter --> Provider[Configured provider]
```

The Domain owns `ILlmClient`, `ILlmClientFactory`, request/schema/completion contracts, stage output records, secret protection and bounded repository-context ports. Infrastructure translates these types to provider SDKs; no provider SDK types cross into Domain.

## Structured call and invalid JSON

```mermaid
sequenceDiagram
    participant S as Stage
    participant C as ILlmClient
    participant A as Adapter
    participant P as Provider
    S->>C: CompleteAsync(request)
    C->>A: structured request
    A->>P: prompt + JSON schema
    P-->>A: malformed JSON
    A-->>C: validation error
    C->>A: retry 1 (error appended)
    A->>P: corrected prompt + schema
    P-->>A: malformed JSON
    C->>A: retry 2 (error appended)
    A->>P: corrected prompt + schema
    P-->>A: malformed JSON
    C-->>S: invalid output; stage records Blocked (D3a)
```

DECISION: the retry loop is not inside `ILlmClient` or an adapter. `CompleteAsync` makes one attempt and returns `LlmErrors.InvalidOutput`; a Domain-level stage helper (built in task 2.7) retries with the error appended and maps the final failure to `StageOutcome.Blocked`. The diagram draws the client as one box for readability. The Blocked stage records the last raw output as its stage output.

The initial call plus at most two retries are allowed. Each retry appends the prior validation error. If parsing still fails, the stage outcome is `StageOutcome.Blocked`; the existing run aggregate maps that outcome to typed `EscalationKind.Blocked`.

## Output contracts

| Output contract | Consumer |
|---|---|
| `AnalystOutput` | Analyst refinement evaluation |
| `PlannerOutput` | `PipelineStage.Planner` |
| `ArchitectOutput` | `PipelineStage.Architect` |
| `ImplementerOutput` | `PipelineStage.Implementer` |
| `ReviewerOutput` | `PipelineStage.Reviewer` |
| `TesterOutput` | `PipelineStage.Tester` |

## Infrastructure adapter plan

Not built in this workstream. Implement `ILlmClient` over Microsoft.Extensions.AI `IChatClient`; implement Ollama using OllamaSharp and the MEAI integration. A commercial provider should use its Microsoft.Extensions.AI adapter. `ILlmClientFactory.Create(AiProviderConfig)` selects by `ProviderKind`; the adapter translates `LlmOutputSchema` to provider structured-output settings and maps usage/model metadata back to `LlmCompletion<T>`. `ISecretProtector` and `IRepositoryContextProvider` receive infrastructure implementations in later work.

**Open vendor question (Proposed):** which commercial provider should `ProviderKind.Commercial` represent? The Domain contract remains provider-neutral until this is confirmed.
