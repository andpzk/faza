using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class SetupDialog : Form
{
    private static readonly Color Background = Color.FromArgb(19, 29, 43);
    private static readonly Color Field = Color.FromArgb(31, 45, 62);
    private static readonly Color Border = Color.FromArgb(61, 79, 99);
    private static readonly Color Accent = Timeline.ColorFor('+');
    private readonly bool highContrast = SystemInformation.HighContrast;
    private readonly float scale = Flyout.GetDpiForSystem() / 96f;
    private readonly TableLayoutPanel layout;
    private readonly Font headingFont;

    internal RegionSelection Selection { get; private set; }

    internal SetupDialog(Func<RegionSelection, bool> saveSelection)
    {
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

        var brand = new Label { Text = Text, AutoSize = true, ForeColor = highContrast ? SystemColors.WindowText : Accent };
        var heading = new Label { Text = "Обери свій графік", AutoSize = true, Font = headingFont };
        var regionLabel = new Label { Text = "Натисни на свою область", AutoSize = true };
        var workWidth = Screen.FromPoint(Cursor.Position).WorkingArea.Width;
        var map = new UkraineMap(Math.Min(Px(600), workWidth - Px(56))) { Anchor = AnchorStyles.None };
        var regionName = new Label { Text = "Регіон ще не вибрано", AutoSize = true, ForeColor = Flyout.Muted };
        var operators = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            AccessibleName = "Оператор",
            Anchor = AnchorStyles.None,
            Visible = false
        };
        RegionProfile region = null;

        var groupLabel = new Label { Text = "Група відключень", AutoSize = true };
        var groups = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            AccessibleName = "Група відключень",
            Anchor = AnchorStyles.None
        };
        var hint = new Label { Text = "Спершу вибери регіон.", AutoSize = true, ForeColor = Flyout.Muted };
        string group = null;

        var submit = ActionButton("Показати графік", true);
        submit.Enabled = false;
        var cancel = ActionButton("Скасувати", false);
        cancel.DialogResult = DialogResult.Cancel;
        var actions = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            ColumnCount = 2
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(44)));
        actions.Controls.Add(submit, 0, 0);
        actions.Controls.Add(cancel, 1, 0);
        submit.Margin = new Padding(0, 0, Px(8), 0);
        cancel.Margin = new Padding(0);

        Action<RegionProfile> chooseRegion = delegate(RegionProfile value)
        {
            region = value;
            group = null;
            submit.Enabled = false;
            hint.Text = "Номер групи є на сайті оператора.";
            FillGroups(groups, value.Groups, delegate(string name)
            {
                group = name;
                submit.Enabled = true;
            });
        };
        Func<string> chosenName = () => region == null ? "Регіон ще не вибрано" : "Вибрано: " + region.Name;
        map.Described += text => regionName.Text = text.Length > 0 ? text : chosenName();
        map.Picked += delegate
        {
            // На Дніпропетровщині кілька операторів зі своїми списками груп.
            var ids = map.SelectedId == "dnipropetrovska-oblast"
                ? new[] { "dnipropetrovska-oblast", "dnipro-dnem", "dnipro-cek" }
                : new[] { map.SelectedId };
            chooseRegion(Array.Find(RegionProfile.All, item => item.Id == ids[0]));
            FillOperators(operators, ids, value =>
            {
                chooseRegion(value);
                regionName.Text = chosenName();
                if (IsHandleCreated) Fit();
            });
            regionName.Text = chosenName();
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

        AddRow(brand, 4);
        AddRow(heading, 18);
        AddRow(regionLabel, 6);
        AddRow(map, 6);
        AddRow(regionName, 12);
        AddRow(operators, 8);
        AddRow(groupLabel, 6);
        AddRow(groups, 8);
        AddRow(hint, 16);
        AddRow(actions, 8);
        AddRow(new Label { Text = "Карта: geoBoundaries.org, © учасники OpenStreetMap (ODbL)", AutoSize = true,
            ForeColor = Flyout.Muted, Font = new Font(Font.FontFamily, Font.SizeInPoints - 1.5f) }, 0);
        Controls.Add(layout);
        AcceptButton = submit;
        CancelButton = cancel;
        ActiveControl = map;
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
        option.CheckedChanged += delegate { option.ForeColor = option.Checked ? Background : Flyout.Ink; };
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
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, filled ? Background : Enabled ? Flyout.Ink : Flyout.Muted,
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
        var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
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
        Location = new Point(workArea.Left + (workArea.Width - Width) / 2, workArea.Top + (workArea.Height - Height) / 2);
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
        if (disposing) headingFont.Dispose();
    }
}
