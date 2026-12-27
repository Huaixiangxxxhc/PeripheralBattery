using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace PeripheralBattery.UI;

/// <summary>Theme colors and small vector glyphs shared by the taskbar widget and the device list.</summary>
internal static class UiDrawing
{
    public static bool IsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int value) return value != 0;
        }
        catch { }
        return false;
    }

    public static Color Good(bool light) => light ? Color.FromArgb(22, 150, 70) : Color.FromArgb(110, 220, 140);
    public static Color Medium(bool light) => light ? Color.FromArgb(200, 112, 8) : Color.FromArgb(250, 190, 70);
    public static Color Low(bool light) => light ? Color.FromArgb(220, 38, 38) : Color.FromArgb(255, 110, 110);
    public static Color Charging(bool light) => light ? Color.FromArgb(2, 132, 199) : Color.FromArgb(96, 185, 255);
    public static Color Muted(bool light) => light ? Color.FromArgb(110, 118, 128) : Color.FromArgb(150, 156, 168);

    public static Color LevelColor(int? level, bool charging, bool trusted, bool light)
    {
        if (charging) return Charging(light);
        if (level is null || !trusted) return Muted(light);
        if (level < 20) return Low(light);
        if (level < 50) return Medium(light);
        return Good(light);
    }

    public static GraphicsPath RoundRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (diameter <= 0.01f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Draws a device-type glyph inside a square box (logical units).</summary>
    public static void DrawKind(Graphics g, RectangleF box, DeviceKind kind, Color color)
    {
        float x = box.X, y = box.Y, w = box.Width, h = box.Height;
        float stroke = Math.Max(1.2f, w / 12f);
        using var pen = new Pen(color, stroke) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var brush = new SolidBrush(color);
        switch (kind)
        {
            case DeviceKind.Keyboard:
            {
                using var body = RoundRect(new RectangleF(x + w * 0.04f, y + h * 0.24f, w * 0.92f, h * 0.52f), w * 0.10f);
                g.DrawPath(pen, body);
                float dot = w * 0.10f;
                for (int i = 0; i < 3; i++)
                    g.FillEllipse(brush, x + w * (0.23f + i * 0.27f) - dot / 2f, y + h * 0.43f - dot / 2f, dot, dot);
                g.FillRectangle(brush, x + w * 0.30f, y + h * 0.60f, w * 0.40f, dot * 0.75f);
                break;
            }
            case DeviceKind.Headset:
            {
                g.DrawArc(pen, x + w * 0.16f, y + h * 0.08f, w * 0.68f, h * 0.86f, 190, 160);
                using var left = RoundRect(new RectangleF(x + w * 0.06f, y + h * 0.50f, w * 0.24f, h * 0.40f), w * 0.10f);
                using var right = RoundRect(new RectangleF(x + w * 0.70f, y + h * 0.50f, w * 0.24f, h * 0.40f), w * 0.10f);
                g.FillPath(brush, left);
                g.FillPath(brush, right);
                break;
            }
            default:
            {
                using var body = RoundRect(new RectangleF(x + w * 0.26f, y + h * 0.06f, w * 0.48f, h * 0.88f), w * 0.24f);
                g.DrawPath(pen, body);
                g.FillRectangle(brush, x + w * 0.47f, y + h * 0.22f, w * 0.06f, h * 0.20f);
                g.DrawLine(pen, x + w * 0.30f, y + h * 0.46f, x + w * 0.70f, y + h * 0.46f);
                break;
            }
        }
    }

    /// <summary>Draws a battery glyph with a proportional fill, independent of Windows' own battery icon style.</summary>
    public static void DrawBattery(Graphics g, RectangleF box, int? level, bool charging, bool trusted, Color fill, Color outline, Color contrast)
    {
        float stroke = Math.Max(1.2f, box.Height / 10f);
        float capW = box.Width * 0.09f;
        float bodyY = box.Y + box.Height * 0.16f;
        float bodyH = box.Height * 0.68f;
        var body = new RectangleF(box.X + stroke / 2f, bodyY, box.Width - capW - stroke, bodyH);
        float radius = Math.Min(body.Height * 0.30f, 3f);
        using (var pen = new Pen(outline, stroke) { LineJoin = LineJoin.Round })
        using (var path = RoundRect(RectangleF.Inflate(body, -stroke / 2f, -stroke / 2f), Math.Max(0.5f, radius - stroke / 2f)))
            g.DrawPath(pen, path);
        using (var cap = new SolidBrush(outline))
            g.FillRectangle(cap, box.Right - capW, box.Y + box.Height * 0.36f, capW, box.Height * 0.28f);

        float inset = stroke + 1.2f;
        var inner = RectangleF.Inflate(body, -inset, -inset);
        if (trusted && level is int value && inner.Width > 0 && inner.Height > 0)
        {
            float fraction = Math.Clamp(value / 100f, 0f, 1f);
            float fillW = Math.Max(Math.Min(inner.Height, inner.Width), inner.Width * fraction);
            using var fillPath = RoundRect(new RectangleF(inner.X, inner.Y, Math.Min(inner.Width, fillW), inner.Height), Math.Min(inner.Height / 2f, 1.6f));
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, fillPath);
        }
        if (charging)
        {
            float boltH = body.Height * 1.05f;
            float boltW = boltH * 0.62f;
            DrawBolt(g, new RectangleF(body.X + body.Width / 2f - boltW / 2f, body.Y + body.Height / 2f - boltH / 2f, boltW, boltH), contrast);
        }
    }

    public static void DrawBolt(Graphics g, RectangleF box, Color color)
    {
        PointF[] points =
        [
            new(box.X + box.Width * 0.62f, box.Y),
            new(box.X + box.Width * 0.08f, box.Y + box.Height * 0.56f),
            new(box.X + box.Width * 0.46f, box.Y + box.Height * 0.56f),
            new(box.X + box.Width * 0.38f, box.Y + box.Height),
            new(box.X + box.Width * 0.92f, box.Y + box.Height * 0.42f),
            new(box.X + box.Width * 0.54f, box.Y + box.Height * 0.42f),
        ];
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, points);
    }
}
