using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using vatsys;

namespace vatSys.DragAndZoom
{
    /// <summary>
    /// Settings window built on vatSys's own BaseForm and controls so it
    /// matches the native vatSys windows.
    ///
    /// It runs on its own UI thread: on the vatSys GUI thread the ASD keeps
    /// taking the keyboard focus (ASD_MouseMove calls Focus()), and a button
    /// that loses focus between press and release never raises Click.
    /// It only reads the published settings and hands back an edited copy.
    /// </summary>
    internal sealed class DragAndZoomSettingsWindow : BaseForm
    {
        private const int Edge = 10;
        private const int ControlColumn = 250;

        private readonly Func<DragAndZoomSettings> current;
        private readonly Action<DragAndZoomSettings> save;
        private readonly Action<string> log;
        private readonly MouseCaptureButton panButton;
        private readonly VatSysToggle keepNormalClick;
        private readonly VatSysToggle disableZoomBox;
        private readonly TextLabel disableZoomBoxLabel;
        private readonly Label zoomBoxHint;
        private readonly KeyCaptureButton shortcutButton;

        /// <param name="current">Returns the settings in force.</param>
        /// <param name="save">Stores and applies new settings; throws on failure.</param>
        public DragAndZoomSettingsWindow(Func<DragAndZoomSettings> current, Action<DragAndZoomSettings> save, Action<string> log)
        {
            this.current = current;
            this.save = save;
            this.log = log;

            Text = "Drag and Zoom";
            Name = "DragAndZoomSettingsWindow";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterScreen;
            Resizeable = false;
            HasCloseButton = true;
            HasMinimizeButton = false;
            MiddleClickClose = false;
            HideOnClose = true;
            // Another thread's window cannot be owned by the vatSys main window.
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(460, 300);

            int y = Edge;
            Controls.Add(CreateLabel("Pan", Edge, y));
            y += 28;

            Controls.Add(CreateLabel("Pan Button", Edge + 8, y + 4));
            panButton = new MouseCaptureButton();
            panButton.Location = new Point(ControlColumn, y);
            panButton.Size = new Size(200, 26);
            panButton.MouseButtonChanged += (sender, args) => UpdateAvailability();
            Controls.Add(panButton);
            y += 36;

            keepNormalClick = new VatSysToggle();
            CreateToggleRow(keepNormalClick, "Keep Normal Click", y);
            y += 24;
            Controls.Add(CreateHint("Pan only when dragging; a click goes to vatSys.", y));
            y += 26;

            disableZoomBox = new VatSysToggle();
            disableZoomBoxLabel = CreateToggleRow(disableZoomBox, "Disable Zoom Box", y);
            y += 24;
            zoomBoxHint = CreateHint("", y);
            Controls.Add(zoomBoxHint);
            y += 32;

            Controls.Add(CreateLabel("Settings Window", Edge, y));
            y += 28;

            Controls.Add(CreateLabel("Shortcut", Edge + 8, y + 4));
            shortcutButton = new KeyCaptureButton();
            shortcutButton.Location = new Point(ControlColumn, y);
            shortcutButton.Size = new Size(200, 26);
            Controls.Add(shortcutButton);
            y += 30;
            Controls.Add(CreateHint("Click, then press keys. Esc/Delete clears.", y));
            y += 34;

            GenericButton saveButton = new GenericButton();
            saveButton.Text = "Save";
            saveButton.Size = new Size(90, 28);
            saveButton.Location = new Point(ClientSize.Width - Edge - 2 * 90 - 8, y);
            saveButton.Click += Save_Click;
            Controls.Add(saveButton);

            GenericButton cancel = new GenericButton();
            cancel.Text = "Cancel";
            cancel.Size = new Size(90, 28);
            cancel.Location = new Point(ClientSize.Width - Edge - 90, y);
            cancel.Click += (sender, args) => Hide();
            Controls.Add(cancel);

            ClientSize = new Size(ClientSize.Width, y + 28 + Edge);
            LoadSettings();
        }

        /// <summary>Shows the settings in force; unsaved edits are discarded.</summary>
        public void LoadSettings()
        {
            DragAndZoomSettings settings = current();
            panButton.MouseButton = settings.PanMouseButton;
            keepNormalClick.Checked = settings.KeepNormalClick;
            disableZoomBox.Checked = settings.DisableNativeZoomBox;
            shortcutButton.Shortcut = settings.SettingsShortcut;
            UpdateAvailability();
        }

        private void UpdateAvailability()
        {
            bool rightButtonPans = panButton.MouseButton == PanMouseButton.Right;
            if (rightButtonPans)
                disableZoomBox.Checked = true;
            disableZoomBox.Enabled = !rightButtonPans;
            disableZoomBoxLabel.InteractiveText = !rightButtonPans;
            zoomBoxHint.Text = rightButtonPans
                ? "Right Button pans; zoom box stays disabled."
                : "Other right-click functions keep working.";
        }

        private void Save_Click(object sender, EventArgs e)
        {
            DragAndZoomSettings next = current().Clone();
            next.PanMouseButton = panButton.MouseButton;
            next.KeepNormalClick = keepNormalClick.Checked;
            next.DisableNativeZoomBox = disableZoomBox.Checked;
            next.SettingsShortcut = shortcutButton.Shortcut;
            try
            {
                save(next);
                Hide();
            }
            catch (Exception exception)
            {
                log("Settings save failed: " + exception);
                MessageBox.Show(this, exception.Message, "Could not save Drag and Zoom settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static TextLabel CreateLabel(string text, int x, int y)
        {
            TextLabel label = new TextLabel(false);
            label.AutoSize = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Location = new Point(x, y);
            label.Text = text;
            return label;
        }

        private static Label CreateHint(string text, int y)
        {
            Label label = new Label();
            label.AutoSize = true;
            label.Location = new Point(Edge + 8, y);
            label.Font = MMI.eurofont_winsml;
            label.ForeColor = Colours.GetColour(Colours.Identities.NonInteractiveText);
            label.BackColor = Color.Transparent;
            label.Text = text;
            return label;
        }

        // vatSys option row: an 18x18 toggle followed by a clickable label.
        private TextLabel CreateToggleRow(VatSysToggle toggle, string text, int y)
        {
            toggle.Location = new Point(Edge + 8, y);
            Controls.Add(toggle);

            TextLabel label = new TextLabel(true);
            label.AutoSize = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Location = new Point(Edge + 32, y);
            label.Text = text;
            label.Click += (sender, args) =>
            {
                if (toggle.Enabled)
                    toggle.Checked = !toggle.Checked;
            };
            Controls.Add(label);
            return label;
        }
    }

    /// <summary>
    /// Same look as vatSys's internal ToggleButton: an 18x18 square that is
    /// raised when off and sunken in the depressed colour when on.
    /// </summary>
    internal sealed class VatSysToggle : CheckBox
    {
        public VatSysToggle()
        {
            Size = new Size(18, 18);
            AutoSize = false;
            Text = "";
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Color fill = Checked
                ? Colours.GetColour(Colours.Identities.WindowButtonDepressed)
                : Colours.GetColour(Colours.Identities.WindowBackground);
            using (SolidBrush brush = new SolidBrush(fill))
                pe.Graphics.FillRectangle(brush, ClientRectangle);
            if (!Enabled)
            {
                using (HatchBrush hatch = new HatchBrush(HatchStyle.Percent50,
                    Colours.GetColour(Colours.Identities.NonInteractiveText), fill))
                    pe.Graphics.FillRectangle(hatch, ClientRectangle);
            }
            ControlPaint.DrawBorder3D(pe.Graphics, ClientRectangle,
                Checked ? Border3DStyle.Sunken : Border3DStyle.Raised);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            Invalidate();
            base.OnCheckedChanged(e);
        }
    }

    /// <summary>
    /// Click, then press a key combination; it is taken on release.
    /// Escape, Backspace, Delete or a middle click clears it.
    /// </summary>
    internal sealed class KeyCaptureButton : GenericButton
    {
        private Keys shortcut;
        private Keys keyValue;
        private Keys modifierValue;
        private bool learning;

        public Keys Shortcut
        {
            get { return shortcut; }
            set
            {
                shortcut = value;
                learning = false;
                keyValue = Keys.None;
                modifierValue = Keys.None;
                Text = Format(value);
                Invalidate();
            }
        }

        public KeyCaptureButton()
        {
            Text = Format(Keys.None);
            TabStop = true;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            keyValue = Keys.None;
            modifierValue = Keys.None;
            learning = true;
            Text = "Press Keys...";
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (learning)
                Shortcut = shortcut;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return learning || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!learning)
                return;

            e.SuppressKeyPress = true;
            e.Handled = true;

            switch (e.KeyCode)
            {
                case Keys.Escape:
                case Keys.Back:
                case Keys.Delete:
                    Shortcut = Keys.None;
                    return;
                case Keys.ControlKey:
                    modifierValue |= Keys.Control;
                    break;
                case Keys.ShiftKey:
                    modifierValue |= Keys.Shift;
                    break;
                case Keys.Menu:
                    modifierValue |= Keys.Alt;
                    break;
                default:
                    keyValue = e.KeyCode;
                    modifierValue |= e.Modifiers;
                    break;
            }

            Text = keyValue == Keys.None ? "Press Keys..." : Format(keyValue | modifierValue);
            Invalidate();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (!learning)
                return;

            e.SuppressKeyPress = true;
            e.Handled = true;
            if (keyValue != Keys.None)
                Shortcut = keyValue | modifierValue;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Middle)
                Shortcut = Keys.None;
            base.OnMouseUp(e);
        }

        public static string Format(Keys value)
        {
            if (value == Keys.None)
                return "None";

            Keys modifiers = value & Keys.Modifiers;
            string prefix = "";
            if ((modifiers & Keys.Control) != Keys.None)
                prefix += "Ctrl+";
            if ((modifiers & Keys.Shift) != Keys.None)
                prefix += "Shift+";
            if ((modifiers & Keys.Alt) != Keys.None)
                prefix += "Alt+";
            return prefix + (value & Keys.KeyCode);
        }
    }

    /// <summary>
    /// Left-click to start learning, then press the wanted button on it.
    /// Middle, right and side buttons are also taken directly.
    /// </summary>
    internal sealed class MouseCaptureButton : GenericButton
    {
        private PanMouseButton mouseButton;
        private bool learning;

        public event EventHandler MouseButtonChanged;

        public PanMouseButton MouseButton
        {
            get { return mouseButton; }
            set
            {
                mouseButton = value;
                learning = false;
                Text = Format(value);
                Invalidate();
            }
        }

        public MouseCaptureButton()
        {
            Text = Format(PanMouseButton.Middle);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            learning = true;
            Text = "Press Mouse Button...";
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (learning)
                MouseButton = mouseButton;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !learning)
            {
                // Normal press: OnClick starts learning on release.
                base.OnMouseDown(e);
                return;
            }

            // Skipping base.OnMouseDown keeps this press from raising Click,
            // which would start learning again.
            MouseButton = FromMouseButtons(e.Button);
            MouseButtonChanged?.Invoke(this, EventArgs.Empty);
        }

        private static PanMouseButton FromMouseButtons(MouseButtons button)
        {
            switch (button)
            {
                case MouseButtons.Left: return PanMouseButton.Left;
                case MouseButtons.Right: return PanMouseButton.Right;
                case MouseButtons.XButton1: return PanMouseButton.XButton1;
                case MouseButtons.XButton2: return PanMouseButton.XButton2;
                default: return PanMouseButton.Middle;
            }
        }

        private static string Format(PanMouseButton button)
        {
            switch (button)
            {
                case PanMouseButton.Left: return "Left Button";
                case PanMouseButton.Right: return "Right Button";
                case PanMouseButton.XButton1: return "XButton 1";
                case PanMouseButton.XButton2: return "XButton 2";
                default: return "Middle Button";
            }
        }
    }
}
