using LaunchkeyPlayer.Core;
using Xunit;

namespace LaunchkeyPlayer.Tests;

public class PlayerTests
{
    private static SynthSource Synth() => new(Path.Combine(AppContext.BaseDirectory, "GeneralUser-GS.sf2"), 48000);
    private static float Peak(SynthSource synth, int seconds = 1)
    {
        var buffer = new float[48000 * 2 * seconds];
        synth.Read(buffer, 0, buffer.Length);
        Assert.All(buffer, sample => Assert.True(float.IsFinite(sample) && Math.Abs(sample) <= 1));
        return buffer.Max(x => Math.Abs(x));
    }

    [Fact] public void NeverSelectsDawPortOrUnrelatedOutput()
    {
        Assert.False(DeviceSelection.IsLaunchkeyInput("MIDIIN2 (Launchkey Mini MK3 MID"));
        Assert.False(DeviceSelection.IsLaunchkeyInput("Launchkey Mini MK3 DAW"));
        Assert.True(DeviceSelection.IsLaunchkeyInput("Launchkey Mini MK3 MIDI"));
        Assert.False(DeviceSelection.IsLaunchkeyInput("Model 12 MIDI"));
        Assert.True(DeviceSelection.IsModel12Return("M12 Out 9/10 - PC Return (USBAudio2-ACX)"));
        Assert.False(DeviceSelection.IsModel12Return("M12 Out 1/2 (USBAudio2-ACX)"));
        Assert.False(DeviceSelection.IsModel12Return("Speakers (Realtek)"));
    }

    [Theory] [InlineData(0)] [InlineData(4)] [InlineData(16)] [InlineData(89)]
    public void PresetsProduceFiniteAudioAndPanicClearsSustainedNotes(int preset)
    {
        var synth = Synth();
        synth.SetProgram(preset);
        Assert.Equal(0, Peak(synth));
        synth.ProcessMidi(0x90, 60, 100);
        Assert.True(Peak(synth) > 0.001);
        synth.ProcessMidi(0xB0, 64, 127);
        synth.ProcessMidi(0x80, 60, 0);
        Assert.True(Peak(synth) > 0.0001);
        synth.Panic();
        Assert.Equal(0, Peak(synth));
    }

    [Fact] public void SelectedOutputUsesExactPairAndRejectsOtherSpeakers()
    {
        Assert.True(DeviceSelection.IsModel12Return("M12 Out 1/2 (USBAudio2-ACX)", "1/2"));
        Assert.False(DeviceSelection.IsModel12Return("M12 Out 9/10 - PC Return (USBAudio2-ACX)", "1/2"));
        Assert.False(DeviceSelection.IsModel12Return("M12 Out 11/12", "1/2"));
        Assert.False(DeviceSelection.IsModel12Return("Speakers 1/2 (Realtek)", "1/2"));
        Assert.False(DeviceSelection.IsModel12Return("M12 Out 3/4", "3/4"));
    }

    [Fact] public void ZeroVolumeIsSilentAndPresetChangeClearsNotes()
    {
        var synth = Synth();
        synth.Volume = 0;
        synth.ProcessMidi(0x90, 64, 100);
        Assert.Equal(0, Peak(synth));
        synth.Volume = 0.5f;
        Assert.True(Peak(synth) > 0.001);
        synth.SetProgram(4);
        Assert.Equal(0, Peak(synth));
    }

    [Fact] public void ElectricPianoFullVolumeProvidesUsableLevelAndPreservesDynamics()
    {
        var synth = Synth();
        synth.SetProgram(4);
        synth.Volume = 1;
        synth.ProcessMidi(0x90, 60, 80);
        float normal = Peak(synth);
        // A normal single note should clear -26 dBFS at full instrument volume.
        Assert.InRange(normal, 0.05f, 0.5f);
        synth.Panic();
        synth.ProcessMidi(0x90, 60, 40);
        float soft = Peak(synth);
        Assert.InRange(soft / normal, 0.5f, 0.95f);
        synth.Panic();
        foreach (int note in new[] { 48, 52, 55, 60, 64, 67, 72, 76 })
            synth.ProcessMidi(0x90, note, 127);
        Assert.InRange(Peak(synth), normal, 0.95f);
    }

    [Theory] [InlineData(0)] [InlineData(4)] [InlineData(16)] [InlineData(89)]
    public void DefaultTouchKeepsLightAndHardStrikesWithinTwelveDecibels(int preset)
    {
        var synth = Synth();
        synth.SetProgram(preset);
        synth.Volume = 0.5f;
        synth.ProcessMidi(0x90, 60, 5);
        float light = Peak(synth);
        synth.Panic();
        synth.ProcessMidi(0x90, 60, 127);
        float hard = Peak(synth);
        Assert.True(light > 0.001f);
        Assert.InRange(hard / light, 1.01f, 4f);
    }

    [Fact] public void ReleasingSustainEventuallySilencesAnOrgan()
    {
        var synth = Synth();
        synth.SetProgram(16);
        synth.ProcessMidi(0x90, 60, 100);
        synth.ProcessMidi(0xB0, 64, 127);
        synth.ProcessMidi(0x80, 60, 0);
        Assert.True(Peak(synth) > 0.001);
        synth.ProcessMidi(0xB0, 64, 0);
        Peak(synth, 8);
        Assert.True(Peak(synth) < 0.0001);
    }

    [Fact] public void SettingsRoundtripAndCorruptFileRecovery()
    {
        string dir = Path.Combine(Path.GetTempPath(), "LaunchkeyPlayer-tests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "settings.json");
        try
        {
            new PlayerSettings { Program = 4, Volume = 37, RememberSound = true, PauseForReason = false, OutputChannels = "1/2" }.Save(path);
            var loaded = PlayerSettings.Load(path);
            Assert.Equal(4, loaded.Program); Assert.Equal(37, loaded.Volume); Assert.False(loaded.PauseForReason);
            Assert.Equal("1/2", loaded.OutputChannels);
            loaded.RememberSound = false; loaded.Save(path);
            Assert.Equal(0, PlayerSettings.Load(path).Program);
            File.WriteAllText(path, "{\"OutputChannels\":\"3/4\"}");
            Assert.Equal("9/10", PlayerSettings.Load(path).OutputChannels);
            File.WriteAllText(path, "{broken");
            Assert.Equal(0, PlayerSettings.Load(path).Program);
            Assert.True(File.Exists(path + ".invalid"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
