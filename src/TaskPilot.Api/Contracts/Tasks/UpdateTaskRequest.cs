using System.Text.Json.Serialization;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>
/// JSON merge patch (RFC 7396) over <c>title</c>, <c>description</c> and <c>position</c> (K8). The <c>Has*</c> flags tell an
/// absent field (unchanged) from an explicit <c>null</c>: the <c>init</c> accessor only runs when the property appears in
/// the JSON. Rules the controller/service apply: <c>title: null</c> is a 400, <c>description: null</c> clears it, at least
/// one field is required (<see cref="HasAnyField"/>). The flags are <see cref="JsonIgnoreAttribute"/> so the OpenAPI schema
/// and the wire format show plain nullable properties.
/// </summary>
public sealed record UpdateTaskRequest
{
    private readonly string? _title;
    private readonly string? _description;
    private readonly double? _position;

    public string? Title
    {
        get => _title;
        init
        {
            _title = value;
            HasTitle = true;
        }
    }

    public string? Description
    {
        get => _description;
        init
        {
            _description = value;
            HasDescription = true;
        }
    }

    public double? Position
    {
        get => _position;
        init
        {
            _position = value;
            HasPosition = true;
        }
    }

    [JsonIgnore]
    public bool HasTitle { get; private init; }

    [JsonIgnore]
    public bool HasDescription { get; private init; }

    [JsonIgnore]
    public bool HasPosition { get; private init; }

    [JsonIgnore]
    public bool HasAnyField => HasTitle || HasDescription || HasPosition;
}
