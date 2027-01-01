using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Flyout : Form
{
    private const int CardWidth = 400;
    private const int Inset = 18;
    private const int ContentWidth = CardWidth - Inset * 2;
    private const int RegionTitleMaxWidth = 185;
    private const int UpdateRowTop = 40;
    private const int UpdateRowHeight = 25;
    private const int ChartTop = 165;
    private const string DropdownMark = " ▾";
    internal static Color Ink { get { return SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Colors.Ink; } }
    internal static Color Muted { get { return SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Colors.Muted; } }
    private readonly float dpiScale;
    private readonly bool demo;
    private readonly List<Font> fonts = new List<Font>();
    private readonly ToolTip tips = new ThemedToolTip();
    private readonly GroupPicker groupPicker = new GroupPicker();
    private bool appliedLight = Theme.IsLight;
    private readonly Label badge;
    private readonly Label statusBolt;
    private readonly Label checkedAt;
    private readonly Label headline;
    private readonly Label value;
    private readonly Label detail;
    private readonly Font regionFont;
    private readonly Font compactRegionFont;
    private readonly LinkLabel region;
    private readonly LinkLabel groups;
    private readonly GlassButton refresh;
    private readonly Timeline today;
    private readonly Timeline tomorrow;

    internal RegionSelection Selection { get; private set; }
    internal event EventHandler SelectionChanged;
    internal event EventHandler RefreshRequested;
    internal event EventHandler RegionRequested;
    internal bool CanRefresh { set { refresh.Enabled = value; } }

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForSystem();

    internal Flyout(bool demo, Icon icon, RegionSelection selection)
    {
        this.demo = demo;
        Selection = selection;
        dpiScale = GetDpiForSystem() / 96f;
        SuspendLayout();
        Text = demo ? Widget.AppName + " · Демонстрація" : Widget.AppName;
        Icon = icon;
        BackColor = Theme.Colors.Card[2];
        ForeColor = Ink;
        Font = MakeFont("Segoe UI", 9);
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;

        regionFont = MakeFont("Segoe UI Semibold", 10.5f);
        compactRegionFont = MakeFont("Segoe UI Semibold", 9.5f);
        region = AddMenuText(regionFont, 13, 27);
        region.LinkClicked += delegate
        {
            var handler = RegionRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        };
        groups = AddMenuText(Font, UpdateRowTop, UpdateRowHeight);
        groups.LinkClicked += delegate
        {
            groupPicker.Open(groups, new Point(0, groups.Height + Px(4)), Selection.Region.Groups, Selection.Group,
                name => Choose(new RegionSelection(Selection.Region, name)));
        };
        UpdateSelection();

        badge = AddLabel("", MakeFont("Segoe UI Semibold", 10), Ink, ContentAlignment.MiddleRight, 157, 16, 225, 23);
        statusBolt = AddLabel("⚡︎", badge.Font, Ink, ContentAlignment.MiddleCenter, 137, 16, 19, 23);
        checkedAt = AddLabel("", Font, Muted, ContentAlignment.MiddleRight, CardWidth - Inset, UpdateRowTop, 0, UpdateRowHeight);
        refresh = AddButton("↻", "Оновити графік", CardWidth - Inset - UpdateRowHeight,
            UpdateRowTop, UpdateRowHeight, UpdateRowHeight);
        refresh.Click += delegate
        {
            var handler = RefreshRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        };
        refresh.Enabled = !demo;

        headline = AddLabel("", MakeFont("Segoe UI", 9.5f), Muted, ContentAlignment.MiddleCenter, Inset, 75, ContentWidth, 20);
        value = AddLabel("", MakeFont("Segoe UI Semibold", 24), Ink, ContentAlignment.MiddleCenter, Inset, 94, ContentWidth, 45);
        detail = AddLabel("", MakeFont("Segoe UI", 9), Muted, ContentAlignment.MiddleCenter, Inset, 136, ContentWidth, 19);

        var axisFont = MakeFont("Segoe UI", 8.5f);
        today = new Timeline("Сьогодні", axisFont, dpiScale);
        tomorrow = new Timeline("Завтра", axisFont, dpiScale);
        today.ToggleRequested += delegate { ToggleSummary(today); };
        tomorrow.ToggleRequested += delegate { ToggleSummary(tomorrow); };
        VisibleChanged += delegate { if (!Visible) ToggleSummary(null); };
        Controls.Add(today);
        Controls.Add(tomorrow);
        KeyDown += delegate(object sender, KeyEventArgs args)
        {
            if (args.KeyCode == Keys.Escape && !groupPicker.Visible)
            {
                Hide();
                args.SuppressKeyPress = true;
            }
        };
        Deactivate += delegate { if (!groupPicker.Visible) Hide(); };
        FormClosing += delegate(object sender, FormClosingEventArgs args)
        {
            if (args.CloseReason != CloseReason.UserClosing) return;
            args.Cancel = true;
            Hide();
        };
        ArrangeCharts(false);
        ResumeLayout(false);
    }

    private int Px(int size) { return (int)Math.Round(size * dpiScale); }

    private Rectangle Box(int x, int y, int width, int height)
    {
        return new Rectangle(Px(x), Px(y), Px(width), Px(height));
    }

    private Font MakeFont(string family, float size)
    {
        var font = new Font(family, size);
        fonts.Add(font);
        return font;
    }

    private Label AddLabel(string text, Font font, Color color, ContentAlignment alignment, int x, int y, int width, int height)
    {
        var label = new Label { Text = text, Font = font, ForeColor = color, TextAlign = alignment, UseMnemonic = false,
            BackColor = Color.Transparent, Bounds = Box(x, y, width, height) };
        Controls.Add(label);
        return label;
    }

    private GlassButton AddButton(string text, string accessible, int x, int y, int width, int height)
    {
        var button = new GlassButton { Text = text, AccessibleName = accessible, Bounds = Box(x, y, width, height) };
        tips.SetToolTip(button, accessible);
        Controls.Add(button);
        return button;
    }

    private LinkLabel AddMenuText(Font font, int y, int height)
    {
        var link = new LinkLabel
        {
            Bounds = Box(Inset, y, 0, height),
            Font = font,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            LinkBehavior = LinkBehavior.NeverUnderline,
            LinkColor = Ink,
            ActiveLinkColor = Ink,
            VisitedLinkColor = Ink,
            DisabledLinkColor = Ink,
            UseMnemonic = false,
            Enabled = !demo
        };
        Controls.Add(link);
        return link;
    }

    internal void Choose(RegionSelection choice)
    {
        if (choice.Key == Selection.Key) return;
        Selection = choice;
        UpdateSelection();
        var handler = SelectionChanged;
        if (handler != null) handler(this, EventArgs.Empty);
    }

    // Перефарбовує картку після зміни теми.
    private void ApplyTheme()
    {
        appliedLight = Theme.IsLight;
        BackColor = Theme.Colors.Card[2];
        ForeColor = value.ForeColor = Ink;
        headline.ForeColor = checkedAt.ForeColor = Muted;
        foreach (var link in new[] { region, groups })
            link.LinkColor = link.ActiveLinkColor = link.VisitedLinkColor = link.DisabledLinkColor = Ink;
        Invalidate(true);
    }

    private void UpdateSelection()
    {
        region.Text = Selection.Region.Name + DropdownMark;
        region.AccessibleName = Selection.Region.Name + ". Вибрати місто або область";
        region.Font = regionFont;
        if (region.GetPreferredSize(Size.Empty).Width > Px(RegionTitleMaxWidth))
            region.Font = compactRegionFont;
        region.Width = region.GetPreferredSize(Size.Empty).Width;
        groups.Text = Selection.Group + " група" + DropdownMark;
        groups.AccessibleName = "Група " + Selection.Group + ". Вибрати іншу групу";
        groups.Width = groups.GetPreferredSize(Size.Empty).Width;
    }

    private void ToggleSummary(Timeline selected)
    {
        today.Expanded = selected == today && !today.Expanded;
        tomorrow.Expanded = selected == tomorrow && !tomorrow.Expanded;
        ArrangeCharts(tomorrow.Requested);
    }

    private void ArrangeCharts(bool hasTomorrow)
    {
        tomorrow.Requested = hasTomorrow;
        today.Bounds = new Rectangle(Px(Inset), Px(ChartTop), Px(ContentWidth), today.ChartHeight);
        tomorrow.Bounds = new Rectangle(today.Left, today.Bottom + Px(12), today.Width, tomorrow.ChartHeight);
        tomorrow.Visible = hasTomorrow;
        ClientSize = new Size(Px(CardWidth), (hasTomorrow ? tomorrow.Bottom : today.Bottom) + Px(12));
        Invalidate();
    }

    internal void Present(Schedule.Indicator current, ScheduleDay first, ScheduleDay next, DateTime now, bool loading)
    {
        if (appliedLight != Theme.IsLight) ApplyTheme();
        var badgeText = current.Icon == '+' ? "Є світло" : current.Icon == '-' ? "Відключення" :
            current.Icon == '!' ? "Скоро відключення" : current.Icon == '~' ? "Можливе заживлення" : "Немає даних";
        if (first != null && first.Emergency) badgeText = "Аварійний режим";
        if (loading) badgeText = "Оновлення";
        if (badge.Text != badgeText)
        {
            badge.Text = badgeText;
            var textWidth = TextRenderer.MeasureText(badgeText, badge.Font).Width;
            badge.SetBounds(Px(CardWidth - Inset) - textWidth, badge.Top, textWidth, badge.Height);
            statusBolt.Left = badge.Left - statusBolt.Width - Px(3);
        }
        statusBolt.Visible = !loading && current.Icon != '?';
        statusBolt.ForeColor = SystemInformation.HighContrast ? Ink : Theme.StatusInk(current.Icon == '~' ? '+' : current.Icon);
        badge.ForeColor = current.Icon == '?' || SystemInformation.HighContrast ? Muted : Theme.StatusInk(current.Icon);
        SetText(headline, loading ? "Чернівціобленерго" : current.Headline);
        SetText(value, loading ? "Оновлюємо графік" : current.Value);
        SetText(detail, loading ? "" : current.Detail);
        detail.ForeColor = current.Icon == '!' && !SystemInformation.HighContrast ? Theme.StatusInk('!') : Muted;

        var available = first ?? next;
        var checkedLabel = "";
        var checkedDescription = "";
        if (!demo && available != null)
        {
            var time = available.Checked.ToString(available.Checked.Date == now.Date ? "HH:mm" : "dd.MM HH:mm", CultureInfo.InvariantCulture);
            checkedLabel = time;
            checkedDescription = available.Source + " · перевірено " + time;
        }
        if (checkedAt.AccessibleName != checkedDescription)
        {
            checkedAt.AccessibleName = checkedDescription;
            tips.SetToolTip(checkedAt, checkedDescription);
        }
        if (checkedAt.Text != checkedLabel)
        {
            checkedAt.Text = checkedLabel;
            var textWidth = TextRenderer.MeasureText(checkedLabel, checkedAt.Font).Width;
            checkedAt.SetBounds(Px(CardWidth - Inset) - textWidth, checkedAt.Top, textWidth, checkedAt.Height);
            refresh.Left = checkedAt.Left - refresh.Width - (textWidth == 0 ? 0 : Px(4));
        }
        today.UpdateDay(first, now.Date, (int)now.TimeOfDay.TotalMinutes);
        tomorrow.UpdateDay(next, now.Date.AddDays(1), -1);
        if (tomorrow.Requested != (next != null) || today.Height != today.ChartHeight || tomorrow.Height != tomorrow.ChartHeight)
            ArrangeCharts(next != null);
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    protected override CreateParams CreateParams
    {
        get { var parameters = base.CreateParams; parameters.ClassStyle |= 0x00020000; return parameters; }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        if (dpiScale > 0 && Width > 0 && Height > 0)
            using (var edge = Rounded(new RectangleF(0, 0, Width, Height), Px(23))) Region = new Region(edge);
        base.OnSizeChanged(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
    }

    private void PaintSurface(Graphics canvas)
    {
        var bounds = ClientRectangle;
        if (bounds.Width < 2 || bounds.Height < 2) return;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        if (SystemInformation.HighContrast) canvas.FillRectangle(SystemBrushes.Window, bounds);
        else
        {
            var card = Theme.Colors.Card;
            using (var glass = new LinearGradientBrush(bounds, card[2], card[2], 39f))
            {
                glass.InterpolationColors = new ColorBlend { Positions = new[] { 0f, 0.30f, 0.65f, 1f }, Colors = card };
                canvas.FillRectangle(glass, bounds);
            }
            using (var reflection = new GraphicsPath())
            {
                reflection.AddEllipse(-bounds.Width * .48f, -bounds.Height * .42f, bounds.Width * 1.48f, bounds.Height * .73f);
                using (var highlight = new PathGradientBrush(reflection))
                {
                    highlight.CenterColor = Color.FromArgb(45, 211, 235, 251);
                    highlight.SurroundColors = new[] { Color.Transparent };
                    canvas.FillPath(highlight, reflection);
                }
            }
        }
        using (var edge = Rounded(new RectangleF(.5f, .5f, bounds.Width - 1f, bounds.Height - 1f), Px(23)))
        using (var stroke = new Pen(SystemInformation.HighContrast ? Ink : Theme.Colors.CardEdge)) canvas.DrawPath(stroke, edge);
    }

    internal static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var curve = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        curve.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        curve.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        curve.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        curve.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        curve.CloseFigure();
        return curve;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        tips.Dispose();
        groupPicker.Dispose();
        foreach (var font in fonts) font.Dispose();
    }

    private sealed class GlassButton : Button
    {
        private bool hovered;

        internal GlassButton()
        {
            FlatStyle = FlatStyle.Flat;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var canvas = e.Graphics;
            var card = Parent as Flyout;
            if (card != null)
            {
                // Paint only the glass surface. Transparent WinForms buttons can copy nearby controls during redraws.
                var original = canvas.Save();
                canvas.TranslateTransform(-Left, -Top);
                card.PaintSurface(canvas);
                canvas.Restore(original);
            }
            else canvas.Clear(Theme.Colors.Card[2]);
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(1, 1, Width - 2, Height - 2);
            using (var capsule = Rounded(rect, Height / 2f))
            using (var surface = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Control :
                Color.FromArgb(Enabled && hovered ? 46 : 20, Theme.Colors.Tint)))
            using (var border = new Pen((Focused && ShowFocusCues) || SystemInformation.HighContrast ? Ink : Color.FromArgb(34, Theme.Colors.Tint)))
            {
                canvas.FillPath(surface, capsule);
                canvas.DrawPath(border, capsule);
            }
            var ink = Enabled ? Ink : Muted;
            if (Text == "↻")
            {
                var x = (Width - 1) / 2f;
                var y = (Height - 1) / 2f;
                var radius = Math.Min(Width, Height) * 0.20f;
                using (var arrow = new Pen(ink, radius / 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    canvas.DrawArc(arrow, x - radius, y - radius, 2 * radius, 2 * radius, 27, 298);
                using (var tip = new SolidBrush(ink))
                    canvas.FillPolygon(tip, new[] { new PointF(x + 1.11f * radius, y - .16f * radius),
                        new PointF(x + .51f * radius, y - .77f * radius), new PointF(x + 1.1f * radius, y - .91f * radius) });
            }
            else TextRenderer.DrawText(canvas, Text, Font, ClientRectangle, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
