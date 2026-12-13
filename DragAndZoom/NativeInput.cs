using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace vatSys.DragAndZoom
{
    /// <summary>Win32 mouse/keyboard message decoding.</summary>
    internal static class NativeInput
    {
        public const int WmKeyDown = 0x0100;
        public const int WmSysKeyDown = 0x0104;
        public const int WmMouseMove = 0x0200;
        public const int WmMouseWheel = 0x020A;
        public const int WmMouseLeave = 0x02A3;

        private const int WmLButtonDown = 0x0201, WmLButtonUp = 0x0202, WmLButtonDblClk = 0x0203;
        private const int WmRButtonDown = 0x0204, WmRButtonUp = 0x0205, WmRButtonDblClk = 0x0206;
        private const int WmMButtonDown = 0x0207, WmMButtonUp = 0x0208, WmMButtonDblClk = 0x0209;
        private const int WmXButtonDown = 0x020B, WmXButtonUp = 0x020C, WmXButtonDblClk = 0x020D;

        private const int MkLButton = 0x0001;
        private const int MkRButton = 0x0002;
        private const int MkMButton = 0x0010;
        private const int MkXButton1 = 0x0020;
        private const int MkXButton2 = 0x0040;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Decodes a mouse button message. A double-click message counts as a
        /// press: a quick second press arrives as one instead of a button-down.
        /// </summary>
        public static bool TryGetButton(Message message, out PanMouseButton button, out bool isPress)
        {
            switch (message.Msg)
            {
                case WmLButtonDown: case WmLButtonDblClk: button = PanMouseButton.Left; isPress = true; return true;
                case WmLButtonUp: button = PanMouseButton.Left; isPress = false; return true;
                case WmRButtonDown: case WmRButtonDblClk: button = PanMouseButton.Right; isPress = true; return true;
                case WmRButtonUp: button = PanMouseButton.Right; isPress = false; return true;
                case WmMButtonDown: case WmMButtonDblClk: button = PanMouseButton.Middle; isPress = true; return true;
                case WmMButtonUp: button = PanMouseButton.Middle; isPress = false; return true;
                case WmXButtonDown: case WmXButtonDblClk: case WmXButtonUp:
                    int which = (int)((message.WParam.ToInt64() >> 16) & 0xffff);
                    button = which == 2 ? PanMouseButton.XButton2 : PanMouseButton.XButton1;
                    isPress = message.Msg != WmXButtonUp;
                    return true;
                default:
                    button = PanMouseButton.Middle;
                    isPress = false;
                    return false;
            }
        }

        /// <summary>Whether a mouse message reports <paramref name="button"/> as held.</summary>
        public static bool IsHeld(Message message, PanMouseButton button)
        {
            int keys = (int)(message.WParam.ToInt64() & 0xffff);
            return (keys & KeyFlag(button)) != 0;
        }

        private static int KeyFlag(PanMouseButton button)
        {
            switch (button)
            {
                case PanMouseButton.Left: return MkLButton;
                case PanMouseButton.Right: return MkRButton;
                case PanMouseButton.XButton1: return MkXButton1;
                case PanMouseButton.XButton2: return MkXButton2;
                default: return MkMButton;
            }
        }

        /// <summary>Client coordinates of a mouse button or move message.</summary>
        public static Point Location(Message message)
        {
            long value = message.LParam.ToInt64();
            return new Point((short)(value & 0xffff), (short)((value >> 16) & 0xffff));
        }

        public static int WheelDelta(Message message)
        {
            return (short)((message.WParam.ToInt64() >> 16) & 0xffff);
        }

        /// <summary>Runs <paramref name="message"/> through its window procedure now.</summary>
        public static void Deliver(Message message)
        {
            SendMessage(message.HWnd, message.Msg, message.WParam, message.LParam);
        }

        /// <summary>Delivers a mouse move at <paramref name="point"/> with <paramref name="button"/> held.</summary>
        public static void DeliverMove(IntPtr hwnd, Point point, PanMouseButton button)
        {
            IntPtr lParam = (IntPtr)(((point.Y & 0xffff) << 16) | (point.X & 0xffff));
            SendMessage(hwnd, WmMouseMove, (IntPtr)KeyFlag(button), lParam);
        }

        public static bool IsBeyondDragThreshold(Point from, Point to)
        {
            Size drag = SystemInformation.DragSize;
            return Math.Abs(to.X - from.X) > drag.Width / 2
                || Math.Abs(to.Y - from.Y) > drag.Height / 2;
        }
    }
}
