using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using vatsys;

namespace vatSys.DragAndZoom
{
    /// <summary>
    /// The only place that touches vatSys internals. vatsys.ASDControlDX is an
    /// internal class, so its members are resolved by reflection once, here.
    /// Every other part of the plugin goes through these methods.
    ///
    /// vatSys behaviour this relies on (ASDControlDX):
    /// - A middle press on an empty part of the ASD stores startPanCentre,
    ///   startPanXY and startCentreXYOffset and sets QuickPan. While QuickPan
    ///   is set, every MouseMove re-centres the map (ASD_MouseMove).
    /// - Its MouseUp (middle) and MouseLeave handlers clear QuickPan and jump
    ///   back to startPanCentre. That jump is what this plugin avoids.
    /// - The visible range is the private double "range"; GetRange() only
    ///   returns it rounded to an int.
    /// - SetZoom(range, setExact, redraw, update) clamps the range to the
    ///   ASD type's limits (10..9999 NM, Ground 0.1..30 NM).
    /// </summary>
    internal static class AsdBridge
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Type asdType;
        private static readonly FieldInfo quickPan;
        private static readonly FieldInfo startPanCentre;
        private static readonly FieldInfo startPanXY;
        private static readonly FieldInfo startCentreXYOffset;
        private static readonly FieldInfo renderSize;
        private static readonly FieldInfo zooming;
        private static readonly FieldInfo range;
        private static readonly MethodInfo getRenderParams;
        private static readonly PropertyInfo screenCentre;
        private static readonly MethodInfo beginInteractiveFunction;
        private static readonly MethodInfo endInteractiveFunction;
        private static readonly MethodInfo setZoom;
        private static readonly FieldInfo interactiveFunctionActive;

        /// <summary>Names of vatSys members that could not be found.</summary>
        public static readonly IList<string> Missing = new List<string>();

        public static readonly bool CanPan;
        public static readonly bool CanZoom;
        public static readonly bool CanSuppressZoomBox;

        static AsdBridge()
        {
            asdType = typeof(MMI).Assembly.GetType("vatsys.ASDControlDX");
            if (asdType == null)
            {
                Missing.Add("vatsys.ASDControlDX");
                return;
            }

            quickPan = Field("QuickPan");
            startPanCentre = Field("startPanCentre");
            startPanXY = Field("startPanXY");
            startCentreXYOffset = Field("startCentreXYOffset");
            renderSize = Field("renderSize");
            zooming = Field("zooming");
            range = Field("range");
            getRenderParams = Method("GetRenderParams", typeof(bool));
            beginInteractiveFunction = Method("BeginInteractiveFunction");
            endInteractiveFunction = Method("EndInteractiveFunction");
            setZoom = Method("SetZoom", typeof(double), typeof(bool), typeof(bool), typeof(bool));

            if (getRenderParams != null)
            {
                screenCentre = getRenderParams.ReturnType.GetProperty("ScreenCentre", Instance);
                if (screenCentre == null)
                    Missing.Add("RenderParams.ScreenCentre");
            }

            interactiveFunctionActive = typeof(MMI).GetField("ASD_INTERACTIVE_FUNCTION_ACTIVE", Static);
            if (interactiveFunctionActive == null)
                Missing.Add("MMI.ASD_INTERACTIVE_FUNCTION_ACTIVE");

            CanPan = quickPan != null && startPanCentre != null && startPanXY != null
                && startCentreXYOffset != null && renderSize != null && getRenderParams != null
                && screenCentre != null && beginInteractiveFunction != null && endInteractiveFunction != null;
            CanZoom = range != null && setZoom != null;
            CanSuppressZoomBox = zooming != null && endInteractiveFunction != null;
        }

        private static FieldInfo Field(string name)
        {
            FieldInfo field = asdType.GetField(name, Instance);
            if (field == null)
                Missing.Add("ASDControlDX." + name);
            return field;
        }

        private static MethodInfo Method(string name, params Type[] parameters)
        {
            MethodInfo method = asdType.GetMethod(name, Instance, null, parameters, null);
            if (method == null)
                Missing.Add("ASDControlDX." + name);
            return method;
        }

        /// <summary>The ASD whose own window is <paramref name="handle"/>, or null.</summary>
        public static Control FromHandle(IntPtr handle)
        {
            if (handle == IntPtr.Zero || asdType == null)
                return null;
            Control control = Control.FromHandle(handle);
            return control != null && !control.IsDisposed && control.GetType() == asdType ? control : null;
        }

        /// <summary>
        /// True while vatSys has a two-click ASD function in progress (label
        /// move, zoom box, BRL, reroute, ...). Its next press must reach vatSys.
        /// </summary>
        public static bool IsInteractiveFunctionActive()
        {
            return interactiveFunctionActive != null && (bool)interactiveFunctionActive.GetValue(null);
        }

        // ---- Pan ------------------------------------------------------------

        /// <summary>
        /// Puts the ASD into vatSys's own temporary-pan state anchored at
        /// <paramref name="anchor"/>, exactly as the tail of ASD_MouseDown does
        /// for the middle button, but without running any click function.
        /// From then on vatSys moves the map on every MouseMove.
        /// </summary>
        public static void BeginPan(Control asd, Point anchor)
        {
            object renderParams = getRenderParams.Invoke(asd, new object[] { false });
            object size = renderSize.GetValue(asd);
            float width = Convert.ToSingle(ReadMember(size, "Width"));
            float height = Convert.ToSingle(ReadMember(size, "Height"));

            startPanCentre.SetValue(asd, screenCentre.GetValue(renderParams, null));
            startPanXY.SetValue(asd, Activator.CreateInstance(startPanXY.FieldType, (float)anchor.X, (float)anchor.Y));
            startCentreXYOffset.SetValue(asd, Activator.CreateInstance(
                startCentreXYOffset.FieldType, width / 2f - anchor.X, height / 2f - anchor.Y));
            quickPan.SetValue(asd, true);
            beginInteractiveFunction.Invoke(asd, null);
        }

        /// <summary>Leaves the temporary-pan state; the map stays where it is.</summary>
        public static void EndPan(Control asd)
        {
            quickPan.SetValue(asd, false);
            endInteractiveFunction.Invoke(asd, null);
        }

        /// <summary>Turns QuickPan on or off without touching anything else.</summary>
        public static void SetQuickPan(Control asd, bool value)
        {
            quickPan.SetValue(asd, value);
        }

        // ---- Zoom -----------------------------------------------------------

        /// <summary>The exact visible range in NM, or a value &lt;= 0 if unknown.</summary>
        public static double GetRange(Control asd)
        {
            return (double)range.GetValue(asd);
        }

        /// <summary>Asks vatSys for a new range; vatSys clamps it to the ASD's limits.</summary>
        public static void SetRange(Control asd, double value)
        {
            // update: true skips SetZoom's "same rounded range" early return,
            // so small steps near 10 NM are not dropped.
            setZoom.Invoke(asd, new object[] { value, true, true, true });
        }

        // ---- Native zoom box ------------------------------------------------

        public static bool IsZoomBoxActive(Control asd)
        {
            return zooming != null && (bool)zooming.GetValue(asd);
        }

        public static void CancelZoomBox(Control asd)
        {
            zooming.SetValue(asd, false);
            endInteractiveFunction.Invoke(asd, null);
        }

        private static object ReadMember(object target, string name)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
            if (field != null)
                return field.GetValue(target);
            return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public).GetValue(target, null);
        }
    }
}
