using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace YutaDynamicIsland.Services;

/// <summary>
/// Manages the Windows system tray NotifyIcon and context menu with full handle disposal.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _showHideItem;
    private readonly ToolStripMenuItem _clickThroughItem;
    private bool _disposed;

    public event Action? ToggleVisibilityRequested;
    public event Action? ToggleExpandRequested;
    public event Action<bool>? ClickThroughToggled;
    public event Action? ClearCacheRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _trayIcon = CreateCapsuleIcon();
        _menu = new ContextMenuStrip();

        _showHideItem = new ToolStripMenuItem("Hide Island", null, (_, _) => ToggleVisibilityRequested?.Invoke());
        var expandItem = new ToolStripMenuItem("Expand / Collapse", null, (_, _) => ToggleExpandRequested?.Invoke());

        _clickThroughItem = new ToolStripMenuItem("Click-Through Mode (WS_EX_TRANSPARENT)")
        {
            CheckOnClick = true,
            Checked = false
        };
        _clickThroughItem.CheckedChanged += (_, _) => ClickThroughToggled?.Invoke(_clickThroughItem.Checked);

        var clearCacheItem = new ToolStripMenuItem("Clear Lyrics & Cover Cache", null, (_, _) => ClearCacheRequested?.Invoke());
        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke());

        _menu.Items.Add(_showHideItem);
        _menu.Items.Add(expandItem);
        _menu.Items.Add(_clickThroughItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(clearCacheItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Yuta Dynamic Island",
            ContextMenuStrip = _menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => ToggleExpandRequested?.Invoke();
    }

    public void UpdateVisibilityLabel(bool isVisible)
    {
        _showHideItem.Text = isVisible ? "Hide Island" : "Show Island";
    }

    private static Icon CreateCapsuleIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(255, 16, 16, 20));
        using var borderPen = new Pen(Color.FromArgb(255, 168, 85, 247), 2f);
        using var path = new GraphicsPath();
        path.AddArc(2, 9, 14, 14, 90, 180);
        path.AddArc(16, 9, 14, 14, 270, 180);
        path.CloseFigure();

        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        using var dotBrush = new SolidBrush(Color.FromArgb(255, 168, 85, 247));
        g.FillEllipse(dotBrush, 8, 13, 6, 6);
        g.FillRectangle(dotBrush, 17, 14, 7, 4);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _trayIcon.Dispose();
    }
}
