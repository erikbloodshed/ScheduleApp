namespace ScheduleApp.Client.Connection;

/// <summary>
/// The app's sign-in (docs/adr/0004): the token every request carries once someone has signed in, one for the process, so
/// the page loading again keeps it. Signing out or a 401 clears it.
/// </summary>
public sealed class SessionToken
{
    private readonly Lock _lock = new();
    private string? _token;

    /// <summary>Raised when the session ends: the server answered 401, or the user signed out.</summary>
    public event Action? Ended;

    /// <summary>Raised when someone signs in: the live changes' line starts with it.</summary>
    public event Action? Started;

    public string? Token
    {
        get
        {
            lock (_lock)
            {
                return _token;
            }
        }
    }

    public void Set(string token)
    {
        lock (_lock)
        {
            _token = token;
        }

        Started?.Invoke();
    }

    public void End()
    {
        lock (_lock)
        {
            if (_token is null)
            {
                return;
            }

            _token = null;
        }

        Ended?.Invoke();
    }
}
