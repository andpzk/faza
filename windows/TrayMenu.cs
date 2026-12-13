using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Меню значка біля годинника в стилі картки; темне або світле, як у Windows.
internal sealed class TrayMenu : ContextMenuStrip
{
    private sealed class Palette
    {
        internal Color Back, Edge, Hover, Ink, Muted, Accent;
    }

    private static readonly Palette Dark = new Palette
    {
        Back = Color.FromArgb(19, 29, 43), Edge = Color.FromArgb(61, 79, 99), Hover = Color.FromArgb(35, 52, 72),
        Ink = Color.FromArgb(246, 247, 251), Muted = Color.FromArgb(140, 151, 170), Accent = Color.FromArgb(114, 198, 157)
    };
    private static readonly Palette Light = new Palette
    {
        Back = Color.FromArgb(250, 251, 253), Edge = Color.FromArgb(214, 220, 228), Hover = Color.FromArgb(232, 237, 244),
        Ink = Color.FromArgb(22, 30, 42), Muted = Color.FromArgb(128, 137, 150), Accent = Color.FromArgb(27, 130, 88)
    };

    // Перевірки підставляють свою тему.
    internal Func<bool> IsLight = SystemUsesLightTheme;

    private readonly float scale = Flyout.GetDpiForSystem() / 96f;
    private readonly bool highContrast = SystemInformation.HighContrast;
    private readonly Font iconFont;
    private Palette colors = Dark;

    internal TrayMenu()
    {
        ShowImageMargin = false;
        iconFont = new Font("Segoe MDL2 Assets", 10.5f);
        if (highContrast)
        {
            // Системному меню потрібне поле для позначки ввімкнених пунктів.
            ShowCheckMargin = true;
            return;
        }

        Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 10f);
        // Ширину пунктів WinForms рахує з тексту, тому мінімум задається самому меню.
        MinimumSize = new Size(Px(252), 0);
        Padding = new Padding(Px(6));
        Renderer = new Painter(this);
    }

    // glyph - значок зі шрифту Segoe MDL2 Assets.
    internal ToolStripMenuItem Add(string text, char glyph, EventHandler click)
    {
        var item = new ToolStripMenuItem(text, null, click) { Tag = glyph.ToString() };
        if (!highContrast)
        {
            item.AutoSize = false;
            item.Size = new Size(Px(244), Px(36));
        }
        Items.Add(item);
        return item;
    }

    internal void AddSeparator()
    {
        var line = new ToolStripSeparator();
        if (!highContrast)
        {
            line.AutoSize = false;
            line.Size = new Size(Px(244), Px(9));
        }
        Items.Add(line);
    }

    private int Px(int size) { return (int)Math.Round(size * scale); }

    private static bool SystemUsesLightTheme()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
        {
            var value = key == null ? null : key.GetValue("AppsUseLightTheme");
            return value is int && (int)value != 0;
        }
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        // Тема читається щоразу: її можуть змінити, поки застосунок працює.
        colors = IsLight() ? Light : Dark;
        BackColor = highContrast ? SystemColors.Menu : colors.Back;
        base.OnOpening(e);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Заокруглені кути Windows 11; старіші системи повертають помилку, і кути лишаються прямими.
        var round = 2;
        DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) iconFont.Dispose();
        base.Dispose(disposing);
    }

    private sealed class Painter : ToolStripRenderer
    {
        private readonly TrayMenu menu;

        internal Painter(TrayMenu menu) { this.menu = menu; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(menu.colors.Back);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(.5f, .5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f);
            using (var shape = Flyout.Rounded(bounds, menu.Px(8)))
            using (var pen = new Pen(menu.colors.Edge)) e.Graphics.DrawPath(pen, shape);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var left = menu.Px(6) - e.Item.Bounds.X;
            var bounds = new RectangleF(left, menu.Px(1), e.ToolStrip.Width - menu.Px(12) - 1f, e.Item.Height - menu.Px(2));
            using (var shape = Flyout.Rounded(bounds, menu.Px(6)))
            using (var brush = new SolidBrush(menu.colors.Hover)) e.Graphics.FillPath(brush, shape);
        }

        // Значок і текст малюються разом, щоб стояти на одній лінії.
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var colors = menu.colors;
            var ink = e.Item.Enabled ? colors.Ink : colors.Muted;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            TextRenderer.DrawText(e.Graphics, e.Item.Tag as string, menu.iconFont,
                new Rectangle(menu.Px(14), 0, menu.Px(24), e.Item.Height), e.Item.Enabled ? colors.Accent : colors.Muted, flags);
            TextRenderer.DrawText(e.Graphics, e.Item.Text, e.TextFont,
                new Rectangle(menu.Px(46), 0, e.Item.Width - menu.Px(50), e.Item.Height), ink, flags | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(menu.colors.Edge))
                e.Graphics.DrawLine(pen, menu.Px(10), e.Item.Height / 2, e.Item.Width - menu.Px(10), e.Item.Height / 2);
        }
    }
}
