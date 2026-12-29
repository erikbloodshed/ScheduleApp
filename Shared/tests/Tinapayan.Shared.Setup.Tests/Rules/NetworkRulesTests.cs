using AwesomeAssertions;

namespace Tinapayan.Shared.Setup.Tests.Rules;

/// <summary>
/// An app on another PC than its database's (docs/adr/0005): the PC's name as it's typed, what's said where PostgreSQL there
/// doesn't let it in, and the lines of pg_hba.conf that do.
/// </summary>
public class NetworkRulesTests
{
    private const string Hba = "# Written by hand\r\nhost    all    all    127.0.0.1/32    scram-sha-256\r\n";

    [Test]
    [Arguments(" Office-PC ", "office-pc")]
    [Arguments("192.168.1.20", "192.168.1.20")]
    [Arguments("office-pc.shop.local", "office-pc.shop.local")]
    public void Another_PCs_name_or_address_is_taken_trimmed_and_in_lower_case(string typed, string taken)
    {
        OtherPcRules.Clean(typed).Should().Be(taken);
        OtherPcRules.Problem(OtherPcRules.Clean(typed), "FRONT-PC").Should().BeNull();
    }

    [Test]
    [Arguments("", "Type the PC's name")]
    [Arguments("localhost", "That's this PC")]
    [Arguments("front-pc", "That's this PC")]
    [Arguments("127.0.0.1", "That's this PC")]
    [Arguments("::1", "That's this PC")]
    [Arguments("office pc", "letters, digits and -")]
    [Arguments("office-pc;Password=x", "letters, digits and -")]
    public void This_PC_or_what_cant_be_a_PCs_name_is_asked_again(string typed, string said)
    {
        OtherPcRules.Problem(typed, "FRONT-PC").Should().Contain(said);
    }

    [Test]
    [Arguments("front-pc.shop.local")]
    [Arguments("192.168.1.10")]
    [Arguments("FE80::1c2d")]
    [Arguments("fe80::1c2d%7")]
    public void This_PC_is_known_by_its_full_name_and_its_addresses(string typed)
    {
        OtherPcRules.Problem(OtherPcRules.Clean(typed), "FRONT-PC", "FRONT-PC.shop.local", "192.168.1.10", "fe80::1c2d%12").Should().Be("That's this PC.");
        OtherPcRules.IsThisPc("192.168.1.11", "FRONT-PC", "192.168.1.10").Should().BeFalse();
    }

    [Test]
    [Arguments("FATAL:  password authentication failed for user \"tinapayancafe\"", "refused that password", true)]
    [Arguments("could not translate host name \"office-pc\" to address: Unknown host", "No PC called office-pc", false)]
    [Arguments("FATAL:  no pg_hba.conf entry for host \"192.168.1.5\", user \"tinapayancafe\", database \"tinapayan\", SSL encryption", "choose to let the shop's other PCs", false)]
    [Arguments("server does not support SSL, but SSL was required", "choose to let the shop's other PCs", false)]
    [Arguments("FATAL:  database \"tinapayan\" does not exist", "Install TinapayanCafe there first", false)]
    [Arguments("connection to server at \"office-pc\" failed: timeout expired", "Check the PC is on", false)]
    [Arguments("something new", "something new", false)]
    public void Where_the_other_PC_doesnt_let_the_app_in_its_said_what_to_do(string errors, string said, bool refused)
    {
        var result = OtherPcRules.Refusal(errors, TestApps.WithApi, "office-pc", "tinapayan");

        result.Right.Should().BeFalse();
        result.Problem.Should().Contain(said);
        result.Refused.Should().Be(refused, "only a password refused is asked again");
    }

    [Test]
    public void A_roles_lines_go_last_once_and_come_out_alone()
    {
        var both = NetworkAccessRules.With(NetworkAccessRules.With(Hba, "tinapayancafe"), "tinapayantill");

        both.Should().StartWith(Hba).And.Contain("\r\nhostssl all tinapayancafe samenet scram-sha-256 #")
            .And.Contain("\r\nhostssl all tinapayancafe fe80::/10 scram-sha-256 #", "samenet is IPv4's alone on Windows, and a PC's name is often found by IPv6 first");
        NetworkAccessRules.With(Hba + NetworkAccessRules.Lines("tinapayancafe")[0] + "\r\n", "tinapayancafe").Split('\n')
            .Should().HaveCount(5, "only the line that's missing is added");
        NetworkAccessRules.With(both, "tinapayancafe").Should().Be(both, "it's there already");
        (NetworkAccessRules.LetsIn(both, "tinapayancafe"), NetworkAccessRules.LetsIn(both, "tinapayan")).Should().Be((true, false));
        NetworkAccessRules.LetsIn(null, "tinapayancafe").Should().BeFalse();

        var one = NetworkAccessRules.Without(both, "tinapayantill");
        (NetworkAccessRules.LetsIn(one, "tinapayancafe"), NetworkAccessRules.LetsAnyIn(one)).Should().Be((true, true));
        NetworkAccessRules.Without(one, "tinapayancafe").Should().Be(Hba);
        NetworkAccessRules.LetsAnyIn(Hba).Should().BeFalse("a line written by hand isn't setup's");
    }

    [Test]
    public void The_line_the_apps_script_wrote_gives_way_to_setups()
    {
        const string Script = "\r\n# TinapayanCafe: its role, to its database, from the shop's network (scripts/Setup-Network.ps1).\r\nhost    tinapayancafe    tinapayancafe    samenet    scram-sha-256\r\n";
        const string Tills = "\r\n# TinapayanTill: its role, to its database, from the shop's network (scripts/Setup-Network.ps1).\r\nhost    tinapayantill    tinapayantill    samenet    scram-sha-256\r\n";

        (NetworkAccessRules.LetsIn(Hba + Script, "tinapayancafe"), NetworkAccessRules.LetsInByScript(Hba + Script, "tinapayancafe"), NetworkAccessRules.LetsIn(Hba + Script, "tinapayantill"))
            .Should().Be((true, true, false));
        var updated = NetworkAccessRules.With(Hba + Script + Tills, "tinapayancafe");
        updated.Should().Be(NetworkAccessRules.With(Hba + "\r\n" + Tills, "tinapayancafe"), "the other app's is its own setup's to replace");
        NetworkAccessRules.LetsInByScript(updated, "tinapayancafe").Should().BeFalse();
        NetworkAccessRules.Without(Hba + Script, "tinapayancafe").Should().Be(Hba + "\r\n");
    }

    [Test]
    public void A_file_whose_last_line_has_no_end_gets_one_before_the_roles_lines()
    {
        NetworkAccessRules.With("host all all ::1/128 scram-sha-256", "tinapayancafe").Split('\n').Should().HaveCount(4)
            .And.StartWith("host all all ::1/128 scram-sha-256");
    }
}
