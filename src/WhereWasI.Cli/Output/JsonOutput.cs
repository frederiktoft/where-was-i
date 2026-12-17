using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhereWasI.Cli.Output;

/// <summary>
/// Writes a JSON document to stdout for <c>--format json</c>. Nothing else is written to stdout, so the
/// output can be piped straight into scripts or LLM tooling.
/// </summary>
/// <remarks>
/// Serialization uses compile-time metadata from <see cref="CliJsonContext"/>, because the portable CLI is
/// trimmed and trimming removes what reflection-based serialization needs. A new document type must be added
/// there with <see cref="JsonSerializableAttribute"/>; a test fails for any <c>…Document</c> type in this namespace
/// that is missing.
/// </remarks>
internal static partial class JsonOutput
{
    /// <summary>
    /// Serializer settings for every JSON document: camelCase property names, indented, <see langword="null"/>
    /// properties omitted, enums as camelCase strings, and non-ASCII characters (paths, commit subjects)
    /// written as-is instead of <c>\uXXXX</c> escapes.
    /// </summary>
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = CliJsonContext.Default,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Serializes <paramref name="document"/> and writes it to stdout followed by a newline.</summary>
    /// <typeparam name="T">The document type, e.g. <see cref="TimelineDocument"/> or <see cref="StatusDocument"/>.</typeparam>
    /// <param name="document">The CLI-owned DTO to write.</param>
    public static void Write<T>(T document) => Console.Out.WriteLine(Serialize(document));

    /// <summary>Serializes <paramref name="document"/> with the CLI's JSON settings, without writing it anywhere.</summary>
    /// <typeparam name="T">The document type.</typeparam>
    /// <param name="document">The CLI-owned DTO to serialize.</param>
    /// <returns>The indented JSON text, without a trailing newline.</returns>
    public static string Serialize<T>(T document) => JsonSerializer.Serialize(document, Options.GetTypeInfo<T>());

    /// <summary>
    /// Compile-time JSON metadata for every document the CLI writes, and through them every DTO they contain. Used
    /// as <see cref="Options"/>' resolver, so the naming, null handling, enum and escaping settings still come from
    /// <see cref="Options"/>.
    /// </summary>
    [JsonSerializable(typeof(TimelineDocument))]
    [JsonSerializable(typeof(StatusDocument))]
    [JsonSerializable(typeof(SessionsDocument))]
    [JsonSerializable(typeof(TicketsDocument))]
    internal sealed partial class CliJsonContext : JsonSerializerContext;
}
