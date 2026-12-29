using AwesomeAssertions;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup.Tests.Rules;

/// <summary>ServerAddressRules: an address typed any way is kept as https://, the PC's name and the port.</summary>
public class ServerAddressRulesTests
{
    [Test]
    [Arguments("office-pc", "https://office-pc:5294")]
    [Arguments("  Office-PC  ", "https://office-pc:5294")]
    [Arguments("office-pc:5300", "https://office-pc:5300")]
    [Arguments("HTTPS://OFFICE-PC/", "https://office-pc:5294")]
    [Arguments("https://office-pc:5294", "https://office-pc:5294")]
    [Arguments("192.168.1.20", "https://192.168.1.20:5294")]
    public void An_address_is_kept_with_https_and_the_servers_port(string typed, string kept)
    {
        ServerAddressRules.TryNormalize(typed, out var address, out var problem).Should().BeTrue(problem);

        address.Should().Be(kept);
    }

    [Test]
    [Arguments("", "Type ScheduleApp Server's address*")]
    [Arguments("http://office-pc:5294", "*https://, never http://*")]
    [Arguments("https://office-pc:5294/status", "*isn't an address*")]
    [Arguments("office pc", "*isn't an address*")]
    public void What_isnt_an_address_is_refused_saying_why(string typed, string why)
    {
        ServerAddressRules.TryNormalize(typed, out var address, out var problem).Should().BeFalse();

        address.Should().BeNull();
        problem.Should().Match(why);
    }

    [Test]
    public void A_servers_address_is_its_pcs_name_in_lower_case()
    {
        ServerAddressRules.ForPc("OFFICE-PC").Should().Be("https://office-pc:5294");
        ServerAddressRules.ForPc("office-pc", 5300).Should().Be("https://office-pc:5300");
    }

    [Test]
    public void Two_ways_of_typing_one_server_are_the_same()
    {
        ServerAddressRules.Same("office-pc", "https://OFFICE-PC:5294/").Should().BeTrue();
        ServerAddressRules.Same("office-pc", "store-pc").Should().BeFalse();
        ServerAddressRules.Same("office-pc", null).Should().BeFalse();
    }

    [Test]
    public void A_fingerprint_is_the_same_however_it_was_typed()
    {
        FingerprintRules.Same("AB:CD:01", "ab cd 01").Should().BeTrue();
        FingerprintRules.Same("AB:CD:01", "AB:CD:02").Should().BeFalse();
        FingerprintRules.Same("", "").Should().BeFalse();
    }
}
