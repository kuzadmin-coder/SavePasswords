using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PasswordManager.App.Services;

/// <summary>
/// Opens a URL in a chosen (or default) browser, or launches an RDP session to a
/// machine. Browser discovery is Windows-specific (registry); URL/RDP launching has
/// best-effort fallbacks for Linux and macOS.
/// </summary>
public static class ConnectionLauncher
{
    /// <summary>Pseudo-entry meaning "use the system default browser".</summary>
    public static BrowserInfo DefaultBrowser { get; } =
        new() { Name = "Браузер по умолчанию", ExecutablePath = "" };

    /// <summary>Returns the default option plus every browser found on the system.</summary>
    public static IReadOnlyList<BrowserInfo> GetInstalledBrowsers()
    {
        var list = new List<BrowserInfo> { DefaultBrowser };
        if (OperatingSystem.IsWindows())
            list.AddRange(ReadWindowsBrowsers());
        return list;
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<BrowserInfo> ReadWindowsBrowsers()
    {
        var found = new List<BrowserInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using var key = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
            if (key is null) continue;

            foreach (var name in key.GetSubKeyNames())
            {
                using var sub = key.OpenSubKey(name);
                if (sub is null) continue;

                var display = sub.GetValue(null) as string ?? name;
                using var cmd = sub.OpenSubKey(@"shell\open\command");
                var exe = CleanCommand(cmd?.GetValue(null) as string);

                if (exe is null || !File.Exists(exe) || !seen.Add(exe))
                    continue;

                found.Add(new BrowserInfo { Name = display, ExecutablePath = exe });
            }
        }

        return found;
    }

    /// <summary>Extracts the executable path from a registry "shell\open\command" value.</summary>
    private static string? CleanCommand(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();

        if (raw.StartsWith('"'))
        {
            var end = raw.IndexOf('"', 1);
            if (end > 1) return raw.Substring(1, end - 1);
        }

        var space = raw.IndexOf(' ');
        return space > 0 ? raw[..space] : raw;
    }

    /// <summary>Opens <paramref name="url"/> in the given browser, or the system default.</summary>
    public static void OpenUrl(string url, BrowserInfo? browser)
    {
        url = NormalizeUrl(url);

        if (browser is null || string.IsNullOrEmpty(browser.ExecutablePath))
        {
            if (OperatingSystem.IsLinux())
                Process.Start("xdg-open", url);
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", url);
            else
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return;
        }

        Process.Start(new ProcessStartInfo(browser.ExecutablePath, Quote(url))
        {
            UseShellExecute = false
        });
    }

    private static string NormalizeUrl(string url)
    {
        url = url.Trim();
        if (!url.Contains("://", StringComparison.Ordinal))
            url = "https://" + url;
        return url;
    }

    /// <summary>
    /// Launches an RDP session to <paramref name="host"/>. On Windows uses mstsc.exe;
    /// if a username is supplied, credentials are pre-stored with cmdkey so the session
    /// authenticates automatically.
    /// </summary>
    public static void LaunchRdp(string host, int port, string username, string password)
    {
        host = host.Trim();
        if (port <= 0) port = 3389;
        var target = port == 3389 ? host : $"{host}:{port}";

        if (OperatingSystem.IsWindows())
        {
            LaunchRdpWindows(host, target, username, password);
        }
        else if (OperatingSystem.IsLinux())
        {
            // Requires an installed RDP client (e.g. xfreerdp).
            var args = $"/v:{target}";
            if (!string.IsNullOrEmpty(username)) args += $" /u:{username}";
            if (!string.IsNullOrEmpty(password)) args += $" /p:{password}";
            Process.Start("xfreerdp", args);
        }
        else if (OperatingSystem.IsMacOS())
        {
            // Opens the Microsoft Remote Desktop app via an rdp:// URL.
            Process.Start("open", $"rdp://full%20address=s:{target}");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void LaunchRdpWindows(string host, string target, string username, string password)
    {
        var credentialTarget = $"TERMSRV/{host}";
        var createdByUs = false;

        // Only store credentials if a login is provided AND no credential for this host
        // already exists. This guarantees we never overwrite or later delete a credential
        // the user created themselves — we only manage the one we add.
        if (!string.IsNullOrEmpty(username) && !CredentialExists(credentialTarget))
        {
            RunHidden("cmdkey",
                $"/generic:{credentialTarget} /user:{Quote(username)} /pass:{Quote(password)}");
            createdByUs = CredentialExists(credentialTarget);
        }

        var mstsc = Process.Start(new ProcessStartInfo("mstsc.exe", $"/v:{Quote(target)}")
        {
            UseShellExecute = true
        });

        if (createdByUs)
            ScheduleCredentialCleanup(credentialTarget, mstsc);
    }

    /// <summary>
    /// Removes the credential we created once the RDP session window closes (or, as a
    /// fallback, after a delay). Deletes only the exact target we added — never the
    /// user's own stored credentials.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void ScheduleCredentialCleanup(string credentialTarget, Process? mstsc)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                if (mstsc is { HasExited: false })
                    await mstsc.WaitForExitAsync();
                else
                    await Task.Delay(TimeSpan.FromSeconds(20));
            }
            catch
            {
                await Task.Delay(TimeSpan.FromSeconds(20));
            }
            finally
            {
                CredDelete(credentialTarget, CRED_TYPE_GENERIC, 0);
            }
        });
    }

    [SupportedOSPlatform("windows")]
    private static bool CredentialExists(string target)
    {
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out var handle))
            return false;
        if (handle != IntPtr.Zero)
            CredFree(handle);
        return true;
    }

    // --- Windows Credential Manager P/Invoke (locale-independent, precise). ---

    private const int CRED_TYPE_GENERIC = 1;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredReadW")]
    [SupportedOSPlatform("windows")]
    private static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredDeleteW")]
    [SupportedOSPlatform("windows")]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredFree")]
    [SupportedOSPlatform("windows")]
    private static extern void CredFree(IntPtr buffer);

    [SupportedOSPlatform("windows")]
    private static void RunHidden(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        using var p = Process.Start(psi);
        p?.WaitForExit(3000);
    }

    private static string Quote(string s) =>
        string.IsNullOrEmpty(s) ? "\"\"" : (s.Contains(' ') ? $"\"{s}\"" : s);
}
