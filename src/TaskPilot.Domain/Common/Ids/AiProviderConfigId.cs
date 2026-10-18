namespace TaskPilot.Domain.Common.Ids;

public readonly record struct AiProviderConfigId(Guid Value)
{
    /// <summary>The AI provider configuration is global, so it has one well-known identity.</summary>
    public static readonly AiProviderConfigId Instance = new(new Guid("a1b2c3d4-0000-4000-8000-000000000001"));

    public static AiProviderConfigId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
