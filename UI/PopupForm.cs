using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PeripheralBattery.UI;

/// <summary>Minimal device list shown above the taskbar widget: type glyph, name and percentage per online device.</summary>
public sealed class PopupForm : Form
{
    private const int WidthDip = 258;
    private const int RowHeightDip = 30;
    private const int PadDip = 6;
    private const int MaxRows = 6;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private readonly Font nameFont = new("Microsoft YaHei UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font valueFont = new("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly StringFormat nameFormat = new()
    {
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    private readonly StringFormat farFormat = new()
    {
        Alignment = StringAlignment.Far,
        LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    private readonly StringFormat centerFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
    };

    private IReadOnlyList<DeviceState> devices = Array.Empty<DeviceState>();
    private int scroll;
    private float scale = 1f;
    private bool light;
    private bool styled;

    /// <summary>UTC timestamp of the last hide caused by losing focus (lets the owner avoid reopening on the same click).</summary>
    public DateTime LastHiddenUtc { get; private set; }

    public PopupForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        DoubleBuffered = true;
        Text = "外设电量";
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        light = UiDrawing.IsLightTheme();
        BackColor = light ? Color.FromArgb(249, 250, 251) : Color.FromArgb(34, 35, 39);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    private int S(int logical) => (int)Math.Round(logical * scale);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        scale = DeviceDpi / 96f;
        ApplyChrome();
        UpdateDevices(devices);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        scale = e.DeviceDpiNew / 96f;
        UpdateDevices(devices);
    }

    private void ApplyChrome()
    {
        if (styled || !IsHandleCreated) return;
        styled = true;
        int preference = 2; // DWMWCP_ROUND
        try { DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int)); } catch { }
        int dark = light ? 0 : 1;
        try { DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); } catch { }
    }

    /// <summary>Shows (or keeps showing) the list above the widget rectangle.</summary>
    public void ShowAbove(IReadOnlyList<DeviceState> snapshot, Rectangle anchor)
    {
        bool lightNow = UiDrawing.IsLightTheme();
        if (lightNow != light)
        {
            light = lightNow;
            BackColor = light ? Color.FromArgb(249, 250, 251) : Color.FromArgb(34, 35, 39);
        }
        _ = Handle; // create the window first so DPI and DWM styling apply before it becomes visible
        ApplyChrome();
        UpdateDevices(snapshot);
        PlaceAbove(anchor);
        if (!Visible) Show();
        else Invalidate();
        Activate();
    }

    /// <summary>Refreshes the list; when an anchor is given and the list is visible it stays attached above it.</summary>
    public void UpdateDevices(IReadOnlyList<DeviceState> snapshot, Rectangle? anchor = null)
    {
        devices = snapshot.Where(d => d.Online).ToList();
        int maxScroll = Math.Max(0, devices.Count - MaxRows);
        if (scroll > maxScroll) scroll = maxScroll;
        int rows = Math.Clamp(devices.Count, 1, MaxRows);
        int pxWidth = S(WidthDip);
        int pxHeight = S(rows * RowHeightDip + PadDip * 2);
        if (ClientSize.Width != pxWidth || ClientSize.Height != pxHeight)
        {
            ClientSize = new Size(pxWidth, pxHeight);
            if (anchor is Rectangle a && Visible) PlaceAbove(a);
        }
        Invalidate();
    }

    private void PlaceAbove(Rectangle anchor)
    {
        var area = Screen.FromRectangle(anchor).WorkingArea;
        int gap = S(6);
        int x = anchor.Right - Width;
        int y = anchor.Top - Height - gap;
        if (y < area.Top + S(4)) y = anchor.Bottom + gap;
        int minX = area.Left + S(4);
        int maxX = Math.Max(minX, area.Right - Width - S(4));
        x = Math.Clamp(x, minX, maxX);
        Location = new Point(x, y);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible)
        {
            LastHiddenUtc = DateTime.UtcNow;
            Hide();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Hide();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int max = Math.Max(0, devices.Count - MaxRows);
        if (max == 0) return;
        int next = Math.Clamp(scroll - Math.Sign(e.Delta), 0, max);
        if (next != scroll)
        {
            scroll = next;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.ScaleTransform(scale, scale);
        int width = WidthDip;
        int height = (int)Math.Round(ClientSize.Height / scale);
        Color bg = light ? Color.FromArgb(249, 250, 251) : Color.FromArgb(34, 35, 39);
        Color border = light ? Color.FromArgb(220, 224, 230) : Color.FromArgb(60, 62, 69);
        g.Clear(bg);
        using (var borderPen = new Pen(border, 1f))
        using (var borderPath = UiDrawing.RoundRect(new RectangleF(0.5f, 0.5f, width - 1, height - 1), 8))
            g.DrawPath(borderPen, borderPath);

        if (devices.Count == 0)
        {
            using var muted = new SolidBrush(UiDrawing.Muted(light));
            g.DrawString("未检测到外接设备", nameFont, muted, new RectangleF(0, 0, width, height), centerFormat);
            return;
        }

        Color fg = light ? Color.FromArgb(22, 26, 33) : Color.FromArgb(235, 237, 242);
        Color mutedColor = UiDrawing.Muted(light);
        using var nameBrush = new SolidBrush(fg);

        int visible = Math.Min(MaxRows, devices.Count - scroll);
        for (int i = 0; i < visible; i++)
        {
            var d = devices[scroll + i];
            float y = PadDip + i * RowHeightDip;
            UiDrawing.DrawKind(g, new RectangleF(10, y + (RowHeightDip - 14) / 2f, 14, 14), d.Kind, mutedColor);
            g.DrawString(d.Name, nameFont, nameBrush, new RectangleF(31, y, width - 31 - 66, RowHeightDip), nameFormat);
            bool hasLevel = d.Level is not null && d.LevelTrusted;
            string text = hasLevel ? $"{d.Level}%" : d.Charging ? "充电" : "--";
            Color valueColor = UiDrawing.LevelColor(d.Level, d.Charging, d.LevelTrusted, light);
            using var valueBrush = new SolidBrush(valueColor);
            float valueRight = width - 10;
            g.DrawString(text, valueFont, valueBrush, new RectangleF(valueRight - 42, y, 42, RowHeightDip), farFormat);
            if (d.Charging)
                UiDrawing.DrawBolt(g, new RectangleF(valueRight - 42 - 12, y + (RowHeightDip - 11) / 2f, 8, 11), valueColor);
        }

        if (devices.Count > MaxRows)
        {
            float track = height - PadDip * 2;
            float thumb = Math.Max(8, track * MaxRows / devices.Count);
            float pos = (track - thumb) * scroll / Math.Max(1, devices.Count - MaxRows);
            using var scrollBrush = new SolidBrush(light ? Color.FromArgb(198, 202, 210) : Color.FromArgb(86, 90, 98));
            using var scrollPath = UiDrawing.RoundRect(new RectangleF(width - 4.5f, PadDip + pos, 2.5f, thumb), 1.25f);
            g.FillPath(scrollBrush, scrollPath);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            nameFont.Dispose();
            valueFont.Dispose();
            nameFormat.Dispose();
            farFormat.Dispose();
            centerFormat.Dispose();
        }
        base.Dispose(disposing);
    }
}
