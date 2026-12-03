using MeltySynth;
using NAudio.Wave;

namespace LaunchkeyPlayer.Core;

public sealed class SynthSource : ISampleProvider
{
    private readonly object gate = new();
    private readonly Synthesizer synth;
    private int program;
    private float volume = 0.6f;
    public WaveFormat WaveFormat { get; }
    public long MidiMessages { get; private set; }
    public long NoteOns { get; private set; }
    public float Peak { get; private set; }

    public SynthSource(string soundFontPath, int sampleRate)
    {
        synth = new Synthesizer(soundFontPath, new SynthesizerSettings(sampleRate)
        {
            BlockSize = 64, MaximumPolyphony = 128, EnableReverbAndChorus = false
        });
        // MeltySynth defaults to 0.5. With this bank that left the Electric Piano
        // sound check at -34 dBFS even with the player's slider at 100%.
        // Give the instrument 12 dB more gain; retain velocity and output bounds.
        synth.MasterVolume = 2.0f;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
    }

    public float Volume
    {
        get { lock (gate) return volume; }
        set { lock (gate) volume = float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0; }
    }

    public void SetProgram(int value)
    {
        lock (gate)
        {
            program = Math.Clamp(value, 0, 127);
            Panic();
        }
    }

    public void Panic()
    {
        lock (gate)
        {
            synth.Reset();
            // All musical channels share the selected sound. Channel 10 retains GM drums.
            for (int channel = 0; channel < 16; channel++)
                if (channel != 9) synth.ProcessMidiMessage(channel, 0xC0, program, 0);
            Peak = 0;
        }
    }

    public void ProcessMidi(int status, int data1, int data2)
    {
        lock (gate)
        {
            int command = status & 0xF0;
            if (command is < 0x80 or >= 0xF0) return;
            // Presets are selected in the player, not accidentally by DAW-oriented controls.
            if (command == 0xC0 || (command == 0xB0 && data1 is 0 or 32)) return;
            int value = data2 & 0x7F;
            // Gentle default touch: a quarter of the incoming velocity range,
            // centered on normal playing (80). Zero remains a note release.
            if (command == 0x90 && value > 0) value = 60 + value / 4;
            synth.ProcessMidiMessage(status & 0x0F, command, data1 & 0x7F, value);
            MidiMessages++;
            if (command == 0x90 && data2 > 0) NoteOns++;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        lock (gate)
        {
            var samples = buffer.AsSpan(offset, count);
            synth.RenderInterleaved(samples);
            float peak = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = Math.Clamp(samples[i] * volume, -0.95f, 0.95f);
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            Peak = peak;
            return count;
        }
    }
}
