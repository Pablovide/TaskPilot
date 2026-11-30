using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>The EF mapping of <c>AiProviderConfig.Endpoint</c> keeps the text as typed (R1-14). No database: the model is enough.</summary>
public sealed class AiProviderEndpointMappingTests
{
    private static TaskPilotDbContext Context() => new(new DbContextOptionsBuilder<TaskPilotDbContext>()
        .UseSqlServer("Server=127.0.0.1,1;Database=none;User Id=x;Password=x;Connect Timeout=1")
        .Options);

    [Theory]
    [InlineData("http://ollama:11434")]
    [InlineData("http://ollama:11434/a%23b%20c")]
    public void TheEndpointIsStoredAndReadBackAsTyped(string endpoint)
    {
        using var db = Context();
        var property = db.Model.FindEntityType(typeof(AiProviderConfig))!.FindProperty(nameof(AiProviderConfig.Endpoint))!;
        var converter = property.GetTypeMapping().Converter!;

        var stored = (string)converter.ConvertToProvider(new Uri(endpoint))!;
        var loaded = (Uri)converter.ConvertFromProvider(stored)!;

        Assert.Equal(endpoint, stored);
        Assert.Equal(endpoint, loaded.OriginalString);
    }

    [Fact]
    public void AChangeOfSpellingOnlyIsStillAChange()
    {
        using var db = Context();
        var comparer = db.Model.FindEntityType(typeof(AiProviderConfig))!.FindProperty(nameof(AiProviderConfig.Endpoint))!.GetValueComparer();

        Assert.False(comparer.Equals(new Uri("http://Ollama:11434"), new Uri("http://ollama:11434")));
        Assert.True(comparer.Equals(new Uri("http://ollama:11434"), new Uri("http://ollama:11434")));
    }
}
