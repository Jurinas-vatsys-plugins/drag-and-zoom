using System;
using System.Drawing;
using System.Windows.Forms;

namespace vatSys.DragAndZoom
{
    /// <summary>
    /// One pan gesture at a time, the same for every pan button:
    ///
    ///   Idle --press--> Pending --moved past drag threshold--> Panning --release--> Idle
    ///                      \--release without moving: press + release go to vatSys as a click
    ///
    /// With "Keep Normal Click" off, a press goes straight to Panning.
    ///
    /// The plugin owns the press and release of a pan: vatSys never sees them,
    /// so its middle-button "jump back on release" never runs. The map is moved
    /// by vatSys itself (QuickPan + its own MouseMove handler); the plugin only
    /// starts and stops that state.
    /// </summary>
    internal sealed class PanController
    {
        private enum State { Idle, Pending, Panning }

        private readonly Action<string> log;
        private readonly Action<Control, Message> deliverPress;

        private State state;
        private Control asd;
        private Message press;
        private PanMouseButton button;

        /// <param name="deliverPress">Gives a held-back press to vatSys.</param>
        public PanController(Action<string> log, Action<Control, Message> deliverPress)
        {
            this.log = log;
            this.deliverPress = deliverPress;
        }

        public bool IsPanning
        {
            get { return state == State.Panning; }
        }

        /// <summary>A press of the pan button on an ASD. Returns true if consumed.</summary>
        public bool OnPress(Control target, Message message, PanMouseButton pressed, bool keepNormalClick)
        {
            Cancel();
            if (!AsdBridge.CanPan)
                return false;
            if (AsdBridge.IsInteractiveFunctionActive())
            {
                log("Press passed to active vatSys function");
                return false;
            }

            asd = target;
            press = message;
            button = pressed;
            // The press is consumed, so WinForms will not capture the mouse.
            // Capture it here so the release still arrives if the cursor has
            // left the ASD by then.
            asd.Capture = true;

            if (keepNormalClick)
                state = State.Pending;
            else
                Start();
            return true;
        }

        /// <summary>A mouse move on an ASD. Returns true if consumed.</summary>
        public bool OnMove(Control target, Message message)
        {
            if (state == State.Idle || target != asd)
                return false;
            if (asd.IsDisposed)
            {
                Reset();
                return false;
            }

            Point point = NativeInput.Location(message);
            if (!NativeInput.IsHeld(message, button))
            {
                // The release was lost (focus change, another window took capture).
                log("Pan button no longer held");
                if (state == State.Panning)
                    Finish(point);
                else
                    Reset();
                return false;
            }

            if (state == State.Pending && NativeInput.IsBeyondDragThreshold(NativeInput.Location(press), point))
                Start();

            // Let the move through: while panning, vatSys's own MouseMove
            // handler moves the map to follow the cursor.
            return false;
        }

        /// <summary>A release of any button on an ASD. Returns true if consumed.</summary>
        public bool OnRelease(Control target, Message message, PanMouseButton released)
        {
            if (state == State.Idle || target != asd || released != button)
                return false;

            if (state == State.Pending)
            {
                // A click: give vatSys the press now, then let the real release through.
                Control clicked = asd;
                Message heldBack = press;
                Reset();
                deliverPress(clicked, heldBack);
                log("Click passed to vatSys");
                return false;
            }

            Finish(NativeInput.Location(message));
            return true;
        }

        /// <summary>
        /// WM_MOUSELEAVE on an ASD. vatSys's MouseLeave handler would end the
        /// pan by jumping back to the start, so run it with QuickPan off.
        /// </summary>
        public bool OnLeave(Control target, Message message)
        {
            if (state != State.Panning || target != asd)
                return false;
            AsdBridge.SetQuickPan(asd, false);
            NativeInput.Deliver(message);
            AsdBridge.SetQuickPan(asd, true);
            return true;
        }

        /// <summary>
        /// The range changed while panning: re-anchor so the next move pans
        /// from the current picture instead of the old scale.
        /// </summary>
        public void OnZoomed()
        {
            if (state != State.Panning || asd.IsDisposed)
                return;
            AsdBridge.BeginPan(asd, asd.PointToClient(Cursor.Position));
        }

        /// <summary>Ends any gesture; a pan keeps the map where it is.</summary>
        public void Cancel()
        {
            if (state == State.Panning && !asd.IsDisposed)
            {
                AsdBridge.EndPan(asd);
                log("Pan cancelled");
            }
            Reset();
        }

        private void Start()
        {
            try
            {
                AsdBridge.BeginPan(asd, NativeInput.Location(press));
                state = State.Panning;
                log("Pan start " + NativeInput.Location(press));
            }
            catch (Exception exception)
            {
                log("Pan start failed: " + exception);
                Control target = asd;
                Message heldBack = press;
                Reset();
                deliverPress(target, heldBack);
            }
        }

        private void Finish(Point point)
        {
            // Apply the release point as a last move, then leave QuickPan:
            // the map stays exactly where the cursor left it.
            NativeInput.DeliverMove(asd.Handle, point, button);
            AsdBridge.EndPan(asd);
            log("Pan end " + point);
            Reset();
        }

        private void Reset()
        {
            if (asd != null && !asd.IsDisposed && asd.Capture)
                asd.Capture = false;
            state = State.Idle;
            asd = null;
            press = default(Message);
        }
    }
}
