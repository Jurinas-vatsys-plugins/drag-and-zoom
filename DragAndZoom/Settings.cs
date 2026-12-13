using System;
using System.IO;
using System.Windows.Forms;

namespace vatSys.DragAndZoom
{
    internal enum PanMouseButton
    {
        Middle,
        Left,
        Right,
        XButton1,
        XButton2
    }

    /// <summary>
    /// Plugin settings. A published instance is never changed: to change
    /// settings, Clone(), edit the copy and hand it to the plugin. That keeps
    /// the settings window's thread and the vatSys GUI thread apart.
    /// </summary>
    internal sealed class DragAndZoomSettings
    {
        public bool Enabled { get; set; } = true;

        public PanMouseButton PanMouseButton { get; set; } = PanMouseButton.Middle;

        /// <summary>A press released without dragging goes to vatSys as a normal click.</summary>
        public bool KeepNormalClick { get; set; } = true;

        public bool DisableNativeZoomBox { get; set; }

        public Keys SettingsShortcut { get; set; }

        /// <summary>
        /// The zoom box is a right-button function; it is off when asked for,
        /// and always when the right button pans.
        /// </summary>
        public bool SuppressZoomBox
        {
            get { return DisableNativeZoomBox || PanMouseButton == PanMouseButton.Right; }
        }

        public DragAndZoomSettings Clone()
        {
            return (DragAndZoomSettings)MemberwiseClone();
        }

        public static DragAndZoomSettings Load(string path)
        {
            DragAndZoomSettings result = new DragAndZoomSettings();
            if (!File.Exists(path))
                return result;

            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                int equals = line.IndexOf('=');
                if (line.StartsWith("#") || equals <= 0)
                    continue;
                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).Trim();

                bool flag;
                switch (key.ToLowerInvariant())
                {
                    case "enabled":
                        if (bool.TryParse(value, out flag)) result.Enabled = flag;
                        break;
                    case "panmousebutton":
                        PanMouseButton button;
                        if (Enum.TryParse(value, true, out button) && Enum.IsDefined(typeof(PanMouseButton), button))
                            result.PanMouseButton = button;
                        break;
                    case "keeporiginalclick":
                        if (bool.TryParse(value, out flag)) result.KeepNormalClick = flag;
                        break;
                    case "disablenativezoombox":
                        if (bool.TryParse(value, out flag)) result.DisableNativeZoomBox = flag;
                        break;
                    case "settingsshortcut":
                        Keys keys;
                        if (Enum.TryParse(value, true, out keys)) result.SettingsShortcut = keys;
                        break;
                }
            }
            return result;
        }

        public void Save(string path)
        {
            File.WriteAllLines(path, new[] {
                "# vatSys Drag and Zoom settings",
                "Enabled=" + Enabled,
                "PanMouseButton=" + PanMouseButton,
                "KeepOriginalClick=" + KeepNormalClick,
                "DisableNativeZoomBox=" + DisableNativeZoomBox,
                "SettingsShortcut=" + SettingsShortcut
            });
        }

        public override string ToString()
        {
            return "Enabled=" + Enabled + "; PanMouseButton=" + PanMouseButton
                + "; KeepNormalClick=" + KeepNormalClick + "; DisableNativeZoomBox=" + DisableNativeZoomBox
                + "; SettingsShortcut=" + SettingsShortcut;
        }
    }
}
