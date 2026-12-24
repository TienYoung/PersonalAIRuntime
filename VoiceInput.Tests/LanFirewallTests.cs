using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace VoiceInput.Tests;

[TestClass]
public sealed class LanFirewallTests
{
    [TestMethod]
    public void OnlyPrivateSubnetInboundTcpRuleEnablesSharing()
    {
        Assert.IsTrue(LanFirewall.IsScoped(true, 1, 1, 6, "8765", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(false, 1, 1, 6, "8765", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 2, 1, 6, "8765", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 1, 0, 6, "8765", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 1, 1, 17, "8765", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 1, 1, 6, "*", 2, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 1, 1, 6, "8765", 6, "LocalSubnet"));
        Assert.IsFalse(LanFirewall.IsScoped(true, 1, 1, 6, "8765", 2, "*"));
    }

    [TestMethod]
    public void ElevatedCommandsUseOnlyTheRuntimeIdentifier()
    {
        var firewall = new LanFirewall(Path.Combine(Path.GetTempPath(), "user's $folder; test"));
        string allow = firewall.Script(true);
        string remove = firewall.Script(false);
        Assert.IsFalse(allow.Contains("$folder"));
        Assert.IsFalse(remove.Contains("$folder"));
        StringAssert.Contains(allow, "-Direction Inbound -Action Allow -Protocol TCP -LocalPort 8765 -Profile Private -RemoteAddress LocalSubnet");
        StringAssert.Contains(remove, "Remove-NetFirewallRule -Name 'VoiceInput.LAN.");
        Assert.IsFalse(remove.Contains("New-NetFirewallRule"));
        Assert.AreNotEqual(remove, new LanFirewall(Path.GetTempPath()).Script(false));
    }

    [TestMethod]
    public void FreshRuntimeHasNoManagedRule()
    {
        var firewall = new LanFirewall(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        Assert.AreEqual(LanFirewall.State.Absent, firewall.Read());
    }
}
