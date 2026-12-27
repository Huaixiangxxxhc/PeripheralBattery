namespace PeripheralBattery;

public enum DeviceKind
{
    Unknown,
    Keyboard,
    Mouse,
    Headset,
}

public sealed record BatteryReading(
    string Key,
    string Name,
    int? Level,
    bool Charging,
    bool Online = true,
    string Source = "",
    DeviceKind Kind = DeviceKind.Unknown);

public sealed class DeviceState
{
    public required string Key { get; init; }
    public required string Name { get; set; }
    public DeviceKind Kind { get; set; }
    public int? Level { get; set; }
    /// <summary>False when the last reading could not verify the stored level (e.g. charging without a percentage).</summary>
    public bool LevelTrusted { get; set; } = true;
    public bool Charging { get; set; }
    public bool Online { get; set; } = true;
    public string Source { get; set; } = "";
    public DateTime LastSeen { get; set; } = DateTime.UtcNow;
    public bool HasLevel => Level is not null;
}

/// <summary>Best-effort device type from a product name when a provider does not know the type.</summary>
public static class DeviceKindGuess
{
    private static readonly string[] HeadsetWords =
    [
        "headset", "headphone", "airpods", "earbud", "buds", "耳机", "耳麦", "arctis", "kraken",
        "blackshark", "barracuda", "virtuoso", "cloud", "inzone", "beats", "xiberia", "西伯利亚",
    ];

    private static readonly string[] MouseWords =
    [
        "mouse", "鼠标", "deathadder", "viper", "basilisk", "naga", "orochi", "cobra", "superlight",
        "g502", "g304", "g102", "g pro wireless", "g pro x", "vxe", "atk ", "v9 max", "k7 ", "a5 pro",
    ];

    private static readonly string[] KeyboardWords =
    [
        "keyboard", "键盘", "keychron", "k87", "k99", "g87", "g98", "g75", "f87", "f75", "f99",
        "f108", "z75", "a87", "f87pro", "nova75", "nova98",
    ];

    public static DeviceKind Guess(string name)
    {
        string lower = name.ToLowerInvariant();
        if (HeadsetWords.Any(lower.Contains)) return DeviceKind.Headset;
        if (MouseWords.Any(lower.Contains)) return DeviceKind.Mouse;
        if (KeyboardWords.Any(lower.Contains)) return DeviceKind.Keyboard;
        return DeviceKind.Unknown;
    }
}
