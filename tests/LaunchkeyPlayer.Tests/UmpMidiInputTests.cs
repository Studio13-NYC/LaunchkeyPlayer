using LaunchkeyPlayer.Core;
using Xunit;

namespace LaunchkeyPlayer.Tests;

public class UmpMidiInputTests
{
    [Theory]
    [InlineData(0x2090401Eu, 0x90, 64, 30)]
    [InlineData(0x20904000u, 0x90, 64, 0)]
    [InlineData(0x20804040u, 0x80, 64, 64)]
    [InlineData(0x20B0407Fu, 0xB0, 64, 127)]
    [InlineData(0x20E00040u, 0xE0, 0, 64)]
    [InlineData(0x20992664u, 0x99, 38, 100)]
    public void DecodesLaunchkeyNotesReleasesAndExpression(uint word, int status, int data1, int data2)
    {
        Assert.True(UmpMidiInput.TryDecode(word, out var message));
        Assert.Equal(new MidiInputMessage(status, data1, data2), message);
    }

    [Theory]
    [InlineData(0x21903C64u)] // Group 2 is the Launchkey DAW port.
    [InlineData(0x10F80000u)] // Clock is not a channel voice message.
    [InlineData(0x40903C00u)] // Not a MIDI 1.0 packet.
    [InlineData(0x20F80000u)] // Invalid channel voice status.
    public void RejectsDawPortClockAndOtherPacketTypes(uint word)
    {
        Assert.False(UmpMidiInput.TryDecode(word, out _));
    }

    [Fact]
    public void CapturedChordReleasesSilenceTheOrgan()
    {
        var synth = new SynthSource(Path.Combine(AppContext.BaseDirectory, "GeneralUser-GS.sf2"), 48000);
        synth.SetProgram(16);
        void Apply(uint word)
        {
            Assert.True(UmpMidiInput.TryDecode(word, out var message));
            synth.ProcessMidi(message.Status, message.Data1, message.Data2);
        }
        // Six actual SDK packets from the first chord in the successful capture.
        foreach (uint word in new uint[] { 0x2090401E, 0x20903C0C, 0x20904310 }) Apply(word);
        var buffer = new float[48000 * 2];
        synth.Read(buffer, 0, buffer.Length);
        Assert.True(buffer.Any(sample => Math.Abs(sample) > 0.001));
        foreach (uint word in new uint[] { 0x20904000, 0x20904300, 0x20903C00 }) Apply(word);
        for (int i = 0; i < 8; i++) synth.Read(buffer, 0, buffer.Length);
        Assert.All(buffer, sample => Assert.True(Math.Abs(sample) < 0.0001));
    }
}
