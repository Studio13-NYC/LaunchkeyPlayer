using System.Text.Json;

namespace LaunchkeyPlayer.Core;

public sealed class PlayerSettings
{
    public int Program { get; set; }
    public int Volume { get; set; } = 60;
    public bool RememberSound { get; set; } = true;
    public bool PauseForReason { get; set; } = true;
    public string OutputChannels { get; set; } = "9/10";
    public static readonly int[] Programs = [0, 4, 16, 89];

    public static PlayerSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var settings = JsonSerializer.Deserialize<PlayerSettings>(File.ReadAllText(path)) ?? new();
            settings.Volume = Math.Clamp(settings.Volume, 0, 100);
            if (settings.OutputChannels is not ("1/2" or "9/10")) settings.OutputChannels = "9/10";
            if (!settings.RememberSound || !Programs.Contains(settings.Program)) settings.Program = 0;
            return settings;
        }
        catch (JsonException)
        {
            try { File.Copy(path, path + ".invalid", true); } catch (IOException) { }
            return new();
        }
        catch (IOException) { return new(); }
        catch (UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, true);
    }
}
