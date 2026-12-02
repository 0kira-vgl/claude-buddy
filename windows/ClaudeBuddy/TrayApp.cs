using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace ClaudeBuddy;

/// The app: tray icon and menu, the pill and its pages, notifications, updates, and staying out of sight
/// while Claude isn't running.
public sealed class TrayApp
{
    readonly Options opts;
    readonly StatusModel model = new();
    readonly TodayStats today = new();
    Sprites sprites = null!;
    Pill pill = null!;
    WF.NotifyIcon tray = null!;
    readonly DispatcherTimer tickTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer frameTimer = new();
    readonly DispatcherTimer presenceTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(3) };
    bool asleep, hiddenByUser;
    double? goneSince;
    double lastStats = -1e9;
    Updater.Release? pendingUpdate;
    bool updating;

    public TrayApp(Options o) => opts = o;

    static bool OnlyWithClaude { get => Settings.Get("OnlyWithClaude", true); set => Settings.Set("OnlyWithClaude", value); }
    static bool Notify { get => Settings.Get("Notifications", true); set => Settings.Set("Notifications", value); }
    static bool RunCommands { get => Settings.Get("RunCommands", false); set => Settings.Set("RunCommands", value); }
    string Dock => opts.Dock ?? Settings.GetString("Dock", "bottom");

    public int Run()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        sprites = Sprites.Load();
        pill = new Pill(sprites, Dock, opts.Expanded);
        pill.View.OnJump = () => Host.Activate(model.FocusSession?.Id);
        pill.View.OnPick = SendCommand;
        pill.View.OnAnswer = Answer;
        pill.View.OnPageChanged = p =>
        {
            if (p == Page.Commands) LoadCommands();
            if (p == Page.Stats) { today.Refresh(5); lastStats = -1e9; }
        };
        BuildTray();

        model.MoodChanged += OnMood;
        tickTimer.Tick += (_, _) => { model.Tick(); UpdateTooltip(); };
        frameTimer.Interval = TimeSpan.FromSeconds(1 / sprites.Fps);
        frameTimer.Tick += (_, _) => Frame();
        presenceTimer.Tick += (_, _) => CheckForClaude();
        updateTimer.Tick += (_, _) => { if (Updater.Due) CheckForUpdate(manual: false); };

        model.Tick();
        bool present = opts.Always || !OnlyWithClaude || Presence.ClaudeRunning();
        if (present || opts.JustInstalled || opts.JustUpdated) Wake(); else Sleep();
        if (opts.Preview is string p) StartPreview(p);
        if (opts.JustInstalled) Greet();
        if (opts.JustUpdated) Note($"Claude Buddy {Updater.CurrentLabel}", "Updated. Thanks for keeping it fresh!");
        tickTimer.Start();
        presenceTimer.Start();
        updateTimer.Start();
        // First update check a minute and a half after starting, then at most once a day.
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
        first.Tick += (_, _) => { first.Stop(); if (Updater.Due) CheckForUpdate(manual: false); };
        first.Start();

        app.Run();
        tray.Visible = false;
        tray.Dispose();
        return 0;
    }

    void Frame()
    {
        pill.View.Show(model.Scene());
        if (pill.View.Expanded && pill.View.Page == Page.Stats)
        {
            today.Refresh(15);
            double now = StatusModel.Now();
            if (now - lastStats > 1)
            {
                lastStats = now;
                pill.View.SetStats(Usage.Latest(), Context.Of(model.FocusSession?.Id), today.Current);
            }
        }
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
        Note("Claude Buddy is ready", "It shows up whenever Claude is running. Hover it to open, drag it anywhere, or right-click this icon for options.");
        pill.Peek(5);
    }

    void UpdateTooltip()
    {
        var text = "Claude Buddy: " + model.Scene().Title.TrimEnd('.');
        tray.Text = text.Length > 63 ? text[..63] : text;
    }

    // MARK: Commands and answers

    void LoadCommands()
    {
        var sid = model.FocusSession?.Id;
        var meta = sid == null ? Array.Empty<string>() : StatusModel.Meta(sid);
        var project = meta.Length > 6 ? meta[6].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        var host = Host.Find(sid);
        bool noTerminal = host != IntPtr.Zero && Keyboard.NoTerminal(Keyboard.ProcessName(host), meta);
        pill.View.SetCommands(CommandCatalog.Load(noTerminal, project));
    }

    /// Types "/name" into the app running Claude (bringing it forward first), and Enter if that's on.
    void SendCommand(SlashCommand cmd)
    {
        var text = "/" + cmd.Name;
        bool run = RunCommands;
        Keyboard.WithTarget(model.FocusSession?.Id, (_, app) =>
        {
            Keyboard.Type(text);
            if (run) Task.Delay(150).ContinueWith(_ => Keyboard.Press(Keyboard.Enter));
            pill.View.Toast(run ? $"Ran {text}" : $"Typed {text}. Press Enter to run it");
        }, () => pill.View.Toast("No Claude window found. Start Claude first"));
    }

    /// Answers the permission prompt of the waiting session: Enter approves, Esc rejects.
    void Answer(bool approve)
    {
        var sid = model.Waiting.OrderByDescending(s => s.Updated).FirstOrDefault()?.Id;
        Keyboard.WithTarget(sid, (_, _) => Keyboard.Press(approve ? Keyboard.Enter : Keyboard.Escape),
            () => Note("Claude Buddy", "Couldn't find the Claude window that's asking."));
    }

    // MARK: Updates

    async void CheckForUpdate(bool manual)
    {
        try
        {
            var r = await Updater.CheckAsync();
            Updater.MarkChecked();
            if (r != null)
            {
                pendingUpdate = r;
                if (manual) UpdateNow();
                else if (Settings.GetString("NotifiedVersion", "") != r.Tag)
                {
                    Settings.SetString("NotifiedVersion", r.Tag);
                    Note($"Claude Buddy {r.Version} is available", "Click here to update, or use the tray icon's menu.");
                }
            }
            else if (manual)
                MessageBox.Show($"Claude Buddy is up to date (version {Updater.CurrentLabel}).", "Claude Buddy");
        }
        catch (Exception e)
        {
            if (manual) MessageBox.Show("Couldn't check for updates:\n\n" + e.Message, "Claude Buddy");
        }
    }

    async void UpdateNow()
    {
        if (pendingUpdate is not Updater.Release r || updating) return;
        var answer = MessageBox.Show(
            $"Update Claude Buddy to {r.Version}?\n\nIt downloads the new ClaudeBuddy.exe ({r.Size / 1_000_000} MB) from GitHub, checks it, and restarts.",
            "Claude Buddy", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        updating = true;
        try
        {
            Note("Updating Claude Buddy", $"Downloading version {r.Version}…");
            var path = await Updater.DownloadAsync(r);
            Updater.Install(path);   // the new copy replaces this one and restarts
            Quit();
        }
        catch (Exception e)
        {
            updating = false;
            MessageBox.Show("Couldn't update:\n\n" + e.Message, "Claude Buddy");
        }
    }

    // MARK: Tray icon and menu

    void BuildTray()
    {
        tray = new WF.NotifyIcon { Icon = TrayIcon(), Text = "Claude Buddy", Visible = false };
        var menu = new WF.ContextMenuStrip();
        var status = new WF.ToolStripMenuItem("Ready") { Enabled = false };
        menu.Items.Add(status);
        var update = new WF.ToolStripMenuItem("Update Claude Buddy…", null, (_, _) => UpdateNow()) { Visible = false };
        menu.Items.Add(update);
        menu.Items.Add(new WF.ToolStripSeparator());

        var show = new WF.ToolStripMenuItem("Hide Claude Buddy", null, (_, _) => ToggleHidden());
        menu.Items.Add(show);
        var position = new WF.ToolStripMenuItem("Position");
        var bottom = new WF.ToolStripMenuItem("Above the taskbar", null, (_, _) => SetDock("bottom"));
        var top = new WF.ToolStripMenuItem("Top of the screen", null, (_, _) => SetDock("top"));
        var custom = new WF.ToolStripMenuItem("Where I dragged it") { Enabled = false };
        position.DropDownItems.Add(bottom);
        position.DropDownItems.Add(top);
        position.DropDownItems.Add(custom);
        menu.Items.Add(position);
        var only = Toggle(menu, "Only while Claude is running", () => OnlyWithClaude, v => { OnlyWithClaude = v; CheckForClaude(); });
        var run = Toggle(menu, "Run slash commands right away", () => RunCommands, v => RunCommands = v);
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

        menu.Items.Add("Check for Updates…", null, (_, _) => CheckForUpdate(manual: true));
        var auto = Toggle(menu, "Check for updates automatically", () => Settings.Get("CheckForUpdates", true), v => Settings.Set("CheckForUpdates", v));
        var connect = new WF.ToolStripMenuItem("Connect to Claude Code", null, (_, _) => ToggleConnect());
        menu.Items.Add(connect);
        menu.Items.Add("Uninstall Claude Buddy…", null, (_, _) => Uninstall());
        menu.Items.Add($"Quit Claude Buddy ({Updater.CurrentLabel})", null, (_, _) => Quit());

        menu.Opening += (_, _) =>
        {
            var sc = model.Scene();
            status.Text = $"{sc.Title.TrimEnd('.')}: {sc.Subtitle}";
            update.Visible = pendingUpdate != null;
            update.Text = pendingUpdate is Updater.Release r ? $"Update to {r.Version}…" : "";
            show.Text = hiddenByUser ? "Show Claude Buddy" : "Hide Claude Buddy";
            bottom.Checked = pill.Dock == "bottom";
            top.Checked = pill.Dock == "top";
            custom.Visible = custom.Checked = pill.Dock == "custom";
            only.Checked = OnlyWithClaude;
            run.Checked = RunCommands;
            notify.Checked = Notify;
            login.Checked = Settings.Get("StartAtLogin", true);
            auto.Checked = Settings.Get("CheckForUpdates", true);
            connect.Text = Setup.Connected ? "Disconnect from Claude Code" : "Connect to Claude Code";
        };
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != WF.MouseButtons.Left) return;
            if (hiddenByUser) ToggleHidden();
            pill.Peek(4);
        };
        tray.BalloonTipClicked += (_, _) => { if (pendingUpdate != null) UpdateNow(); };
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

    void SetDock(string d)
    {
        Settings.SetString("Dock", d);
        pill.SetDock(d);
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
