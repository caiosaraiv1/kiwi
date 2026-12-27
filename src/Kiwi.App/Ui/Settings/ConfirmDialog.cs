using System.Drawing;
using System.Windows.Forms;

namespace Kiwi.App.Ui.Settings;

/// <summary>The question asked before measuring an online game, over the dimmed window.</summary>
internal static class ConfirmDialog
{
    public static bool Ask(Form owner, Theme theme, string game)
    {
        using var scrim = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ShowInTaskbar = false,
            BackColor = Color.FromArgb(0x1A, 0x1C, 0x16),
            Opacity = 0.3,
            Bounds = owner.RectangleToScreen(owner.ClientRectangle),
            AutoScaleMode = AutoScaleMode.None,
        };
        using var dialog = Build(theme, game);
        dialog.Location = new Point(
            owner.Left + (owner.Width - dialog.Width) / 2,
            owner.Top + (owner.Height - dialog.Height) / 2 - theme.Px(16));
        scrim.Show(owner);
        try
        {
            return dialog.ShowDialog(scrim) == DialogResult.OK;
        }
        finally
        {
            scrim.Close();
            owner.Activate();
        }
    }

    private static DialogForm Build(Theme theme, string game)
    {
        var dialog = new DialogForm(theme) { Text = $"Medir {game}?" };
        var width = theme.Px(392);
        var y = theme.Px(24);

        Add(dialog.Text, theme.Title, theme.Px(30));
        y += theme.Px(12);
        Add("O Kiwi vai usar o modo seguro: mede só o FPS, a placa de vídeo e a memória, sem consultar o processador.", theme.Body);
        y += theme.Px(12);
        Add("Isso reduz o risco com sistemas antitrapaça, mas não o elimina. A decisão é sua.", theme.Body);
        y += theme.Px(24);

        var cancel = new KiwiButton(theme, "Cancelar") { DialogResult = DialogResult.Cancel };
        var accept = new KiwiButton(theme, "Ativar modo seguro", primary: true) { DialogResult = DialogResult.OK };
        cancel.Place(theme.Px(152), y, theme.Px(90));
        accept.Place(theme.Px(250), y, theme.Px(166));
        dialog.Controls.Add(cancel);
        dialog.Controls.Add(accept);
        dialog.CancelButton = cancel;
        // The focus starts on the choice that changes nothing.
        dialog.ActiveControl = cancel;
        dialog.ClientSize = new Size(theme.Px(440), y + theme.Px(56));
        return dialog;

        void Add(string text, Font font, int height = 0)
        {
            if (height == 0)
            {
                height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height;
            }

            dialog.Controls.Add(new Label
            {
                Text = text,
                Font = font,
                ForeColor = theme.Ink,
                UseMnemonic = false,
                AutoEllipsis = true,
                Bounds = new Rectangle(theme.Px(21), y, width + theme.Px(6), height),
            });
            y += height;
        }
    }

    private sealed class DialogForm : Form
    {
        private readonly Theme _theme;

        public DialogForm(Theme theme)
        {
            _theme = theme;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = theme.Background;
            AccessibleRole = AccessibleRole.Dialog;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var round = 2;
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            var border = ColorTranslator.ToWin32(_theme.Line);
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));
        }
    }
}
