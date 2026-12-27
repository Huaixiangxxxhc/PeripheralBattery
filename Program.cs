namespace PeripheralBattery;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--diagnostics")
        {
            string path = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "PeripheralBattery-diag.txt");
            try { Diagnostics.RunAsync(path).GetAwaiter().GetResult(); }
            catch (Exception ex) { try { File.WriteAllText(path, "diagnostics failed: " + ex); } catch { } }
            return;
        }
        using var mutex = new Mutex(true, "PeripheralBattery.SingleInstance", out bool createdNew);
        if (!createdNew) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext(args.Contains("--show", StringComparer.OrdinalIgnoreCase)));
    }
}
