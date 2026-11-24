namespace TaskPilot.Domain.Agents.Llm;

/// <summary>The one-property contract of the TestAiProvider probe (<c>{ "ok": true }</c>, task 3.5a O8). Not an agent output; it lives in the same catalogue so no caller hand-writes a schema.</summary>
public sealed record ConnectionProbeOutput(bool Ok);
