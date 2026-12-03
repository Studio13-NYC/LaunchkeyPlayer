using System.Runtime.InteropServices;
using LaunchkeyPlayer.Core;

namespace LaunchkeyPlayer;

internal sealed class PlayerForm : Form
{
    private readonly PlayerController player;
    private readonly Label status;
    private readonly Label detail;
    private readonly Label activity;
    private readonly Label keyboard;
    private readonly Button pause;
    private readonly Button test;
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem pauseItem;
    private readonly Icon playerIcon;
    private long lastNoteOns;
    private DateTime lastActivity;
    private bool exiting;
    private bool resumePending;
    private readonly System.Windows.Forms.Timer reconnectTimer = new() { Interval = 1000 };
    private static readonly Color Ink = Color.FromArgb(29, 46, 46);
    private static readonly Color Muted = Color.FromArgb(89, 109, 105);
    private static readonly Color Accent = Color.FromArgb(24, 105, 81);

    public PlayerForm(PlayerController player)
    {
        this.player = player;
        reconnectTimer.Tick += (_, _) =>
        {
            reconnectTimer.Stop();
            bool resume = resumePending;
            resumePending = false;
            if (resume) player.Retry();
            else player.RefreshDevices();
        };
        SuspendLayout();
        Text = "Launchkey Player";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(480, 580);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Color.FromArgb(247, 249, 246);
        ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        playerIcon = CreatePlayerIcon(); Icon = playerIcon;

        AddLabel("STUDIO13  /  PLAY", 28, 22, 420, 20, 9, true, Muted);
        AddLabel("Launchkey Player", 26, 48, 430, 45, 24, true);
        AddLabel("A little space to sit down and play.", 28, 99, 420, 25, 10, false, Muted);

        var statusPanel = new Panel { Bounds = new Rectangle(28, 139, 424, 91), BackColor = Color.FromArgb(228, 241, 233) };
        Controls.Add(statusPanel);
        status = new Label { Bounds = new Rectangle(15, 10, 394, 26), Font = new Font(Font, FontStyle.Bold), ForeColor = Accent };
        detail = new Label { Bounds = new Rectangle(15, 39, 394, 44), Font = new Font("Segoe UI", 9), ForeColor = Ink };
        statusPanel.Controls.AddRange([status, detail]);

        AddLabel("SOUND", 28, 252, 100, 22, 9, true, Muted);
        var sounds = new ComboBox { Bounds = new Rectangle(148, 246, 304, 32), DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Sound", Font = new Font("Segoe UI", 11) };
        sounds.Items.AddRange(["Grand Piano", "Electric Piano", "Organ", "Warm Pad"]);
        sounds.SelectedIndex = Array.IndexOf(PlayerSettings.Programs, player.Settings.Program);
        sounds.SelectedIndexChanged += (_, _) => player.SetProgram(PlayerSettings.Programs[sounds.SelectedIndex]);
        Controls.Add(sounds);

        AddLabel("VOLUME", 28, 299, 100, 22, 9, true, Muted);
        var volumeText = AddLabel(player.Settings.Volume + "%", 406, 299, 48, 22, 10);
        var volume = new TrackBar { Bounds = new Rectangle(139, 291, 263, 39), Minimum = 0, Maximum = 100,
            TickStyle = TickStyle.None, Value = player.Settings.Volume, SmallChange = 1, LargeChange = 10, AccessibleName = "Volume" };
        volume.ValueChanged += (_, _) => { volumeText.Text = volume.Value + "%"; player.SetVolume(volume.Value); };
        Controls.Add(volume);

        keyboard = AddLabel("Launchkey Mini", 28, 340, 424, 22, 10);
        AddLabel("OUTPUT", 28, 366, 100, 22, 9, true, Muted);
        var outputs = new ComboBox { Bounds = new Rectangle(148, 361, 304, 30),
            DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Output" };
        outputs.Items.AddRange(["Model 12 · 1/2", "Model 12 · 9/10"]);
        outputs.SelectedIndex = player.Settings.OutputChannels == "1/2" ? 0 : 1;
        outputs.SelectedIndexChanged += (_, _) => player.SetOutput(outputs.SelectedIndex == 0 ? "1/2" : "9/10");
        Controls.Add(outputs);
        activity = AddLabel("Play a key to see MIDI activity", 28, 392, 424, 22, 9, false, Muted);

        var startup = AddCheck("Start with Windows", 28, 428, StartupRegistration.Enabled);
        startup.CheckedChanged += (_, _) =>
        {
            try { StartupRegistration.Enabled = startup.Checked; }
            catch (Exception ex)
            {
                MessageBox.Show("Could not update startup: " + ex.Message, Text);
                startup.Checked = StartupRegistration.Enabled;
            }
        };
        var remember = AddCheck("Remember last sound", 28, 455, player.Settings.RememberSound);
        remember.CheckedChanged += (_, _) => { player.Settings.RememberSound = remember.Checked; player.Save(); };
        var reason = AddCheck("Pause while Reason is running", 28, 482, player.Settings.PauseForReason);
        reason.CheckedChanged += (_, _) => { player.Settings.PauseForReason = reason.Checked; player.Save(); player.Retry(); };

        pause = AddButton("Pause", 28, 528, 108);
        pause.BackColor = Accent; pause.ForeColor = Color.White;
        pause.Click += (_, _) => player.TogglePause();
        test = AddButton("Test sound", 148, 528, 125);
        test.Click += async (_, _) => await player.TestSound();
        var hide = AddButton("Hide to tray", 285, 528, 167);
        hide.Click += (_, _) => Hide();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Launchkey Player", null, (_, _) => Reveal());
        pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => player.TogglePause());
        menu.Items.Add(pauseItem);
        menu.Items.Add("Stop all notes", null, (_, _) => player.Panic());
        menu.Items.Add("Reconnect", null, (_, _) => player.Retry());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitPlayer());
        tray = new NotifyIcon { Icon = playerIcon, Text = "Launchkey Player", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
        player.Changed += RefreshStatus;
        FormClosing += (_, e) =>
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };
        RefreshStatus();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
        Shown += (_, _) => AppFiles.Log($"Window: dpi={DeviceDpi}; client={ClientSize}; scale={AutoScaleDimensions}");
    }

    private Label AddLabel(string text, int x, int y, int width, int height, float size, bool bold = false, Color? color = null)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, width, height),
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color ?? Ink };
        Controls.Add(label); return label;
    }
    private CheckBox AddCheck(string text, int x, int y, bool value)
    {
        var box = new CheckBox { Text = text, Bounds = new Rectangle(x, y, 424, 25), Checked = value, AutoSize = false };
        Controls.Add(box); return box;
    }
    private Button AddButton(string text, int x, int y, int width)
    {
        var button = new Button { Text = text, Bounds = new Rectangle(x, y, width, 34), FlatStyle = FlatStyle.Flat,
            BackColor = Color.White, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderColor = Color.FromArgb(192, 210, 201);
        Controls.Add(button); return button;
    }
    private void RefreshStatus()
    {
        if (IsDisposed) return;
        status.Text = (player.Ready ? "●  " : "○  ") + player.Status;
        detail.Text = player.Detail;
        status.ForeColor = player.Ready ? Accent : Muted;
        keyboard.Text = player.Keyboard;
        pause.Text = player.ManualPause ? "Resume" : "Pause";
        pauseItem.Text = pause.Text;
        test.Enabled = player.Ready && !player.Testing;
        test.Text = player.Testing ? "Playing…" : "Test sound";
        string tooltip = "Launchkey Player · " + player.Status;
        tray.Text = tooltip[..Math.Min(tooltip.Length, 63)];
        if (player.NoteOns != lastNoteOns)
        {
            lastNoteOns = player.NoteOns; lastActivity = DateTime.Now;
        }
        activity.Text = player.Testing ? "Playing the sound check through Model 12" :
            DateTime.Now - lastActivity < TimeSpan.FromSeconds(2) ? "●  MIDI received" : "Play a key to see MIDI activity";
    }
    public void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    public void ExitPlayer() { exiting = true; Close(); Application.Exit(); }
    protected override void WndProc(ref Message message)
    {
        const int DeviceChange = 0x0219, PowerBroadcast = 0x0218;
        // Standard Windows device-tree and resume notifications also reach a hidden tray window.
        // Debounce device enumeration without dropping healthy connections.
        // Resume still rebuilds streams; ordinary device changes only recheck them.
        bool devicesChanged = message.Msg == DeviceChange && message.WParam.ToInt64() == 7;
        bool resumed = message.Msg == PowerBroadcast && message.WParam.ToInt64() is 7 or 18;
        if (!exiting && (devicesChanged || resumed))
        {
            resumePending |= resumed;
            reconnectTimer.Stop(); reconnectTimer.Start();
        }
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            player.Changed -= RefreshStatus;
            reconnectTimer.Dispose();
            tray.Visible = false; tray.ContextMenuStrip?.Dispose(); tray.Dispose(); playerIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Icon CreatePlayerIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Accent);
        using var white = new SolidBrush(Color.White);
        using var dark = new SolidBrush(Ink);
        for (int i = 0; i < 4; i++) graphics.FillRectangle(white, 4 + 6 * i, 9, 5, 17);
        foreach (int x in new[] { 8, 14, 20 }) graphics.FillRectangle(dark, x, 9, 3, 10);
        IntPtr handle = bitmap.GetHicon();
        try { using var icon = Icon.FromHandle(handle); return (Icon)icon.Clone(); }
        finally { DestroyIcon(handle); }
    }
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
}
