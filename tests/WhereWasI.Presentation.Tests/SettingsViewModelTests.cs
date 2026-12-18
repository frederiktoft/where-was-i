using WhereWasI.Application.Abstractions;
using WhereWasI.Presentation.About;
using WhereWasI.Presentation.Settings;

namespace WhereWasI.Presentation.Tests;

/// <summary>
/// Tests of <see cref="SettingsViewModel"/> for the editor command, session gap and ticket pattern:
/// loading, saving (blank as null, clamping) and validating the ticket pattern.
/// </summary>
public sealed class SettingsViewModelTests
{
    /// <summary>The in-memory store the view model saves to.</summary>
    private readonly FakeSettingsStore _store = new(new AppSettings());

    /// <summary>The settings handed to the owner after each successful save.</summary>
    private readonly List<AppSettings> _saved = [];

    /// <summary>Records the About boxes the view model opens.</summary>
    private readonly FakeAboutDialog _aboutDialog = new();

    /// <summary>Creates the editor over <see cref="_store"/>, loaded with <paramref name="settings"/>.</summary>
    private SettingsViewModel Create(AppSettings settings)
    {
        var vm = new SettingsViewModel(_store, new FakeFolderPicker(null), s =>
        {
            _saved.Add(s);
            return Task.CompletedTask;
        }, FakeAboutDialog.Info, _aboutDialog);
        vm.Load(settings);
        return vm;
    }

    [Fact]
    public void ShowAbout_opens_the_about_box_with_the_app_information()
    {
        var vm = Create(new AppSettings());

        vm.ShowAboutCommand.Execute(null);

        var shown = Assert.Single(_aboutDialog.Shown);
        Assert.Same(FakeAboutDialog.Info, shown);
        Assert.Same(shown, vm.About);
    }

    [Fact]
    public void Load_fills_the_new_fields_with_blank_for_null()
    {
        var withValues = Create(new AppSettings { EditorCommand = "notepad++", SessionGapMinutes = 45, TicketPattern = @"#\d+" });
        var withDefaults = Create(new AppSettings());

        Assert.Equal("notepad++", withValues.EditorCommand);
        Assert.Equal(45, withValues.SessionGapMinutes);
        Assert.Equal(@"#\d+", withValues.TicketPattern);
        Assert.Equal(string.Empty, withDefaults.EditorCommand);
        Assert.Equal(30, withDefaults.SessionGapMinutes);
        Assert.Equal(string.Empty, withDefaults.TicketPattern);
    }

    [Fact]
    public async Task Save_stores_the_new_fields_trimming_the_editor_command()
    {
        var vm = Create(new AppSettings());
        vm.EditorCommand = "  code-insiders  ";
        vm.SessionGapMinutes = 90;
        vm.TicketPattern = @"[A-Z]+-\d+";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("code-insiders", _store.Current.EditorCommand);
        Assert.Equal(90, _store.Current.SessionGapMinutes);
        Assert.Equal(@"[A-Z]+-\d+", _store.Current.TicketPattern);
        Assert.Same(_store.Current, Assert.Single(_saved));
    }

    [Fact]
    public async Task Save_stores_blank_editor_command_and_ticket_pattern_as_null()
    {
        var vm = Create(new AppSettings { EditorCommand = "notepad++", TicketPattern = @"#\d+" });
        vm.EditorCommand = " ";
        vm.TicketPattern = string.Empty;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(_store.Current.EditorCommand);
        Assert.Null(_store.Current.TicketPattern);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(5000, 1440)]
    [InlineData(1440, 1440)]
    public async Task Save_clamps_the_session_gap(int entered, int saved)
    {
        var vm = Create(new AppSettings());
        vm.SessionGapMinutes = entered;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(saved, _store.Current.SessionGapMinutes);
    }

    [Fact]
    public async Task Save_with_an_invalid_ticket_pattern_shows_a_validation_message_and_does_not_save()
    {
        var vm = Create(new AppSettings());
        vm.TicketPattern = "[A-Z+";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(vm.HasTicketPatternError);
        Assert.StartsWith("Not a valid regular expression", vm.TicketPatternError, StringComparison.Ordinal);
        Assert.Equal(0, _store.SaveCount);
        Assert.Empty(_saved);
    }

    [Fact]
    public async Task The_validation_message_clears_when_the_pattern_is_edited_or_the_page_is_loaded()
    {
        var vm = Create(new AppSettings());
        vm.TicketPattern = "(";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.HasTicketPatternError);

        vm.TicketPattern = "(a)";
        Assert.False(vm.HasTicketPatternError);

        vm.TicketPattern = "(";
        await vm.SaveCommand.ExecuteAsync(null);
        vm.Load(new AppSettings());
        Assert.False(vm.HasTicketPatternError);
    }
}
