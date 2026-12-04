using System.Windows;
using System.Windows.Interop;

namespace Blanker.Native;

internal static class WindowChrome
{
    // COLORREF: 0x00BBGGRR
    private const int CaptionColor = 0x000F0C0B; // #0B0C0F
    private const int BorderColor = 0x0030241F;  // #1F2430
    private const int TextColor = 0x00FBF6F4;    // #F4F6FB

    public static void ApplyDarkTitleBar(Window window)
    {
        void Apply()
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var useDark = 1;
            _ = Win32.DwmSetWindowAttribute(
                hwnd,
                Win32.DWMWA_USE_IMMERSIVE_DARK_MODE,
                ref useDark,
                sizeof(int));
            _ = Win32.DwmSetWindowAttribute(
                hwnd,
                Win32.DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1,
                ref useDark,
                sizeof(int));

            var caption = CaptionColor;
            var border = BorderColor;
            var text = TextColor;
            _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
            _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_BORDER_COLOR, ref border, sizeof(int));
            _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_TEXT_COLOR, ref text, sizeof(int));
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            Apply();
        else
            window.SourceInitialized += (_, _) => Apply();
    }
}
