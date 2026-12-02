using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ClaudeBuddy;

/// The pill's contents: the mascot, what Claude is doing, and for how long. Closed it's a small pill;
/// open it adds the details. Kept apart from the window so the screenshot tests can render it alone.
public sealed class PillView : Border
{
    public static readonly Size ClosedSize = new(250, 40), OpenSize = new(470, 100);
    static readonly Color Ink = Color.FromRgb(0x0E, 0x0E, 0x10), Amber = Color.FromRgb(0x5A, 0x33, 0x0C);
    static readonly SolidColorBrush Muted = Frozen(Color.FromRgb(0xA3, 0xA0, 0x9A)), Orange = Frozen(Color.FromRgb(0xFF, 0x9E, 0x33)),
        Green = Frozen(Color.FromRgb(0x73, 0xD9, 0x80)), White = Frozen(Colors.White);

    readonly Sprites sprites;
    readonly Image mascot = new() { VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };
    readonly TextBlock title = new() { Foreground = White, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock subtitle = new() { Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
    readonly TextBlock shortText = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly SolidColorBrush fill = new(Ink);
    bool dockTop;

    public bool Expanded { get; private set; }

    static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public PillView(Sprites sprites)
    {
        this.sprites = sprites;
        Background = fill;
        BorderBrush = Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        BorderThickness = new Thickness(1);
        SnapsToDevicePixels = true;
        Cursor = Cursors.Hand;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        RenderOptions.SetBitmapScalingMode(mascot, BitmapScalingMode.HighQuality);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        texts.Children.Add(title);
        texts.Children.Add(subtitle);
        var grid = new Grid { Margin = new Thickness(10, 0, 16, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(mascot, 0);
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(shortText, 2);
        grid.Children.Add(mascot);
        grid.Children.Add(texts);
        grid.Children.Add(shortText);
        Child = grid;
        ApplyLayout();
        Width = ClosedSize.Width;
        Height = ClosedSize.Height;
    }

    /// Hanging from the top of the screen it's square on top, like a notch; above the taskbar it's round.
    public void SetDock(bool top)
    {
        dockTop = top;
        ApplyLayout();
    }

    void ApplyLayout()
    {
        double r = Expanded ? 18 : 20;
        CornerRadius = dockTop ? new CornerRadius(0, 0, r, r) : new CornerRadius(r);
        if (Expanded)
        {
            mascot.Width = 160; mascot.Height = 60;
            title.FontSize = 18;
            subtitle.FontSize = 12.5;
            subtitle.Visibility = Visibility.Visible;
            shortText.FontSize = 15;
        }
        else
        {
            mascot.Width = 72; mascot.Height = 27;
            title.FontSize = 13;
            subtitle.Visibility = Visibility.Collapsed;
            shortText.FontSize = 13;
        }
    }

    public void SetExpanded(bool on, bool animate)
    {
        Expanded = on;
        ApplyLayout();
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
        mascot.Source = sprites.Frame(sc.Key, sc.T);
        title.Text = sc.Title;
        subtitle.Text = sc.Subtitle;
        shortText.Text = sc.Short;
        shortText.Foreground = sc.Mood switch { Mood.Waiting => Orange, Mood.Done => Green, _ => White };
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
}

/// The window holding the pill: always on top, never takes the keyboard (clicks leave you where you were),
/// not in the taskbar or Alt+Tab. It's as big as the open pill; the clear part lets clicks through.
public sealed class Pill : Window
{
    public readonly PillView View;
    public Action? OnJump;
    bool dockTop, hovering, pinned, forceOpen;
    double openUntil;
    readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    readonly DispatcherTimer collapseTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly DispatcherTimer peekTimer = new();
    const double Gap = 10;

    public Pill(Sprites sprites, bool top, bool forceOpen)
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
        Height = PillView.OpenSize.Height + Gap + 10;

        View = new PillView(sprites) { HorizontalAlignment = HorizontalAlignment.Center };
        var root = new Grid();   // no background: only the pill catches the mouse
        root.Children.Add(View);
        Content = root;

        this.forceOpen = forceOpen;
        SetDock(top);
        if (forceOpen) View.SetExpanded(true, false);

        View.MouseEnter += (_, _) => { hovering = true; collapseTimer.Stop(); if (!View.Expanded) hoverTimer.Start(); };
        View.MouseLeave += (_, _) => { hovering = false; hoverTimer.Stop(); collapseTimer.Start(); };
        View.MouseLeftButtonUp += (_, _) =>
        {
            if (View.Expanded) OnJump?.Invoke();
            else Peek(3);
        };
        hoverTimer.Tick += (_, _) => { hoverTimer.Stop(); if (hovering) Expand(); };
        collapseTimer.Tick += (_, _) => { collapseTimer.Stop(); CollapseIfIdle(); };
        peekTimer.Tick += (_, _) => { peekTimer.Stop(); CollapseIfIdle(); };

        SourceInitialized += (_, _) => NeverActivate();
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.WorkArea)) Place(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Place);
    }

    public bool DockTop => dockTop;

    public void SetDock(bool top)
    {
        dockTop = top;
        View.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        View.Margin = top ? new Thickness(0) : new Thickness(0, 0, 0, Gap);
        View.SetDock(top);
        Place();
    }

    /// Centred on the main screen, just above the taskbar, or hanging from the top edge.
    void Place()
    {
        var wa = SystemParameters.WorkArea;
        Left = Math.Round(wa.Left + (wa.Width - Width) / 2);
        Top = dockTop ? wa.Top : wa.Bottom - Height;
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
                pinned = true;   // keep it in view until Claude moves on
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
