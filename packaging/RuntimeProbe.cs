// Compile separately so Setup can check the same x64 loader as the app before copying any app files.
using System;
using System.Runtime.InteropServices;
internal static class RuntimeProbe {
    [DllImport("WebView2Loader.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int GetAvailableCoreWebView2BrowserVersionString(string folder, out IntPtr version);
    private static int Main() {
        try {
            IntPtr version;
            int status = GetAvailableCoreWebView2BrowserVersionString(null, out version);
            if (status < 0 || version == IntPtr.Zero) return 22;
            try { return String.IsNullOrWhiteSpace(Marshal.PtrToStringUni(version)) ? 22 : 0; }
            finally { Marshal.FreeCoTaskMem(version); }
        } catch(Exception) { return 23; }
    }
}
