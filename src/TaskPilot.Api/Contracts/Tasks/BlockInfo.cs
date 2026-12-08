namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Why the task is blocked.</summary>
public sealed record BlockInfo(string Text, DateTimeOffset At, bool SetByAgent);
