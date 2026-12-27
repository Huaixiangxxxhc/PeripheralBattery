using Microsoft.Win32;
using PeripheralBattery.UI;

namespace PeripheralBattery;

/// <summary>Owns the device service, the taskbar widget and the device list popup, and their context menu.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "PeripheralBattery";

    private readonly DeviceService service = new();
    private readonly WidgetForm widget;
    private readonly PopupForm popup;
    private readonly ContextMenuStrip menu;
    private readonly SynchronizationContext uiContext;
    private readonly bool showOnStart;
    private bool exiting;
    private bool shownOnce;

    public TrayApplicationContext(bool showPopupOnStart = false)
    {
        showOnStart = showPopupOnStart;
        uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        widget = new WidgetForm();
        popup = new PopupForm();

        menu = new ContextMenuStrip();
        var refreshItem = new ToolStripMenuItem("立即刷新");
        refreshItem.Click += (_, _) => service.RequestRefresh();
        var autoStartItem = new ToolStripMenuItem("开机自启") { CheckOnClick = true, Checked = IsAutoStart() };
        autoStartItem.Click += (_, _) =>
        {
            try { SetAutoStart(autoStartItem.Checked); }
            catch { autoStartItem.Checked = IsAutoStart(); }
        };
        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(refreshItem);
        menu.Items.Add(autoStartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        widget.ContextMenuStrip = menu;
        widget.ToggleRequested += ToggleList;

        widget.Show();
        widget.UpdateDevices(service.Snapshot());
        service.Updated += OnServiceUpdated;
        service.Start();
    }

    private void OnServiceUpdated()
    {
        if (exiting) return;
        uiContext.Post(_ => ApplySnapshot(), null);
    }

    private void ApplySnapshot()
    {
        if (exiting) return;
        var snapshot = service.Snapshot();
        widget.UpdateDevices(snapshot);
        if (popup.Visible) popup.UpdateDevices(snapshot, widget.Bounds);
        if (showOnStart && !shownOnce && !popup.Visible && widget.IsDocked)
        {
            shownOnce = true;
            OpenList(snapshot);
        }
    }

    private void ToggleList()
    {
        if (popup.Visible)
        {
            popup.Hide();
            return;
        }
        // The popup hides itself when the click moves focus to the widget; do not reopen on that same click.
        if ((DateTime.UtcNow - popup.LastHiddenUtc).TotalMilliseconds < 300) return;
        OpenList(service.Snapshot());
    }

    private void OpenList(IReadOnlyList<DeviceState> snapshot)
    {
        popup.ShowAbove(snapshot, widget.Bounds);
    }

    private void ExitApplication()
    {
        if (exiting) return;
        exiting = true;
        try { popup.Close(); popup.Dispose(); } catch { }
        try { widget.Close(); widget.Dispose(); } catch { }
        try { menu.Dispose(); } catch { }
        try { service.Dispose(); } catch { }
        ExitThread();
    }

    private static bool IsAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue(AppName) is not string value || value.Length == 0) return false;
            string? path = Environment.ProcessPath;
            return path is not null && value.Contains(path, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void SetAutoStart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            string? path = Environment.ProcessPath;
            if (path is null) return;
            key.SetValue(AppName, $"\"{path}\"");
        }
        else
        {
            key.DeleteValue(AppName, false);
        }
    }
}
