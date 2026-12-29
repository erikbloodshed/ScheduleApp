using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>The app couldn't reach ScheduleApp Server at all (docs/adr/0002): it isn't on, or the network is down.</summary>
public sealed class ServerUnreachableException : UnavailableException
{
    public ServerUnreachableException()
    {
    }

    public ServerUnreachableException(string message)
        : base(message)
    {
    }

    public ServerUnreachableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>What the screens say, naming the server's PC.</summary>
    public static string TextFor(string server) => $"Can't reach ScheduleApp Server at {server}. Check it's on, then try again.";
}
