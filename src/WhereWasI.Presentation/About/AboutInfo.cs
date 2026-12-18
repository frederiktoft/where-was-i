using System.Globalization;

namespace WhereWasI.Presentation.About;

/// <summary>What the About box shows: version, build, copyright, license and the repository link.</summary>
/// <remarks>
/// The front end reads the values from its assembly's attributes and passes them to <see cref="FromMetadata"/>,
/// which turns them into display-ready text; this class has no access to assemblies itself.
/// </remarks>
/// <param name="Version">The version without build metadata, e.g. <c>0.1.0</c> or <c>0.0.0-dev</c>.</param>
/// <param name="Commit">The short commit hash the build was made from; null when unknown.</param>
/// <param name="BuildDate">The day the build was made; null when unknown.</param>
/// <param name="Copyright">The copyright line, e.g. <c>Copyright © 2026 Name</c>; empty when unknown.</param>
/// <param name="RepositoryUrl">The source repository; null when unknown.</param>
/// <param name="License">The license as an SPDX expression, e.g. <c>GPL-3.0-only</c>; null when unknown.</param>
public sealed record AboutInfo(string Version, string? Commit, DateOnly? BuildDate, string Copyright, Uri? RepositoryUrl, string? License)
{
    /// <summary>Length of the short commit hash shown, as git shows it.</summary>
    private const int ShortCommitLength = 7;

    /// <summary>The version line, e.g. "Version 0.1.0".</summary>
    public string VersionText => $"Version {Version}";

    /// <summary>
    /// The build line, e.g. "Build 3907bd6 · 17 Dec 2026", "Build 3907bd6" or "Built 17 Dec 2026"; null when neither
    /// the commit nor the date is known.
    /// </summary>
    public string? BuildText => (Commit, BuildDate) switch
    {
        ({ } commit, { } date) => $"Build {commit} · {FormatDate(date)}",
        ({ } commit, null) => $"Build {commit}",
        (null, { } date) => $"Built {FormatDate(date)}",
        _ => null,
    };

    /// <summary>
    /// The license line, e.g. "License: GNU GPL v3 only"; the SPDX expression itself for licenses without a readable
    /// name here; null when unknown.
    /// </summary>
    public string? LicenseText => License switch
    {
        null => null,
        "GPL-3.0-only" => "License: GNU GPL v3 only",
        _ => $"License: {License}",
    };

    /// <summary>The repository link text without the scheme, e.g. "github.com/owner/repo"; null without a URL.</summary>
    public string? RepositoryText => RepositoryUrl is null ? null : RepositoryUrl.Host + RepositoryUrl.AbsolutePath.TrimEnd('/');

    /// <summary>Builds the About information from the raw assembly attribute values.</summary>
    /// <param name="informationalVersion">
    /// The informational version, e.g. <c>0.1.0+3907bd6f46…</c>; the part after <c>+</c> is the commit, shortened to
    /// seven characters. Null or blank gives version "unknown".
    /// </param>
    /// <param name="buildDate">The build day as <c>yyyy-MM-dd</c>; anything else is ignored.</param>
    /// <param name="copyright">The copyright line; null gives an empty string.</param>
    /// <param name="repositoryUrl">An absolute http or https URL; anything else is ignored.</param>
    /// <param name="license">The license as an SPDX expression; null or blank means unknown.</param>
    /// <returns>The parsed information.</returns>
    public static AboutInfo FromMetadata(string? informationalVersion, string? buildDate, string? copyright, string? repositoryUrl, string? license)
    {
        var (version, commit) = SplitVersion(informationalVersion);
        DateOnly? date = DateOnly.TryParseExact(buildDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;
        var url = Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri
            : null;
        return new AboutInfo(version, commit, date, copyright?.Trim() ?? string.Empty, url, string.IsNullOrWhiteSpace(license) ? null : license.Trim());
    }

    /// <summary>Splits <c>0.1.0+sha</c> into the version and the short commit.</summary>
    /// <param name="informationalVersion">The informational version; may be null.</param>
    /// <returns>The version ("unknown" when blank) and the short commit (null when there is none).</returns>
    private static (string Version, string? Commit) SplitVersion(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return ("unknown", null);
        }

        var plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0)
        {
            return (informationalVersion.Trim(), null);
        }

        var version = informationalVersion[..plus].Trim();
        var build = informationalVersion[(plus + 1)..].Trim();
        return (version.Length == 0 ? "unknown" : version, build.Length == 0 ? null : build[..Math.Min(ShortCommitLength, build.Length)]);
    }

    /// <summary>Formats a build day like the rest of the app, e.g. "17 Dec 2026".</summary>
    /// <param name="date">The day.</param>
    /// <returns>The formatted day.</returns>
    private static string FormatDate(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
