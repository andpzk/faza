using System;
using System.Drawing;
using System.Windows.Forms;

// Випадна панель груп: усі варіанти кнопками, поточна залита акцентом.
internal sealed class GroupPicker : ToolStripDropDown
{
    private readonly float scale = Flyout.GetDpiForSystem() / 96f;

    internal GroupPicker()
    {
        Renderer = new SurfaceRenderer();
        Padding = new Padding(Px(10));
        DropShadowEnabled = true;
    }

    internal void Open(Control anchor, Point location, string[] names, string current, Action<string> choose)
    {
        Theme.Refresh();
        var colors = Theme.Colors;
        BackColor = colors.Surface;
        while (Items.Count > 0) Items[0].Dispose();

        var columns = names.Length > 18 ? 10 : names.Length > 12 ? 6 : names.Length > 6 ? 4 : 3;
        if (names.Length == 12) columns = 4;
        var size = new Size(Px(columns > 6 ? 40 : 54), Px(34));
        var grid = new TableLayoutPanel
        {
            ColumnCount = columns,
            RowCount = (names.Length + columns - 1) / columns,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = colors.Surface,
            Margin = new Padding(0)
        };
        Button selected = null;
        for (var i = 0; i < names.Length; i++)
        {
            var name = names[i];
            var chosen = name == current;
            var button = new Button
            {
                Text = name,
                AccessibleName = "Група " + name + (chosen ? ", вибрана" : ""),
                Size = size,
                Margin = new Padding(Px(3)),
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            if (!SystemInformation.HighContrast)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = chosen ? colors.Accent : colors.Field;
                button.ForeColor = chosen ? colors.OnAccent : colors.Ink;
                button.FlatAppearance.BorderColor = chosen ? colors.Accent : colors.Border;
                button.FlatAppearance.MouseOverBackColor = chosen ? colors.Accent : colors.Hover;
            }
            button.Click += delegate
            {
                Close();
                choose(name);
            };
            if (chosen) selected = button;
            grid.Controls.Add(button, i % columns, i / columns);
        }
        var preferred = grid.GetPreferredSize(Size.Empty);
        Items.Add(new ToolStripControlHost(grid) { AutoSize = false, Size = preferred, Margin = new Padding(0), Padding = new Padding(0) });
        Show(anchor, location);
        if (selected != null) selected.Focus();
    }

    private int Px(int size) { return (int)Math.Round(size * scale); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.RoundCorners(Handle);
    }
}
