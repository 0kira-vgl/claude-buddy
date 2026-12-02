using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClaudeBuddy;

public sealed class Options
{
    public bool Always, NoSetup, Expanded, JustInstalled;
    public string? Dock, Preview, SnapshotDir;

    /// --always        show even while Claude isn't running
    /// --no-setup      run from here, without installing or touching Claude Code's settings
    /// --expanded      keep the pill open
    /// --dock top|bottom, --preview working|waiting|done|..., --snapshot <folder> (render pictures, then quit)
    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--always": o.Always = true; break;
                case "--no-setup": o.NoSetup = true; break;
                case "--expanded": o.Expanded = true; break;
                case "--installed": o.JustInstalled = true; break;
                case "--dock" when i + 1 < args.Length: o.Dock = args[++i]; break;
                case "--preview" when i + 1 < args.Length: o.Preview = args[++i]; break;
                case "--snapshot" when i + 1 < args.Length: o.SnapshotDir = args[++i]; break;
            }
        }
        return o;
    }
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // What Claude Code runs: no window, no output, done in a moment.
        if (args.Length >= 2 && args[0] == "--hook") return Hook.Run(args[1]);
        if (args.Length >= 1 && args[0] == "--statusline") return Hook.StatusLine();
        if (args.Length >= 1 && args[0] == "--connect") { Setup.ConnectHooks(); return 0; }
        if (args.Length >= 1 && args[0] == "--disconnect") { Setup.DisconnectHooks(); return 0; }

        var o = Options.Parse(args);
        if (o.SnapshotDir != null) return Snapshot.Run(o.SnapshotDir);
        if (!Setup.EnsureInstalled(o)) return 0;

        using var single = new Mutex(true, @"Local\ClaudeBuddy", out bool first);
        if (!first) return 0;   // already running
        return new TrayApp(o).Run();
    }
}

/// Renders the pill in its main states to PNGs, without showing anything (for the screenshot tests).
public static class Snapshot
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var sprites = Sprites.Load();
        var model = new StatusModel();
        var shots = new (string name, Mood mood, string activity, string celebration, bool open, bool top, double t)[]
        {
            ("closed-idle", Mood.Idle, "command", "normal", false, false, 2.0),
            ("closed-working", Mood.Working, "command", "normal", false, false, 1.5),
            ("open-working", Mood.Working, "command", "normal", true, false, 1.5),
            ("open-reading-top", Mood.Working, "read", "normal", true, true, 2.0),
            ("open-waiting", Mood.Waiting, "command", "normal", true, false, 0.6),
            ("open-done-push", Mood.Done, "command", "push", true, false, 1.2),
        };
        foreach (var s in shots)
        {
            model.StartPreview(s.mood, s.activity, s.celebration, 999);
            var scene = model.Scene() with { T = s.t };   // a fixed moment, so pictures are repeatable
            var view = new PillView(sprites);
            view.SetDock(s.top);
            view.SetExpanded(s.open, false);
            view.Show(scene);
            var size = s.open ? PillView.OpenSize : PillView.ClosedSize;
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)(size.Width * 2), (int)(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create(Path.Combine(dir, s.name + ".png"));
            png.Save(file);
        }
        return 0;
    }
}
