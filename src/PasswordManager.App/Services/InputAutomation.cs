using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace PasswordManager.App.Services;

/// <summary>
/// Types credentials into the currently focused window by emulating keyboard input.
/// Used by "Log in in browser": after the page opens, the browser is the foreground
/// window and usually focuses the first field, so we send login → Tab → password → Enter
/// (or just password → Enter when there is no login).
///
/// This is a best-effort approach — it types into whatever window is focused, so the
/// browser must be in the foreground. It does not inspect the DOM.
/// </summary>
public static class InputAutomation
{
    private const int StepDelayMs = 140;

    /// <param name="delayBeforePasswordMs">
    /// Extra pause inserted after the login (and Tab) but before the password is typed.
    /// Only applied when both a login and a password are present — useful for two-step
    /// forms that reveal the password field only after the login is submitted.
    /// </param>
    public static void FillLogin(string username, string password, int delayBeforePasswordMs = 0)
    {
        var hasUser = !string.IsNullOrEmpty(username);
        var hasPass = !string.IsNullOrEmpty(password);
        if (!hasUser && !hasPass)
            return;

        // The extra wait only makes sense between a login and a following password.
        var passwordDelayMs = (hasUser && hasPass) ? Math.Max(0, delayBeforePasswordMs) : 0;

        if (OperatingSystem.IsWindows())
            FillWindows(username, password, hasUser, hasPass, passwordDelayMs);
        else if (OperatingSystem.IsLinux())
            FillLinux(username, password, hasUser, hasPass, passwordDelayMs);
        else if (OperatingSystem.IsMacOS())
            FillMac(username, password, hasUser, hasPass, passwordDelayMs);
    }

    /// <summary>
    /// Types a single line of text into the focused window and presses Enter.
    /// Used to fill an address (URL or machine name) into a browser address bar
    /// or an RDP connection dialog. Like <see cref="FillLogin"/>, it types into
    /// whatever window is in the foreground.
    /// </summary>
    public static void FillText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (OperatingSystem.IsWindows())
        {
            DisableImeOnForegroundWindow();
            TypeText(text);
            Thread.Sleep(StepDelayMs);
            PressKey(VK_RETURN);
        }
        else if (OperatingSystem.IsLinux())
        {
            RunXdotool("type", "--clearmodifiers", "--", text);
            RunXdotool("key", "Return");
        }
        else if (OperatingSystem.IsMacOS())
        {
            RunOsascript($"keystroke \"{EscapeAppleScript(text)}\"");
            RunOsascript("keystroke return");
        }
    }

    // ---------------- Windows (SendInput) ----------------

    [SupportedOSPlatform("windows")]
    private static void FillWindows(string user, string pass, bool hasUser, bool hasPass, int delayBeforePasswordMs)
    {
        // Disable any active IME (e.g. a Chinese input method) on the focused window,
        // otherwise it captures our Unicode keystrokes for composition and nothing is typed.
        DisableImeOnForegroundWindow();

        if (hasUser) TypeText(user);
        if (hasUser && hasPass) { Thread.Sleep(StepDelayMs); PressKey(VK_TAB); Thread.Sleep(StepDelayMs); }
        if (delayBeforePasswordMs > 0) Thread.Sleep(delayBeforePasswordMs);
        if (hasPass) TypeText(pass);
        Thread.Sleep(StepDelayMs);
        PressKey(VK_RETURN);
    }

    [SupportedOSPlatform("windows")]
    private static void TypeText(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (var c in text)
        {
            inputs.Add(MakeUnicode(c, keyUp: false));
            inputs.Add(MakeUnicode(c, keyUp: true));
        }
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    [SupportedOSPlatform("windows")]
    private static void PressKey(ushort vk)
    {
        var inputs = new[] { MakeVk(vk, keyUp: false), MakeVk(vk, keyUp: true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT MakeUnicode(char c, bool keyUp) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = KEYEVENTF_UNICODE | (keyUp ? KEYEVENTF_KEYUP : 0u),
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };

    private static INPUT MakeVk(ushort vk, bool keyUp) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = keyUp ? KEYEVENTF_KEYUP : 0u,
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };

    /// <summary>
    /// Turns off the IME (input method editor) for the foreground window so synthetic
    /// Unicode keystrokes are inserted literally instead of being intercepted for
    /// East-Asian (Chinese/Japanese/Korean) composition.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void DisableImeOnForegroundWindow()
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return;

            var ime = ImmGetDefaultIMEWnd(fg);
            if (ime == IntPtr.Zero) return;

            // Close IME composition…
            SendMessage(ime, WM_IME_CONTROL, (IntPtr)IMC_SETOPENSTATUS, IntPtr.Zero);
            // …and force alphanumeric conversion mode.
            SendMessage(ime, WM_IME_CONTROL, (IntPtr)IMC_SETCONVERSIONMODE, (IntPtr)IME_CMODE_ALPHANUMERIC);
        }
        catch { /* IME not present / not applicable */ }
    }

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;
    private const ushort VK_TAB = 0x09;
    private const ushort VK_RETURN = 0x0D;

    private const uint WM_IME_CONTROL = 0x0283;
    private const int IMC_SETCONVERSIONMODE = 0x0002;
    private const int IMC_SETOPENSTATUS = 0x0006;
    private const int IME_CMODE_ALPHANUMERIC = 0x0000;

    [DllImport("user32.dll")]
    [SupportedOSPlatform("windows")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("imm32.dll")]
    [SupportedOSPlatform("windows")]
    private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [SupportedOSPlatform("windows")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    // ---------------- Linux (xdotool) ----------------

    private static void FillLinux(string user, string pass, bool hasUser, bool hasPass, int delayBeforePasswordMs)
    {
        if (hasUser) RunXdotool("type", "--clearmodifiers", "--", user);
        if (hasUser && hasPass) RunXdotool("key", "Tab");
        if (delayBeforePasswordMs > 0) Thread.Sleep(delayBeforePasswordMs);
        if (hasPass) RunXdotool("type", "--clearmodifiers", "--", pass);
        RunXdotool("key", "Return");
    }

    private static void RunXdotool(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("xdotool") { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi)?.WaitForExit(3000);
        }
        catch { /* xdotool not installed */ }
    }

    // ---------------- macOS (osascript / System Events) ----------------

    private static void FillMac(string user, string pass, bool hasUser, bool hasPass, int delayBeforePasswordMs)
    {
        if (hasUser) RunOsascript($"keystroke \"{EscapeAppleScript(user)}\"");
        if (hasUser && hasPass) RunOsascript("key code 48"); // Tab
        if (delayBeforePasswordMs > 0) Thread.Sleep(delayBeforePasswordMs);
        if (hasPass) RunOsascript($"keystroke \"{EscapeAppleScript(pass)}\"");
        RunOsascript("keystroke return");
    }

    private static void RunOsascript(string action)
    {
        try
        {
            var psi = new ProcessStartInfo("osascript") { UseShellExecute = false };
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add($"tell application \"System Events\" to {action}");
            Process.Start(psi)?.WaitForExit(3000);
        }
        catch { /* ignore */ }
    }

    private static string EscapeAppleScript(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
