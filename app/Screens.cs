// The usable part of the screen a window is on, in WPF units.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PCMonitor
{
    public static class Screens
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int size; public RECT monitor, work; public uint flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);

        public static Rect WorkArea(Window w)
        {
            try
            {
                var source = PresentationSource.FromVisual(w);
                var mi = new MONITORINFO { size = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (source != null && GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(w).Handle, 2), ref mi))
                {
                    var m = source.CompositionTarget.TransformFromDevice;
                    return new Rect(m.Transform(new Point(mi.work.L, mi.work.T)), m.Transform(new Point(mi.work.R, mi.work.B)));
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }
    }
}
