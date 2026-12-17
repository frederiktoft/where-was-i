using System.Text.Json;
using System.Text.Json.Serialization;
using WhereWasI.Application.Abstractions;

namespace WhereWasI.Infrastructure.Settings;

/// <summary>
/// Compile-time JSON metadata for <see cref="AppSettings"/>: Web defaults (camelCase names, case-insensitive
/// reading) with indentation, so the file is easy to edit by hand.
/// </summary>
/// <remarks>
/// Source-generated rather than reflection-based so that trimmed builds (the portable CLI) keep working: trimming
/// removes the metadata that reflection-based serialization needs.
/// </remarks>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
