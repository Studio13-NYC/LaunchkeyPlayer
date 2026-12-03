namespace LaunchkeyPlayer.Core;

public static class DeviceSelection
{
    public static bool IsLaunchkeyInput(string name) =>
        name.Contains("Launchkey", StringComparison.OrdinalIgnoreCase) &&
        !name.Contains("MIDIIN2", StringComparison.OrdinalIgnoreCase) &&
        !name.Contains("DAW", StringComparison.OrdinalIgnoreCase);

    public static bool IsModel12Return(string name, string channels = "9/10") =>
        channels is "1/2" or "9/10" &&
        (name.Contains("M12", StringComparison.OrdinalIgnoreCase) ||
         name.Contains("Model 12", StringComparison.OrdinalIgnoreCase)) &&
        System.Text.RegularExpressions.Regex.IsMatch(name, @"(?<!\d)" + channels + @"(?!\d)");
}
