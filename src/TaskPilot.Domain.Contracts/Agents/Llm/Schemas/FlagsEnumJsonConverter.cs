using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>
/// Reads and writes a <c>[Flags]</c> enum as an array of camelCase names (<c>["design","pattern"]</c>), the clearest shape for a model:
/// no arithmetic, no comma-separated string. The zero member is the empty array and has no name. Unknown or repeated names are rejected.
/// </summary>
internal sealed class FlagsEnumJsonConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        return typeToConvert.IsEnum && typeToConvert.IsDefined(typeof(FlagsAttribute), inherit: false);
    }

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        return (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;
    }

    /// <summary>The single-bit members of a flags enum with their wire names, in declaration order.</summary>
    internal static IReadOnlyList<(string Name, long Bit)> Members(Type enumType) =>
        Enum.GetNames(enumType)
            .Select(name => (Name: name, Bit: Convert.ToInt64(Enum.Parse(enumType, name), System.Globalization.CultureInfo.InvariantCulture)))
            .Where(member => member.Bit != 0)
            .Select(member => (JsonNamingPolicy.CamelCase.ConvertName(member.Name), member.Bit))
            .ToList();

    private sealed class Converter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        private static readonly IReadOnlyList<(string Name, long Bit)> Known = Members(typeof(TEnum));

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("A flags value must be an array of names.");
            }

            long combined = 0;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("A flags value must only contain names.");
                }

                var name = reader.GetString();
                var match = Known.Where(member => member.Name == name).Select(member => (long?)member.Bit).FirstOrDefault()
                    ?? throw new JsonException($"'{name}' is not one of {string.Join(", ", Known.Select(member => member.Name))}.");
                if ((combined & match) != 0)
                {
                    throw new JsonException($"'{name}' is repeated.");
                }

                combined |= match;
            }

            return (TEnum)Enum.ToObject(typeof(TEnum), combined);
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);

            var bits = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
            writer.WriteStartArray();
            foreach (var member in Known.Where(member => (bits & member.Bit) == member.Bit))
            {
                writer.WriteStringValue(member.Name);
            }

            writer.WriteEndArray();
        }
    }
}
