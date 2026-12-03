using System.Diagnostics;
using LaunchkeyPlayer.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LaunchkeyPlayer;

internal sealed class PlayerController : IDisposable
{
    private readonly SynthSource synth;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };
    private WindowsMidiInput? midi;
    private WasapiOut? output;
    private MMDevice? device;
    private string? midiName;
    private string? outputId;
    private volatile string? streamError;
    private DateTime nextAttempt;
    private DateTime nextDeviceCheck;
    private int generation;
    private long hardwareNoteOns;
    private long lastReportedMidiEvents;
    private bool disposed;
    public PlayerSettings Settings { get; }
    public string Status { get; private set; } = "Starting";
    public string Detail { get; private set; } = "Loading your instrument…";
    public string Keyboard { get; private set; } = "Launchkey Mini";
    public string AudioOutput => "Model 12 · " + Settings.OutputChannels;
    public bool ManualPause { get; private set; }
    public bool Ready => midi != null && output != null;
    public bool Testing { get; private set; }
    public long NoteOns => Interlocked.Read(ref hardwareNoteOns);
    public float Peak => synth.Peak;
    public event Action? Changed;

    public PlayerController(PlayerSettings settings)
    {
        Settings = settings;
        synth = new SynthSource(Path.Combine(AppContext.BaseDirectory, "assets", "GeneralUser-GS.sf2"), 48000);
        synth.SetProgram(settings.Program);
        synth.Volume = settings.Volume / 100f;
        timer.Tick += (_, _) => Reconcile();
    }

    public void Start() { Reconcile(); timer.Start(); }
    public void TogglePause() { ManualPause = !ManualPause; Reconcile(); }
    public void Retry() { CloseDevices(); streamError = null; nextAttempt = DateTime.MinValue; Reconcile(); }
    public void RefreshDevices()
    {
        // A device-tree notification can be for an unrelated device. Keep an
        // existing MIDI session; Reconcile handles actual disconnect/error state.
        nextAttempt = DateTime.MinValue;
        nextDeviceCheck = DateTime.MinValue;
        Reconcile();
        AppFiles.Log($"Device availability checked; connected={Ready}");
    }
    public void Panic() { generation++; synth.Panic(); AppFiles.Log("All notes stopped"); }
    public void SetProgram(int program)
    {
        generation++;
        Settings.Program = program; synth.SetProgram(program); Save();
        AppFiles.Log($"Sound changed: program {program}");
    }
    public void SetVolume(int volume) { Settings.Volume = volume; synth.Volume = volume / 100f; Save(); }
    public void SetOutput(string channels)
    {
        if (channels is not ("1/2" or "9/10")) throw new ArgumentOutOfRangeException(nameof(channels));
        Settings.OutputChannels = channels; Save(); Retry();
    }
    public void Save()
    {
        try { Settings.Save(AppFiles.SettingsPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppFiles.Log("Settings save failed: " + ex.Message);
            MessageBox.Show("Your changes work for this session, but could not be saved.\n" + ex.Message,
                "Launchkey Player", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static bool ReasonIsRunning()
    {
        var processes = Process.GetProcessesByName("Reason");
        bool found = processes.Length != 0;
        foreach (var process in processes) process.Dispose();
        return found;
    }

    private void SetStatus(string status, string detail)
    {
        if (Status != status || Detail != detail) AppFiles.Log($"{status}: {detail}");
        Status = status; Detail = detail; Changed?.Invoke();
    }

    private void Reconcile()
    {
        if (disposed) return;
        try
        {
            if (ManualPause || (Settings.PauseForReason && ReasonIsRunning()))
            {
                CloseDevices();
                SetStatus(ManualPause ? "Paused" : "Paused for Reason",
                    ManualPause ? "Press Resume when you’re ready to play." : "Reason has the keyboard. Playback resumes when it closes.");
                return;
            }
            streamError ??= midi?.Error;
            if (streamError != null)
            {
                string error = streamError; streamError = null;
                CloseDevices(); nextAttempt = DateTime.Now.AddSeconds(3);
                SetStatus("Reconnecting", error);
            }
            if (Ready)
            {
                if (DateTime.Now >= nextDeviceCheck)
                {
                    nextDeviceCheck = DateTime.Now.AddSeconds(2);
                    long received = midi!.NoteOns + midi.Releases;
                    if (received != lastReportedMidiEvents)
                    {
                        lastReportedMidiEvents = received;
                        AppFiles.Log($"MIDI SDK activity: note-ons={midi.NoteOns}; releases={midi.Releases}");
                    }
                    using var enumerator = new MMDeviceEnumerator();
                    using var current = enumerator.GetDevice(outputId!);
                    if (current.State != DeviceState.Active) CloseDevices();
                }
                if (Ready) { Changed?.Invoke(); return; }
            }
            if (DateTime.Now < nextAttempt) return;
            nextAttempt = DateTime.Now.AddSeconds(3);
            using var devices = new MMDeviceEnumerator();
            foreach (var candidate in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                if (device == null && DeviceSelection.IsModel12Return(candidate.FriendlyName, Settings.OutputChannels)) device = candidate;
                else candidate.Dispose();
            }
            if (device == null) { SetStatus("Waiting for Model 12", $"Turn on the Model 12. Waiting for output {Settings.OutputChannels}."); return; }

            outputId = device.ID;
            synth.Panic();
            output = new WasapiOut(device, AudioClientShareMode.Shared, true, 20);
            output.PlaybackStopped += OnPlaybackStopped;
            output.Init(synth.ToWaveProvider());
            midi = new WindowsMidiInput(OnMidi);
            lastReportedMidiEvents = 0;
            midiName = midi.Name;
            Keyboard = midiName;
            output.Play();
            nextDeviceCheck = DateTime.Now.AddSeconds(2);
            AppFiles.Log($"Connected MIDI={midiName}; audio={device.FriendlyName}; id={outputId}; 48000 Hz stereo; requested buffer=20 ms shared WASAPI");
            SetStatus("Ready to play", "Your keyboard is listening. Just play.");
        }
        catch (Exception ex)
        {
            CloseDevices(); nextAttempt = DateTime.Now.AddSeconds(3);
            SetStatus("Waiting for audio / MIDI", "Device unavailable or in use. Retrying automatically. " + ex.Message);
        }
    }

    private void OnMidi(MidiInputMessage message)
    {
        synth.ProcessMidi(message.Status, message.Data1, message.Data2);
        if ((message.Status & 0xF0) == 0x90 && message.Data2 > 0)
            Interlocked.Increment(ref hardwareNoteOns);
    }
    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (sender == output) streamError = e.Exception?.Message ?? "Audio playback stopped. Reconnecting.";
    }

    private void CloseDevices()
    {
        if (midi == null && output == null && device == null) return;
        generation++;
        var oldMidi = midi; midi = null;
        if (oldMidi != null)
        {
            try { oldMidi.Dispose(); } catch (Exception ex) { AppFiles.Log("MIDI close: " + ex.Message); }
        }
        synth.Panic();
        var oldOutput = output; output = null;
        if (oldOutput != null)
        {
            oldOutput.PlaybackStopped -= OnPlaybackStopped;
            try { oldOutput.Dispose(); } catch (Exception ex) { AppFiles.Log("Audio close: " + ex.Message); }
        }
        device?.Dispose(); device = null;
        AppFiles.Log("Released MIDI and audio handles");
    }

    // Plays through the same synth/output as the keyboard. No separate audio handles.
    public async Task TestSound()
    {
        if (!Ready || Testing) return;
        Testing = true; Changed?.Invoke();
        int currentGeneration = generation;
        try
        {
            foreach (int note in new[] { 60, 64, 67 })
            {
                if (generation != currentGeneration || !Ready) break;
                synth.ProcessMidi(0x90, note, 70);
                await Task.Delay(220);
                if (generation != currentGeneration || !Ready) break;
                synth.ProcessMidi(0x80, note, 0);
            }
            await Task.Delay(300);
            AppFiles.Log($"Sound check played; cancelled={generation != currentGeneration}");
        }
        finally
        {
            if (generation == currentGeneration) synth.Panic();
            Testing = false;
            if (!disposed) Changed?.Invoke();
        }
    }
    public void Dispose()
    {
        disposed = true; timer.Stop(); timer.Dispose(); CloseDevices();
    }
}
