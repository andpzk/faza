using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

// Карта України для вибору регіону: клік або стрілки та Enter.
internal sealed class UkraineMap : Control
{
    private sealed class Area
    {
        internal string Iso, ProfileId, Label;
        internal PointF Center;
        internal GraphicsPath Path;
    }

    private readonly List<Area> areas = new List<Area>();
    private readonly bool highContrast = SystemInformation.HighContrast;
    private readonly Font labelFont;
    private readonly float zoom;
    private Area hover, selected, cursor;
    private bool keyboard;

    // Ідентифікатор профілю обраної області ("" - нічого не обрано).
    internal string SelectedId { get { return selected == null ? "" : selected.ProfileId; } }
    internal event EventHandler Picked;
    internal event Action<string> Described;
    // Натиснули на порожнє місце карти: за нього можна перетягнути вікно.
    internal event EventHandler DragRequested;

    internal UkraineMap(int width)
    {
        zoom = width / (float)UkraineMapData.Width;
        Size = new Size(width, (int)Math.Ceiling(UkraineMapData.Height * zoom) + 1);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleName = "Карта України: вибір області";
        labelFont = new Font(SystemFonts.MessageBoxFont.FontFamily, Math.Max(6.5f, 11.5f * zoom), FontStyle.Regular, GraphicsUnit.Pixel);
        if (labelFont.Size < 9.5f) labelFont = new Font(labelFont.FontFamily, 9.5f, GraphicsUnit.Pixel);

        foreach (var row in UkraineMapData.Areas)
        {
            var path = new GraphicsPath(FillMode.Alternate);
            foreach (var ring in row[5].Split(';'))
            {
                var points = Array.ConvertAll(ring.Split(','), pair =>
                {
                    var xy = pair.Split(' ');
                    return new PointF(Number(xy[0]) * zoom, Number(xy[1]) * zoom);
                });
                path.AddPolygon(points);
            }
            var area = new Area { Iso = row[0], ProfileId = row[1], Label = row[2], Path = path,
                Center = new PointF(Number(row[3]) * zoom, Number(row[4]) * zoom) };
            // Місто замале, щоб влучити мишею: замість контуру — кружок.
            if (area.Iso == "UA-30")
            {
                path.Reset();
                var radius = 17f * zoom;
                path.AddEllipse(area.Center.X - radius, area.Center.Y - radius, radius * 2, radius * 2);
            }
            areas.Add(area);
        }
    }

    private static float Number(string text) { return float.Parse(text, CultureInfo.InvariantCulture); }

    internal void PickProfile(string profileId)
    {
        // Оператори Дніпра живуть на тій самій області, що й обленерго.
        if (profileId.StartsWith("dnipro-", StringComparison.Ordinal)) profileId = "dnipropetrovska-oblast";
        var area = areas.Find(item => item.ProfileId == profileId);
        if (area != null) Choose(area);
    }

    internal void Pick(string iso)
    {
        var area = areas.Find(item => item.Iso == iso);
        if (area != null) Choose(area);
    }

    private void Choose(Area area)
    {
        if (area.ProfileId.Length == 0) { Describe(area); return; }
        selected = cursor = area;
        Invalidate();
        if (Picked != null) Picked(this, EventArgs.Empty);
    }

    // Підписи областей є на карті, тож пояснення потрібне лише недоступним.
    private void Describe(Area area)
    {
        if (Described != null)
            Described(area != null && area.ProfileId.Length == 0 ? "Графіків поки немає" : "");
    }

    // Останній у списку лежить зверху, тому пошук з кінця.
    private Area At(Point point)
    {
        for (var i = areas.Count - 1; i >= 0; i--)
            if (areas[i].Path.IsVisible(point)) return areas[i];
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var area = At(e.Location);
        if (area != hover)
        {
            hover = area;
            Cursor = area != null && area.ProfileId.Length > 0 ? Cursors.Hand : Cursors.Default;
            Describe(area);
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = null;
        Describe(null);
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        keyboard = false;
        Focus();
        var area = At(e.Location);
        if (area != null && e.Button == MouseButtons.Left) Choose(area);
        base.OnMouseClick(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && At(e.Location) == null && DragRequested != null)
            DragRequested(this, EventArgs.Empty);
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
            (key == Keys.Enter && cursor != null && cursor != selected) || base.IsInputKey(keyData);
    }

    // Стрілки переходять до найближчої доступної області в тому напрямку.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        keyboard = true;
        Invalidate();
        if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && cursor != null) Choose(cursor);
        var dx = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0;
        var dy = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0;
        if (dx != 0 || dy != 0)
        {
            var from = cursor ?? selected;
            Area best = null;
            var bestScore = float.MaxValue;
            foreach (var area in areas)
            {
                if (area.ProfileId.Length == 0 || area == from) continue;
                if (from == null) { best = area; break; }
                float x = area.Center.X - from.Center.X, y = area.Center.Y - from.Center.Y;
                var along = x * dx + y * dy;
                if (along <= 0) continue;
                var score = along + 2 * Math.Abs(x * dy - y * dx);
                if (score < bestScore) { bestScore = score; best = area; }
            }
            if (best != null) { cursor = best; Describe(best); Invalidate(); }
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? BackColor : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var available = highContrast ? SystemColors.Control : Theme.Colors.MapArea;
        var hovered = highContrast ? SystemColors.ControlDark : Theme.Colors.MapHover;
        var missing = highContrast ? SystemColors.Window : Theme.Colors.MapMissing;
        var chosen = highContrast ? SystemColors.Highlight : Theme.Colors.Accent;
        var edge = highContrast ? SystemColors.WindowText : Theme.Colors.Surface;

        using (var line = new Pen(edge, 1.2f) { LineJoin = LineJoin.Round })
            foreach (var area in areas)
            {
                var color = area == selected ? chosen : area.ProfileId.Length == 0 ? missing
                    : area == hover ? hovered : available;
                using (var brush = new SolidBrush(color)) g.FillPath(brush, area.Path);
                g.DrawPath(line, area.Path);
            }

        // Рамка курсора потрібна лише тому, хто керує клавіатурою.
        if (keyboard && Focused && cursor != null)
            using (var ring = new Pen(highContrast ? SystemColors.Highlight : Flyout.Ink, 2f))
                g.DrawPath(ring, cursor.Path);

        foreach (var area in areas)
        {
            if (area.Label.Length == 0) continue;
            var color = area == selected ? (highContrast ? SystemColors.HighlightText : Theme.Colors.OnAccent)
                : area.ProfileId.Length == 0 ? Flyout.Muted : Flyout.Ink;
            var at = area.Center;
            if (area.Iso == "UA-30") at.Y -= 26f * zoom;
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(area.Label, labelFont, brush, at, format);
        }

        // Джерело карти: цього вимагає ліцензія ODbL.
        using (var brush = new SolidBrush(Color.FromArgb(150, Flyout.Muted)))
        using (var format = new StringFormat { LineAlignment = StringAlignment.Far })
            g.DrawString("© OpenStreetMap · geoBoundaries", labelFont, brush, 0, Height, format);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            labelFont.Dispose();
            foreach (var area in areas) area.Path.Dispose();
        }
        base.Dispose(disposing);
    }
}
