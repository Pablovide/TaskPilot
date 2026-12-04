using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// A versioned prompt template, written <c>{name}.v{version}</c> (for example <c>analyst.v1</c>); the template is the embedded
/// resource <c>Prompts/{name}.v{version}.md</c> (R3) and the id is recorded on the run (<c>AgentRun.RecordPromptTemplate</c>).
/// </summary>
public sealed partial record PromptTemplateId
{
    private PromptTemplateId(string name, int version)
    {
        Name = name;
        Version = version;
    }

    public string Name { get; }

    public int Version { get; }

    [GeneratedRegex("^[a-z][a-z0-9-]{0,60}$")]
    private static partial Regex NamePattern();

    public static PromptTemplateId Create(string name, int version)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!NamePattern().IsMatch(name))
        {
            throw new ArgumentException("A template name is lower-case letters, digits and dashes.", nameof(name));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        return new PromptTemplateId(name, version);
    }

    /// <summary>The id as stored on the run and used in the resource name, for example <c>analyst.v1</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name}.v{Version}");
}
