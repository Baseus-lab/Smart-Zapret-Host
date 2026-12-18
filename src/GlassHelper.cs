using System;using System.Runtime.InteropServices;
namespace SmartZapretHost {
static class GlassHelper {
[StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
[StructLayout(LayoutKind.Sequential)] struct WData { public int A; public IntPtr D; public int S; }
[StructLayout(LayoutKind.Sequential)] struct APol { public int S, F, G, I; }
[DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
[DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
[DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WData d);
public static void ApplyWpfGlass(IntPtr hwnd) {
try {
int dark = 1; DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
int corner = 2; DwmSetWindowAttribute(hwnd, 33, ref corner, 4);
var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 }; DwmExtendFrameIntoClientArea(hwnd, ref m);
int backdrop = 3; DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4);
var pol = new APol { S = 4, F = 2, G = unchecked((int)0x65181410), I = 0 };
int sz = Marshal.SizeOf(pol); IntPtr ptr = Marshal.AllocHGlobal(sz); Marshal.StructureToPtr(pol, ptr, false);
var data = new WData { A = 19, S = sz, D = ptr }; SetWindowCompositionAttribute(hwnd, ref data); Marshal.FreeHGlobal(ptr);
} catch {}
}
}}
