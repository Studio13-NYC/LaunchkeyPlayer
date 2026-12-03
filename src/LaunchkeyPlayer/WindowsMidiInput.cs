using System.Collections.Concurrent;
using LaunchkeyPlayer.Core;
using Microsoft.Windows.Devices.Midi2;
using Microsoft.Windows.Devices.Midi2.Initialization;

namespace LaunchkeyPlayer;

// One direct SDK connection. The callback only queues messages; synthesis runs
// on a worker so audio rendering cannot block the Windows MIDI callback.
internal sealed class WindowsMidiInput : IDisposable
{
    private readonly BlockingCollection<MidiInputMessage> messages = new(8192);
    private readonly object gate = new();
    private readonly object deliveryGate = new();
    private MidiDesktopAppSdkInitializer? initializer;
    private MidiSession? session;
    private MidiEndpointConnection? connection;
    private Task? worker;
    private volatile bool closed;
    private volatile string? error;
    private long noteOns;
    private long releases;
    public string Name { get; private set; } = "Launchkey Mini";
    public string? Error => error;
    public long NoteOns => Interlocked.Read(ref noteOns);
    public long Releases => Interlocked.Read(ref releases);

    public WindowsMidiInput(Action<MidiInputMessage> receive)
    {
        try
        {
            initializer = MidiDesktopAppSdkInitializer.Create()
                ?? throw new InvalidOperationException("Windows MIDI Services SDK runtime is unavailable.");
            if (!initializer.InitializeSdkRuntime() || !initializer.EnsureServiceAvailable())
                throw new InvalidOperationException("Windows MIDI Services RC4 runtime/service is unavailable.");
            var endpoint = MidiEndpointDeviceInformation.FindAll()
                .FirstOrDefault(e => DeviceSelection.IsLaunchkeyInput(e.Name))
                ?? throw new InvalidOperationException("Waiting for Launchkey. Connect or power on the keyboard.");
            Name = endpoint.Name;
            session = MidiSession.Create("Studio13 Launchkey Player");
            // RC4 only watches removals (and raises EndpointDeviceDisconnected)
            // for connections with AutoReconnect enabled. The controller still
            // disposes this generation on disconnect so held notes are silenced.
            connection = session.CreateEndpointConnection(endpoint.EndpointDeviceId,
                new MidiEndpointConnectionBasicSettings(false, true));
            connection.MessageReceived += OnMessage;
            connection.EndpointDeviceDisconnected += OnDisconnected;
            worker = Task.Factory.StartNew(() =>
            {
                try
                {
                    foreach (var message in messages.GetConsumingEnumerable())
                    {
                        lock (deliveryGate)
                        {
                            if (closed || error != null) break;
                            receive(message);
                            if ((message.Status & 0xF0) == 0x90 && message.Data2 > 0) noteOns++;
                            if ((message.Status & 0xF0) == 0x80 ||
                                ((message.Status & 0xF0) == 0x90 && message.Data2 == 0)) releases++;
                        }
                    }
                }
                catch (Exception ex) { error = "MIDI processing: " + ex.Message; }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (!connection.Open()) throw new InvalidOperationException("Could not open Launchkey SDK input.");
            AppFiles.Log($"MIDI SDK connected: {Name}; group=0; endpoint={endpoint.EndpointDeviceId}");
        }
        catch { Dispose(); throw; }
    }

    private void OnMessage(object sender, MidiMessageReceivedEventArgs args)
    {
        try
        {
            var words = new List<uint>(4);
            args.AppendWordsToList(words);
            if (words.Count != 1 || !UmpMidiInput.TryDecode(words[0], out var message)) return;
            lock (gate)
            {
                if (!closed && error == null && !messages.TryAdd(message))
                    error = "MIDI input queue overflow. Reconnecting to prevent stuck notes.";
            }
        }
        catch (Exception ex) { error = "MIDI receive: " + ex.Message; }
    }

    private void OnDisconnected(IMidiEndpointConnectionSource sender, object args)
    {
        error = "Launchkey disconnected. Reconnecting.";
        AppFiles.Log("MIDI SDK endpoint disconnected; retiring input connection");
    }

    public void Dispose()
    {
        lock (deliveryGate)
        {
            if (closed) return;
            closed = true;
        }
        lock (gate) messages.CompleteAdding();
        if (connection != null)
        {
            connection.MessageReceived -= OnMessage;
            connection.EndpointDeviceDisconnected -= OnDisconnected;
            try { session?.DisconnectEndpointConnection(connection.ConnectionId); }
            catch (Exception ex) { AppFiles.Log("SDK disconnect: " + ex.Message); }
        }
        // closed is protected by the same gate as receive: no synth calls can
        // occur after this point, even if the worker has not exited yet.
        worker?.GetAwaiter().GetResult();
        session?.Dispose();
        initializer?.Dispose();
        messages.Dispose();
        AppFiles.Log($"MIDI SDK released: note-ons={noteOns}; releases={releases}");
    }
}
