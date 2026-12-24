using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace SmartZapretHost
{
    static class Win11Glass
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void AttachChrome(Window window)
        {
            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(12);
            chrome.GlassFrameThickness = new Thickness(0, 0, 0, 1);
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(window, chrome);
        }

        public static void ApplyDwm(Window window, Color borderColor)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                int captionRgb = 0x000B0807; // BGR for #07080B
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionRgb, sizeof(int));

                UpdateBorderColor(window, borderColor);
            }
            catch { }
        }

        public static void UpdateBorderColor(Window window, Color borderColor)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                // DWM COLORREF uses 0x00BBGGRR
                int colorRef = (borderColor.B << 16) | (borderColor.G << 8) | borderColor.R;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
            catch { }
        }
    }
}
