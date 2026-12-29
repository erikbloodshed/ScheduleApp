using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Core.Tests.Rules;

public class FingerprintRulesTests
{
    [Test]
    public void A_fingerprint_is_the_certificate_s_SHA_256_in_pairs() =>
        FingerprintRules.Of([1, 2, 3]).Should().Be("03:90:58:C6:F2:C0:CB:49:2C:53:3B:0A:4D:14:EF:77:CC:0F:78:AB:CC:CE:D5:28:7D:84:A1:A2:01:1C:FB:81");

    [Test]
    [Arguments("AB:CD", "ab cd", true)]
    [Arguments("AB:CD", "AB:CE", false)]
    [Arguments("", "", false)]
    [Arguments(null, null, false)]
    public void Two_are_the_same_however_they_re_typed(string? first, string? second, bool same) => FingerprintRules.Same(first, second).Should().Be(same);
}
