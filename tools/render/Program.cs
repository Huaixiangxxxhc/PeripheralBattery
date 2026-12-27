using System.Drawing.Imaging;
using System.Reflection;
using PeripheralBattery;
using PeripheralBattery.UI;

internal static class RenderProgram
{
    private static MethodInfo? drawContent;

    [STAThread]
    private static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        Directory.CreateDirectory(outDir);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        DeviceState Mouse(int level) => new() { Key = "k7", Name = "MCHOSE K7 V2 Ultra+", Kind = DeviceKind.Mouse, Level = level, LevelTrusted = true, Online = true };
        DeviceState Keyboard(int level) => new() { Key = "f87", Name = "AULA F87ProV2D Dongle", Kind = DeviceKind.Keyboard, Level = level, LevelTrusted = true, Online = true };
        DeviceState Headset(int level, bool charging = false) => new() { Key = "k03", Name = "XIBERIA K03S V2 PRO", Kind = DeviceKind.Headset, Level = level, LevelTrusted = true, Charging = charging, Online = true };
        var snapshot = new List<DeviceState> { Mouse(65), Keyboard(100), Headset(90) };

        drawContent = typeof(WidgetForm).GetMethod("DrawContent", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingMethodException("WidgetForm.DrawContent");

        foreach (bool light in new[] { false, true })
        {
            string theme = light ? "light" : "dark";
            Color taskbar = light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
            const float s = 1.5f;

            using (var widget = new WidgetForm())
            {
                SetField(widget, "light", light);
                SetField(widget, "scale", s);

                SetField(widget, "shown", new List<DeviceState> { Mouse(65), Headset(90), Keyboard(100) });
                SaveWidget(widget, s, 165, taskbar, false, Path.Combine(outDir, $"widget-{theme}-onbar.png"));
                SaveWidget(widget, s, 165, taskbar, false, Path.Combine(outDir, $"widget-{theme}.png"));
                SetField(widget, "hover", true);
                SaveWidget(widget, s, 165, taskbar, false, Path.Combine(outDir, $"widget-{theme}-hover.png"));
                SetField(widget, "hover", false);

                SetField(widget, "shown", new List<DeviceState> { Mouse(65), Keyboard(100) });
                SaveWidget(widget, s, 112, taskbar, true, Path.Combine(outDir, $"widget-{theme}-two.png"));

                SetField(widget, "shown", new List<DeviceState> { Mouse(18), Headset(90, charging: true) });
                SaveWidget(widget, s, 112, taskbar, true, Path.Combine(outDir, $"widget-{theme}-charging.png"));

                SetField(widget, "shown", new List<DeviceState>());
                SaveWidget(widget, s, 42, taskbar, true, Path.Combine(outDir, $"widget-{theme}-empty.png"));
            }

            using var popup = new PopupForm();
            _ = popup.Handle;
            SetField(popup, "light", light);
            SetField(popup, "scale", s);
            popup.UpdateDevices(snapshot);
            Save(popup, Path.Combine(outDir, $"popup-{theme}.png"));

            var charging = snapshot.Select(d => new DeviceState
            {
                Key = d.Key, Name = d.Name, Kind = d.Kind, Level = d.Level, LevelTrusted = d.LevelTrusted,
                Charging = d.Kind != DeviceKind.Keyboard, Online = true,
            }).ToList();
            popup.UpdateDevices(charging);
            Save(popup, Path.Combine(outDir, $"popup-{theme}-charging.png"));
            Console.WriteLine($"{theme}: popup={popup.Width}x{popup.Height}");
        }
    }

    private static void SetField(object target, string name, object? value)
    {
        var field = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(target.GetType().Name, name);
        field.SetValue(target, value);
    }

    private static void SaveWidget(WidgetForm widget, float scale, int dipWidth, Color background, bool transparent, string path)
    {
        widget.Size = new Size((int)Math.Round(dipWidth * scale), (int)Math.Round(32 * scale));
        int w = widget.Width, h = widget.Height;
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(transparent ? Color.Transparent : background);
            g.ScaleTransform(scale, scale);
            drawContent!.Invoke(widget, new object[] { g });
        }
        bitmap.Save(path, ImageFormat.Png);
        Console.WriteLine($"{Path.GetFileName(path)}: {w}x{h}");
    }

    private static void Save(Control control, string path)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
        bitmap.Save(path, ImageFormat.Png);
    }
}
