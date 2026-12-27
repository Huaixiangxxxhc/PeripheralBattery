using PeripheralBattery.Native;
using PeripheralBattery.Providers;

namespace PeripheralBattery;

/// <summary>Polls HID and Bluetooth battery sources, merges readings into cached device states.</summary>
public sealed class DeviceService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan OfflineRetention = TimeSpan.FromMinutes(5);

    private readonly IHidProvider[] hidProviders =
    [
        new LogitechProvider(),
        new RazerProvider(),
        new CompxProvider(),
        new XiberiaProvider(),
        new AulaProvider(),
        new MchoseProvider(),
    ];

    private readonly BluetoothBatteryProvider bluetooth = new();
    private readonly Dictionary<string, DeviceState> states = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private readonly SemaphoreSlim refreshSignal = new(0, 1);
    private CancellationTokenSource? cts;
    private Task? loop;
    private bool disposed;

    public event Action? Updated;

    public void Start()
    {
        if (loop is not null) return;
        cts = new CancellationTokenSource();
        loop = Task.Run(() => LoopAsync(cts.Token));
    }

    public void RequestRefresh()
    {
        try { refreshSignal.Release(); }
        catch (SemaphoreFullException) { }
    }

    public IReadOnlyList<DeviceState> Snapshot()
    {
        lock (gate)
        {
            return states.Values
                .OrderByDescending(s => s.Online)
                .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new DeviceState
                {
                    Key = s.Key, Name = s.Name, Kind = s.Kind, Level = s.Level, LevelTrusted = s.LevelTrusted,
                    Charging = s.Charging, Online = s.Online, Source = s.Source, LastSeen = s.LastSeen
                })
                .ToList();
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch { /* keep polling */ }
            try
            {
                await refreshSignal.WaitAsync(PollInterval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task PollOnceAsync(CancellationToken ct)
    {
        var devices = await Task.Run(HidNative.Enumerate, ct).ConfigureAwait(false);
        var tasks = new List<Task<IReadOnlyList<BatteryReading>>>(hidProviders.Length + 1);
        foreach (var provider in hidProviders)
        {
            var local = provider;
            tasks.Add(RunWithTimeoutAsync(() => local.PollAsync(devices, ct), ct));
        }
        tasks.Add(RunWithTimeoutAsync(() => bluetooth.PollAsync(ct), ct));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        lock (gate)
        {
            foreach (var reading in results.SelectMany(r => r))
            {
                if (string.IsNullOrEmpty(reading.Key) || seen.Contains(reading.Key)) continue;
                seen.Add(reading.Key);
                if (!states.TryGetValue(reading.Key, out var state))
                {
                    state = new DeviceState
                    {
                        Key = reading.Key,
                        Name = reading.Name,
                        Source = reading.Source,
                        Kind = reading.Kind != DeviceKind.Unknown ? reading.Kind : DeviceKindGuess.Guess(reading.Name),
                    };
                    states[reading.Key] = state;
                }
                if (!string.IsNullOrWhiteSpace(reading.Name)) state.Name = reading.Name;
                if (reading.Kind != DeviceKind.Unknown) state.Kind = reading.Kind;
                else if (state.Kind == DeviceKind.Unknown) state.Kind = DeviceKindGuess.Guess(state.Name);
                if (reading.Level is not null)
                {
                    state.Level = reading.Level;
                    state.LevelTrusted = true;
                }
                else if (!state.LevelTrusted || !state.Online)
                {
                    state.LevelTrusted = false;
                }
                else
                {
                    state.LevelTrusted = false; // charging without a verified percentage
                }
                state.Charging = reading.Charging;
                state.Online = reading.Online;
                state.Source = reading.Source;
                state.LastSeen = now;
            }
            var pruneBefore = now - OfflineRetention;
            foreach (var state in states.Values)
            {
                if (seen.Contains(state.Key)) continue;
                state.Online = false;
                state.Charging = false;
            }
            foreach (var stale in states.Values.Where(s => !s.Online && s.LastSeen < pruneBefore).Select(s => s.Key).ToList())
                states.Remove(stale);
        }
        Updated?.Invoke();
    }

    private static async Task<IReadOnlyList<BatteryReading>> RunWithTimeoutAsync(
        Func<Task<IReadOnlyList<BatteryReading>>> action, CancellationToken ct)
    {
        try
        {
            var task = Task.Run(action, ct);
            var finished = await Task.WhenAny(task, Task.Delay(ProviderTimeout, ct)).ConfigureAwait(false);
            if (finished != task) return Array.Empty<BatteryReading>();
            return await task.ConfigureAwait(false);
        }
        catch
        {
            return Array.Empty<BatteryReading>();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { cts?.Cancel(); } catch { }
        try { refreshSignal.Dispose(); } catch { }
        cts?.Dispose();
    }
}
