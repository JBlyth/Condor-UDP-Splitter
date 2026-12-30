using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;

namespace CondorSplitter
{
    public partial class MainForm : Form
    {
        internal NumericUpDown[] Ports;
        internal TextBox[] Titles;
        internal CheckBox[] Routes;
        internal Label[] counts, errors;
        private readonly string settings, preferences;
        private readonly string[] simulators;
        private readonly int session;
        private readonly EventWaitHandle wake;
        internal readonly NotifyIcon Tray;
        internal readonly ContextMenuStrip Commands;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Dictionary<string,Icon> icons = new Dictionary<string,Icon>();
        private bool hiddenLaunch, ready, released, seen;
        private readonly System.Windows.Forms.Timer discovery;
        private Process simulator;
        private long stoppedCount, lastTipTime, tipCount = -1;
        private double tipHz = -1;
        private double[] rates;
        private string waitingMessage, receivingMessage;
        internal bool Searching => discovery.Enabled;
        internal bool Watching => simulator != null;
        private long sampleTime;
        private long[] sampleCounts;
        internal ComboBox[] Intervals;
        internal Label[] Hz;
        private string optionsError = "", relayError = "";
        internal Relay Current { get; private set; }
        internal string State { get; private set; }

        public MainForm() : this(Application.StartupPath, false, null) { }

        internal MainForm(string folder, bool hidden, EventWaitHandle signal, params string[] processNames)
        {
            InitializeComponent();
            Controls.Add(incomingValue);
            var tips = new ToolTip(components);
            tips.SetToolTip(intervalHead, "Original forwards every packet. Enter milliseconds to limit an output rate.");
            tips.SetToolTip(hzHead, "Packets received or sent per second, averaged over a short period.");
            tips.SetToolTip(head2, "Output counts show sends. UDP does not confirm delivery.");
            tips.SetToolTip(head0, "Stop / Edit pauses forwarding and unlocks the output tick boxes.");
            tips.SetToolTip(addOutput, "Add a new application or restore a removed output.");
            tips.SetToolTip(local, "Minimise to the taskbar or use the tray menu. Closing the window exits.");
            count0.AutoEllipsis = error0.AutoEllipsis = true;
            AddMenu = new ContextMenuStrip(components);
            addOutput.Click += (s,e)=>OfferOutputs();
            settings = Path.Combine(folder, "Routes.xml");
            preferences = Path.Combine(folder, "Startup.txt");
            wake = signal;
            simulators = processNames.Length == 0 ? new[] { "Condor", "Condor3" } : processNames;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            foreach (var key in new[] { "App", "Waiting", "Stopped", "Receiving", "Fault" })
                using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream(key + ".ico"))
                    icons.Add(key, new Icon(stream, 32, 32));
            Icon = icons["App"];
            Commands = new ContextMenuStrip(components);
            Commands.Items.Add("Open", null, (s,e) => Reveal());
            Commands.Items.Add("Save / Start", null, (s,e) => StartRelay());
            Commands.Items.Add("Stop / Edit", null, (s,e) => StopRelay());
            var hideToTray = Commands.Items.Add("Minimise to tray", null, (s,e) => Hide());
            Commands.Opening += (s,e) => hideToTray.Visible = Visible;
            Commands.Items.Add(new ToolStripSeparator());
            AddSupportCommands();
            Commands.Items.Add(new ToolStripSeparator());
            Commands.Items.Add("Exit", null, (s,e) => Close());
            Tray = new NotifyIcon(components) { Icon = Icon, Text = Text, ContextMenuStrip = Commands };
            Tray.DoubleClick += (s,e) => Reveal();
            action.Click += (s,e) => { if (Current == null) StartRelay(); else StopRelay(); };
            discovery = new System.Windows.Forms.Timer(components) { Interval = 2000 };
            discovery.Tick += (s,e) => FindSimulator();
            timer = new System.Windows.Forms.Timer(components) { Interval = 400 };
            VisibleChanged += (s,e) => SyncWindowState();
            Resize += (s,e) => SyncWindowState();
            Activated += (s,e) => QueuePlacement();
            ResizeEnd += (s,e) => QueuePlacement();
            timer.Tick += (s,e) => {
                if (wake != null && wake.WaitOne(0)) Reveal();
                UpdateStats();
            };
            port0.ValueChanged += ClearInputError;
            sourceName.TextChanged += ClearInputError;
            hiddenLaunch = hidden;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (DesignMode) return;
            try
            {
                if (File.Exists(preferences))
                {
                    var prefs = File.ReadAllLines(preferences);
                    if (prefs.Length != 2) throw new FormatException();
                    bool mini = bool.Parse(prefs[0]), exit = bool.Parse(prefs[1]);
                    startHidden.Checked = mini;
                    exitWithSim.Checked = exit;
                }
            }
            catch (Exception) { optionsError = "Check startup options. Could not read Startup.txt."; }
            startHidden.CheckedChanged += SaveOptions;
            exitWithSim.CheckedChanged += SaveOptions;
            try { LoadPorts(); StartRelay(); }
            catch (Exception ex) when (ex is System.Xml.XmlException || ex is FormatException || ex is IOException ||
                ex is UnauthorizedAccessException || ex is OverflowException || ex is ArgumentOutOfRangeException)
            {
                outputs.Clear();
                removed.Clear();
                BuildRows();
                Report("Fault","Check settings before saving.","Cannot read " +
                    (File.Exists(settings) ? "Routes.xml" : "Ports.txt") + ". " + ex.Message);
            }
            hiddenLaunch = (hiddenLaunch || startHidden.Checked) && Current != null && warning.Text.Length == 0;
            if (hiddenLaunch) { ShowInTaskbar = false; WindowState = FormWindowState.Minimized; }
            Tray.Visible = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (DesignMode) return;
            ready = true;
            if (hiddenLaunch) { Hide(); WindowState = FormWindowState.Normal; }
            SyncWindowState();
            QueuePlacement();
            timer.Start();
            ConfigureMonitor();
        }

        private void ClearInputError(object sender, EventArgs e)
        {
            if (rebuilding) return;
            if (ready && Current == null && sender is CheckBox) ResetRates();
            if (ready && State == "Fault" && Current == null)
                Report("Stopped", "Stopped", "");
        }

        private void Reveal()
        {
            // Bringing an invisible but "normal" window forward cannot fix its surface.
            // ShowInTaskbar itself recreates the handle on first reveal from startup.
            bool replace = ShowInTaskbar;
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            if (replace) RebuildWindow();
            else rebuildPending = false;
            Show();
            EnsureOnScreen();
            Refresh();
            BringToFront();
            Activate();
            QueuePlacement();
        }

        private void SaveOptions(object sender, EventArgs args)
        {
            if (sender == exitWithSim) ConfigureMonitor();
            try
            {
                File.WriteAllLines(preferences, new[] { startHidden.Checked.ToString(), exitWithSim.Checked.ToString() });
                optionsError = "";
            }
            catch (Exception) { optionsError = "Cannot save Startup.txt. Use a writable folder."; }
            ShowWarnings();
        }

        private void ConfigureMonitor()
        {
            discovery.Stop();
            DetachSimulator();
            seen = false;
            if (exitWithSim.Checked) FindSimulator();
        }

        private void DetachSimulator()
        {
            if (simulator == null) return;
            simulator.Exited -= OnSimulatorExit;
            simulator.Dispose();
            simulator = null;
        }

        private void OnSimulatorExit(object sender, EventArgs e)
        {
            // Exited is marshalled to the form. Ignore callbacks from an old subscription.
            if (released || !ReferenceEquals(sender, simulator)) return;
            DetachSimulator();
            discovery.Interval = 1200;
            discovery.Start();
        }

        private void FindSimulator()
        {
            discovery.Stop();
            if (released || !exitWithSim.Checked || simulator != null) return;
            try
            {
                foreach (string name in simulators)
                {
                    var matches = Process.GetProcessesByName(name);
                    try
                    {
                        foreach (var process in matches)
                        {
                            if (process.SessionId != session) continue;
                            // Keep only this process handle. Windows wakes us on exit.
                            simulator = process;
                            process.SynchronizingObject = this;
                            process.Exited += OnSimulatorExit;
                            process.EnableRaisingEvents = true;
                            seen = true;
                            return;
                        }
                    }
                    finally
                    {
                        foreach (var p in matches)
                            if (!ReferenceEquals(p, simulator)) p.Dispose();
                    }
                }
                // Recheck after an exit so another running copy keeps us alive.
                if (seen) { Close(); return; }
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                // A failed query is not evidence that the simulator closed.
                DetachSimulator();
            }
            discovery.Interval = 2000;
            discovery.Start();
        }

        private void StartRelay()
        {
            if (Current != null) return;
            sourceName.Text = string.IsNullOrWhiteSpace(sourceName.Text) ? "UDP source" : sourceName.Text.Trim();
            sourceName.SelectionStart = 0;
            CaptureRows();
            for (int i=1; i<Ports.Length; i++)
            {
                string name = outputs[i-1].Name;
                Titles[i].Text = name;
                Titles[i].SelectionStart = 0;
                Ports[i].AccessibleName = name + " port";
                Intervals[i].AccessibleName = name + " interval in milliseconds";
                Routes[i].AccessibleName = "Enable " + name;
                RemoveButtons[i-1].AccessibleName = "Remove " + name;
            }
            var ports = Ports.Select((p,i) => i == 0 || Routes[i].Checked ? (int)p.Value : 0).ToArray();
            var ms = new int[ports.Length];
            for (int i = 1; i < ports.Length; ++i)
            {
                string entry = Intervals[i].Text.Trim();
                if (!entry.Equals("Original", StringComparison.OrdinalIgnoreCase) &&
                    (!int.TryParse(entry, out ms[i]) || ms[i] <= 0))
                {
                    Report("Fault", "Check output " + i + " interval",
                        "Choose Original or type a positive whole number of milliseconds.");
                    if (ready) Reveal();
                    Intervals[i].Focus();
                    Intervals[i].SelectAll();
                    return;
                }
                Intervals[i].Text = ms[i] == 0 ? "Original" : ms[i].ToString();
            }
            try { Current = new Relay(ports, ms); }
            catch (Exception ex) when (ex is SocketException || ex is ArgumentException)
            {
                Report("Fault", "Cannot start on " + ports[0], ex.Message);
                if (ready) Reveal();
                return;
            }
            relayError = "";
            try { SavePorts(); }
            catch (Exception) { relayError = "Running, but cannot save Routes.xml. Use a writable folder."; }
            SetEditing(false);
            waitingMessage = "Waiting for " + sourceName.Text + " on " + ports[0];
            receivingMessage = "Receiving from " + sourceName.Text + " on " + ports[0];
            sampleTime = Stopwatch.GetTimestamp();
            tipCount = -1;
            lastTipTime = 0;
            ResetRates();
            Report("Waiting", waitingMessage);
            UpdateStats();
        }

        private void StopRelay()
        {
            if (Current != null)
            {
                stoppedCount = Interlocked.Read(ref Current.Counts[0]);
                ShowCounts();
            }
            Current?.Dispose();
            Current = null;
            SetEditing(true);
            ResetRates();
            Report("Stopped", "Stopped");
        }

        private void SetEditing(bool edit)
        {
            SuspendLayout();
            rowsPanel.SuspendLayout();
            addOutput.Visible = edit;
            // Reuse the Remove column for longer names while forwarding. Keep the
            // original editors and their values intact behind the read-only view.
            int extra = edit ? 0 : Px(78);
            int origin = AutoScrollPosition.X + extra;
            head1.Left = origin + Px(211);
            input.Left = origin + Px(143);
            intervalHead.Left = origin + Px(301);
            hzHead.Left = origin + Px(412);
            head2.Left = origin + Px(492);
            head3.Left = origin + Px(591);
            inputMs.Left = origin + Px(304);
            incomingValue.SetBounds(origin + Px(214),inputMs.Top,port0.Width,inputMs.Height);
            for (int i = 0; i < Ports.Length; ++i)
            {
                int offset = i == 0 ? origin : rowsPanel.AutoScrollPosition.X + extra;
                Hz[i].Left = offset + Px(415);
                counts[i].Left = offset + Px(495);
                errors[i].Left = offset + Px(594);
                Ports[i].Visible = edit;
                portValues[i].Left = offset + Px(214);
                portValues[i].Text = Ports[i].Value.ToString();
                portValues[i].AccessibleName = Ports[i].AccessibleName;
                portValues[i].Visible = !edit;
                var title = Titles[i];
                title.ReadOnly = !edit;
                title.TabStop = edit;
                title.BorderStyle = edit ? BorderStyle.FixedSingle : BorderStyle.None;
                title.Width = Px(i==0 ? 191 : 168) + extra;
                title.BackColor = Color.White;
                title.ForeColor = ForeColor;
                if (i == 0) continue;
                RemoveButtons[i-1].Visible = edit;
                Routes[i].AutoCheck = Routes[i].TabStop = edit;
                Intervals[i].Visible = edit;
                intervalValues[i].Left = offset + Px(304);
                intervalValues[i].Text = Intervals[i].Text;
                intervalValues[i].AccessibleName = Intervals[i].AccessibleName;
                intervalValues[i].Visible = !edit;
            }
            rowsPanel.ResumeLayout(true);
            ResumeLayout(true);
            ShowWarnings();
            action.Text = edit ? "Save / Start" : "Stop / Edit";
        }

        private void ShowWarnings()
        {
            warning.Text = (relayError + " " + optionsError).Trim();
            warning.Visible = warning.Text.Length != 0;
            info.Visible = Current != null && warning.Text.Length == 0;
        }

        private void Report(string state, string message, string detail = null)
        {
            if (detail != null) relayError = detail;
            ShowWarnings();
            status.Text = message;
            status.ForeColor = state == "Fault" ? Color.Maroon : Color.Teal;
            Commands.Items[1].Enabled = Current == null;
            Commands.Items[2].Enabled = Current != null;
            UpdateTray(state, Current == null ? stoppedCount : Interlocked.Read(ref Current.Counts[0]));
        }

        private void UpdateTray(string state, long total)
        {
            bool changed = State != state;
            if (changed) { State = state; Tray.Icon = icons[state]; }
            long now = Stopwatch.GetTimestamp();
            double hz = Current == null ? 0 : rates[0];
            if (!changed && (now - lastTipTime < Stopwatch.Frequency ||
                (total == tipCount && hz == tipHz))) return;
            tipCount = total;
            tipHz = hz;
            lastTipTime = now;
            string tip = $"Condor UDP | {state} | {hz:F1} Hz | {total:N0} packets";
            Tray.Text = tip.Length > 63 ? tip.Substring(0,63) : tip;
        }

        private void ResetRates()
        {
            Array.Clear(rates, 0, rates.Length);
            Array.Clear(sampleCounts, 0, sampleCounts.Length);
            inputMs.Text = "—";
            rate.Text = "0.0 Hz";
            for (int i = 0; i < Hz.Length; ++i)
                Hz[i].Text = i == 0 || Routes[i].Checked ? "0.0" : "—";
        }

        private void UpdateStats()
        {
            if (Current == null) return;
            string fault = Current.Fault;
            if (fault != null)
            {
                StopRelay();
                Report("Fault","Receiver stopped",fault);
                if (ready) Reveal();
                return;
            }
            long now = Stopwatch.GetTimestamp();
            long stamp = Interlocked.Read(ref Current.LastPacket);
            bool idle = stamp == 0 || now - stamp > 3L * Stopwatch.Frequency;
            double seconds = (now - sampleTime) / (double)Stopwatch.Frequency;
            if (seconds >= 2 || (idle && rates[0] != 0))
            {
                for (int i = 0; i < rates.Length; ++i)
                {
                    long total = Interlocked.Read(ref Current.Counts[i]);
                    rates[i] = idle ? 0 : (total - sampleCounts[i]) / seconds;
                    sampleCounts[i] = total;
                }
                sampleTime = now;
            }
            bool failed = false;
            for (int i = 1; i < Ports.Length; ++i)
                failed |= Interlocked.Read(ref Current.Errors[i]) > 0;
            string state = failed ? "Fault" : idle ? "Waiting" : "Receiving";
            long received = Interlocked.Read(ref Current.Counts[0]);
            if (InBackground && ready)
            {
                UpdateTray(state, received);
                return;
            }
            ShowCounts();
            string message = failed ? "Output errors. Check the Errors column." :
                stamp == 0 ? waitingMessage : idle ? "No packets for 3 seconds" : receivingMessage;
            if (status.Text != message || State != state) Report(state, message);
            else UpdateTray(state, received);
        }

        private void ShowCounts()
        {
            for (int i = 0; i < Ports.Length; ++i)
            {
                counts[i].Text = Interlocked.Read(ref Current.Counts[i]).ToString("N0");
                errors[i].Text = Interlocked.Read(ref Current.Errors[i]).ToString();
                Hz[i].Text = i == 0 || Routes[i].Checked ? rates[i].ToString("F1") : "—";
            }
            inputMs.Text = rates[0] > 0 ? (1000 / rates[0]).ToString("F1") : "—";
            rate.Text = Hz[0].Text + " Hz";
        }

        private void ReleaseResources()
        {
            if (released) return;
            released = true;
            activeCheck?.Cancel();
            timer?.Stop();
            discovery?.Stop();
            DetachSimulator();
            Current?.Dispose();
            Current = null;
            if (Tray != null) Tray.Visible = false;
            foreach (var icon in icons.Values) icon.Dispose();
        }
    }
}



