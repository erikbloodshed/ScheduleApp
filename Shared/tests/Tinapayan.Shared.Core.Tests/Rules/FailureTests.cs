using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Core.Tests.Rules;

/// <summary>Failure: what a screen says when something failed, a rule's refusal in its own words.</summary>
public class FailureTests
{
    [Test]
    public void A_rules_refusal_is_shown_as_written_and_is_the_users_to_put_right()
    {
        var failure = Failure.Of(new BusinessRuleException("Nobody approves what they raised."));

        failure.Should().Be(new Failure("Nobody approves what they raised.", IsRejection: true));
    }

    [Test]
    public void A_bug_is_still_shown_with_the_first_line_of_what_it_said()
    {
        var failure = Failure.Of(new InvalidOperationException("Sequence contains no elements\nat somewhere"));

        failure.IsRejection.Should().BeFalse();
        failure.Text.Should().Be("Something went wrong, and the details went to the log: Sequence contains no elements");
    }

    [Test]
    public void A_timeout_says_to_try_again()
    {
        Failure.Of(new TimeoutException()).Should().Be(new Failure(Failure.TimedOutText, IsRejection: false));
    }

    [Test]
    public void Another_program_out_of_reach_or_refusing_is_told_in_its_own_words()
    {
        Failure.Of(new Unreachable()).Should().Be(new Failure("Is it on?", IsRejection: false));
        Failure.Of(new Refusing()).Should().Be(new Failure("Sign in again.", IsRejection: true));
    }

    private sealed class Unreachable() : UnavailableException("Is it on?");

    private sealed class Refusing() : UnavailableException("Sign in again.")
    {
        public override bool IsRejection => true;
    }
}
