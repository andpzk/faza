using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Power - «Як у мережі»: світла тема, коли за графіком є світло, темна - коли його немає.
internal enum ThemeMode { System, Power, Dark, Light }

internal sealed class Palette
{
    internal Color Surface, Field, Border, Hover, Ink, Muted, Accent, OnAccent, CardEdge, Tint;
    internal Color MapArea, MapHover, MapMissing;
    internal Color[] Card;
}

// Спільні кольори застосунку. Тема за замовчуванням така, як у Windows.
internal static class Theme
{
    private static readonly Palette Dark = new Palette
    {
        Surface = Color.FromArgb(19, 29, 43), Field = Color.FromArgb(31, 45, 62), Border = Color.FromArgb(61, 79, 99),
        Hover = Color.FromArgb(35, 52, 72), Ink = Color.FromArgb(246, 247, 251), Muted = Color.FromArgb(181, 189, 205),
        Accent = Color.FromArgb(114, 198, 155), OnAccent = Color.FromArgb(19, 29, 43),
        CardEdge = Color.FromArgb(66, 207, 226, 246), Tint = Color.FromArgb(210, 230, 255),
        MapArea = Color.FromArgb(47, 66, 89), MapHover = Color.FromArgb(73, 101, 132), MapMissing = Color.FromArgb(27, 38, 53),
        Card = new[] { Color.FromArgb(40, 59, 72), Color.FromArgb(19, 29, 43), Color.FromArgb(11, 18, 28), Color.FromArgb(29, 45, 65) }
    };
    private static readonly Palette Light = new Palette
    {
        Surface = Color.FromArgb(250, 251, 253), Field = Color.FromArgb(236, 240, 246), Border = Color.FromArgb(208, 216, 226),
        Hover = Color.FromArgb(226, 233, 242), Ink = Color.FromArgb(22, 30, 42), Muted = Color.FromArgb(84, 96, 112),
        Accent = Color.FromArgb(27, 128, 86), OnAccent = Color.White,
        CardEdge = Color.FromArgb(120, 130, 146, 166), Tint = Color.FromArgb(40, 62, 92),
        MapArea = Color.FromArgb(204, 216, 232), MapHover = Color.FromArgb(170, 191, 217), MapMissing = Color.FromArgb(233, 237, 243),
        Card = new[] { Color.White, Color.FromArgb(246, 249, 252), Color.FromArgb(237, 242, 248), Color.FromArgb(250, 252, 255) }
    };

    private static readonly string ModeFile = Path.Combine(Path.GetDirectoryName(Schedule.GroupFile), "theme.txt");
    private static ThemeMode mode = ReadMode();
    // Чи є світло за графіком зараз; null - стан невідомий.
    private static bool? powerOn;
    private static bool light = Resolve();

    internal static ThemeMode Mode { get { return mode; } }
    internal static bool IsLight { get { return light; } }
    internal static Palette Colors { get { return light ? Light : Dark; } }

    // Перечитує тему Windows: її можуть змінити, поки застосунок працює.
    internal static void Refresh() { light = Resolve(); }

    // Запам'ятовує стан світла для режиму «Як у мережі» й перечитує тему.
    // '+' і '!' - світло є; '-' і '~' (можливе заживлення) - світла немає; інше - невідомо.
    internal static void Follow(char state)
    {
        powerOn = state == '+' || state == '!' ? true : state == '-' || state == '~' ? false : (bool?)null;
        Refresh();
    }

    internal static void Use(ThemeMode value, bool save)
    {
        mode = value;
        Refresh();
        if (!save) return;
        try
        {
            if (value == ThemeMode.System) File.Delete(ModeFile);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ModeFile));
                File.WriteAllText(ModeFile, value.ToString());
            }
        }
        // Не вдалося зберегти: вибір діє до перезапуску.
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Колір стану для тексту: на світлому тлі потрібні темніші відтінки, ніж на шкалі.
    internal static Color StatusInk(char state)
    {
        if (!light) return Timeline.ColorFor(state);
        switch (state)
        {
            case '+': return Color.FromArgb(27, 128, 86);
            case '-': return Color.FromArgb(186, 56, 62);
            case '!': return Color.FromArgb(172, 98, 8);
            case '~': return Color.FromArgb(140, 106, 14);
            default: return Colors.Muted;
        }
    }

    private static ThemeMode ReadMode()
    {
        try
        {
            ThemeMode value;
            return File.Exists(ModeFile) && Enum.TryParse(File.ReadAllText(ModeFile).Trim(), out value) ? value : ThemeMode.System;
        }
        catch (IOException) { return ThemeMode.System; }
        catch (UnauthorizedAccessException) { return ThemeMode.System; }
    }

    private static bool Resolve()
    {
        if (mode == ThemeMode.Dark || mode == ThemeMode.Light) return mode == ThemeMode.Light;
        // Поки стан світла невідомий (немає графіка), «Як у мережі» бере тему Windows.
        if (mode == ThemeMode.Power && powerOn.HasValue) return powerOn.Value;
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
        {
            var value = key == null ? null : key.GetValue("AppsUseLightTheme");
            return value is int && (int)value != 0;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // Заокруглені кути Windows 11; старіші системи повертають помилку, і кути лишаються прямими.
    internal static void RoundCorners(IntPtr window)
    {
        var round = 2;
        DwmSetWindowAttribute(window, 33, ref round, sizeof(int));
    }
}

// Тло й рамка випадних панелей.
internal class SurfaceRenderer : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(Theme.Colors.Surface);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(.5f, .5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f);
        using (var shape = Flyout.Rounded(bounds, 8 * Flyout.GetDpiForSystem() / 96f))
        using (var pen = new Pen(Theme.Colors.Border)) e.Graphics.DrawPath(pen, shape);
    }
}

// Підказка в кольорах теми замість системної.
internal sealed class ThemedToolTip : ToolTip
{
    private readonly float scale = Flyout.GetDpiForSystem() / 96f;
    private readonly Font font = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f);

    internal ThemedToolTip()
    {
        if (SystemInformation.HighContrast) return;
        OwnerDraw = true;
        Popup += delegate(object sender, PopupEventArgs e)
        {
            var size = TextRenderer.MeasureText(GetToolTip(e.AssociatedControl), font);
            e.ToolTipSize = new Size(size.Width + Px(18), size.Height + Px(12));
        };
        Draw += delegate(object sender, DrawToolTipEventArgs e)
        {
            var property = typeof(ToolTip).GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic);
            if (property != null) Theme.RoundCorners((IntPtr)property.GetValue(this, null));
            Paint(e.Graphics, e.Bounds, e.ToolTipText);
        };
    }

    internal void Paint(Graphics canvas, Rectangle bounds, string text)
    {
        var colors = Theme.Colors;
        using (var back = new SolidBrush(colors.Field)) canvas.FillRectangle(back, bounds);
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = Flyout.Rounded(new RectangleF(.5f, .5f, bounds.Width - 1f, bounds.Height - 1f), Px(8)))
        using (var pen = new Pen(colors.Border)) canvas.DrawPath(pen, shape);
        TextRenderer.DrawText(canvas, text, font, bounds, colors.Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private int Px(int size) { return (int)Math.Round(size * scale); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) font.Dispose();
        base.Dispose(disposing);
    }
}
