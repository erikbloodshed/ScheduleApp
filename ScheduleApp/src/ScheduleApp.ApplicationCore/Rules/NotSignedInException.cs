using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// A request came with no session, or one that has ended (docs/plan/server.md): the server answers 401, and the app shows
/// its sign-in panel.
/// </summary>
public sealed class NotSignedInException : UnavailableException
{
    public const string EndedText = "Your sign-in has ended. Sign in again to go on.";

    public NotSignedInException()
        : base(EndedText)
    {
    }

    public NotSignedInException(string message)
        : base(message)
    {
    }

    public NotSignedInException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public override bool IsRejection => true;
}
