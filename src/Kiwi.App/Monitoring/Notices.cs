using System.Globalization;
using Kiwi.Core.Models;

namespace Kiwi.App.Monitoring;

/// <summary>The notifications, in the words of the design.</summary>
internal static class Notices
{
    public static Notice Ready(SessionAnalysis analysis, string reportPath)
    {
        var summary = analysis.Summary;
        var fps = Math.Round(summary.AverageFps, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
        var text = summary.FrameCount == 0
            ? "Não há quadros do jogo em primeiro plano para analisar."
            : $"FPS médio de {fps}. " + (analysis.Suggestions.Count == 0 ? "Nenhum ajuste sugerido." : analysis.Suggestions[0].Kind switch
            {
                SuggestionKind.GpuLimit => "A placa de vídeo foi o limite em parte da sessão.",
                // The analysis only suspects the processor.
                SuggestionKind.PossibleCpuLimit => "O processador pode ter sido o limite em parte da sessão.",
                SuggestionKind.Overheating => "Há sinais de aquecimento.",
                SuggestionKind.Stutter => "O jogo teve travadinhas.",
                SuggestionKind.Headroom => "Há folga para aumentar a qualidade gráfica.",
                _ => "O relatório traz uma sugestão.",
            });
        return new Notice($"{summary.Info.Game.Name}: relatório pronto", text, reportPath);
    }

    public static Notice Recovered(SessionInfo info, TimeSpan duration, string reportPath) => new(
        $"Sessão de {info.Game.Name} recuperada",
        $"A medição foi interrompida. O relatório vai até as {Clock(info.StartedAt + duration)}.",
        reportPath);

    /// <summary>The measurement stopped, and what there is will still make a report.</summary>
    public static Notice StoppedAndKept(SessionInfo info, TimeSpan duration) => new(
        $"A medição de {info.Game.Name} parou",
        $"O que foi medido até as {Clock(info.StartedAt + duration)} está salvo e vai entrar no relatório.");

    /// <param name="started">Whether any frame was measured before it failed.</param>
    public static Notice Failed(Game game, bool started, string reason) =>
        new($"A medição de {game.Name} {(started ? "parou" : "não começou")}", reason);

    public static Notice DiskFailed(Game game) =>
        new($"A medição de {game.Name} parou", "Não foi possível gravar no disco. Verifique o espaço livre.");

    public static Notice ReportFailed(Game game) => new(
        $"Não foi possível criar o relatório de {game.Name}",
        "Os dados estão salvos. O Kiwi tenta de novo na próxima vez que for aberto.");

    private static string Clock(DateTimeOffset time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
