using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace VoiceInput;

// Keep the rule specific to this runtime so removal cannot affect another checkout.
internal sealed class LanFirewall(string root)
{
    private readonly string id = "VoiceInput.LAN." + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToUpperInvariant())))[..16];
    private string Name => $"Voice Input Speech Backend ({id})";

    internal enum State { Absent, Enabled, Modified }

    internal State Read()
    {
        if (!OperatingSystem.IsWindows()) return State.Absent;
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;
        dynamic rule;
        try { rule = policy.Rules.Item(Name); }
        catch (Exception error) when (error.HResult == unchecked((int)0x80070002)) { return State.Absent; }
        if (rule.Description != id) throw new InvalidOperationException("Firewall rule name is already in use.");
        return !rule.EdgeTraversal && IsScoped(rule.Enabled, rule.Direction, rule.Action, rule.Protocol,
            rule.LocalPorts, rule.Profiles, rule.RemoteAddresses) ? State.Enabled : State.Modified;
    }

    internal static bool IsScoped(bool enabled, int direction, int action, int protocol,
        string? ports, int profiles, string? addresses) =>
        enabled && direction == 1 && action == 1 && protocol == 6 && ports == "8765" && profiles == 2 &&
        string.Equals(addresses, "LocalSubnet", StringComparison.OrdinalIgnoreCase);

    internal bool EnsureAccess()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;
            foreach (int profile in new[] { 1, 2, 4 })
                if (!policy.FirewallEnabled[profile] || policy.DefaultInboundAction[profile] != 0)
                    return false;
            Set(true);
            return true;
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Firewall unavailable; using loopback: {0}", error.Message);
            return false;
        }
    }

    // Only fixed strings and the hex identifier enter the elevated process.
    internal string Script(bool enable)
    {
        string action = enable
            ? $$"""
              if ($rule) { Remove-NetFirewallRule -Name '{{id}}' }
              New-NetFirewallRule -Name '{{id}}' -DisplayName '{{Name}}' -Description '{{id}}' -Enabled True -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8765 -Profile Private -RemoteAddress LocalSubnet -EdgeTraversalPolicy Block | Out-Null
              """
            : $$"""
              if (!$rule) { throw 'Missing firewall rule' }
              Remove-NetFirewallRule -Name '{{id}}'
              """;
        return $$"""
            $ErrorActionPreference = 'Stop'
            Import-Module "$PSHOME\Modules\NetSecurity\NetSecurity.psd1"
            $rule = Get-NetFirewallRule -Name '{{id}}' -ErrorAction SilentlyContinue
            if ($rule -and ($rule.Description -ne '{{id}}' -or $rule.DisplayName -ne '{{Name}}')) { throw 'Unexpected firewall rule' }
            {{action}}
            """;
    }

    internal void Set(bool enable)
    {
        var expected = enable ? State.Enabled : State.Absent;
        if (Read() == expected) return;
        string system = Environment.SystemDirectory;
        var info = new ProcessStartInfo(Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = system,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", Script(enable) }
        };
        try
        {
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start Windows PowerShell.");
            process.WaitForExit();
            if (process.ExitCode != 0 || Read() != expected)
                throw new InvalidOperationException("Could not verify the firewall change. Check Windows Firewall.");
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Firewall permission canceled.", error);
        }
    }
}
