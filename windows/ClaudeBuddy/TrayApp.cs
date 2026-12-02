using System;
using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace ClaudeBuddy;

/// The app: tray icon and menu, the pill, notifications, and staying out of sight while Claude isn't running.
public sealed class TrayApp
{
    readonly Options opts;
    readonly StatusModel model = new();
    Sprites sprites = null!;
    Pill pill = null!;
    WF.NotifyIcon tray = null!;
    readonly DispatcherTimer tickTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer frameTimer = new();
    readonly DispatcherTimer presenceTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool asleep, hiddenByUser;
    double? goneSince;

    public TrayApp(Options o) => opts = o;

    static bool OnlyWithClaude { get => Settings.Get("OnlyWithClaude", true); set => Settings.Set("OnlyWithClaude", value); }
    static bool Notify { get => Settings.Get("Notifications", true); set => Settings.Set("Notifications", value); }
    bool DockTop => opts.Dock != null ? opts.Dock == "top" : Settings.GetString("Dock", "bottom") == "top";

    public int Run()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        sprites = Sprites.Load();
        pill = new Pill(sprites, DockTop, opts.Expanded) { OnJump = () => Host.Activate(model.FocusSession?.Id) };
        BuildTray();

        model.MoodChanged += OnMood;
        tickTimer.Tick += (_, _) => { model.Tick(); UpdateTooltip(); };
        frameTimer.Interval = TimeSpan.FromSeconds(1 / sprites.Fps);
        frameTimer.Tick += (_, _) => pill.View.Show(model.Scene());
        presenceTimer.Tick += (_, _) => CheckForClaude();

        model.Tick();
        bool present = opts.Always || !OnlyWithClaude || Presence.ClaudeRunning();
        if (present || opts.JustInstalled) Wake(); else Sleep();
        if (opts.Preview is string p) StartPreview(p);
        if (opts.JustInstalled) Greet();
        tickTimer.Start();
        presenceTimer.Start();

        app.Run();
        tray.Visible = false;
        tray.Dispose();
        return 0;
    }

    // MARK: Claude coming and going

    void CheckForClaude()
    {
        if (opts.Always || !OnlyWithClaude || Presence.ClaudeRunning())
        {
            goneSince = null;
            if (asleep) Wake();
        }
        else if (!asleep)
        {
            // Wait a moment, so quitting and restarting Claude doesn't make it flicker.
            double now = StatusModel.Now();
            if (goneSince is double g) { if (now - g >= 3) Sleep(); }
            else goneSince = now;
        }
    }

    void Sleep()
    {
        asleep = true;
        goneSince = null;
        pill.Hide();
        tray.Visible = false;
        frameTimer.Stop();
    }

    void Wake()
    {
        asleep = false;
        tray.Visible = true;
        pill.View.Show(model.Scene());
        if (!hiddenByUser) pill.Show();
        frameTimer.Start();
    }

    void OnMood(Mood m)
    {
        if (hiddenByUser && m != Mood.Idle) { hiddenByUser = false; if (!asleep) pill.Show(); }   // a status change brings it back
        pill.MoodChanged(m);
        if (asleep || model.Previewing || !Notify) return;
        var sc = model.Scene();
        if (m == Mood.Waiting) Note("Claude needs you", sc.Subtitle);
        else if (m == Mood.Done) Note("Claude is done", sc.Subtitle);
    }

    void Note(string title, string text) => tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None);

    void Greet()
    {
        Note("Claude Buddy is ready", "It shows up whenever Claude is running. Hover it to open, or right-click this icon for options.");
        pill.Peek(5);
    }

    void UpdateTooltip()
    {
        var text = "Claude Buddy: " + model.Scene().Title.TrimEnd('.');
        tray.Text = text.Length > 63 ? text[..63] : text;
    }

    // MARK: Tray icon and menu

    void BuildTray()
    {
        tray = new WF.NotifyIcon { Icon = TrayIcon(), Text = "Claude Buddy", Visible = false };
        var menu = new WF.ContextMenuStrip();
        var status = new WF.ToolStripMenuItem("Ready") { Enabled = false };
        menu.Items.Add(status);
        menu.Items.Add(new WF.ToolStripSeparator());

        var show = new WF.ToolStripMenuItem("Hide Claude Buddy", null, (_, _) => ToggleHidden());
        menu.Items.Add(show);
        var position = new WF.ToolStripMenuItem("Position");
        var bottom = new WF.ToolStripMenuItem("Above the taskbar", null, (_, _) => SetDock(false));
        var top = new WF.ToolStripMenuItem("Top of the screen", null, (_, _) => SetDock(true));
        position.DropDownItems.Add(bottom);
        position.DropDownItems.Add(top);
        menu.Items.Add(position);
        var only = Toggle(menu, "Only while Claude is running", () => OnlyWithClaude, v => { OnlyWithClaude = v; CheckForClaude(); });
        var notify = Toggle(menu, "Notifications", () => Notify, v => Notify = v);
        var login = Toggle(menu, "Start when I log in", () => Settings.Get("StartAtLogin", true),
                           v => { Settings.Set("StartAtLogin", v); Setup.SetStartAtLogin(v); });
        menu.Items.Add(new WF.ToolStripSeparator());

        var preview = new WF.ToolStripMenuItem("Preview animation");
        foreach (var (label, key) in new[] { ("Working", "working"), ("Reading", "read"), ("Writing", "write"), ("Needs you", "waiting"),
                                             ("Done", "done"), ("Done: push", "done-push"), ("Done: tests", "done-tests") })
            preview.DropDownItems.Add(label, null, (_, _) => StartPreview(key));
        menu.Items.Add(preview);
        menu.Items.Add(new WF.ToolStripSeparator());

        var connect = new WF.ToolStripMenuItem("Connect to Claude Code", null, (_, _) => ToggleConnect());
        menu.Items.Add(connect);
        menu.Items.Add("Uninstall Claude Buddy…", null, (_, _) => Uninstall());
        menu.Items.Add("Quit Claude Buddy", null, (_, _) => Quit());

        menu.Opening += (_, _) =>
        {
            var sc = model.Scene();
            status.Text = $"{sc.Title.TrimEnd('.')}: {sc.Subtitle}";
            show.Text = hiddenByUser ? "Show Claude Buddy" : "Hide Claude Buddy";
            bottom.Checked = !pill.DockTop;
            top.Checked = pill.DockTop;
            only.Checked = OnlyWithClaude;
            notify.Checked = Notify;
            login.Checked = Settings.Get("StartAtLogin", true);
            connect.Text = Setup.Connected ? "Disconnect from Claude Code" : "Connect to Claude Code";
        };
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != WF.MouseButtons.Left) return;
            if (hiddenByUser) ToggleHidden();
            pill.Peek(4);
        };
    }

    static WF.ToolStripMenuItem Toggle(WF.ContextMenuStrip menu, string title, Func<bool> get, Action<bool> set)
    {
        var item = new WF.ToolStripMenuItem(title) { Checked = get() };
        item.Click += (_, _) => { set(!get()); item.Checked = get(); };
        menu.Items.Add(item);
        return item;
    }

    static Icon TrayIcon()
    {
        using var stream = Sprites.Resource("sprites/tray.png");
        using var source = new Bitmap(stream);
        using var small = new Bitmap(source, new System.Drawing.Size(32, 32));
        return Icon.FromHandle(small.GetHicon());
    }

    void ToggleHidden()
    {
        hiddenByUser = !hiddenByUser;
        if (hiddenByUser) pill.Hide();
        else if (!asleep) pill.Show();
    }

    void SetDock(bool top)
    {
        Settings.SetString("Dock", top ? "top" : "bottom");
        pill.SetDock(top);
    }

    void StartPreview(string key)
    {
        var (mood, activity, celebration) = key switch
        {
            "waiting" => (Mood.Waiting, "command", "normal"),
            "done" => (Mood.Done, "command", "normal"),
            "done-push" => (Mood.Done, "command", "push"),
            "done-tests" => (Mood.Done, "command", "tests"),
            "working" => (Mood.Working, "command", "normal"),
            _ => (Mood.Working, key, "normal"),
        };
        double secs = mood == Mood.Done ? 12 : 10;
        if (hiddenByUser) ToggleHidden();
        model.StartPreview(mood, activity, celebration, secs);
        pill.Peek(secs);
    }

    void ToggleConnect()
    {
        try
        {
            if (Setup.Connected)
            {
                Setup.DisconnectHooks();
                Settings.Set("Connected", false);
                Note("Disconnected", "Claude Code won't report to Claude Buddy any more.");
            }
            else
            {
                var note = Setup.ConnectHooks();
                Settings.Set("Connected", true);
                Note("Connected to Claude Code", note ?? "New Claude Code sessions will show up here.");
            }
        }
        catch (Exception e)
        {
            MessageBox.Show("Couldn't update Claude Code's settings.json:\n\n" + e.Message, "Claude Buddy");
        }
    }

    void Uninstall()
    {
        var answer = MessageBox.Show(
            "Uninstall Claude Buddy?\n\nThis removes its Claude Code hooks (your other settings stay), the login item, and the app.",
            "Claude Buddy", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        Setup.Uninstall();
        Quit();
    }

    void Quit()
    {
        tray.Visible = false;
        Application.Current.Shutdown();
    }
}
