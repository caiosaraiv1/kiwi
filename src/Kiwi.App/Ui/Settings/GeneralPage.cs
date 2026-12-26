using System.Drawing;
using System.Windows.Forms;
using Kiwi.Core.Contracts;
using Microsoft.Win32;

namespace Kiwi.App.Ui.Settings;

/// <summary>The "Geral" tab.</summary>
internal sealed class GeneralPage : Page
{
    private readonly Label _targetTitle;
    private readonly Label _targetText;
    private readonly FpsStepper _target;
    private readonly Label _temperatureTitle;
    private readonly Label _temperatureState;
    private readonly Label _temperatureText;
    private readonly KiwiButton? _pawnIo;
    private readonly Label _dataTitle;
    private readonly Label _dataText;
    private readonly KiwiButton _folder;
    private int _temperatureEnd;

    public GeneralPage(Theme theme, IGameSettingsStore settings, string reportsFolder)
        : base(theme)
    {
        _targetTitle = AddLabel("Meta padrão", theme.Strong, theme.Ink);
        _targetText = AddLabel("Vale para jogos novos. Você pode mudar em cada jogo.", theme.Small, theme.Secondary);
        _target = new FpsStepper(theme, "meta padrão de FPS", (int)Math.Round(settings.DefaultTargetFps), editable: true);
        _target.Committed += value => settings.DefaultTargetFps = value;
        Items.Add(_target);

        var installed = PawnIoInstalled();
        _temperatureTitle = AddLabel("Temperatura do processador", theme.Strong, theme.Ink);
        _temperatureState = AddLabel(installed ? "Disponível" : "Indisponível", theme.Body, theme.Ink);
        _temperatureText = AddLabel(
            installed
                ? "O driver PawnIO está instalado. O Kiwi lê a temperatura do processador,\nexceto em jogos online, que são medidos no modo seguro."
                : "Para ler a temperatura do processador, o Kiwi precisa do driver PawnIO. Ele é opcional:\nsem ele, o resto funciona e o relatório omite esse dado.",
            theme.Small, theme.Secondary, ContentAlignment.TopLeft);
        if (!installed)
        {
            _pawnIo = new KiwiButton(theme, "Ver como instalar o PawnIO");
            _pawnIo.Click += (_, _) => Shell.Open(Shell.PawnIoPage);
            Items.Add(_pawnIo);
        }

        _dataTitle = AddLabel("Dados", theme.Strong, theme.Ink);
        _dataText = AddLabel(
            "Os quadros de cada sessão são apagados após 30 dias. Os resumos ficam guardados.", theme.Small, theme.Secondary);
        _folder = new KiwiButton(theme, "Abrir pasta dos relatórios");
        _folder.Click += (_, _) => Shell.OpenFolder(reportsFolder);
        Items.Add(_folder);
        Rearrange();
    }

    /// <summary>
    /// The same test LibreHardwareMonitor makes, without loading it or touching the driver: the uninstall
    /// entry that the PawnIO setup writes.
    /// </summary>
    private static bool PawnIoInstalled() =>
        new[] { RegistryView.Registry64, RegistryView.Registry32 }.Any(view =>
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return key?.GetValue("DisplayVersion") is not null;
        });

    protected override int Arrange(int width, int viewHeight)
    {
        if (_folder is null)
        {
            return 0;
        }

        var left = Theme.Px(49);
        var right = width - left;
        // On a narrow window the buttons go below their texts.
        var narrow = right - left < Theme.Px(800);

        Row(_targetTitle, 36, right - left - 180);
        Row(_targetText, 61, right - left - 180);
        _target.SetBounds(right - Theme.Px(146), Theme.Px(42), Theme.Px(146), Theme.Px(32));

        // The texts stop before the column of the buttons.
        var textWidth = narrow ? right - left : Theme.Px(600);
        Row(_temperatureTitle, 128, textWidth);
        Row(_temperatureState, 150, textWidth);
        var textHeight = TextRenderer.MeasureText(_temperatureText.Text, _temperatureText.Font,
            new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak).Height + Theme.Px(4);
        Place(_temperatureText, left, Theme.Px(172), textWidth, textHeight);
        var y = Theme.Px(172) + textHeight;
        if (_pawnIo is not null)
        {
            _pawnIo.Place(narrow ? left : right - Theme.Px(214), narrow ? y + Theme.Px(8) : Theme.Px(154), Theme.Px(214));
            y += narrow ? Theme.Px(40) : 0;
        }

        _temperatureEnd = y + Theme.Px(24);
        Place(_dataTitle, left, _temperatureEnd, textWidth, Theme.Px(20));
        var dataTextHeight = TextRenderer.MeasureText(_dataText.Text, _dataText.Font,
            new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak).Height + Theme.Px(2);
        Place(_dataText, left, _temperatureEnd + Theme.Px(24), textWidth, dataTextHeight);
        var buttonY = narrow ? _temperatureEnd + Theme.Px(32) + dataTextHeight : _temperatureEnd + Theme.Px(6);
        _folder.Place(narrow ? left : right - Theme.Px(199), buttonY, Theme.Px(199));
        return buttonY + Theme.Px(64);

        void Row(Label label, int top, int rowWidth) => Place(label, left, Theme.Px(top), rowWidth, Theme.Px(20));
    }

    protected override void PaintContent(Graphics graphics, int width)
    {
        var left = Theme.Px(49);
        Theme.HorizontalLine(graphics, left, width - left, Theme.Px(101));
        Theme.HorizontalLine(graphics, left, width - left, _temperatureEnd - Theme.Px(14));
    }
}
