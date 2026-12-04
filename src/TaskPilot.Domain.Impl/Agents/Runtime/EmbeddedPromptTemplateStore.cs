using System.Collections.Concurrent;
using System.Text;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// Reads prompt templates from the embedded resources of every registered <see cref="PromptTemplateAssembly"/> (R3, ADR 0117).
/// The template <c>analyst.v1</c> is the resource whose manifest name ends with <c>.Prompts.analyst.v1.md</c> (the MSBuild name of
/// <c>Prompts/analyst.v1.md</c>) or is exactly <c>Prompts.analyst.v1.md</c>. Texts are cached after the first read.
/// </summary>
public sealed class EmbeddedPromptTemplateStore(IEnumerable<PromptTemplateAssembly> sources) : IPromptTemplateStore
{
    private readonly PromptTemplateAssembly[] _sources = [.. sources.DistinctBy(s => s.Assembly)];
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

    public string GetTemplate(PromptTemplateId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _cache.GetOrAdd(id.ToString(), Load);
    }

    private string Load(string id)
    {
        var exact = $"Prompts.{id}.md";
        var suffix = "." + exact;
        var matches = _sources
            .SelectMany(source => source.Assembly.GetManifestResourceNames()
                .Where(name => name == exact || name.EndsWith(suffix, StringComparison.Ordinal))
                .Select(name => (source.Assembly, Name: name)))
            .ToList();

        if (matches.Count == 0)
        {
            throw new KeyNotFoundException($"The prompt template '{id}' is not an embedded resource of a registered assembly.");
        }

        // DECISION: two resources for one id is a packaging bug; refusing beats picking one silently.
        if (matches.Count > 1)
        {
            throw new InvalidOperationException($"The prompt template '{id}' is embedded more than once.");
        }

        var (assembly, name) = matches[0];
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new KeyNotFoundException($"The prompt template '{id}' could not be opened.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();
        return string.IsNullOrWhiteSpace(text)
            ? throw new InvalidOperationException($"The prompt template '{id}' is empty.")
            : text;
    }
}
