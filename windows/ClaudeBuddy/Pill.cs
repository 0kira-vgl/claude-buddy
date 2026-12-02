using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ClaudeBuddy;

public enum Page { Status, Commands, Stats }

/// The pill's contents. Closed: the mascot, what Claude is doing, and for how long. Open: three pages,
/// Status (with ✓ Yes / ✕ No while Claude asks), Commands and Stats, switched with the buttons on the right.
/// Kept apart from the window so the screenshot tests can render it alone.
public sealed class PillView : Border
{
    public static readonly Size ClosedSize = new(250, 40), OpenSize = new(560, 112);
    static readonly Color Ink = Color.FromRgb(0x0E, 0x0E, 0x10), Amber = Color.FromRgb(0x5A, 0x33, 0x0C);
    static readonly SolidColorBrush Muted = Brush(0xA3, 0xA0, 0x9A), Orange = Brush(0xFF, 0x9E, 0x33), Green = Brush(0x73, 0xD9, 0x80),
        White = Brush(0xFF, 0xFF, 0xFF), Chip = Brush(0x24, 0x24, 0x28), ChipHover = Brush(0x34, 0x34, 0x3A), Selected = Brush(0x3A, 0x3A, 0x42),
        Gold = Brush(0xF2, 0xC1, 0x4E), Clay = Brush(0xD9, 0x77, 0x57), Sky = Brush(0x6F, 0xB7, 0xE8), Track = Brush(0x33, 0x33, 0x38),
        YesFill = Brush(0x2F, 0x8F, 0x46), NoFill = Brush(0xB3, 0x3D, 0x37);

    public Action<SlashCommand>? OnPick;
    public Action<bool>? OnAnswer;
    public Action? OnJump;
    public Action<Page>? OnPageChanged;
    public bool Expanded { get; private set; }
    public Page Page { get; private set; } = Page.Status;

    readonly Sprites sprites;
    readonly SolidColorBrush fill = new(Ink);
    bool roundTop = true;

    // Closed
    readonly Grid closed = new() { Margin = new Thickness(10, 0, 16, 0) };
    readonly Image miniMascot = Mascot(72, 27);
    readonly TextBlock miniTitle = Text(13, White, FontWeights.SemiBold);
    readonly TextBlock miniShort = Text(13, White, FontWeights.SemiBold);
    // Open
    readonly Grid open = new() { Margin = new Thickness(8, 8, 8, 8) };
    readonly Grid statusPage = new();
    readonly Image bigMascot = Mascot(128, 48);
    readonly TextBlock title = Text(18, White, FontWeights.SemiBold);
    readonly TextBlock subtitle = Text(12.5, Muted, FontWeights.Normal);
    readonly TextBlock bigShort = Text(15, White, FontWeights.SemiBold);
    readonly StackPanel answers = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly Grid commandsPage = new();
    readonly WrapPanel commandList = new() { Margin = new Thickness(4, 2, 4, 2) };
    readonly Border toast = new() { Background = Brush(0x05, 0x05, 0x06), Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(8) };
    readonly TextBlock toastText = Text(13, White, FontWeights.SemiBold);
    readonly WrapPanel statsPage = new() { Margin = new Thickness(8, 6, 4, 4), VerticalAlignment = VerticalAlignment.Center };
    readonly Border[] navButtons = new Border[3];
    DispatcherTimer? toastTimer;
    List<SlashCommand> commands = new();

    static SolidColorBrush Brush(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    static TextBlock Text(double size, Brush color, FontWeight weight) =>
        new() { FontSize = size, Foreground = color, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    static Image Mascot(double w, double h)
    {
        var i = new Image { Width = w, Height = h, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }

    public PillView(Sprites sprites)
    {
        this.sprites = sprites;
        Background = fill;
        BorderBrush = Brush(0x3A, 0x3A, 0x40);
        BorderThickness = new Thickness(1);
        SnapsToDevicePixels = true;
        Cursor = Cursors.Hand;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Text, Segoe UI"));

        // Closed: mascot | title | short
        Columns(closed, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        miniTitle.Margin = new Thickness(8, 0, 10, 0);
        Place(closed, miniMascot, 0); Place(closed, miniTitle, 1); Place(closed, miniShort, 2);

        // Open: page | page switcher
        Columns(open, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        var pages = new Grid();
        pages.Children.Add(statusPage);
        pages.Children.Add(commandsPage);
        pages.Children.Add(statsPage);
        Place(open, pages, 0);
        var nav = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        navButtons[0] = NavButton(new Image { Source = sprites.Frame("idle", 0), Width = 26, Height = 10, Stretch = Stretch.Uniform }, Page.Status, "Status");
        navButtons[1] = NavButton(new TextBlock { Text = "/", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center }, Page.Commands, "Commands");
        navButtons[2] = NavButton(Bars(), Page.Stats, "Stats");
        foreach (var b in navButtons) nav.Children.Add(b);
        Place(open, nav, 1);

        // Status page: mascot | title + subtitle | short, or Yes / No
        Columns(statusPage, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        subtitle.Margin = new Thickness(0, 2, 0, 0);
        texts.Children.Add(title);
        texts.Children.Add(subtitle);
        bigShort.Margin = new Thickness(0, 0, 8, 0);
        var right = new Grid();
        right.Children.Add(bigShort);
        right.Children.Add(answers);
        answers.Children.Add(Button("✓ Yes", YesFill, () => OnAnswer?.Invoke(true), 74));
        answers.Children.Add(Button("✕ No", NoFill, () => OnAnswer?.Invoke(false), 66));
        Place(statusPage, bigMascot, 0); Place(statusPage, texts, 1); Place(statusPage, right, 2);

        // Commands page: a scrollable cloud of commands, and a note over it after one is sent
        // No scrollbar (Windows draws a light one); the wheel scrolls, and the last row fades to say there's more.
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = commandList };
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fade.GradientStops.Add(new GradientStop(Colors.Black, 0));
        fade.GradientStops.Add(new GradientStop(Colors.Black, 0.72));
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        fade.Freeze();
        scroll.OpacityMask = fade;
        commandsPage.Children.Add(scroll);
        toastText.Margin = new Thickness(12, 0, 12, 0);
        toastText.TextWrapping = TextWrapping.Wrap;
        toastText.HorizontalAlignment = HorizontalAlignment.Center;
        toast.Child = toastText;
        commandsPage.Children.Add(toast);

        var root = new Grid();
        root.Children.Add(closed);
        root.Children.Add(open);
        Child = root;
        SetExpanded(false, false);
        SetPage(Page.Status);
    }

    static void Columns(Grid g, params GridLength[] widths) { foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w }); }
    static void Place(Grid g, UIElement e, int col) { Grid.SetColumn(e, col); g.Children.Add(e); }

    /// Three little bars, the Stats icon.
    static UIElement Bars()
    {
        var c = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Height = 14 };
        foreach (var h in new[] { 7.0, 11, 14 }) c.Children.Add(new Rectangle { Width = 4, Height = h, Fill = White, Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Bottom, RadiusX = 1, RadiusY = 1 });
        return c;
    }

    /// A clickable rounded box. It marks the mouse events handled, so a click on it never drags the pill.
    static Border Clickable(UIElement content, Brush normal, Brush hover, Action click)
    {
        var b = new Border { Background = normal, CornerRadius = new CornerRadius(8), Child = content, Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = hover;
        b.MouseLeave += (_, _) => b.Background = normal;
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    Border NavButton(UIElement icon, Page page, string tip)
    {
        var b = Clickable(icon, Brushes.Transparent, ChipHover, () => SetPage(page));
        b.Width = 40; b.Height = 30; b.Margin = new Thickness(0, 1, 0, 1); b.ToolTip = tip;
        if (icon is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
        return b;
    }

    static Border Button(string label, Brush fill, Action click, double width)
    {
        var t = Text(13, White, FontWeights.Bold);
        t.Text = label;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var b = Clickable(t, fill, fill, click);
        b.Width = width; b.Height = 34; b.Margin = new Thickness(4, 0, 0, 0);
        b.MouseEnter += (_, _) => b.Opacity = 0.85;
        b.MouseLeave += (_, _) => b.Opacity = 1;
        return b;
    }

    public void SetPage(Page p)
    {
        Page = p;
        statusPage.Visibility = p == Page.Status ? Visibility.Visible : Visibility.Collapsed;
        commandsPage.Visibility = p == Page.Commands ? Visibility.Visible : Visibility.Collapsed;
        statsPage.Visibility = p == Page.Stats ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < navButtons.Length; i++)
        {
            var on = i == (int)p;
            navButtons[i].Background = on ? Selected : Brushes.Transparent;
        }
        OnPageChanged?.Invoke(p);
    }

    /// Square on top when it hangs from the top edge of the screen (like a notch), round otherwise.
    public void SetRoundTop(bool round)
    {
        roundTop = round;
        ApplyCorners();
    }

    void ApplyCorners()
    {
        double r = Expanded ? 18 : 20;
        CornerRadius = roundTop ? new CornerRadius(r) : new CornerRadius(0, 0, r, r);
    }

    public void SetExpanded(bool on, bool animate)
    {
        Expanded = on;
        closed.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        open.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyCorners();
        var size = on ? OpenSize : ClosedSize;
        if (animate)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(WidthProperty, new DoubleAnimation(size.Width, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            BeginAnimation(HeightProperty, new DoubleAnimation(size.Height, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        }
        else
        {
            BeginAnimation(WidthProperty, null);
            BeginAnimation(HeightProperty, null);
            Width = size.Width;
            Height = size.Height;
        }
    }

    public void Show(SceneInfo sc)
    {
        var frame = sprites.Frame(sc.Key, sc.T);
        miniMascot.Source = frame;
        miniTitle.Text = sc.Title;
        miniShort.Text = sc.Short;
        var tone = sc.Mood switch { Mood.Waiting => Orange, Mood.Done => Green, _ => White };
        miniShort.Foreground = tone;
        if (Expanded)
        {
            bigMascot.Source = frame;
            title.Text = sc.Title;
            subtitle.Text = sc.Subtitle;
            bigShort.Text = sc.Short;
            bigShort.Foreground = tone;
            bool asking = sc.Mood == Mood.Waiting;
            answers.Visibility = asking ? Visibility.Visible : Visibility.Collapsed;
            bigShort.Visibility = asking ? Visibility.Collapsed : Visibility.Visible;
        }
        // Claude needs you: pulse amber, strongly at first, then gently, so it's seen from the corner of the eye.
        if (sc.Mood == Mood.Waiting)
        {
            double k = 0.5 + 0.5 * Math.Sin(sc.T * 2 * Math.PI / 1.2);
            double a = sc.T < 10 ? 0.35 + 0.65 * k : 0.15 + 0.35 * k;
            fill.Color = Mix(Ink, Amber, a);
        }
        else if (fill.Color != Ink) fill.Color = Ink;
    }

    static Color Mix(Color a, Color b, double k) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));

    // MARK: Commands page

    public void SetCommands(List<SlashCommand> list)
    {
        if (list.Count == commands.Count && list.TrueForAll(c => commands.Contains(c))) return;
        commands = list;
        commandList.Children.Clear();
        foreach (var cmd in list)
        {
            var t = new TextBlock { FontSize = 13, FontWeight = FontWeights.Medium, Margin = new Thickness(10, 4, 10, 4) };
            t.Inlines.Add(new Run("/") { Foreground = Muted });
            t.Inlines.Add(new Run(cmd.Name)
            {
                Foreground = cmd.Kind switch { CommandKind.Project => Gold, CommandKind.User => Clay, CommandKind.Plugin => Sky, _ => White },
            });
            var c = cmd;
            var chip = Clickable(t, Chip, ChipHover, () => OnPick?.Invoke(c));
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.ToolTip = "/" + cmd.Name;
            commandList.Children.Add(chip);
        }
    }

    /// A short note over the commands (what was typed, or why it couldn't be).
    public void Toast(string message, double seconds = 2.4)
    {
        toastText.Text = message;
        toast.Visibility = Visibility.Visible;
        toastTimer?.Stop();
        toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        toastTimer.Tick += (_, _) => { toastTimer!.Stop(); toast.Visibility = Visibility.Collapsed; };
        toastTimer.Start();
    }

    // MARK: Stats page

    public void SetStats(Usage.Plan? plan, Context.Info? ctx, TodayStats.Totals today)
    {
        statsPage.Children.Clear();
        if (plan != null)
        {
            if (plan.FiveHour is double f)
                statsPage.Children.Add(Stat("5 HOURS" + (plan.FiveReset is double r ? " ↻" + Usage.ResetIn(r) : ""), $"{Math.Round(f)}%", f / 100));
            if (plan.Week is double w)
                statsPage.Children.Add(Stat("WEEK" + (plan.WeekReset is double r2 ? " ↻" + Usage.ResetIn(r2) : ""), $"{Math.Round(w)}%", w / 100));
            var age = DateTime.UtcNow - plan.At;
            if (age > TimeSpan.FromMinutes(5))
                statsPage.Children.Add(Stat("AS OF", age.TotalHours >= 1 ? $"{(int)age.TotalHours}h ago" : $"{(int)age.TotalMinutes}m ago", null, dim: true));
        }
        else statsPage.Children.Add(Stat("PLAN USAGE", "send a prompt in Claude Code", null, dim: true));
        if (ctx != null)
            statsPage.Children.Add(Stat("CONTEXT", $"{Context.Compact(ctx.Tokens)}/{Context.Compact(ctx.Limit)}", (double)ctx.Tokens / ctx.Limit));
        statsPage.Children.Add(Stat("TOKENS TODAY", Context.Compact((int)Math.Min(int.MaxValue, today.Tokens)), null));
        statsPage.Children.Add(Stat("PROMPTS", today.Prompts.ToString(CultureInfo.InvariantCulture), null));
        statsPage.Children.Add(Stat("SESSIONS", today.Sessions.ToString(CultureInfo.InvariantCulture), null));
    }

    static UIElement Stat(string label, string value, double? gauge, bool dim = false)
    {
        var box = new StackPanel { Margin = new Thickness(0, 0, 20, 8) };
        var l = Text(10, Muted, FontWeights.Bold);
        l.Text = label;
        box.Children.Add(l);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        if (gauge is double g)
        {
            g = Math.Clamp(g, 0, 1);
            var color = g >= 0.9 ? Brush(0xFF, 0x5C, 0x54) : g >= 0.7 ? Brush(0xFF, 0xC7, 0x45) : Brush(0x8B, 0xD1, 0x7C);
            var track = new Border { Width = 56, Height = 6, Background = Track, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            track.Child = new Border { Width = Math.Max(2, 56 * g), HorizontalAlignment = HorizontalAlignment.Left, Background = color, CornerRadius = new CornerRadius(3) };
            row.Children.Add(track);
        }
        var v = Text(14, dim ? Muted : White, FontWeights.SemiBold);
        v.Text = value;
        row.Children.Add(v);
        box.Children.Add(row);
        return box;
    }
}

/// The window holding the pill: always on top, never takes the keyboard (clicks leave you where you were),
/// not in the taskbar or Alt+Tab. It's as big as the open pill; the clear part lets clicks through.
/// Drag the pill to put it anywhere; it remembers the spot and opens towards the middle of the screen.
public sealed class Pill : Window
{
    public readonly PillView View;
    public Action? OnClosedClick;
    public Action? OnMoved;
    string dock = "bottom";            // "bottom" (above the taskbar), "top" (hanging from the top edge) or "custom"
    bool anchorTop, hovering, pinned, forceOpen, dragged;
    Point? pressAt;
    double openUntil;
    readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    readonly DispatcherTimer collapseTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly DispatcherTimer peekTimer = new();
    const double Gap = 10;

    public Pill(Sprites sprites, string dock, bool forceOpen)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        Title = "Claude Buddy";
        Width = PillView.OpenSize.Width + 20;
        Height = PillView.OpenSize.Height + 2 * Gap;

        View = new PillView(sprites) { HorizontalAlignment = HorizontalAlignment.Center };
        var root = new Grid();   // no background of its own: only the pill catches the mouse
        root.Children.Add(View);
        Content = root;

        this.forceOpen = forceOpen;
        SetDock(dock);
        if (forceOpen) View.SetExpanded(true, false);

        View.MouseEnter += (_, _) => { hovering = true; collapseTimer.Stop(); if (!View.Expanded) hoverTimer.Start(); };
        View.MouseLeave += (_, _) => { hovering = false; hoverTimer.Stop(); collapseTimer.Start(); };
        // Press and move to drag; press and release to click.
        // Capture the mouse on press, so a quick flick that leaves the pill at once still drags it.
        View.MouseLeftButtonDown += (_, e) => { pressAt = e.GetPosition(this); dragged = false; View.CaptureMouse(); };
        View.MouseMove += (_, e) =>
        {
            if (pressAt is not Point p || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - p).Length < 5) return;
            pressAt = null;
            dragged = true;
            hoverTimer.Stop();
            View.ReleaseMouseCapture();
            try { DragMove(); } catch (InvalidOperationException) { }
            Dropped();
        };
        View.MouseLeftButtonUp += (_, _) =>
        {
            pressAt = null;
            View.ReleaseMouseCapture();
            if (dragged) { dragged = false; return; }
            if (View.Expanded) { if (View.Page == Page.Status) View.OnJump?.Invoke(); }
            else { Peek(3); OnClosedClick?.Invoke(); }
        };
        hoverTimer.Tick += (_, _) => { hoverTimer.Stop(); if (hovering && Mouse.LeftButton == MouseButtonState.Released) Expand(); };
        collapseTimer.Tick += (_, _) => { collapseTimer.Stop(); CollapseIfIdle(); };
        peekTimer.Tick += (_, _) => { peekTimer.Stop(); CollapseIfIdle(); };

        SourceInitialized += (_, _) => NeverActivate();
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.WorkArea)) Place(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Place);
    }

    public string Dock => dock;

    /// "bottom", "top", or "custom" (where you dragged it, kept in Settings).
    public void SetDock(string d)
    {
        dock = d is "top" or "custom" ? d : "bottom";
        anchorTop = dock == "top" || (dock == "custom" && Settings.GetString("PillAnchor", "bottom") == "top");
        View.VerticalAlignment = anchorTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        View.Margin = dock == "top" ? new Thickness(0) : anchorTop ? new Thickness(0, Gap, 0, 0) : new Thickness(0, 0, 0, Gap);
        View.SetRoundTop(dock != "top");
        Place();
    }

    void Place()
    {
        var wa = SystemParameters.WorkArea;
        if (dock == "custom" && TryCustom(out double cx, out double y))
        {
            Left = Math.Round(cx - Width / 2);
            Top = anchorTop ? y - Gap : y - Height + Gap;   // y is the pill's top (opens down) or bottom (opens up)
            return;
        }
        if (dock == "custom") { dock = "bottom"; SetDock("bottom"); return; }   // the saved spot is off-screen now
        Left = Math.Round(wa.Left + (wa.Width - Width) / 2);
        Top = dock == "top" ? wa.Top : wa.Bottom - Height;
    }

    static bool TryCustom(out double cx, out double y)
    {
        var c = CultureInfo.InvariantCulture;
        bool ok = double.TryParse(Settings.GetString("PillX", ""), NumberStyles.Float, c, out cx)
                & double.TryParse(Settings.GetString("PillY", ""), NumberStyles.Float, c, out y);
        // Still on a screen?
        return ok && cx >= SystemParameters.VirtualScreenLeft && cx <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                  && y >= SystemParameters.VirtualScreenTop && y <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
    }

    /// After a drag: remember where the pill is, and open towards the middle of the screen from now on.
    void Dropped()
    {
        var origin = View.TranslatePoint(new Point(0, 0), this);
        double pillLeft = Left + origin.X, pillTop = Top + origin.Y;
        double cx = pillLeft + View.ActualWidth / 2;
        double vsLeft = SystemParameters.VirtualScreenLeft, vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
        cx = Math.Clamp(cx, vsLeft + Width / 2, vsRight - Width / 2);   // room to open without going off-screen
        double midY = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight / 2;
        bool top = pillTop + View.ActualHeight / 2 < midY;
        double y = top ? pillTop : pillTop + View.ActualHeight;
        var c = CultureInfo.InvariantCulture;
        Settings.SetString("PillX", cx.ToString(c));
        Settings.SetString("PillY", y.ToString(c));
        Settings.SetString("PillAnchor", top ? "top" : "bottom");
        Settings.SetString("Dock", "custom");
        SetDock("custom");
        OnMoved?.Invoke();
    }

    public void Expand()
    {
        collapseTimer.Stop();
        if (!View.Expanded) View.SetExpanded(true, true);
    }

    /// Closes unless something keeps it open: the pointer on it, Claude waiting, or a timed peek.
    public void CollapseIfIdle()
    {
        if (forceOpen || hovering || pinned || StatusModel.Now() < openUntil) return;
        if (View.Expanded) View.SetExpanded(false, true);
    }

    /// Opens on its own for a few seconds (Done, previews, a click).
    public void Peek(double seconds)
    {
        openUntil = StatusModel.Now() + seconds;
        Expand();
        peekTimer.Stop();
        peekTimer.Interval = TimeSpan.FromSeconds(seconds + 0.1);
        peekTimer.Start();
    }

    public void MoodChanged(Mood m)
    {
        switch (m)
        {
            case Mood.Waiting:
                pinned = true;   // keep Yes / No in reach until Claude moves on
                View.SetPage(Page.Status);
                Expand();
                break;
            case Mood.Done:
                pinned = false;
                Peek(4);
                break;
            default:
                pinned = false;
                collapseTimer.Start();
                break;
        }
    }

    void NeverActivate()
    {
        var h = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr(ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    const int GWL_EXSTYLE = -20;
    const long WS_EX_NOACTIVATE = 0x08000000L, WS_EX_TOOLWINDOW = 0x00000080L;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
