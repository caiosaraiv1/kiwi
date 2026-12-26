using Kiwi.Core.Models;

namespace Kiwi.App.Ui;

internal enum MenuCommand
{
    None,
    MonitorCurrentApp,
    EnableOnlineGame,
    IgnoreGame,
    OpenLastReport,
    Settings,
    Quit,
}

internal abstract record MenuEntry
{
    public sealed record Header(string Title, string Detail) : MenuEntry;

    public sealed record Item(MenuCommand Command, string Text, bool Enabled = true) : MenuEntry;

    public sealed record Separator : MenuEntry;
}

/// <summary>What the tray shows in each state.</summary>
internal static class TrayText
{
    public static TrayState IconOf(MonitorState state) => state switch
    {
        MonitorState.Measuring => TrayState.Measuring,
        MonitorState.OnlineDisabled => TrayState.NotMeasuring,
        _ => TrayState.Waiting,
    };

    public static string Tooltip(MonitorState state) => state switch
    {
        MonitorState.Measuring measuring => $"Kiwi: medindo {measuring.Game.Name}",
        MonitorState.OnlineDisabled online => $"Kiwi: {online.Game.Name} não está sendo medido",
        _ => "Kiwi: aguardando um jogo",
    };

    public static Game? GameOf(MonitorState state) => state switch
    {
        MonitorState.Measuring measuring => measuring.Game,
        MonitorState.OnlineDisabled online => online.Game,
        _ => null,
    };

    public static IReadOnlyList<MenuEntry> Menu(MonitorState state, bool hasReport)
    {
        var header = state switch
        {
            MonitorState.Measuring measuring => new MenuEntry.Header(
                $"Medindo {measuring.Game.Name}",
                Detail(measuring)),
            MonitorState.OnlineDisabled online => new MenuEntry.Header(
                $"{online.Game.Name} não está sendo medido",
                "Jogos online ficam desligados até você ativar"),
            _ => new MenuEntry.Header("Aguardando um jogo", "A medição começa sozinha"),
        };

        return
        [
            header,
            new MenuEntry.Separator(),
            state is MonitorState.OnlineDisabled
                ? new MenuEntry.Item(MenuCommand.EnableOnlineGame, "Ativar para este jogo…")
                : new MenuEntry.Item(MenuCommand.MonitorCurrentApp, "Monitorar o app atual", state is MonitorState.Waiting),
            new MenuEntry.Item(MenuCommand.IgnoreGame, "Ignorar este jogo", GameOf(state) is not null),
            new MenuEntry.Separator(),
            new MenuEntry.Item(MenuCommand.OpenLastReport, "Abrir último relatório", hasReport),
            new MenuEntry.Item(MenuCommand.Settings, "Configurações…"),
            new MenuEntry.Separator(),
            new MenuEntry.Item(MenuCommand.Quit, "Sair do Kiwi"),
        ];
    }

    // The choice is confirmed at first; after that the time says more.
    private static string Detail(MonitorState.Measuring measuring)
    {
        var active = measuring.ActiveTime();
        return measuring.ChosenByUser && active < TimeSpan.FromMinutes(1)
            ? "Você escolheu este app. O Kiwi vai lembrar."
            : ActiveTime(active);
    }

    public static string ActiveTime(TimeSpan time)
    {
        var minutes = (long)time.TotalMinutes;
        var text = minutes < 1 ? "Menos de 1 min"
            : minutes < 60 ? $"{minutes} min"
            : $"{minutes / 60} h {minutes % 60:00} min";
        return $"{text} de jogo ativo";
    }
}
