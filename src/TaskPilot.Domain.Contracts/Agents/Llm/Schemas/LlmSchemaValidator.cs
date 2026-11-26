using System.Globalization;
using System.Text.Json;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>
/// Validates a parsed JSON instance against the subset of JSON Schema that the catalogue produces: <c>type</c> (a name or an array,
/// so <c>["string","null"]</c> is nullable), <c>properties</c>, <c>required</c>, <c>enum</c>, <c>items</c> and
/// <c>additionalProperties: false</c>. Other keywords are ignored. It runs on the raw <see cref="JsonElement"/> BEFORE binding, so the
/// failing path is exact and a mistake is reported as a schema violation instead of a serializer message (ADR 0095); binding with
/// <see cref="LlmJson.Options"/> then repeats the structural checks as a second guard. Returns the first violation, or null.
/// </summary>
public static class LlmSchemaValidator
{
    public static LlmSchemaViolation? Validate(LlmOutputSchema schema, JsonElement instance)
    {
        ArgumentNullException.ThrowIfNull(schema);

        return Validate(schema.JsonSchema, instance);
    }

    public static LlmSchemaViolation? Validate(string jsonSchema, JsonElement instance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonSchema);

        using var document = JsonDocument.Parse(jsonSchema);

        return Check(document.RootElement, instance, "$");
    }

    private static LlmSchemaViolation? Check(JsonElement schema, JsonElement instance, string path)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        if (schema.ValueKind != JsonValueKind.Object)
        {
            return new LlmSchemaViolation(path, "no value is allowed here.");
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var allowed = AllowedTypes(type);
            if (instance.ValueKind == JsonValueKind.Null && allowed.Contains("null"))
            {
                return null;
            }

            if (!allowed.Any(name => IsOfType(instance, name)))
            {
                return new LlmSchemaViolation(path, $"expected {string.Join(" or ", allowed)} but found {Describe(instance)}.");
            }
        }

        if (schema.TryGetProperty("enum", out var members) && !members.EnumerateArray().Any(member => Same(member, instance)))
        {
            return new LlmSchemaViolation(path, "the value is not one of the allowed values.");
        }

        return instance.ValueKind switch
        {
            JsonValueKind.Object => CheckObject(schema, instance, path),
            JsonValueKind.Array => CheckArray(schema, instance, path),
            _ => null,
        };
    }

    private static LlmSchemaViolation? CheckObject(JsonElement schema, JsonElement instance, string path)
    {
        var properties = schema.TryGetProperty("properties", out var declared) && declared.ValueKind == JsonValueKind.Object
            ? declared
            : (JsonElement?)null;

        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(item => item.GetString()!))
            {
                if (!instance.TryGetProperty(name, out _))
                {
                    return new LlmSchemaViolation(Member(path, name), "the property is required.");
                }
            }
        }

        foreach (var property in instance.EnumerateObject())
        {
            if (properties is { } known && known.TryGetProperty(property.Name, out var propertySchema))
            {
                if (Check(propertySchema, property.Value, Member(path, property.Name)) is { } violation)
                {
                    return violation;
                }
            }
            else if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
            {
                // The name is model text and violations are safe to log, so only the parent is reported.
                return new LlmSchemaViolation(path, "an undeclared property is not allowed.");
            }
        }

        return null;
    }

    private static LlmSchemaViolation? CheckArray(JsonElement schema, JsonElement instance, string path)
    {
        if (!schema.TryGetProperty("items", out var items))
        {
            return null;
        }

        var index = 0;
        foreach (var item in instance.EnumerateArray())
        {
            if (Check(items, item, $"{path}[{index}]") is { } violation)
            {
                return violation;
            }

            index++;
        }

        return null;
    }

    private static string[] AllowedTypes(JsonElement type) => type.ValueKind == JsonValueKind.Array
        ? type.EnumerateArray().Select(name => name.GetString()!).ToArray()
        : [type.GetString()!];

    private static bool IsOfType(JsonElement instance, string name) => name switch
    {
        "object" => instance.ValueKind == JsonValueKind.Object,
        "array" => instance.ValueKind == JsonValueKind.Array,
        "string" => instance.ValueKind == JsonValueKind.String,
        "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => instance.ValueKind == JsonValueKind.Null,
        "number" => instance.ValueKind == JsonValueKind.Number,
        "integer" => instance.ValueKind == JsonValueKind.Number && instance.TryGetDecimal(out var number) && number == decimal.Truncate(number),
        _ => false,
    };

    private static bool Same(JsonElement member, JsonElement instance) =>
        member.ValueKind == instance.ValueKind && member.ValueKind switch
        {
            JsonValueKind.String => member.GetString() == instance.GetString(),
            JsonValueKind.Number => member.TryGetDecimal(out var left) && instance.TryGetDecimal(out var right) && left == right,
            _ => true,
        };

    private static string Describe(JsonElement instance) => instance.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Number => instance.TryGetDecimal(out var number) && number != decimal.Truncate(number) ? "a non-integer number" : "number",
        _ => instance.ValueKind.ToString().ToLower(CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// The longest prefix of <paramref name="path"/> made only of names the schema declares and of array indexes. A serializer path can
    /// carry a property name chosen by the model, which must never reach a violation.
    /// </summary>
    internal static string DeclaredPath(string jsonSchema, string? path)
    {
        if (path is null || !path.StartsWith('$'))
        {
            return "$";
        }

        using var document = JsonDocument.Parse(jsonSchema);
        var schema = document.RootElement;
        var position = 1;
        while (position < path.Length && schema.ValueKind == JsonValueKind.Object)
        {
            if (path[position] == '.' && schema.TryGetProperty("properties", out var properties))
            {
                var end = path.IndexOfAny(['.', '['], position + 1);
                end = end < 0 ? path.Length : end;
                if (!properties.TryGetProperty(path[(position + 1)..end], out var member))
                {
                    break;
                }

                (schema, position) = (member, end);
            }
            else if (path[position] == '[' && schema.TryGetProperty("items", out var items))
            {
                var close = path.IndexOf(']', position);
                if (close < 0
                    || !int.TryParse(path.AsSpan(position + 1, close - position - 1), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                {
                    break;
                }

                (schema, position) = (items, close + 1);
            }
            else
            {
                break;
            }
        }

        return path[..position];
    }

    private static string Member(string path, string name) => $"{path}.{name}";
}
