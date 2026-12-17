using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereWasI.Application.Abstractions;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Presentation.Settings;

/// <summary>Edits a copy of the settings; nothing changes until <see cref="SaveCommand"/> runs.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _store;
    private readonly IFolderPicker _folderPicker;
    private readonly Func<AppSettings, Task> _onSaved;
    private AppSettings _loaded = new();

    public SettingsViewModel(ISettingsStore store, IFolderPicker folderPicker, Func<AppSettings, Task> onSaved)
    {
        _store = store;
        _folderPicker = folderPicker;
        _onSaved = onSaved;
    }

    public ObservableCollection<string> RootFolders { get; } = [];

    public ObservableCollection<string> AdditionalEmails { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveFolderCommand))]
    public partial string? SelectedRootFolder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveEmailCommand))]
    public partial string? SelectedEmail { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddEmailCommand))]
    public partial string NewEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int DefaultDays { get; set; }

    [ObservableProperty]
    public partial int DiscoveryMaxDepth { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    public bool HasError => ErrorMessage is not null;

    public void Load(AppSettings settings)
    {
        _loaded = settings;
        RootFolders.Clear();
        foreach (var folder in settings.RootFolders)
        {
            RootFolders.Add(folder);
        }

        AdditionalEmails.Clear();
        foreach (var email in settings.AdditionalEmails)
        {
            AdditionalEmails.Add(email);
        }

        NewEmail = string.Empty;
        DefaultDays = settings.DefaultDays;
        DiscoveryMaxDepth = settings.DiscoveryMaxDepth;
        ErrorMessage = null;
    }

    [RelayCommand]
    private void AddFolder()
    {
        var folder = _folderPicker.PickFolder();
        if (folder is not null && !RootFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            RootFolders.Add(folder);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveFolder))]
    private void RemoveFolder() => RootFolders.Remove(SelectedRootFolder!);

    private bool CanRemoveFolder() => SelectedRootFolder is not null;

    [RelayCommand(CanExecute = nameof(CanAddEmail))]
    private void AddEmail()
    {
        var email = NewEmail.Trim();
        if (!AdditionalEmails.Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            AdditionalEmails.Add(email);
        }

        NewEmail = string.Empty;
    }

    private bool CanAddEmail() => !string.IsNullOrWhiteSpace(NewEmail);

    [RelayCommand(CanExecute = nameof(CanRemoveEmail))]
    private void RemoveEmail() => AdditionalEmails.Remove(SelectedEmail!);

    private bool CanRemoveEmail() => SelectedEmail is not null;

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var settings = _loaded with
        {
            RootFolders = [.. RootFolders],
            AdditionalEmails = [.. AdditionalEmails],
            DefaultDays = Math.Clamp(DefaultDays, 1, 365),
            DiscoveryMaxDepth = Math.Clamp(DiscoveryMaxDepth, 0, 10),
        };

        try
        {
            await _store.SaveAsync(settings, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"Could not save settings: {ex.Message}";
            return;
        }

        _loaded = settings;
        ErrorMessage = null;
        await _onSaved(settings);
    }
}
