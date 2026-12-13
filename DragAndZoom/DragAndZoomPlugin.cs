using System;
using System.ComponentModel.Composition;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using vatsys;
using vatsys.Plugin;

namespace vatSys.DragAndZoom
{
    /// <summary>
    /// Drag and Zoom: persistent ASD panning with a configurable mouse button,
    /// plus mouse-wheel zoom.
    ///
    /// All ASD input is read from the GUI thread's message pump
    /// (IMessageFilter), before vatSys sees it. Each message is either left
    /// alone, or consumed and handled by the plugin; vatSys internals are only
    /// reached through <see cref="AsdBridge"/>.
    /// </summary>
    [Export(typeof(IPlugin))]
    public sealed class DragAndZoomPlugin : IPlugin, IMessageFilter
    {
        /// <summary>Range factor per wheel notch (120 units): zoom out x1.25, zoom in /1.25.</summary>
        private const double ZoomFactorPerNotch = 1.25;

        private static readonly object logLock = new object();

        private readonly string logPath;
        private readonly string settingsPath;
        private readonly PanController pan;
        private volatile DragAndZoomSettings settings;

        private readonly object settingsWindowLock = new object();
        private DragAndZoomSettingsWindow settingsWindow;
        private Thread settingsThread;

        private ToolStripMenuItem activeMenuItem;
        private ToolStripMenuItem inactiveMenuItem;

        public DragAndZoomPlugin()
        {
            string directory = Path.GetDirectoryName(typeof(DragAndZoomPlugin).Assembly.Location);
            logPath = Path.Combine(directory, "DragAndZoom.log");
            settingsPath = Path.Combine(directory, "DragAndZoom.settings");

            settings = LoadSettings(directory);
            pan = new PanController(Log, DeliverPress);
            Log("Plugin loaded; " + settings);
            if (AsdBridge.Missing.Count > 0)
                Log("vatSys members not found: " + string.Join(", ", AsdBridge.Missing)
                    + "; pan=" + AsdBridge.CanPan + " zoom=" + AsdBridge.CanZoom
                    + " zoomBox=" + AsdBridge.CanSuppressZoomBox);

            Application.AddMessageFilter(this);
            try
            {
                AddMenuItems();
            }
            catch (Exception exception)
            {
                Log("Menu registration failed: " + exception);
            }
        }

        public string Name
        {
            get { return "Drag and Zoom"; }
        }

        public void OnFDRUpdate(vatsys.FDP2.FDR fdr) { }

        public void OnRadarTrackUpdate(vatsys.RDP.RadarTrack radarTrack) { }

        // ---- Input ----------------------------------------------------------

        public bool PreFilterMessage(ref Message message)
        {
            try
            {
                DragAndZoomSettings current = settings;

                if (IsSettingsShortcut(message, current))
                {
                    ShowSettingsWindow();
                    return true;
                }

                if (!current.Enabled)
                    return false;

                Control asd = AsdBridge.FromHandle(message.HWnd);
                if (asd == null)
                    return false;

                PanMouseButton button;
                bool isPress;
                if (NativeInput.TryGetButton(message, out button, out isPress))
                {
                    if (!isPress)
                        return pan.OnRelease(asd, message, button);
                    if (button == current.PanMouseButton)
                        return pan.OnPress(asd, message, button, current.KeepNormalClick);
                    if (button == PanMouseButton.Right && current.SuppressZoomBox)
                    {
                        DeliverPress(asd, message);
                        return true;
                    }
                    return false;
                }

                switch (message.Msg)
                {
                    case NativeInput.WmMouseMove:
                        return pan.OnMove(asd, message);
                    case NativeInput.WmMouseLeave:
                        return pan.OnLeave(asd, message);
                    case NativeInput.WmMouseWheel:
                        return Zoom(asd, NativeInput.WheelDelta(message));
                }
            }
            catch (Exception exception)
            {
                Log(exception.ToString());
            }
            return false;
        }

        /// <summary>
        /// Gives a press to vatSys now. A right press that would open the
        /// native zoom box has the box cancelled when it is suppressed; any
        /// other right-click function (label move, track menus) is untouched.
        /// </summary>
        private void DeliverPress(Control asd, Message press)
        {
            PanMouseButton button;
            bool isPress;
            bool watchZoomBox = settings.SuppressZoomBox && AsdBridge.CanSuppressZoomBox
                && NativeInput.TryGetButton(press, out button, out isPress) && button == PanMouseButton.Right;
            bool boxWasOpen = watchZoomBox && AsdBridge.IsZoomBoxActive(asd);

            NativeInput.Deliver(press);

            if (watchZoomBox && !boxWasOpen && AsdBridge.IsZoomBoxActive(asd))
            {
                AsdBridge.CancelZoomBox(asd);
                Log("Native zoom box suppressed");
            }
        }

        /// <summary>
        /// Multiplies the exact range by a fixed factor per wheel notch.
        /// vatSys clamps the result to the ASD's own limits.
        /// </summary>
        private bool Zoom(Control asd, int delta)
        {
            if (!AsdBridge.CanZoom)
                return false;
            if (delta == 0)
                return true;

            double before = AsdBridge.GetRange(asd);
            if (before <= 0)
                return true; // the ASD has not rendered yet

            double requested = before * Math.Pow(ZoomFactorPerNotch, -delta / 120.0);
            AsdBridge.SetRange(asd, requested);
            pan.OnZoomed();
            Log("Zoom " + before.ToString("0.###") + " -> " + AsdBridge.GetRange(asd).ToString("0.###")
                + " NM (requested " + requested.ToString("0.###") + ")");
            return true;
        }

        private static bool IsSettingsShortcut(Message message, DragAndZoomSettings current)
        {
            if (current.SettingsShortcut == Keys.None
                || (message.Msg != NativeInput.WmKeyDown && message.Msg != NativeInput.WmSysKeyDown))
                return false;
            Keys pressed = (Keys)(int)message.WParam.ToInt64() & Keys.KeyCode;
            return (pressed | (Control.ModifierKeys & Keys.Modifiers)) == current.SettingsShortcut;
        }

        // ---- Settings -------------------------------------------------------

        private DragAndZoomSettings LoadSettings(string directory)
        {
            // Carry settings over from the plugin's former name.
            string legacyPath = Path.Combine(directory, "PersistentPan.settings");
            string path = File.Exists(settingsPath) || !File.Exists(legacyPath) ? settingsPath : legacyPath;
            try
            {
                return DragAndZoomSettings.Load(path);
            }
            catch (Exception exception)
            {
                Log("Settings load failed, using defaults: " + exception);
                return new DragAndZoomSettings();
            }
        }

        /// <summary>Saves <paramref name="next"/> and puts it in force. Any thread; throws if saving fails.</summary>
        private void SaveSettings(DragAndZoomSettings next)
        {
            next.Save(settingsPath);
            Log("Settings saved; " + next);
            MMI.InvokeOnGUI(() =>
            {
                // A changed button or switch-off must not leave a pan half done.
                pan.Cancel();
                settings = next;
                UpdateMenuState();
            });
        }

        private void SetEnabled(bool enabled)
        {
            DragAndZoomSettings next = settings.Clone();
            next.Enabled = enabled;
            try
            {
                SaveSettings(next);
            }
            catch (Exception exception)
            {
                Log("Settings save failed: " + exception);
                MessageBox.Show(exception.Message, "Could not save Drag and Zoom settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowSettingsWindow()
        {
            lock (settingsWindowLock)
            {
                DragAndZoomSettingsWindow window = settingsWindow;
                if (window != null && !window.IsDisposed)
                {
                    try
                    {
                        window.BeginInvoke((MethodInvoker)(() =>
                        {
                            window.LoadSettings();
                            window.Show();
                            window.WindowState = FormWindowState.Normal;
                            window.Activate();
                        }));
                    }
                    catch (InvalidOperationException) { }
                    return;
                }

                if (settingsThread != null && settingsThread.IsAlive)
                    return;

                settingsThread = new Thread(SettingsThreadMain);
                settingsThread.IsBackground = true;
                settingsThread.SetApartmentState(ApartmentState.STA);
                settingsThread.Start();
            }
        }

        private void SettingsThreadMain()
        {
            try
            {
                DragAndZoomSettingsWindow window = new DragAndZoomSettingsWindow(() => settings, SaveSettings, Log);
                lock (settingsWindowLock)
                    settingsWindow = window;
                Application.Run(window);
            }
            catch (Exception exception)
            {
                Log("Settings window failed: " + exception);
            }
            finally
            {
                lock (settingsWindowLock)
                {
                    settingsWindow = null;
                    settingsThread = null;
                }
            }
        }

        // ---- Menu -----------------------------------------------------------

        private void AddMenuItems()
        {
            activeMenuItem = new ToolStripMenuItem("Active");
            activeMenuItem.Click += (sender, args) => SetEnabled(true);
            inactiveMenuItem = new ToolStripMenuItem("Inactive");
            inactiveMenuItem.Click += (sender, args) => SetEnabled(false);

            ToolStripMenuItem pluginState = new ToolStripMenuItem("Plugin state");
            pluginState.DropDownItems.Add(activeMenuItem);
            pluginState.DropDownItems.Add(inactiveMenuItem);

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings...");
            settingsItem.Click += (sender, args) => ShowSettingsWindow();

            ToolStripMenuItem menu = new ToolStripMenuItem("Drag and Zoom");
            menu.DropDownItems.Add(pluginState);
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(settingsItem);

            MMI.AddCustomMenuItem(new CustomToolStripMenuItem(
                CustomToolStripMenuItemWindowType.Main,
                CustomToolStripMenuItemCategory.Settings,
                menu));
            UpdateMenuState();
        }

        private void UpdateMenuState()
        {
            bool enabled = settings.Enabled;
            if (activeMenuItem != null)
                activeMenuItem.Checked = enabled;
            if (inactiveMenuItem != null)
                inactiveMenuItem.Checked = !enabled;
        }

        // ---- Log ------------------------------------------------------------

        private void Log(string text)
        {
            try
            {
                lock (logLock)
                    File.AppendAllText(logPath, DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch { }
        }
    }
}
