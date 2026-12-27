using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace PeripheralBattery.UI;

/// <summary>Small tile docked in the free taskbar area beside the notification area: device glyph, battery glyph and percentage for the lowest online device.</summary>
public sealed class WidgetForm : Form
{
    private const int HeightDip = 32;
    private const int MaxSegments = 3;
    private const int GlyphWidthDip = 15;
    private const int GlyphHeightDip = 16;
    private const int BatteryWidthDip = 24;
    private const int BatteryHeightDip = 12;
    private const int BatteryGapDip = 4;
    private const int SegmentGapDip = 10;
    private const int PadLeftDip = 7;
    private const int PadRightDip = 9;
    private const int EmptyWidthDip = 42;
    private const float SegmentWidthDip = GlyphWidthDip + BatteryGapDip + BatteryWidthDip;
    private const float StartSlotDip = 45f; // width of the Start button (+ gap) used when its window handle is unavailable

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const byte AC_SRC_OVER = 0;
    private const byte AC_SRC_ALPHA = 1;
    private const uint ULW_ALPHA = 0x02;
    private static readonly IntPtr HwndTopMost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Width, Height;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    private readonly ToolTip tip = new() { InitialDelay = 350, ReshowDelay = 150, AutoPopDelay = 6000 };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1500 };
    private List<DeviceState> shown = new();
    private float scale = 1f;
    private bool light;
    private bool hover;
    private bool hiddenByUs;
    private bool contentDirty = true;
    private string tooltipText = "外设电量";

    /// <summary>Raised on a left click; the owner toggles the device list.</summary>
    public event Action? ToggleRequested;

    /// <summary>True while the tile is actually docked and shown on the taskbar.</summary>
    public bool IsDocked => IsHandleCreated && !hiddenByUs;

    public WidgetForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000); // off-screen until RefreshPlacement docks it on the taskbar
        Size = new Size((int)WidthDipFor(0), HeightDip);
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "外设电量";
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        light = UiDrawing.IsLightTheme();
        timer.Tick += (_, _) => RefreshPlacement();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // WS_EX_TOOLWINDOW keeps the tile out of Alt+Tab; WS_EX_LAYERED gives a per-pixel alpha surface.
            cp.ExStyle |= 0x00000080 | WS_EX_LAYERED;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RefreshPlacement();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        TopMost = true;
        timer.Start();
        RefreshPlacement();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        base.OnFormClosed(e);
    }

    /// <summary>Device segments shown on the taskbar: up to three online devices with usable readings, lowest level first.</summary>
    public void UpdateDevices(IReadOnlyList<DeviceState> snapshot)
    {
        var online = snapshot.Where(d => d.Online).ToList();
        shown = online
            .Where(d => (d.Level is not null && d.LevelTrusted) || d.Charging)
            .OrderBy(d => d.Level is int level && d.LevelTrusted ? level : int.MaxValue)
            .ThenBy(d => d.Kind)
            .Take(MaxSegments)
            .ToList();
        tooltipText = BuildTooltip(online.Count);
        tip.SetToolTip(this, tooltipText);
        contentDirty = true;
        RefreshPlacement();
    }

    private static float WidthDipFor(int count) => count <= 0
        ? EmptyWidthDip
        : PadLeftDip + count * SegmentWidthDip + (count - 1) * SegmentGapDip + PadRightDip;

    private string BuildTooltip(int onlineCount)
    {
        if (onlineCount == 0) return "未检测到外接设备";
        if (shown.Count == 0) return $"{onlineCount} 台在线 · 点击查看设备列表";
        var sb = new StringBuilder();
        foreach (var d in shown)
        {
            string kind = d.Kind switch
            {
                DeviceKind.Mouse => "鼠标",
                DeviceKind.Keyboard => "键盘",
                DeviceKind.Headset => "耳机",
                _ => "设备",
            };
            string level = d.Level is int value && d.LevelTrusted ? $"{value}%" : d.Charging ? "充电中" : "电量未知";
            if (d.Charging && level != "充电中") level += " · 充电中";
            sb.Append(kind).Append(' ').Append(d.Name).Append("  ").Append(level).Append('\n');
        }
        if (onlineCount > shown.Count) sb.Append($"另有 {onlineCount - shown.Count} 台在线\n");
        sb.Append("点击查看设备列表");
        return sb.ToString();
    }

    // ---- placement: docked just left of the centred Start/app-button group ----

    private void RefreshPlacement()
    {
        if (!IsHandleCreated) return;
        bool lightNow = UiDrawing.IsLightTheme();
        if (lightNow != light)
        {
            light = lightNow;
            contentDirty = true;
        }
        Rectangle rect = default;
        bool hide = IsFullscreenForeground() || !TryComputeRect(out rect);
        if (hide)
        {
            // Re-assert every tick: Form.Show() right after OnHandleCreated can make the window visible again.
            SetWindowPos(Handle, HwndTopMost, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_HIDEWINDOW);
            hiddenByUs = true;
            return;
        }
        bool wasHidden = hiddenByUs;
        hiddenByUs = false;
        bool moved = Bounds != rect;
        if (moved) Bounds = rect;
        if (moved || wasHidden || contentDirty)
        {
            SetWindowPos(Handle, HwndTopMost, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            Render();
            contentDirty = false;
        }
    }

    private bool TryComputeRect(out Rectangle rect)
    {
        rect = default;
        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out RECT tb)) return false;
        if (tb.Height <= 0 || tb.Width <= 0 || tb.Height > tb.Width) return false; // horizontal bottom taskbar only

        uint dpi = GetDpiForWindow(taskbar);
        float s = dpi == 0 ? 1f : dpi / 96f;
        if (scale != s)
        {
            scale = s;
            contentDirty = true;
        }
        int width = (int)Math.Round(WidthDipFor(shown.Count) * scale);
        int height = (int)Math.Round(HeightDip * scale);
        int margin = (int)Math.Round(8 * scale);

        // Pick the free slot that matches the user's taskbar layout:
        //  - centred layout: hug the left side of the centred Start / app-button group;
        //  - left-aligned layout (no room left of Start): sit between the app-button group and the
        //    system tray, hugging the tray side.
        int minX = tb.Left + margin;
        int maxX = tb.Right - margin - width;
        Rectangle startRect = GetTaskbarChildRect(taskbar, "Start");
        Rectangle rebarRect = GetTaskbarChildRect(taskbar, "ReBarWindow32");
        Rectangle trayRect = GetTaskbarChildRect(taskbar, "TrayNotifyWnd");

        int leftBoundary;
        if (startRect.Width > 0) leftBoundary = startRect.Left;
        else if (rebarRect.Width > 0) leftBoundary = rebarRect.Left - (int)Math.Round(StartSlotDip * scale);
        else leftBoundary = tb.Left;

        int x;
        if (leftBoundary - margin - width >= minX)
        {
            x = leftBoundary - margin - width;
        }
        else
        {
            int startRight = startRect.Width > 0 ? startRect.Right : tb.Left;
            int rebarRight = rebarRect.Width > 0 ? rebarRect.Right : tb.Left;
            int groupRight = Math.Max(startRight, rebarRight);
            int trayLeft = trayRect.Width > 0 ? trayRect.Left : tb.Right;
            x = trayLeft - groupRight - margin * 2 >= width ? trayLeft - margin - width : minX;
        }
        if (x > maxX) x = maxX;
        if (x < minX) x = minX;
        int y = tb.Top + (tb.Height - height) / 2;
        rect = new Rectangle(x, y, width, height);
        return true;
    }

    private static Rectangle GetTaskbarChildRect(IntPtr taskbar, string className)
    {
        IntPtr child = FindWindowEx(taskbar, IntPtr.Zero, className, null);
        if (child == IntPtr.Zero || !GetWindowRect(child, out RECT r) || r.Width <= 0 || r.Height <= 0)
            return Rectangle.Empty;
        return new Rectangle(r.Left, r.Top, r.Width, r.Height);
    }

    private bool IsFullscreenForeground()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return false;
        if (!GetWindowRect(fg, out RECT r)) return false;
        IntPtr monitor = MonitorFromWindow(fg, 2); // MONITOR_DEFAULTTONEAREST
        if (monitor == IntPtr.Zero) return false;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        return r.Left <= info.rcMonitor.Left && r.Top <= info.rcMonitor.Top
            && r.Right >= info.rcMonitor.Right && r.Bottom >= info.rcMonitor.Bottom;
    }

    // ---- interaction ----

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = true;
        Cursor = Cursors.Hand;
        Render();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = false;
        Cursor = Cursors.Default;
        Render();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left) ToggleRequested?.Invoke();
    }

    // ---- painting ----

    /// <summary>Composes the tile into a per-pixel alpha bitmap and pushes it to the layered window.</summary>
    private void Render()
    {
        if (!IsHandleCreated || IsDisposed) return;
        int w = Width, h = Height;
        if (w <= 0 || h <= 0) return;
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.ScaleTransform(scale, scale);
            g.Clear(Color.Transparent);
            DrawContent(g);
        }
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
        IntPtr oldBitmap = SelectObject(memDc, hBitmap);
        try
        {
            var dest = new POINT { X = Left, Y = Top };
            var size = new SIZE { Width = w, Height = h };
            var src = new POINT();
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA,
            };
            UpdateLayeredWindow(Handle, screenDc, ref dest, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            SelectObject(memDc, oldBitmap);
            DeleteObject(hBitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>Paints the content in DIP space; the caller has already applied the DPI transform and cleared the surface.</summary>
    private void DrawContent(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float widthDip = Width / scale;
        // Alpha 1 is invisible but keeps the whole tile hit-testable (alpha 0 lets clicks fall through to the taskbar).
        using (var hitPath = UiDrawing.RoundRect(new RectangleF(0, 0, widthDip, HeightDip), 9))
        using (var hitBrush = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
            g.FillPath(hitBrush, hitPath);
        if (hover)
        {
            using var pillPath = UiDrawing.RoundRect(new RectangleF(0, 0, widthDip, HeightDip), 9);
            using var pill = new SolidBrush(light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255));
            g.FillPath(pill, pillPath);
        }

        Color fg = light ? Color.FromArgb(28, 32, 40) : Color.FromArgb(234, 236, 241);
        Color muted = UiDrawing.Muted(light);
        Color outline = light ? Color.FromArgb(70, 78, 90) : Color.FromArgb(196, 202, 212);
        float glyphY = (HeightDip - GlyphHeightDip) / 2f;
        float batteryY = (HeightDip - BatteryHeightDip) / 2f;
        if (shown.Count == 0)
        {
            float emptyX = (widthDip - BatteryWidthDip) / 2f;
            UiDrawing.DrawBattery(g, new RectangleF(emptyX, batteryY, BatteryWidthDip, BatteryHeightDip),
                null, false, false, muted, muted, Color.White);
            return;
        }

        float x = PadLeftDip;
        foreach (var d in shown)
        {
            if (x + SegmentWidthDip > widthDip - PadRightDip + 0.5f) break;
            UiDrawing.DrawKind(g, new RectangleF(x, glyphY, GlyphWidthDip, GlyphHeightDip), d.Kind, fg);
            bool readable = d.Level is not null && d.LevelTrusted;
            Color levelColor = UiDrawing.LevelColor(d.Level, d.Charging, d.LevelTrusted, light);
            UiDrawing.DrawBattery(g, new RectangleF(x + GlyphWidthDip + BatteryGapDip, batteryY, BatteryWidthDip, BatteryHeightDip),
                d.Level, d.Charging, d.LevelTrusted, levelColor, outline, d.Charging && !readable ? fg : Color.White);
            x += SegmentWidthDip + SegmentGapDip;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tip.Dispose();
        }
        base.Dispose(disposing);
    }
}
