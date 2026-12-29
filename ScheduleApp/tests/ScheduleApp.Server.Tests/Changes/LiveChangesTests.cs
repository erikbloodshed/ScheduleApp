using AwesomeAssertions;
using ScheduleApp.Client.Changes;
using ScheduleApp.Client.Connection;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Server.Tests.Changes;

/// <summary>
/// Live changes (docs/adr/0005): a change one PC saves reaches every other signed-in PC's line, as its kind and id; a line
/// lost comes back however long the server is away; and no line opens without a session.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class LiveChangesTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromSeconds(20); waited += TimeSpan.FromMilliseconds(50))
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Still waiting for {what}.");
    }

    [Test]
    public async Task A_user_saved_on_one_pc_is_heard_of_on_another()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("sup", isAdministrator: true);
        using var office = NewPc();
        using var store = NewPc();
        var heard = new List<(ChangeArea Area, long Id)>();
        var line = On<ChangeFeedClient>(store);
        line.Changed += (area, id) =>
        {
            lock (heard)
            {
                heard.Add((area, id));
            }
        };

        await On<ISignIn>(store).SignInAsync(new SignInRequest("sup", TestPassword, "STORE"), Cancellation);
        await WaitUntilAsync(() => line.IsConnected, "the store's line to open");
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        var id = await On<IUserEditor>(office).SaveAsync(new UserSaveRequest(0, "clerk", "Clerk", false, true, [], TestPassword, null), Cancellation);

        await WaitUntilAsync(() => { lock (heard) { return heard.Contains((ChangeArea.Users, id)); } }, "the change to reach the store");
    }

    [Test]
    public async Task A_line_lost_comes_back_by_itself_however_many_tries_it_takes_and_says_so()
    {
        await SeedUserAsync("sup", isAdministrator: true);
        using var store = NewPc();
        using var network = new Network();
        await using var line = new ChangeFeedClient(
            On<ServerConnection>(store), On<SessionToken>(store), () => network.To(NewServerHandler()), TimeSpan.FromMilliseconds(20));
        var (cameBack, heard) = (0, 0);
        line.Reconnected += () => Interlocked.Increment(ref cameBack);
        line.Changed += (_, _) => Interlocked.Increment(ref heard);
        await On<ISignIn>(store).SignInAsync(new SignInRequest("sup", TestPassword, "STORE"), Cancellation);
        await WaitUntilAsync(() => line.IsConnected, "the line to open");

        network.Cut();
        await WaitUntilAsync(() => network.Refused >= 10, "more tries than the four SignalR makes by itself");
        line.IsConnected.Should().BeFalse();
        network.Mend();

        await WaitUntilAsync(() => Volatile.Read(ref cameBack) == 1, "the line to come back and say so");
        await On<IUserEditor>(store).SaveAsync(new UserSaveRequest(0, "clerk", "Clerk", false, true, [], TestPassword, null), Cancellation);
        await WaitUntilAsync(() => Volatile.Read(ref heard) > 0, "a change to reach it again");
    }

    [Test]
    public async Task No_line_opens_without_a_session()
    {
        using var pc = NewPc();
        var line = On<ChangeFeedClient>(pc);

        await Task.Delay(500);

        line.IsConnected.Should().BeFalse("nobody has signed in");
    }

    // The wire between a PC and the server, to cut and mend: cut, whatever is on its way fails, and so does everything sent.
    private sealed class Network : IDisposable
    {
        private readonly Lock _lock = new();
        private CancellationTokenSource _cut = new();
        private int _refused;

        public int Refused => Volatile.Read(ref _refused);

        public void Cut()
        {
            lock (_lock)
            {
                _cut.Cancel();
            }
        }

        public void Mend()
        {
            lock (_lock)
            {
                _cut = new CancellationTokenSource();
            }
        }

        public HttpMessageHandler To(HttpMessageHandler server) => new Wire(this, server);

        public void Dispose() => _cut.Dispose();

        private CancellationToken Now()
        {
            lock (_lock)
            {
                return _cut.Token;
            }
        }

        private sealed class Wire(Network network, HttpMessageHandler server) : DelegatingHandler(server)
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var cut = network.Now();
                using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, cut);
                try
                {
                    either.Token.ThrowIfCancellationRequested();
                    return await base.SendAsync(request, either.Token);
                }
                catch (OperationCanceledException) when (cut.IsCancellationRequested)
                {
                    Interlocked.Increment(ref network._refused);
                    throw new HttpRequestException("The server can't be reached.");
                }
            }
        }
    }
}
