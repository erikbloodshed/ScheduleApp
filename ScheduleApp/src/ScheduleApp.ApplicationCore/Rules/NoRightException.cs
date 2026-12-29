using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// The signed-in user hasn't the right for what they asked (AccessRules, docs/adr/0004). A refusal like any other, shown as
/// written; the server answers it with 403, and the app's client throws it again (docs/adr/0002).
/// </summary>
public sealed class NoRightException : BusinessRuleException
{
    public NoRightException()
    {
    }

    public NoRightException(string message)
        : base(message)
    {
    }

    public NoRightException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
