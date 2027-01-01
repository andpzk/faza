using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle(Widget.AppName)]
[assembly: AssemblyProduct(Widget.AppName)]
[assembly: AssemblyVersion(Widget.AppVersion + ".0")]
[assembly: AssemblyFileVersion(Widget.AppVersion + ".0")]
[assembly: AssemblyInformationalVersion(Widget.AppVersion)]
[assembly: AssemblyDescription("Графік відключень електроенергії")]

internal sealed class Widget : ApplicationContext
{
    internal const string AppName = "Фаза";
    internal const string AppVersion = "1.0.8";
    private readonly bool demo;
    private readonly EventWaitHandle showRequest;
    private readonly DateTime demoTime = new DateTime(2026, 11, 23, 15, 48, 0);
    private readonly Stopwatch demoClock = Stopwatch.StartNew();
    private readonly ScheduleDay[] demoDays;
    private readonly Dictionary<string, ScheduleDay[]> schedules = new Dictionary<string, ScheduleDay[]>(StringComparer.Ordinal);
    private readonly Dictionary<char, Icon> icons = new Dictionary<char, Icon>();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly OutageReminders reminders;
    private readonly ThemedMenu menu = new ThemedMenu();
    private readonly ThemedMenu themeMenu = new ThemedMenu();
    private bool choosingRegion;
    private const int RingSteps = 48;
    private Icon ringIcon;
    private string ringKey;
    // Файл з'являється, лише коли таймер вимкнули: за замовчуванням він увімкнений.
    private static readonly string RingOffFile = Path.Combine(Path.GetDirectoryName(Schedule.GroupFile), "tray-ring-off");
    private bool showRing;
    private readonly Timer timer = new Timer { Interval = 1000 };
    private readonly Flyout panel;
    private readonly ToolStripItem refreshItem;
    private readonly ToolStripItem updateItem;
    private readonly UpdateToast updateToast;
    private RegionSelection selection;
    private bool refreshing;
    private DateTime nextRefresh;
    private DateTime refreshDay;
    private DateTime nextUpdateCheck = DateTime.UtcNow.AddSeconds(3);
    private WindowsUpdate availableUpdate;
    private Version announcedUpdate;
    private bool checkingUpdate;
    private bool installingUpdate;

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply-update")
        {
            var message = WindowsUpdate.Apply(Application.ExecutablePath, args);
            if (message != null) MessageBox.Show(message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var demo = Array.IndexOf(args, "--demo") >= 0;
        var autostart = args.Length == 1 && args[0] == WindowsStartup.Argument;
        // Share the single-instance lock with the previous build.
        var name = @"Local\SvitloPoruchWindows" + (demo ? "Demo" : "");
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + "Show"))
        using (var mutex = new Mutex(false, name))
        {
            bool acquired;
            try { acquired = mutex.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
            {
                if (!autostart) signal.Set();
                return;
            }

            try
            {
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var selection = demo ? RegionSelection.Default : Schedule.ReadSavedSelection(Schedule.GroupFile);
                if (selection == null)
                {
                    if (autostart) return;
                    using (var setup = new SetupDialog(TrySaveSelection))
                    {
                        if (setup.ShowDialog() != DialogResult.OK) return;
                        selection = setup.Selection;
                    }
                }
                using (var widget = new Widget(demo, signal, selection))
                {
                    if (WindowsUpdate.SignalReady(Application.ExecutablePath, args))
                        widget.tray.ShowBalloonTip(10000, AppName, "Віджет оновлено до версії " + AppVersion + ".", ToolTipIcon.Info);
                    else if (!autostart)
                        widget.Open(null);
                    Application.Run(widget);
                }
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    internal Widget(bool demo, EventWaitHandle showRequest, RegionSelection initialSelection)
    {
        this.demo = demo;
        this.showRequest = showRequest;
        selection = initialSelection;
        if (!demo) reminders = new OutageReminders(Path.Combine(Path.GetDirectoryName(Schedule.GroupFile), "outage-reminders.txt"));
        if (demo)
            demoDays = new[]
            {
                new ScheduleDay(demoTime.Date, "++++++++++++----++++~+++++++++++-----+++++++++++", demoTime, "Демонстрація"),
                new ScheduleDay(demoTime.Date.AddDays(1), "++++++++--------++++++~~++++++++------++++++++++", demoTime, "Демонстрація")
            };
        foreach (var state in "+-~?!") icons[state] = DrawIcon(state, TraySize());
        panel = new Flyout(demo, icons['+'], selection);
        panel.SizeChanged += delegate
        {
            if (panel.Visible) Place(Screen.FromControl(panel));
        };
        panel.SelectionChanged += delegate
        {
            selection = panel.Selection;
            TrySaveSelection(selection);
            nextRefresh = DateTime.MinValue;
            Render(Now());
            Refresh();
        };
        panel.RefreshRequested += delegate { Refresh(); };
        panel.RegionRequested += delegate { ChooseRegion(); };

        menu.Add("Показати графік", '\uE787', delegate { Open(null); });
        refreshItem = menu.Add("Оновити графік", '\uE72C', delegate { Refresh(); });
        if (!demo)
        {
            updateToast = UpdateToast.Register(Application.ExecutablePath);
            updateItem = menu.Add("Перевірити оновлення", '\uE896', delegate
            {
                if (availableUpdate == null) CheckForUpdate(true);
                else InstallUpdate();
            });
            AddStartupOption();
        }
        showRing = !File.Exists(RingOffFile);
        ToolStripMenuItem ringItem = null;
        ringItem = menu.Add("Таймер на значку", CheckGlyph(showRing), delegate
        {
            showRing = !showRing;
            ringItem.Checked = showRing;
            ringItem.Tag = CheckGlyph(showRing).ToString();
            if (!demo) SaveRingChoice(showRing);
            Render(Now());
        });
        ringItem.Checked = showRing;
        var themeItem = menu.Add("Тема", '\uE790', null);
        AddTheme("Як у системі", ThemeMode.System);
        AddTheme("Як у мережі", ThemeMode.Power);
        AddTheme("Темна", ThemeMode.Dark);
        AddTheme("Світла", ThemeMode.Light);
        themeItem.DropDown = themeMenu;
        menu.AddSeparator();
        menu.Add("Вийти", '\uE7E8', delegate { ExitThread(); });
        tray.ContextMenuStrip = menu;
        tray.MouseClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Open(Cursor.Position);
        };
        tray.BalloonTipClicked += delegate { Open(null); };
        timer.Tick += delegate
        {
            if (showRequest.WaitOne(0)) Open(null);
            if (updateToast != null)
            {
                var action = updateToast.TakeAction();
                if (action == UpdateToast.ActionRequest.Update) InstallUpdate();
                else if (action == UpdateToast.ActionRequest.Open) Open(null);
            }
            var now = Now();
            if (!demo && (DateTime.UtcNow >= nextRefresh || now.Date != refreshDay)) Refresh();
            if (!demo && DateTime.UtcNow >= nextUpdateCheck) CheckForUpdate(false);
            Render(now);
        };

        Render(Now());
        tray.Visible = true;
        refreshItem.Enabled = !demo;
        timer.Start();
        Refresh();
    }

    private DateTime Now() { return demo ? demoTime + demoClock.Elapsed : Schedule.Kyiv(DateTimeOffset.UtcNow); }

    private async void CheckForUpdate(bool manual)
    {
        if (checkingUpdate || installingUpdate) return;
        checkingUpdate = true;
        updateItem.Enabled = false;
        updateItem.Text = "Перевіряємо оновлення…";
        try
        {
            availableUpdate = await WindowsUpdate.Check(new Version(AppVersion));
            nextUpdateCheck = DateTime.UtcNow.AddDays(1);
            if (panel.IsDisposed) return;
            if (availableUpdate != null && !Equals(announcedUpdate, availableUpdate.Version))
            {
                announcedUpdate = availableUpdate.Version;
                if (updateToast == null || !updateToast.Show(availableUpdate.Version))
                    tray.ShowBalloonTip(10000, AppName + " · доступна версія " + availableUpdate.Version,
                        "Натисни правою кнопкою на блискавку й обери «Оновити».", ToolTipIcon.Info);
            }
            else if (manual && availableUpdate == null)
                tray.ShowBalloonTip(10000, AppName, "Нових версій для Windows немає.", ToolTipIcon.Info);
        }
        catch (Exception error)
        {
            if (!WindowsUpdate.IsExpected(error)) throw;
            nextUpdateCheck = DateTime.UtcNow.AddHours(1);
            if (manual && !panel.IsDisposed)
                tray.ShowBalloonTip(10000, AppName, "Не вдалося перевірити оновлення. Спробуй пізніше.", ToolTipIcon.Warning);
        }
        finally
        {
            checkingUpdate = false;
            if (!panel.IsDisposed) ShowUpdateAction();
        }
    }

    private async void InstallUpdate()
    {
        if (checkingUpdate || installingUpdate || availableUpdate == null) return;
        installingUpdate = true;
        updateItem.Enabled = false;
        updateItem.Text = "Завантажуємо оновлення…";
        try { await availableUpdate.Start(Application.ExecutablePath); }
        catch (Exception error)
        {
            if (!WindowsUpdate.IsExpected(error)) throw;
            installingUpdate = false;
            if (!panel.IsDisposed)
            {
                ShowUpdateAction();
                tray.ShowBalloonTip(10000, AppName, "Не вдалося встановити оновлення. Спробуй пізніше.", ToolTipIcon.Warning);
            }
            return;
        }
        ExitThread();
    }

    private void ShowUpdateAction()
    {
        updateItem.Text = availableUpdate == null ? "Перевірити оновлення" : "Оновити до " + availableUpdate.Version;
        updateItem.Enabled = true;
    }

    private void Open(Point? trayPosition)
    {
        var screen = trayPosition.HasValue ? Screen.FromPoint(trayPosition.Value) : Screen.PrimaryScreen;
        panel.PerformLayout();
        Place(screen);
        panel.Show();
        panel.Activate();
    }

    private void Place(Screen screen)
    {
        var area = screen.WorkingArea;
        panel.Location = PopupLocation(area, panel.Size, area.Top > screen.Bounds.Top);
    }

    internal static Point PopupLocation(Rectangle area, Size size, bool taskbarAtTop)
    {
        const int verticalGap = 8;
        var bottom = area.Bottom - size.Height;
        var y = taskbarAtTop ? area.Top + verticalGap : bottom - verticalGap;
        return new Point(Math.Max(area.Left, area.Right - size.Width), Math.Max(area.Top, Math.Min(y, bottom)));
    }

    private async void Refresh()
    {
        if (demo || refreshing) return;
        var requested = selection;
        var requestedDay = Now().Date;
        refreshing = true;
        panel.CanRefresh = refreshItem.Enabled = false;
        ScheduleDay[] cached;
        schedules.TryGetValue(requested.Key, out cached);
        Render(Now());
        try { schedules[requested.Key] = await Schedule.Refresh(requested, cached); }
        finally
        {
            nextRefresh = requested.Key == selection.Key ? DateTime.UtcNow.AddMinutes(5) : DateTime.MinValue;
            refreshDay = requestedDay;
            refreshing = false;
            if (!panel.IsDisposed)
            {
                panel.CanRefresh = refreshItem.Enabled = true;
                Render(Now());
            }
        }
    }

    private void Render(DateTime now)
    {
        ScheduleDay[] days;
        schedules.TryGetValue(selection.Key, out days);
        if (demo) days = demoDays;
        var first = Schedule.Find(days, now, 0);
        var next = Schedule.Find(days, now, 1);
        var current = Schedule.Status(first, next, now);
        Theme.Follow(current.Icon);
        var message = refreshing && first == null ? "Оновлюємо графік…" : current.Text;
        ShowTrayIcon(current.Icon, first, next, now);
        if (tray.Text != message) tray.Text = message;
        panel.Present(current, first, next, now, refreshing && first == null);
        if (reminders != null && tray.Visible && current.ReminderAt.HasValue && reminders.TryRecord(selection.Key, current.ReminderAt.Value))
        {
            var start = current.ReminderAt.Value;
            var clock = (start.Date > now.Date ? "завтра о " : "о ") + start.ToString("HH:mm", CultureInfo.InvariantCulture);
            var minutes = (int)Math.Ceiling((start - now).TotalMinutes);
            tray.ShowBalloonTip(10000, AppName + " · Скоро відключення світла",
                selection.Region.Name + " · група " + selection.Group + " · за графіком " + clock +
                " (через " + minutes + " хв).", ToolTipIcon.Warning);
        }
    }

    // Кільце навколо блискавки тане за годинниковою стрілкою до кінця поточного етапу.
    private void ShowTrayIcon(char bolt, ScheduleDay today, ScheduleDay tomorrow, DateTime now)
    {
        char state;
        var share = Schedule.RemainingShare(today, tomorrow, now, out state);
        if (!showRing) share = -1;
        // Значок перемальовується, лише коли кільце помітно змінюється.
        var key = share < 0 ? "" : bolt.ToString() + state + (int)Math.Ceiling(share * RingSteps);
        if (key == ringKey && (share < 0 ? tray.Icon == icons[bolt] : tray.Icon == ringIcon)) return;
        var previous = ringIcon;
        ringIcon = share < 0 ? null : DrawIcon(bolt, TraySize(), Math.Ceiling(share * RingSteps) / RingSteps, state);
        ringKey = key;
        tray.Icon = ringIcon ?? icons[bolt];
        if (previous != null) previous.Dispose();
    }

    // Прапорець увімкненого або порожній квадрат зі шрифту Segoe MDL2 Assets.
    private static char CheckGlyph(bool on) { return on ? '\uE73A' : '\uE739'; }

    private void AddStartupOption()
    {
        var executable = Application.ExecutablePath;
        var item = menu.Add("Запускати з Windows", CheckGlyph(false), null);
        menu.Opening += delegate
        {
            item.Checked = WindowsStartup.IsEnabled(executable);
            item.Tag = CheckGlyph(item.Checked).ToString();
        };
        item.Click += delegate
        {
            if (!WindowsStartup.SetEnabled(executable, !item.Checked))
                tray.ShowBalloonTip(10000, AppName, "Не вдалося змінити автозапуск.", ToolTipIcon.Warning);
        };
    }

    private static void SaveRingChoice(bool on)
    {
        try
        {
            if (on) File.Delete(RingOffFile);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RingOffFile));
                File.WriteAllText(RingOffFile, "");
            }
        }
        // Не вдалося зберегти: вибір діє до перезапуску.
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void AddTheme(string text, ThemeMode mode)
    {
        var item = themeMenu.Add(text, ' ', delegate
        {
            Theme.Use(mode, !demo);
            MarkTheme();
            Render(Now());
        });
        item.Name = mode.ToString();
        MarkTheme();
    }

    private void MarkTheme()
    {
        foreach (ToolStripMenuItem item in themeMenu.Items)
        {
            item.Checked = item.Name == Theme.Mode.ToString();
            item.Tag = item.Checked ? "\uE73E" : "";
        }
    }

    // Область змінюється тим самим вікном із картою, що й під час першого запуску.
    private void ChooseRegion()
    {
        if (choosingRegion) return;
        choosingRegion = true;
        panel.Hide();
        using (var setup = new SetupDialog(TrySaveSelection, selection))
            if (setup.ShowDialog() == DialogResult.OK) panel.Choose(setup.Selection);
        choosingRegion = false;
        Open(null);
    }

    private static bool TrySaveSelection(RegionSelection value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Schedule.GroupFile));
            var temporary = Schedule.GroupFile + ".new";
            File.WriteAllText(temporary, value.Key);
            if (File.Exists(Schedule.GroupFile)) File.Replace(temporary, Schedule.GroupFile, null);
            else File.Move(temporary, Schedule.GroupFile);
            return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    internal static Color BoltColor(char state) { return Timeline.ColorFor(state == '~' ? '+' : state); }

    private static int TraySize() { return Math.Max(16, SystemInformation.SmallIconSize.Width); }

    // share < 0 - лише блискавка; інакше навколо неї кільце на таку частку кола.
    internal static Icon DrawIcon(char state, int size, double share = -1, char ring = '?')
    {
        using (var bitmap = new Bitmap(size, size))
        using (var canvas = Graphics.FromImage(bitmap))
        using (var fill = new SolidBrush(BoltColor(state)))
        using (var border = new Pen(Color.FromArgb(40, 41, 43), 1.4f) { LineJoin = LineJoin.Round })
        {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            canvas.ScaleTransform(size / 16f, size / 16f);
            var bolt = new[] { new PointF(9.5f, 1), new PointF(2.5f, 9), new PointF(7, 9),
                new PointF(6.5f, 15), new PointF(13.5f, 6.5f), new PointF(9, 6.5f) };
            if (share >= 0)
            {
                var circle = new RectangleF(1.25f, 1.25f, 13.5f, 13.5f);
                using (var track = new Pen(Color.FromArgb(140, 128, 134, 144), 2.2f)) canvas.DrawEllipse(track, circle);
                using (var left = new Pen(Timeline.ColorFor(ring), 2.2f))
                    canvas.DrawArc(left, circle, -90f + 360f * (float)(1 - share), 360f * (float)share);
                // Блискавка меншає, щоб уміститися всередині кільця.
                canvas.TranslateTransform(8, 8);
                canvas.ScaleTransform(.64f, .64f);
                canvas.TranslateTransform(-8, -8);
            }
            canvas.DrawPolygon(border, bolt);
            canvas.FillPolygon(fill, bolt);
            var handle = bitmap.GetHicon();
            try { using (var icon = Icon.FromHandle(handle)) return (Icon)icon.Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (updateToast != null) updateToast.Dispose();
            timer.Dispose();
            tray.Dispose();
            menu.Dispose();
            themeMenu.Dispose();
            panel.Dispose();
            foreach (var icon in icons.Values) icon.Dispose();
            if (ringIcon != null) ringIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class Timeline : Control
{
    private readonly string title;
    private readonly float scale;
    private readonly ToolTip hint = new ThemedToolTip();
    private ScheduleDay data;
    private DateTime date;
    private int minute = -1;
    private int lastHover = -1;
    internal bool Requested;
    private const TextFormatFlags LabelFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
    private readonly List<Transition> transitions = new List<Transition>();
    private int upperRows;
    private int RowHeight { get { return Font.Height + (int)Math.Ceiling(8 * scale); } }
    private int TrackWidth { get { return Math.Max(1, ClientSize.Width - (int)Math.Round(25 * scale)); } }
    private int PlotHeight { get { return (upperRows + 1) * RowHeight + (int)Math.Ceiling(9 * scale); } }
    private readonly List<KeyValuePair<char, decimal>> totals = new List<KeyValuePair<char, decimal>>();
    internal bool Expanded { get; set; }
    internal event EventHandler ToggleRequested;
    internal int ChartHeight
    {
        get { return PlotHeight + (Expanded ? totals.Count * RowHeight + (int)Math.Round(22 * scale) : 0); }
    }

    private sealed class Transition
    {
        internal string Text;
        internal int Left, Row;
        internal float X;
    }

    internal Timeline(string title, Font font, float scale)
    {
        this.title = title;
        this.scale = scale;
        AccessibleName = title;
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = true;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = font;
    }

    internal void UpdateDay(ScheduleDay day, DateTime date, int minute)
    {
        if (day != data || this.date != date)
        {
            if (this.date != date || day == null) Expanded = false;
            totals.Clear();
            if (day != null) totals.AddRange(day.DailyHours());
            else totals.Add(new KeyValuePair<char, decimal>('?', 24m));
            LayoutTransitions(day == null ? Schedule.Unknown : day.Cells);
            AccessibleName = title + " " + date.ToString("dd.MM", CultureInfo.InvariantCulture);
            var summary = new List<string>();
            if (day != null)
                for (int i = 0; i < day.Cells.Length;)
                {
                    int end = i + 1;
                    while (end < day.Cells.Length && day.Cells[i] == day.Cells[end]) end++;
                    summary.Add(Clock(i) + "–" + Clock(end) + " · " + Description(day.Cells[i]));
                    i = end;
                }
            AccessibleDescription = summary.Count == 0 ? "Графік недоступний" : string.Join(". ", summary);
            foreach (var entry in totals)
                AccessibleDescription += ". " + Description(entry.Key) + " · " + Duration(entry.Value);
            lastHover = -1;
            hint.SetToolTip(this, null);
        }
        if (data == day && this.date == date && this.minute == minute) return;
        data = day;
        this.date = date;
        this.minute = minute;
        Invalidate();
    }

    internal static Color ColorFor(char cell)
    {
        switch (cell)
        {
            case '+': return Color.FromArgb(114, 198, 155);
            case '-': return Color.FromArgb(220, 133, 135);
            case '!': return Color.FromArgb(247, 183, 96);
            case '~': return Color.FromArgb(221, 191, 118);
            default: return Color.FromArgb(112, 121, 134);
        }
    }

    private static string Description(char cell)
    {
        switch (cell)
        {
            case '+': return "Живлення";
            case '-': return "Відключення";
            case '~': return "Можливе заживлення";
            default: return "Немає даних";
        }
    }

    private static string Clock(int cell) { return string.Format("{0:00}:{1:00}", cell / 2, cell % 2 * 30); }

    private void LayoutTransitions(string cells)
    {
        transitions.Clear();
        // Row zero is below the bar. Reserve space above only for overlapping labels.
        var rowEnds = new List<int>();
        for (int slot = 1; slot < cells.Length; slot++)
        {
            if (cells[slot] == cells[slot - 1]) continue;
            var text = Clock(slot);
            int width = TextRenderer.MeasureText(text, Font, Size.Empty, LabelFlags).Width;
            float x = (float)slot * TrackWidth / cells.Length;
            int left = Math.Max(0, Math.Min(TrackWidth - width, (int)Math.Round(x - width / 2f)));
            int row = 0;
            while (row < rowEnds.Count && left < rowEnds[row]) row++;
            if (row == rowEnds.Count) rowEnds.Add(0);
            rowEnds[row] = left + width + (int)Math.Ceiling(4 * scale);
            transitions.Add(new Transition { Text = text, Left = left, X = x, Row = row });
        }
        upperRows = Math.Max(0, rowEnds.Count - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        var chartWidth = TrackWidth;
        var trackY = upperRows * RowHeight + 2 * scale;
        var trackHeight = 9 * scale;
        var cells = data == null ? Schedule.Unknown : data.Cells;
        using (var capsule = Flyout.Rounded(new RectangleF(0, trackY, chartWidth, trackHeight), trackHeight / 2))
        {
            var state = canvas.Save();
            canvas.SetClip(capsule, CombineMode.Intersect);
            for (int slot = 0; slot < cells.Length;)
            {
                int end = slot + 1;
                while (end < cells.Length && cells[end] == cells[slot]) end++;
                var color = ColorFor(cells[slot]);
                var left = (float)slot * chartWidth / 48;
                var right = (float)end * chartWidth / 48;
                using (var fill = new SolidBrush(color)) canvas.FillRectangle(fill, left, trackY, right - left, trackHeight);
                if (cells[slot] == '-' || cells[slot] == '~')
                {
                    var pattern = cells[slot] == '-' ? HatchStyle.ForwardDiagonal : HatchStyle.Percent20;
                    using (var marks = new HatchBrush(pattern, Color.FromArgb(65, 21, 27, 37), Color.Transparent))
                        canvas.FillRectangle(marks, left, trackY, right - left, trackHeight);
                }
                slot = end;
            }
            canvas.Restore(state);
        }
        if (minute >= 0)
        {
            var x = Math.Max(scale, Math.Min(chartWidth - scale, minute * chartWidth / 1440f));
            using (var outline = new Pen(Color.FromArgb(181, Theme.Colors.Surface), 3.3f * scale))
                canvas.DrawLine(outline, x, trackY - 2 * scale, x, trackY + trackHeight + 2 * scale);
            using (var line = new Pen(Flyout.Ink, 1.7f * scale))
                canvas.DrawLine(line, x, trackY - 2 * scale, x, trackY + trackHeight + 2 * scale);
        }
        using (var tick = new Pen(Flyout.Muted, Math.Max(1f, scale * .75f)))
        {
            foreach (var label in transitions)
            {
                bool above = label.Row > 0;
                float edge = above ? trackY : trackY + trackHeight;
                float y = above ? trackY - label.Row * RowHeight : edge + 5 * scale;
                canvas.DrawLine(tick, label.X, edge, label.X, edge + (above ? -4 : 4) * scale);
                TextRenderer.DrawText(canvas, label.Text, Font, new Point(label.Left, (int)Math.Round(y)), Flyout.Muted, LabelFlags);
            }
        }
        float centerX = Width - 9 * scale;
        float centerY = trackY + trackHeight / 2;
        float direction = Expanded ? -2 * scale : 2 * scale;
        using (var pen = new Pen(Flyout.Muted, 1.5f * scale) { LineJoin = LineJoin.Round })
            canvas.DrawLines(pen, new[] {
                new PointF(centerX - 5 * scale, centerY - direction),
                new PointF(centerX, centerY + direction),
                new PointF(centerX + 5 * scale, centerY - direction)
            });
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(canvas, new Rectangle(0, 0, Width, PlotHeight), Flyout.Ink, Theme.Colors.Surface);
        if (Expanded) DrawSummary(canvas);
    }

    private static string Duration(decimal hours)
    {
        return hours.ToString("0.#", CultureInfo.GetCultureInfo("uk-UA")) + " год";
    }

    private void DrawSummary(Graphics canvas)
    {
        float top = PlotHeight + 6 * scale;
        using (var shape = Flyout.Rounded(new RectangleF(0, top, Width, Height - top), 12 * scale))
        using (var fill = new SolidBrush(Color.FromArgb(14, Flyout.Ink)))
            canvas.FillPath(fill, shape);
        int y = (int)Math.Round(top + 8 * scale);
        foreach (var entry in totals)
        {
            using (var dot = new SolidBrush(ColorFor(entry.Key)))
                canvas.FillEllipse(dot, 12 * scale, y + RowHeight / 2f - 4 * scale, 8 * scale, 8 * scale);
            var bounds = new Rectangle((int)(28 * scale), y, Width - (int)(40 * scale), RowHeight);
            var name = entry.Key == '+' ? "Зі світлом" : entry.Key == '-' ? "Без світла" : Description(entry.Key);
            var flags = LabelFlags | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(canvas, name, Font, bounds, Flyout.Ink, flags);
            TextRenderer.DrawText(canvas, Duration(entry.Value), Font, bounds, Flyout.Ink, flags | TextFormatFlags.Right);
            y += RowHeight;
        }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        hint.Hide(this);
        var handler = ToggleRequested;
        if (handler != null) handler(this, e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            e.SuppressKeyPress = true;
            OnClick(EventArgs.Empty);
        }
        else base.OnKeyDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.X >= TrackWidth || e.Y >= PlotHeight)
        {
            if (lastHover != -1) hint.SetToolTip(this, null);
            lastHover = -1;
            return;
        }
        var slot = Math.Max(0, Math.Min(47, e.X * 48 / TrackWidth));
        if (lastHover == slot) return;
        lastHover = slot;
        var cells = data == null ? Schedule.Unknown : data.Cells;
        var start = slot;
        var end = slot + 1;
        while (start > 0 && cells[start - 1] == cells[slot]) start--;
        while (end < cells.Length && cells[end] == cells[slot]) end++;
        hint.SetToolTip(this, Clock(start) + "–" + Clock(end) + " · " + Description(cells[slot]));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) hint.Dispose();
        base.Dispose(disposing);
    }
}
