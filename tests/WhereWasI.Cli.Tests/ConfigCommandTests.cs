using WhereWasI.Application.Abstractions;
using WhereWasI.Cli.Commands;

namespace WhereWasI.Cli.Tests;

/// <summary>Tests for the <c>config</c> edits of the session gap, ticket pattern and editor in <see cref="ConfigCommand"/>.</summary>
public sealed class ConfigCommandTests
{
    /// <summary>Default settings to edit.</summary>
    private static readonly AppSettings Defaults = new();

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 45 ", 45)]
    [InlineData("1440", 1440)]
    public void Session_gap_accepts_whole_minutes_in_range(string value, int expected)
    {
        var (settings, _) = ConfigCommand.SetSessionGap(Defaults, value);

        Assert.Equal(expected, settings?.SessionGapMinutes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1441")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("abc")]
    public void Session_gap_rejects_other_values(string value)
    {
        var (settings, message) = ConfigCommand.SetSessionGap(Defaults, value);

        Assert.Null(settings);
        Assert.Contains("1 to 1440", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ticket_pattern_is_validated_before_saving()
    {
        var (rejected, message) = ConfigCommand.SetTicketPattern(Defaults, "[A-Z");
        Assert.Null(rejected);
        Assert.Contains("not a valid regular expression", message, StringComparison.Ordinal);

        Assert.Null(ConfigCommand.SetTicketPattern(Defaults, "  ").Item1);

        var (saved, _) = ConfigCommand.SetTicketPattern(Defaults, @"#\d+");
        Assert.Equal(@"#\d+", saved?.TicketPattern);
        Assert.Null(ConfigCommand.ClearTicketPattern(saved!).Item1.TicketPattern);
    }

    [Fact]
    public void Editor_is_trimmed_and_can_be_cleared()
    {
        Assert.Null(ConfigCommand.SetEditor(Defaults, " ").Item1);

        var (saved, _) = ConfigCommand.SetEditor(Defaults, "  code  ");
        Assert.Equal("code", saved?.EditorCommand);
        Assert.Null(ConfigCommand.ClearEditor(saved!).Item1.EditorCommand);
    }
}
