using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

internal static class UiTest
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lparam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; public int Width => Right - Left; public int Height => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lparam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int idx);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);

    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004,
        MOUSEEVENTF_ABSOLUTE = 0x8000, KEYEVENTF_KEYUP = 0x0002;

    private static string Describe(IntPtr h)
    {
        var c = new StringBuilder(128); GetClassName(h, c, 128);
        var t = new StringBuilder(128); GetWindowText(h, t, 128);
        GetWindowRect(h, out RECT r);
        return $"{h} [{r.Left},{r.Top} {r.Width}x{r.Height}] vis={IsWindowVisible(h)} class={c} title={t}";
    }

    private static bool IsFullscreenForeground()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || !GetWindowRect(fg, out RECT r)) return false;
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        return r.Left <= 0 && r.Top <= 0 && r.Right >= w && r.Bottom >= h;
    }

    private static List<IntPtr> AppWindows(uint pid)
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out uint p); if (p == pid) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    private static void MouseAt(int x, int y, uint flags)
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion { mi = new MOUSEINPUT
            {
                dx = (int)Math.Round((double)x * 65535 / (w - 1)),
                dy = (int)Math.Round((double)y * 65535 / (h - 1)),
                dwFlags = flags | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_MOVE,
            } },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    private static void KeyEscape()
    {
        var down = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = 0x1B } } };
        var up = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = 0x1B, dwFlags = KEYEVENTF_KEYUP } } };
        SendInput(1, new[] { down }, Marshal.SizeOf<INPUT>());
        Thread.Sleep(40);
        SendInput(1, new[] { up }, Marshal.SizeOf<INPUT>());
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "popup.png";
        var proc = Process.GetProcessesByName("PeripheralBattery").FirstOrDefault();
        if (proc is null) { Console.WriteLine("no process"); return 1; }

        int waited = 0, stable = 0;
        while (waited < 180000)
        {
            if (!IsFullscreenForeground()) stable += 200; else stable = 0;
            if (stable >= 2000) break;
            Thread.Sleep(200); waited += 200;
        }
        if (stable < 2000)
        {
            Console.WriteLine($"timeout waiting desktop, pid={proc.Id}");
            foreach (var h in AppWindows((uint)proc.Id)) if (IsWindowVisible(h)) Console.WriteLine("  visible: " + Describe(h));
            return 1;
        }

        IntPtr prior = GetForegroundWindow();
        Console.WriteLine($"waited={waited} FOREGROUND: {Describe(prior)}");

        // The widget is the visible app window docked at the bottom of the screen.
        IntPtr widget = IntPtr.Zero;
        GetWindowRect(GetDesktopWindowSafe(), out RECT desk);
        foreach (var h in AppWindows((uint)proc.Id))
        {
            if (!IsWindowVisible(h)) continue;
            GetWindowRect(h, out RECT r);
            if (r.Height > 24 && r.Height < 100 && r.Top > 1000) widget = h;
        }
        if (widget == IntPtr.Zero) { Console.WriteLine("widget not visible/found"); return 1; }
        GetWindowRect(widget, out RECT wr);
        Console.WriteLine("WIDGET: " + Describe(widget));

        GetCursorPos(out POINT saved);
        int tx = wr.Left + wr.Width / 2, ty = wr.Top + wr.Height / 2;
        MouseAt(tx, ty, 0);
        Thread.Sleep(250);
        MouseAt(tx, ty, MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(60);
        MouseAt(tx, ty, MOUSEEVENTF_LEFTUP);
        Thread.Sleep(900);

        IntPtr popup = IntPtr.Zero;
        foreach (var h in AppWindows((uint)proc.Id))
        {
            if (!IsWindowVisible(h) || h == widget) continue;
            Console.WriteLine("  visible: " + Describe(h));
            popup = h;
        }
        Console.WriteLine("FG after click: " + Describe(GetForegroundWindow()));
        Console.WriteLine("popupFound=" + (popup != IntPtr.Zero));

        var bounds = Screen.PrimaryScreen!.Bounds;
        using (var full = new Bitmap(bounds.Width, bounds.Height))
        {
            using (var g = Graphics.FromImage(full)) g.CopyFromScreen(0, 0, 0, 0, bounds.Size);
            using var crop = new Bitmap(900, 440);
            using (var gc = Graphics.FromImage(crop))
                gc.DrawImage(full, new Rectangle(0, 0, 900, 440), new Rectangle(0, 1000, 900, 440), GraphicsUnit.Pixel);
            crop.Save(outPath, ImageFormat.Png);
        }
        Console.WriteLine($"saved {outPath} ({bounds.Width}x{bounds.Height})");

        if (popup != IntPtr.Zero)
        {
            Thread.Sleep(150);
            using (var full = new Bitmap(bounds.Width, bounds.Height))
            {
                using (var g = Graphics.FromImage(full)) g.CopyFromScreen(0, 0, 0, 0, bounds.Size);
                using var crop = new Bitmap(900, 440);
                using (var gc = Graphics.FromImage(crop))
                    gc.DrawImage(full, new Rectangle(0, 0, 900, 440), new Rectangle(0, 1000, 900, 440), GraphicsUnit.Pixel);
                crop.Save(outPath.Replace(".png", "-2.png"), ImageFormat.Png);
            }
            KeyEscape();
            Thread.Sleep(500);
            Console.WriteLine("popup visible after Esc: " + IsWindowVisible(popup));
            if (IsWindowVisible(popup))
            {
                // Clicking back on the owning window closes it via deactivation.
                MouseAt(tx, ty, MOUSEEVENTF_LEFTDOWN);
                Thread.Sleep(60);
                MouseAt(tx, ty, MOUSEEVENTF_LEFTUP);
                Thread.Sleep(500);
                Console.WriteLine("popup visible after toggle click: " + IsWindowVisible(popup));
            }
        }

        if (prior != IntPtr.Zero) SetForegroundWindow(prior);
        MouseAt(saved.X, saved.Y, 0);
        Thread.Sleep(200);
        Console.WriteLine("FG at end: " + Describe(GetForegroundWindow()));
        return 0;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    private static IntPtr GetDesktopWindowSafe() => GetDesktopWindow();
}
