using AwesomeAssertions;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;

namespace Tinapayan.Shared.Core.Tests.Services;

/// <summary>What the sign-in panel says of a server that won't let the app in, on this PC and on another, and what it won't send there.</summary>
public sealed class ServerSetupTests
{
    private static ServerSetup Setup(string? otherPc = null) => new(new Account { OtherPc = otherPc }, "Bakeshop");

    [Test]
    [Arguments(null, ServerAccess.NotAnswering, "PostgreSQL isn't answering on this PC (localhost, port 5432).")]
    [Arguments("office-pc", ServerAccess.NotAnswering, "The database is on office-pc, which isn't answering (office-pc, port 5432).")]
    [Arguments("office-pc", ServerAccess.NotLetIn, "The database is on office-pc, which doesn't let the shop's other PCs in. On office-pc, run Bakeshop's setup")]
    public void A_server_no_password_would_help_with_says_what_to_do(string? otherPc, ServerAccess access, string says) =>
        Setup(otherPc).WhatToDo(access).Should().StartWith(says).And.Contain("Then press Try Again");

    [Test]
    [Arguments(ServerAccess.NoAccount)]
    [Arguments(ServerAccess.Ready)]
    [Arguments(null)]
    public void Anything_else_has_nothing_to_do_first(ServerAccess? access) => Setup().WhatToDo(access).Should().BeNull();

    [Test]
    public void It_asks_for_postgress_password_then_the_accounts_own_and_for_that_alone_where_the_database_is_on_another_PC()
    {
        Setup().WhatIsAsked(needsRolePassword: false).Should().StartWith("Bakeshop can't sign in to PostgreSQL on this PC yet. Type the password of PostgreSQL's postgres account");
        Setup().WhatIsAsked(needsRolePassword: true).Should().StartWith("Bakeshop's account on PostgreSQL, bakeshop, is there already");
        Setup("office-pc").WhatIsAsked(needsRolePassword: true).Should().StartWith("Bakeshop's database is on office-pc. Type the password of the app's account there, bakeshop");
    }

    [Test]
    public async Task An_empty_password_is_refused_before_the_server_is_asked()
    {
        await FluentActions.Awaiting(() => Setup().SetUpAsync("", CancellationToken.None)).Should().ThrowAsync<BusinessRuleException>().WithMessage("Type the password of PostgreSQL's postgres account.");
        await FluentActions.Awaiting(() => Setup().KeepPasswordAsync("", CancellationToken.None)).Should().ThrowAsync<BusinessRuleException>().WithMessage("Type the password of bakeshop.");
    }

    private sealed class Account : IServerAccount
    {
        public string Role => "bakeshop";

        public string Server => $"{OtherPc ?? "localhost"}, port 5432";

        public string? OtherPc { get; init; }

        public Task<ServerAccess> CheckAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
