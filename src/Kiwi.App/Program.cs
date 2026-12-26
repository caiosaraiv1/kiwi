using Kiwi.App.Monitoring;
using Kiwi.App.Ui;
using Kiwi.Capture;
using Kiwi.Core.Analysis;
using Kiwi.Detection;
using Kiwi.Report;
using Kiwi.Sensors;
using Kiwi.Storage;

namespace Kiwi.App;

internal static class Program
{
    // Synchronous, because after an await the thread would no longer be the STA one.
    [STAThread]
    private static void Main()
    {
        // Also protects the data: a second Kiwi would take the session being recorded for an interrupted one.
        using var mutex = new Mutex(true, AppPaths.InstanceName, out var first);
        if (!first)
        {
            if (!TrayApp.ShowSettingsOfRunningInstance())
                TrayApp.ShowError("O Kiwi ainda está encerrando. Tente de novo em alguns segundos.");
            return;
        }

        try
        {
            Run();
        }
        catch (Exception e)
        {
            new ErrorLog(AppPaths.Log).Write("Kiwi", e);
            TrayApp.ShowError($"O Kiwi precisou fechar.\n\n{e.Message}");
        }
    }

    private static void Run()
    {
        var presentMon = Path.Combine(AppContext.BaseDirectory, "PresentMon.exe");
        if (!File.Exists(presentMon))
        {
            TrayApp.ShowError("Falta o PresentMon.exe na pasta do Kiwi. Sem ele, não dá para medir o FPS.\n\n"
                + "Baixe com scripts/get-presentmon.ps1 e compile o Kiwi de novo.");
            return;
        }

        using var database = new KiwiDatabase(AppPaths.Database);
        var detector = new GameDetector(database);
        var monitor = new GameMonitor(
            detector, new PresentMonFrameCapture(presentMon), new SensorReaderFactory(), database, database,
            new SessionAnalyzer(), new HtmlReportGenerator(), AppPaths.Reports, TimeProvider.System);
        var tray = new TrayApp(monitor, database, detector.IsOnline, AppPaths.Reports);
        if (database.SetAsidePath is { } aside)
        {
            tray.Notify(new Notice("O histórico não pôde ser lido",
                $"O Kiwi começou um novo. O antigo está guardado como {Path.GetFileName(aside)}."));
        }

        using var quit = new CancellationTokenSource();
        var monitoring = monitor.RunAsync(quit.Token);
        try
        {
            tray.Run();
        }
        finally
        {
            // Ends the session in progress, report included, before the database closes.
            quit.Cancel();
            monitoring.GetAwaiter().GetResult();
        }
    }
}
