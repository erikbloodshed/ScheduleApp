namespace Tinapayan.Shared.Core.Rules;

/// <summary>
/// Another program the app asks (another of the shop's apps' API, the app's own server) couldn't be reached, or wouldn't
/// answer. The message says which, and what to check, for the screen to show as it is (<see cref="Failure"/>). Each app
/// derives one for each program it asks, so what catches it knows which.
/// </summary>
public abstract class UnavailableException : Exception
{
    protected UnavailableException()
    {
    }

    protected UnavailableException(string message)
        : base(message)
    {
    }

    protected UnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>True when the other program refused, which is the user's to put right (signing in again, say); false when it couldn't be reached.</summary>
    public virtual bool IsRejection => false;
}
