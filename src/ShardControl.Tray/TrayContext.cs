using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ShardControl.Contracts;

namespace ShardControl.Tray;

/// <summary>Icona nella barra: colore dello Shard Score, menu, avvisi quando il punteggio scende.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly NotifyIcon icon;
    private readonly ServiceConnection service = new();
    private readonly System.Windows.Forms.Timer poll = new() { Interval = 60_000 };
    private readonly EventWaitHandle showSignal = new(false, EventResetMode.AutoReset, @"Local\ShardControl.Tray.Show");
    private readonly RegisteredWaitHandle showWait;
    // controllo invisibile per tornare sul thread dell'interfaccia dai callback in background
    private readonly Control invoker = new();
    private MainWindow? window;
    private int? lastScore;

    public TrayContext(bool startHidden)
    {
        icon = new NotifyIcon
        {
            Icon = MakeIcon(Color.FromArgb(0x68, 0x68, 0x68)),
            Text = "Shard Control · avvio…",
            Visible = true,
            ContextMenuStrip = BuildMenu(),
        };
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        // un secondo avvio dell'app porta in primo piano questa finestra
        _ = invoker.Handle;
        showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => invoker.BeginInvoke(ShowWindow), null, -1, false);

        poll.Tick += async (_, _) => await RefreshAsync();
        poll.Start();
        _ = RefreshAsync();
        if (!startHidden) ShowWindow();
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Apri Shard Control", null, (_, _) => ShowWindow());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Esci", null, (_, _) => ExitThread());
        return menu;
    }

    private void ShowWindow()
    {
        if (window is null || window.IsDisposed) window = new MainWindow();
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    private async Task RefreshAsync()
    {
        var status = await service.GetStatusAsync(CancellationToken.None);
        if (status?.LastCheckup is not { } report)
        {
            SetIcon(Color.FromArgb(0x68, 0x68, 0x68));
            icon.Text = status is null ? "Shard Control · servizio non raggiungibile" : "Shard Control · primo check-up in corso";
            return;
        }

        var score = report.Score;
        SetIcon(ScoreColor(score));
        var label = status.Tier == Tier.Base ? "" : status.Tier == Tier.Vip ? " · VIP" : " · Pro";
        icon.Text = $"Shard Control · Shard Score {score}/100{label}";

        if (lastScore is { } previous && score < 60 && previous >= 60)
        {
            icon.ShowBalloonTip(8000, "Il tuo PC ha bisogno di attenzione",
                $"Lo Shard Score è sceso a {score}. Apri Shard Control per vedere cosa sistemare.", ToolTipIcon.Warning);
        }
        lastScore = score;
    }

    private static Color ScoreColor(int score) => score switch
    {
        >= 80 => Color.FromArgb(0x2B, 0xD9, 0xA0),
        >= 60 => Color.FromArgb(0xFF, 0xA3, 0x1A),
        _ => Color.FromArgb(0xFF, 0x4D, 0x5E),
    };

    private void SetIcon(Color state)
    {
        var old = icon.Icon;
        icon.Icon = MakeIcon(state);
        old?.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    /// <summary>Disegna l'icona: le due schegge bianche con un segno del colore dello stato.</summary>
    private static Icon MakeIcon(Color state)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var white = new SolidBrush(Color.White);
            g.FillPolygon(white, [new PointF(5, 13), new PointF(24, 2), new PointF(21, 11), new PointF(5, 24)]);
            g.FillPolygon(white, [new PointF(10, 23), new PointF(24, 13), new PointF(21, 22), new PointF(7, 31)]);
            using var dot = new SolidBrush(state);
            g.FillEllipse(dot, 20, 20, 11, 11);
        }
        var handle = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    protected override void ExitThreadCore()
    {
        poll.Stop();
        showWait.Unregister(null);
        icon.Visible = false;
        icon.Dispose();
        service.Dispose();
        window?.Dispose();
        invoker.Dispose();
        base.ExitThreadCore();
    }
}
