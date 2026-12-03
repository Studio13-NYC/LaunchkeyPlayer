namespace LaunchkeyPlayer.Core;

public readonly record struct MidiInputMessage(int Status, int Data1, int Data2);

public static class UmpMidiInput
{
    public static bool TryDecode(uint word, out MidiInputMessage message)
    {
        message = default;
        // Launchkey musical input is MIDI 1.0 UMP group 0; group 1 is DAW control.
        if ((word >> 24) != 0x20) return false;
        int status = (int)(word >> 16) & 255;
        if (status < 0x80 || status >= 0xF0) return false;
        message = new(status, (int)(word >> 8) & 127, (int)word & 127);
        return true;
    }
}
