using System.Runtime.InteropServices;
using System.Windows;

namespace YutaDynamicIsland.Interop;

/// <summary>
/// Win32 P/Invoke definitions and helpers for layered, topmost, click-through overlay windows
/// with custom rounded-capsule hit-testing.
/// </summary>
public static partial class Win32Native
{
    public const int GWL_EXSTYLE = -20;

    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_TOPMOST = 0x00000008;
    public const uint WS_EX_LAYERED = 0x00080000;
    public const uint WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_NCHITTEST = 0x0084;
    public static readonly IntPtr HTTRANSPARENT = new(-1);
    public static readonly IntPtr HTCLIENT = new(1);

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static partial IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static partial int GetWindowLong32(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static partial IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static partial int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    public static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex)
            : new IntPtr(GetWindowLong32(hWnd, nIndex));
    }

    public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    /// <summary>
    /// Applies WS_EX_LAYERED, WS_EX_TOPMOST, WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE,
    /// and optional WS_EX_TRANSPARENT (global click-through) to the window handle.
    /// </summary>
    public static void ApplyOverlayWindowStyles(IntPtr hwnd, bool clickThrough)
    {
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;

        if (clickThrough)
            exStyle |= WS_EX_TRANSPARENT;
        else
            exStyle &= ~WS_EX_TRANSPARENT;

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
        EnsureTopMost(hwnd);
    }

    /// <summary>
    /// Toggles WS_EX_TRANSPARENT dynamically at runtime.
    /// </summary>
    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if (clickThrough)
            exStyle |= WS_EX_TRANSPARENT;
        else
            exStyle &= ~WS_EX_TRANSPARENT;

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
        SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    /// <summary>
    /// Forces the window to remain in the HWND_TOPMOST z-order band without activating it.
    /// </summary>
    public static void EnsureTopMost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>
    /// Extracts screen coordinates from WM_NCHITTEST lParam.
    /// </summary>
    public static POINT GetPointFromLParam(IntPtr lParam)
    {
        long raw = lParam.ToInt64();
        int x = unchecked((short)(raw & 0xFFFF));
        int y = unchecked((short)((raw >> 16) & 0xFFFF));
        return new POINT { X = x, Y = y };
    }

    /// <summary>
    /// Performs an exact rounded-rectangle hit-test for the Dynamic Island capsule.
    /// Points outside the rounded capsule return false (click-through).
    /// </summary>
    public static bool IsPointInsideCapsule(Rect capsuleRect, double cornerRadius, System.Windows.Point clientDipPoint)
    {
        if (capsuleRect.IsEmpty || !capsuleRect.Contains(clientDipPoint))
            return false;

        double r = Math.Min(cornerRadius, Math.Min(capsuleRect.Width, capsuleRect.Height) / 2.0);
        if (r <= 0)
            return true;

        double left = capsuleRect.Left + r;
        double right = capsuleRect.Right - r;
        double top = capsuleRect.Top + r;
        double bottom = capsuleRect.Bottom - r;

        // Check if point is in the central cross (non-corner region)
        if ((clientDipPoint.X >= left && clientDipPoint.X <= right) ||
            (clientDipPoint.Y >= top && clientDipPoint.Y <= bottom))
        {
            return true;
        }

        // Check distance to nearest corner arc center
        double cx = clientDipPoint.X < left ? left : right;
        double cy = clientDipPoint.Y < top ? top : bottom;
        double dx = clientDipPoint.X - cx;
        double dy = clientDipPoint.Y - cy;
        return (dx * dx + dy * dy) <= (r * r);
    }
}
