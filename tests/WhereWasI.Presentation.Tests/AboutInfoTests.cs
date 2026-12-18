using WhereWasI.Presentation.About;

namespace WhereWasI.Presentation.Tests;

/// <summary>Tests of <see cref="AboutInfo"/>: parsing the assembly metadata and the display texts.</summary>
public sealed class AboutInfoTests
{
    [Fact]
    public void A_release_build_shows_version_short_commit_date_copyright_and_link()
    {
        var info = AboutInfo.FromMetadata(
            "0.1.0+3907bd6f4616893a5a05d80b7810bf9e7288376e",
            "2026-12-17",
            "Copyright © 2026 Someone",
            "https://github.com/owner/repo",
            "GPL-3.0-only");

        Assert.Equal("Version 0.1.0", info.VersionText);
        Assert.Equal("Build 3907bd6 · 17 Dec 2026", info.BuildText);
        Assert.Equal("Copyright © 2026 Someone", info.Copyright);
        Assert.Equal("License: GNU GPL v3 only", info.LicenseText);
        Assert.Equal(new Uri("https://github.com/owner/repo"), info.RepositoryUrl);
        Assert.Equal("github.com/owner/repo", info.RepositoryText);
    }

    [Fact]
    public void A_prerelease_version_keeps_its_suffix()
    {
        var info = AboutInfo.FromMetadata("0.2.0-beta.1+abc1234", null, null, null, null);

        Assert.Equal("Version 0.2.0-beta.1", info.VersionText);
        Assert.Equal("Build abc1234", info.BuildText);
    }

    [Theory]
    [InlineData("0.0.0-dev", "2026-12-18", "Built 18 Dec 2026")]
    [InlineData("0.0.0-dev+", null, null)]
    [InlineData("0.0.0-dev", "18/12/2026", null)]
    public void The_build_line_shows_what_is_known(string version, string? buildDate, string? expected)
    {
        var info = AboutInfo.FromMetadata(version, buildDate, null, null, null);

        Assert.Equal("Version 0.0.0-dev", info.VersionText);
        Assert.Equal(expected, info.BuildText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("+abc1234")]
    public void A_missing_version_is_shown_as_unknown(string? informationalVersion)
    {
        Assert.Equal("Version unknown", AboutInfo.FromMetadata(informationalVersion, null, null, null, null).VersionText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a url")]
    [InlineData("file:///C:/repo")]
    [InlineData("github.com/owner/repo")]
    public void Only_web_links_are_accepted(string? url)
    {
        var info = AboutInfo.FromMetadata("1.0.0", null, "© Someone", url, null);

        Assert.Null(info.RepositoryUrl);
        Assert.Null(info.RepositoryText);
        Assert.Equal("© Someone", info.Copyright);
    }

    [Fact]
    public void A_missing_copyright_is_empty()
    {
        Assert.Equal(string.Empty, AboutInfo.FromMetadata("1.0.0", null, null, null, null).Copyright);
    }

    [Theory]
    [InlineData("GPL-3.0-only", "License: GNU GPL v3 only")]
    [InlineData("MIT", "License: MIT")]
    [InlineData(" MIT ", "License: MIT")]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    public void The_license_line_names_the_license(string? license, string? expected)
    {
        Assert.Equal(expected, AboutInfo.FromMetadata("1.0.0", null, null, null, license).LicenseText);
    }
}
