using Kiwi.App.Ui;
using Kiwi.Core.Models;

namespace Kiwi.App.Tests.Ui;

public class TrayTextTests
{
    private static readonly Game Rdr2 = new(@"C:\Games\RDR2.exe", "Red Dead Redemption 2");

    private static MonitorState Measuring() =>
        new MonitorState.Measuring(Rdr2, () => new TimeSpan(1, 4, 30), ChosenByUser: false);

    [Fact]
    public void WaitingOffersToMonitorTheCurrentApp()
    {
        var menu = TrayText.Menu(new MonitorState.Waiting(), hasReport: false);

        Assert.Equal(new MenuEntry.Header("Aguardando um jogo", "A medição começa sozinha"), menu[0]);
        Assert.Equal(
            [
                new(MenuCommand.MonitorCurrentApp, "Monitorar o app atual"),
                new(MenuCommand.IgnoreGame, "Ignorar este jogo", Enabled: false),
                new(MenuCommand.OpenLastReport, "Abrir último relatório", Enabled: false),
                new(MenuCommand.Settings, "Configurações…"),
                new MenuEntry.Item(MenuCommand.Quit, "Sair do Kiwi"),
            ],
            menu.OfType<MenuEntry.Item>());
    }

    [Fact]
    public void MeasuringShowsTheActiveTimeAndAllowsIgnoring()
    {
        var menu = TrayText.Menu(Measuring(), hasReport: true);
        var items = menu.OfType<MenuEntry.Item>().ToList();

        Assert.Equal(new MenuEntry.Header("Medindo Red Dead Redemption 2", "1 h 04 min de jogo ativo"), menu[0]);
        Assert.False(items[0].Enabled);
        Assert.True(items[1].Enabled);
        Assert.True(items[2].Enabled);
    }

    [Fact]
    public void MeasuringAnAppTheUserChoseSaysSoInTheFirstMinute()
    {
        static string Detail(int seconds) => Assert.IsType<MenuEntry.Header>(TrayText.Menu(
            new MonitorState.Measuring(Rdr2, () => TimeSpan.FromSeconds(seconds), ChosenByUser: true), hasReport: true)[0]).Detail;

        Assert.Equal("Você escolheu este app. O Kiwi vai lembrar.", Detail(59));
        Assert.Equal("1 min de jogo ativo", Detail(60));
    }

    [Fact]
    public void DisabledOnlineGameOffersToEnableItInPlaceOfMonitoring()
    {
        var state = new MonitorState.OnlineDisabled(new Game(@"C:\Games\Overwatch.exe", "Overwatch 2"));
        var menu = TrayText.Menu(state, hasReport: true);

        Assert.Equal(
            new MenuEntry.Header("Overwatch 2 não está sendo medido", "Jogos online ficam desligados até você ativar"), menu[0]);
        Assert.Equal(new MenuEntry.Item(MenuCommand.EnableOnlineGame, "Ativar para este jogo…"), menu[2]);
        Assert.DoesNotContain(menu, entry => entry is MenuEntry.Item { Command: MenuCommand.MonitorCurrentApp });
        Assert.Equal(TrayState.NotMeasuring, TrayText.IconOf(state));
        Assert.Equal("Kiwi: Overwatch 2 não está sendo medido", TrayText.Tooltip(state));
    }

    [Theory]
    [InlineData(0, 0, "Menos de 1 min de jogo ativo")]
    [InlineData(0, 7, "7 min de jogo ativo")]
    [InlineData(1, 4, "1 h 04 min de jogo ativo")]
    [InlineData(26, 0, "26 h 00 min de jogo ativo")]
    public void ActiveTimeIsWrittenOut(int hours, int minutes, string expected) =>
        Assert.Equal(expected, TrayText.ActiveTime(new TimeSpan(hours, minutes, 59)));
}
