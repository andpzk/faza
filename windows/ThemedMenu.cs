using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Меню значка біля годинника в стилі картки.
internal sealed class ThemedMenu : ContextMenuStrip
{
    private readonly float scale = Flyout.GetDpiForSystem() / 96f;
    private readonly bool highContrast = SystemInformation.HighContrast;
    private readonly Font iconFont;

    internal ThemedMenu()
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

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        Theme.Refresh();
        BackColor = highContrast ? SystemColors.Menu : Theme.Colors.Surface;
        base.OnOpening(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.RoundCorners(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) iconFont.Dispose();
        base.Dispose(disposing);
    }

    private sealed class Painter : SurfaceRenderer
    {
        private readonly ThemedMenu menu;

        internal Painter(ThemedMenu menu) { this.menu = menu; }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var left = menu.Px(6) - e.Item.Bounds.X;
            var bounds = new RectangleF(left, menu.Px(1), e.ToolStrip.Width - menu.Px(12) - 1f, e.Item.Height - menu.Px(2));
            using (var shape = Flyout.Rounded(bounds, menu.Px(6)))
            using (var brush = new SolidBrush(Theme.Colors.Hover)) e.Graphics.FillPath(brush, shape);
        }

        // Значок і текст малюються разом, щоб стояти на одній лінії.
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Стрілку підменю WinForms теж пропонує намалювати як текст - це не наш підпис.
            if (e.Text != e.Item.Text) return;
            var colors = Theme.Colors;
            var ink = e.Item.Enabled ? colors.Ink : colors.Muted;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            TextRenderer.DrawText(e.Graphics, e.Item.Tag as string, menu.iconFont,
                new Rectangle(menu.Px(14), 0, menu.Px(24), e.Item.Height), e.Item.Enabled ? colors.Accent : colors.Muted, flags);
            TextRenderer.DrawText(e.Graphics, e.Item.Text, e.TextFont,
                new Rectangle(menu.Px(46), 0, e.Item.Width - menu.Px(50), e.Item.Height), ink, flags | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Colors.Muted;
            // Без цього стрілка стає посеред пункту: ширину меню задано вручну.
            e.ArrowRectangle = new Rectangle(e.Item.Width - menu.Px(26), 0, menu.Px(16), e.Item.Height);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Colors.Border))
                e.Graphics.DrawLine(pen, menu.Px(10), e.Item.Height / 2, e.Item.Width - menu.Px(10), e.Item.Height / 2);
        }
    }
}
