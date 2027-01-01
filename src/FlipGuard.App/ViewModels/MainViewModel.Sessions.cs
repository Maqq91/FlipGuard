using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>Enough for a comparison. The log of games has all of them.</summary>
    private const int ComparedSessions = 300;

    private const int ListedSessions = 60;

    public ObservableCollection<SessionRow> Sessions { get; } = [];

    public ObservableCollection<ContrastRow> Contrasts { get; } = [];

    public ObservableCollection<FactorRow> Factors { get; } = [];

    [ObservableProperty]
    public partial string SessionsNote { get; private set; } = "";

    /// <summary>Shown on the first page once the game is over.</summary>
    [ObservableProperty]
    public partial SessionRow? LastSession { get; private set; }

    [RelayCommand]
    private void RateSharp(SessionRow row) => Rate(row, ImageRating.Sharp);

    [RelayCommand]
    private void RateBad(SessionRow row) => Rate(row, ImageRating.Bad);

    [RelayCommand]
    private void OpenGameLog(SessionRow row) => _services.Open(_services.LogOf(row.Session));

    [RelayCommand]
    private void OpenGameLogs() => _services.Open(_services.LogOf());

    private void Rate(SessionRow row, ImageRating rating)
    {
        _services.Sessions.Rate(row.Session, row.Session.Rating == rating ? null : rating);
        ReloadSessions();
    }

    private void ReloadSessions()
    {
        var sessions = _services.Sessions.Load(ComparedSessions);
        _services.UpdateLog(Text);
        Replace(Sessions, [.. sessions.Take(ListedSessions).Select(session => new SessionRow(session, Text))]);
        LastSession = Sessions.FirstOrDefault();
        Replace(Contrasts, [.. OverlayContrast.Find(sessions).Select(contrast => ContrastRow.From(contrast, Text))]);
        Replace(Factors, [.. SessionComparer.Compare(sessions).Select(factor => FactorRow.From(factor, Text))]);

        bool canCompare = sessions.Any(session => session.Rating == ImageRating.Sharp) && sessions.Any(session => session.Rating == ImageRating.Bad);
        SessionsNote = (sessions.Count, canCompare, Factors.Count) switch
        {
            (0, _, _) => Text.NoSessionsYet,
            (_, false, _) => Text.RateSessions,
            (_, true, 0) => Text.NoDifference,
            _ => "",
        };
    }
}
