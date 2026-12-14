using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class SetupDialog : Form
{
    private static Color Background { get { return Theme.Colors.Surface; } }
    private static Color Field { get { return Theme.Colors.Field; } }
    private static Color Border { get { return Theme.Colors.Border; } }
    private static Color Accent { get { return Theme.Colors.Accent; } }
    private readonly bool highContrast = SystemInformation.HighContrast;
    private readonly float scale = Flyout.GetDpiForSystem() / 96f;
    private readonly TableLayoutPanel layout;
    private readonly Font headingFont;
    private readonly ToolTip mapTip = new ThemedToolTip();
    private bool placed;

    internal RegionSelection Selection { get; private set; }

    internal SetupDialog(Func<RegionSelection, bool> saveSelection, RegionSelection current = null)
    {
        Theme.Refresh();
        Text = Widget.AppName;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = highContrast ? SystemColors.Window : Background;
        ForeColor = Flyout.Ink;
        Font = SystemFonts.MessageBoxFont;
        headingFont = new Font(Font.FontFamily, Font.SizeInPoints + 9, FontStyle.Bold);

        layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(Px(20)),
            ColumnCount = 1
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var heading = new Label { Text = "Обери область", AutoSize = true, Font = headingFont, Anchor = AnchorStyles.Left };
        var close = ActionButton("✕", false);
        close.AccessibleName = "Закрити";
        close.DialogResult = DialogResult.Cancel;
        close.AutoSize = false;
        close.MinimumSize = Size.Empty;
        close.Padding = new Padding(0);
        close.Size = new Size(Px(36), Px(36));
        close.Anchor = AnchorStyles.Right;
        close.Margin = new Padding(0);
        var header = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            ColumnCount = 2
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(close, 1, 0);

        var workWidth = Screen.FromPoint(Cursor.Position).WorkingArea.Width;
        var map = new UkraineMap(Math.Min(Px(600), workWidth - Px(56))) { Anchor = AnchorStyles.None };

        // Решта кроків з'являється лише тоді, коли для них настала черга.
        var operators = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            AccessibleName = "Оператор",
            Anchor = AnchorStyles.None,
            Visible = false
        };
        var regionName = new Label { AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Flyout.Muted, Visible = false };
        var groups = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            AccessibleName = "Група відключень",
            Anchor = AnchorStyles.None,
            Visible = false
        };
        var submit = ActionButton("Показати графік", true);
        submit.Dock = DockStyle.Top;
        submit.Height = Px(44);
        submit.Visible = false;

        RegionProfile region = null;
        string group = null;

        Action<RegionProfile> chooseRegion = delegate(RegionProfile value)
        {
            region = value;
            group = null;
            submit.Visible = false;
            // Коли є кнопки операторів, назва області вже на них.
            regionName.Text = value.Name;
            regionName.Visible = map.SelectedId != "dnipropetrovska-oblast";
            FillGroups(groups, value.Groups, delegate(string name)
            {
                group = name;
                if (submit.Visible) return;
                submit.Visible = true;
                if (IsHandleCreated) Fit();
            });
            groups.Visible = true;
        };
        map.Described += text => mapTip.SetToolTip(map, text);
        map.DragRequested += delegate { DragWindow(); };
        map.Picked += delegate
        {
            heading.Text = "Обери групу";
            // На Дніпропетровщині кілька операторів зі своїми списками груп.
            var ids = map.SelectedId == "dnipropetrovska-oblast"
                ? new[] { "dnipropetrovska-oblast", "dnipro-dnem", "dnipro-cek" }
                : new[] { map.SelectedId };
            chooseRegion(Array.Find(RegionProfile.All, item => item.Id == ids[0]));
            FillOperators(operators, ids, value =>
            {
                chooseRegion(value);
                if (IsHandleCreated) Fit();
            });
            if (IsHandleCreated) Fit();
        };
        submit.Click += delegate
        {
            var selection = new RegionSelection(region, group);
            if (!saveSelection(selection))
            {
                MessageBox.Show(this, "Не вдалося зберегти вибір. Спробуй ще раз.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Selection = selection;
            DialogResult = DialogResult.OK;
        };

        if (current != null)
        {
            map.PickProfile(current.Region.Id);
            Check(operators, current.Region.Name);
            Check(groups, current.Group);
        }

        AddRow(header, 12);
        AddRow(map, 8);
        AddRow(operators, 8);
        AddRow(regionName, 10);
        AddRow(groups, 10);
        AddRow(submit, 0);
        Controls.Add(layout);
        AcceptButton = submit;
        CancelButton = close;
        ActiveControl = map;

        // Вікно без рамки, тому тягнути його можна за будь-яке вільне місце.
        foreach (var surface in new Control[] { this, layout, header, heading, operators, regionName, groups })
            surface.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) DragWindow();
            };
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    // Передає Windows перетягування так, ніби схопили за заголовок.
    private void DragWindow()
    {
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
    }

    private static void Check(Control row, string text)
    {
        foreach (Control control in row.Controls)
        {
            var option = control as RadioButton;
            if (option != null && option.Text == text) option.Checked = true;
        }
    }

    private int Px(int size) { return (int)Math.Round(size * scale); }

    private void AddRow(Control control, int gap)
    {
        var row = layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Margin = new Padding(0, 0, 0, Px(gap));
        layout.Controls.Add(control, 0, row);
    }

    private void FillOperators(TableLayoutPanel row, string[] ids, Action<RegionProfile> choose)
    {
        row.SuspendLayout();
        while (row.Controls.Count > 0) row.Controls[0].Dispose();
        row.Visible = ids.Length > 1;
        if (ids.Length > 1)
        {
            row.ColumnCount = ids.Length;
            for (var i = 0; i < ids.Length; i++)
            {
                var profile = Array.Find(RegionProfile.All, item => item.Id == ids[i]);
                var option = Option(profile.Name, "Оператор: " + profile.Name, new Size(Px(190), Px(36)));
                option.Checked = i == 0;
                option.CheckedChanged += delegate { if (option.Checked) choose(profile); };
                row.Controls.Add(option, i, 0);
            }
        }
        row.ResumeLayout(true);
    }

    private RadioButton Option(string text, string name, Size size)
    {
        var option = new RadioButton
        {
            Text = text,
            AccessibleName = name,
            Appearance = Appearance.Button,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = size,
            Margin = new Padding(0, 0, Px(6), Px(6))
        };
        if (highContrast) return option;

        option.FlatStyle = FlatStyle.Flat;
        option.BackColor = Field;
        option.ForeColor = Flyout.Ink;
        option.Cursor = Cursors.Hand;
        option.FlatAppearance.BorderColor = Border;
        option.FlatAppearance.CheckedBackColor = Accent;
        option.FlatAppearance.MouseOverBackColor = Border;
        option.CheckedChanged += delegate { option.ForeColor = option.Checked ? Theme.Colors.OnAccent : Flyout.Ink; };
        return option;
    }

    // Групи показані всі одразу: перемикачі-кнопки, вибрати можна одну.
    private void FillGroups(TableLayoutPanel grid, string[] names, Action<string> choose)
    {
        grid.SuspendLayout();
        while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
        var columns = names.Length > 18 ? 12 : 6;
        grid.ColumnCount = columns;
        grid.RowCount = (names.Length + columns - 1) / columns;
        var size = new Size(Px(columns > 6 ? 44 : 58), Px(36));
        for (var i = 0; i < names.Length; i++)
        {
            var name = names[i];
            var option = Option(name, "Група " + name, size);
            option.CheckedChanged += delegate { if (option.Checked) choose(name); };
            grid.Controls.Add(option, i % columns, i / columns);
        }
        grid.ResumeLayout(true);
    }

    private Button ActionButton(string text, bool primary)
    {
        var button = highContrast ? new Button() : new SetupButton(primary, Px(8));
        button.Text = text;
        button.AutoSize = true;
        button.Dock = DockStyle.Fill;
        button.MinimumSize = new Size(Px(primary ? 150 : 110), Px(44));
        button.Padding = new Padding(Px(10), Px(5), Px(10), Px(5));
        return button;
    }

    // Стандартна плоска кнопка малює вимкнений текст системним темним кольором,
    // якого не видно на темному тлі, тому кнопка малюється тут.
    private sealed class SetupButton : Button
    {
        private readonly bool primary;
        private readonly int radius;
        private bool hover;

        internal SetupButton(bool primary, int radius)
        {
            this.primary = primary;
            this.radius = radius;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var filled = primary && Enabled;
            var fill = filled ? Accent : (hover && Enabled) || !Enabled ? Field : Background;
            if (filled && hover) fill = ControlPaint.Light(Accent, .3f);
            e.Graphics.Clear(Parent == null || Parent.BackColor.A < 255 ? Background : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (var shape = Flyout.Rounded(bounds, radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(Focused && ShowFocusCues ? Flyout.Ink : filled ? fill : Border))
            {
                e.Graphics.FillPath(brush, shape);
                e.Graphics.DrawPath(pen, shape);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, filled ? Theme.Colors.OnAccent : Enabled ? Flyout.Ink : Flyout.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        Fit();
        base.OnLoad(e);
    }

    private void Fit()
    {
        var workArea = (placed ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position)).WorkingArea;
        var previous = Location;
        var preferredWidth = Px(420);
        foreach (Control control in layout.Controls)
            if (control is Label || control is UkraineMap || control is TableLayoutPanel && control.Dock != DockStyle.Top)
                preferredWidth = Math.Max(preferredWidth, control.GetPreferredSize(Size.Empty).Width + layout.Padding.Horizontal);
        var width = Math.Min(preferredWidth, workArea.Width - Px(16));
        foreach (Control control in layout.Controls)
            if (control is Label) control.MaximumSize = new Size(width - layout.Padding.Horizontal, 0);
        AutoScroll = false;
        ClientSize = new Size(width, ClientSize.Height);
        PerformLayout();
        var height = Math.Min(layout.Height, workArea.Height - Px(16));
        ClientSize = new Size(width, height);
        AutoScroll = layout.Height > height;
        Location = placed
            ? new Point(previous.X, Math.Max(workArea.Top, Math.Min(previous.Y, workArea.Bottom - Height)))
            : new Point(workArea.Left + (workArea.Width - Width) / 2, workArea.Top + (workArea.Height - Height) / 2);
        placed = true;
        Invalidate();
    }

    protected override CreateParams CreateParams
    {
        get { var parameters = base.CreateParams; parameters.ClassStyle |= 0x00020000; return parameters; }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        if (scale > 0 && Width > 0 && Height > 0)
            using (var edge = Flyout.Rounded(ClientRectangle, Px(20))) Region = new Region(edge);
        base.OnSizeChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = Flyout.Rounded(new RectangleF(.5f, .5f, Width - 1f, Height - 1f), Px(20)))
        using (var stroke = new Pen(highContrast ? SystemColors.WindowText : Border)) e.Graphics.DrawPath(stroke, edge);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        headingFont.Dispose();
        mapTip.Dispose();
    }
}
