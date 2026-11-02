using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NodaTime;
using NodaTime.Text;
namespace App.Data.Library;

public static class LibraryJson
{
    public static JsonSerializerOptions Options { get; } = Create();
    private static JsonSerializerOptions Create() { var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, MaxDepth = 32, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true }; options.Converters.Add(new DecimalConverter()); options.Converters.Add(new DateConverter()); options.Converters.Add(new TimeConverter()); options.Converters.Add(new InstantConverter()); return options; }
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options) ?? throw new JsonException("LibraryInvalidData");
    private sealed class DecimalConverter : JsonConverter<decimal> { public override decimal Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.TokenType == JsonTokenType.String && decimal.TryParse(reader.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : throw new JsonException("LibraryInvalidAmount"); public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture)); }
    private sealed class DateConverter : JsonConverter<LocalDate> { public override LocalDate Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) { var value = LocalDatePattern.Iso.Parse(reader.GetString() ?? ""); return value.Success ? value.Value : throw new JsonException("LibraryInvalidDate"); } public override void Write(Utf8JsonWriter writer, LocalDate value, JsonSerializerOptions options) => writer.WriteStringValue(LocalDatePattern.Iso.Format(value)); }
    private sealed class TimeConverter : JsonConverter<LocalDateTime> { public override LocalDateTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) { var value = LocalDateTimePattern.ExtendedIso.Parse(reader.GetString() ?? ""); return value.Success ? value.Value : throw new JsonException("LibraryInvalidTime"); } public override void Write(Utf8JsonWriter writer, LocalDateTime value, JsonSerializerOptions options) => writer.WriteStringValue(LocalDateTimePattern.ExtendedIso.Format(value)); }
    private sealed class InstantConverter : JsonConverter<Instant> { public override Instant Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) { var value = InstantPattern.ExtendedIso.Parse(reader.GetString() ?? ""); return value.Success ? value.Value : throw new JsonException("LibraryInvalidInstant"); } public override void Write(Utf8JsonWriter writer, Instant value, JsonSerializerOptions options) => writer.WriteStringValue(InstantPattern.ExtendedIso.Format(value)); }
}
