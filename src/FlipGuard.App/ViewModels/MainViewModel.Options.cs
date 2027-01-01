using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlipGuard.App.Localization;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;

namespace FlipGuard.App.ViewModels;

/// <summary>An entry of the language list. Only its name changes, so the selection survives a switch of the language.</summary>
internal sealed partial class LanguageOption(UiLanguage language, string name) : ObservableObject
{
    public UiLanguage Language { get; } = language;

    [ObservableProperty]
    public partial string Name { get; set; } = name;
}

internal sealed partial class MainViewModel
{
    private bool _isLoading = true;
    private bool _isLoadingAutostart = true;

    [ObservableProperty]
    public partial string FrameSensorText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsFrameSensorFailed { get; private set; }

    [ObservableProperty]
    public partial string LibrarySensorText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsLibrarySensorFailed { get; private set; }

    [ObservableProperty]
    public partial string VrrSensorText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsVrrSensorFailed { get; private set; }

    [ObservableProperty]
    public partial string CostText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadText))]
    public partial string? MissingTool { get; private set; }

    /// <summary>Answer to the last button, next to it.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool SoundOnDetour { get; set; }

    [ObservableProperty]
    public partial bool SoundOnCaution { get; set; }

    [ObservableProperty]
    public partial bool HasPulsar { get; set; }

    /// <summary>Null while the field is being edited.</summary>
    [ObservableProperty]
    public partial decimal? PulsarLowFps { get; set; }

    [ObservableProperty]
    public partial string GamesText { get; set; } = "";

    [ObservableProperty]
    public partial LanguageOption? SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial bool CanAutostart { get; private set; }

    [ObservableProperty]
    public partial bool IsAutostartOn { get; set; }

    public IReadOnlyList<LanguageOption> Languages { get; } =
        [new(UiLanguage.Automatic, ""), new(UiLanguage.English, "English"), new(UiLanguage.Polish, "Polski")];

    public string DownloadText => Text.Download(MissingTool);

    public static string VersionText => $"FlipGuard {AppVersion.Short}";

    public static bool HasProjectPage => AppVersion.ProjectPage is not null;

    private void LoadOptions(AppSettings settings)
    {
        SoundOnDetour = settings.SoundOnDetour;
        SoundOnCaution = settings.SoundOnCaution;
        HasPulsar = settings.HasPulsar ?? false;
        PulsarLowFps = (decimal)settings.PulsarLowFps;
        GamesText = string.Join(", ", settings.Games);
        Languages[0].Name = Text.LanguageOfWindows;
        SelectedLanguage = Languages.First(option => option.Language == settings.Language);
        _isLoading = false;
    }

    private void ShowSensors(SensorReport sensors)
    {
        (FrameSensorText, IsFrameSensorFailed) = Describe(sensors.Frames);
        (LibrarySensorText, IsLibrarySensorFailed) = Describe(sensors.Modules);
        (VrrSensorText, IsVrrSensorFailed) = Describe(sensors.Vrr);
        MissingTool = sensors.MissingTool;
        CostText = Text.Cost(sensors.CpuPercent);
    }

    /// <summary>Until the user decides, the names of the connected monitors do.</summary>
    private void DetectPulsar(IReadOnlyList<MonitorInfo> monitors)
    {
        if (_services.Settings.Current.HasPulsar is null)
        {
            _isLoading = true;
            HasPulsar = monitors.Any(monitor => PulsarMonitors.IsKnown(monitor.Name));
            _isLoading = false;
        }
    }

    private (string Text, bool IsFailed) Describe(SensorStatus status) => (Text.Describe(status), status.State == SensorState.Failed);

    [RelayCommand]
    private void PlayDetourSound() => _services.PlaySound(AlertKind.Detour);

    [RelayCommand]
    private void PlayCautionSound() => _services.PlaySound(AlertKind.Caution);

    [RelayCommand]
    private async Task DownloadCaptureToolAsync(CancellationToken cancellationToken)
    {
        Message = Text.Downloading;
        try
        {
            await _services.DownloadCaptureToolAsync(cancellationToken);
            Message = Text.Downloaded;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Message = Text.DownloadFailed(exception.Message);
        }
    }

    [RelayCommand]
    private void SaveReport()
    {
        try
        {
            Message = Text.ReportSaved(_services.SaveReport(_latest));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Message = Text.ReportFailed(exception.Message);
        }
    }

    [RelayCommand]
    private void OpenProjectPage()
    {
        if (AppVersion.ProjectPage is { } page)
        {
            _services.Open(page.AbsoluteUri);
        }
    }

    [RelayCommand]
    private void SaveGames()
    {
        var entered = EnteredGames().ToList();
        ChangeGames(_ => entered, neverGames => neverGames.Except(entered, ProcessNames.Comparer));
        Message = Text.ListSaved;
    }

    private IEnumerable<string> EnteredGames() => GamesText
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(ProcessNames.Normalize);

    partial void OnSoundOnDetourChanged(bool value) => Save(settings => settings with { SoundOnDetour = value });

    partial void OnSoundOnCautionChanged(bool value) => Save(settings => settings with { SoundOnCaution = value });

    partial void OnHasPulsarChanged(bool value) => Save(settings => settings with { HasPulsar = value });

    partial void OnPulsarLowFpsChanged(decimal? value)
    {
        if (value is { } fps)
        {
            Save(settings => settings with { PulsarLowFps = (double)fps });
        }
    }

    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (_isLoading || value is null)
        {
            return;
        }

        Save(settings => settings with { Language = value.Language });
        Text = Texts.For(value.Language);
        Languages[0].Name = Text.LanguageOfWindows;
        Message = "";
        ReloadSessions();
        OnPropertyChanged(nameof(ExcludeText));
        OnPropertyChanged(nameof(AddedGameText));
        OnPropertyChanged(nameof(DownloadText));
        if (_latest is not null)
        {
            Show(_latest);
        }
    }

    partial void OnIsAutostartOnChanged(bool value)
    {
        if (!_isLoadingAutostart)
        {
            _ = ChangeAutostartAsync(value);
        }
    }

    private void Save(Func<AppSettings, AppSettings> change)
    {
        if (!_isLoading)
        {
            _services.Settings.Update(change);
        }
    }

    private async Task LoadAutostartAsync()
    {
        // schtasks.exe takes a moment, so it must not delay the window.
        bool? installed = await Task.Run(() => _services.IsAutostartOn);
        _onUi(() =>
        {
            CanAutostart = installed is not null;
            IsAutostartOn = installed ?? false;
            _isLoadingAutostart = false;
        });

        try
        {
            if (installed == true && await Task.Run(_services.UpdateAutostartCopy))
            {
                _onUi(() => Message = Text.AutostartUpdated(AppVersion.Short));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _onUi(() => Message = Text.AutostartFailed(exception.Message));
        }
    }

    private async Task ChangeAutostartAsync(bool enabled)
    {
        try
        {
            await _services.SetAutostartAsync(enabled);
            Message = enabled ? Text.AutostartOn : Text.AutostartOff;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            Message = Text.AutostartFailed(exception.Message);
            _isLoadingAutostart = true;
            IsAutostartOn = !enabled;
            _isLoadingAutostart = false;
        }
    }
}
