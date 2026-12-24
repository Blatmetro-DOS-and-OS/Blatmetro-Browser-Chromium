using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace BlatmetroBrowser;

public partial class MainWindow
{
    private void ConfigureStartupWindow(Rect workArea)
    {
        // WPF reports the work area in device-independent units, excluding the taskbar.
        const double preferredWidth = 1280, preferredHeight = 820, gap = 16;
        MinWidth = Math.Min(MinWidth, workArea.Width);
        MinHeight = Math.Min(MinHeight, workArea.Height);
        Width = Math.Max(MinWidth, Math.Min(preferredWidth, workArea.Width - gap * 2));
        Height = Math.Max(MinHeight, Math.Min(preferredHeight, workArea.Height - gap * 2));
        if (workArea.Width >= preferredWidth && workArea.Height >= preferredHeight) return;

        // Supply explicit restore bounds when starting maximized.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Top + (workArea.Height - Height) / 2;
        WindowState = WindowState.Maximized;
    }

    private void UpdateWindowInsets()
    {
        var root = (FrameworkElement)Content;
        if (_isFullscreen || WindowState != WindowState.Maximized)
        {
            root.Margin = new Thickness(0);
            return;
        }

        // A maximized Win32 window can extend beyond the monitor's work area by
        // the invisible resize border. Keep the entire custom caption inside it.
        var handle = new WindowInteropHelper(this).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var bounds) ||
            !GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
        {
            root.Margin = SystemParameters.WindowResizeBorderThickness;
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var work = info.WorkArea;
        root.Margin = new Thickness(
            Math.Max(0, work.Left - bounds.Left) / dpi.DpiScaleX,
            Math.Max(0, work.Top - bounds.Top) / dpi.DpiScaleY,
            Math.Max(0, bounds.Right - work.Right) / dpi.DpiScaleX,
            Math.Max(0, bounds.Bottom - work.Bottom) / dpi.DpiScaleY);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Screen, WorkArea;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
}
