using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow
{
    // Keep an ordinary shell-managed app window, but let WebView draw its chrome.
    const int NativeWindowStyles = 0x00C00000 /* caption */ |
        0x00080000 /* system menu */ | 0x00040000 /* thick frame */ |
        0x00020000 /* minimize box */ | 0x00010000 /* maximize box */;
    const int WmNcCalcSize = 0x0083;
    const int WmGetMinMaxInfo = 0x0024;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= NativeWindowStyles;
            return parameters;
        }
    }

    bool HandleWindowChrome(ref Message message)
    {
        if (message.Msg == WmNcCalcSize && message.WParam != IntPtr.Zero)
        {
            // Do not reserve space for a second, native title bar.
            message.Result = IntPtr.Zero;
            return true;
        }

        return false;
    }

    void FinishWindowChrome(ref Message message)
    {

        if (message.Msg == WmGetMinMaxInfo && message.LParam != IntPtr.Zero &&
            message.HWnd != IntPtr.Zero && !fullscreen)
        {
            // No invisible native borders are subtracted, so the maximize
            // rectangle must be exactly the monitor work area.
            var screen = Screen.FromHandle(message.HWnd);
            var info = (WindowMinMaxInfo)Marshal.PtrToStructure(message.LParam, typeof(WindowMinMaxInfo));
            info.MaxPosition.X = screen.WorkingArea.Left - screen.Bounds.Left;
            info.MaxPosition.Y = screen.WorkingArea.Top - screen.Bounds.Top;
            info.MaxSize.X = screen.WorkingArea.Width;
            info.MaxSize.Y = screen.WorkingArea.Height;
            Marshal.StructureToPtr(info, message.LParam, false);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeWindowPoint
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowMinMaxInfo
    {
        public NativeWindowPoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }
}
