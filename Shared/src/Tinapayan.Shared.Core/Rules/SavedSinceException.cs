
namespace Tinapayan.Shared.Core.Rules;

/// <summary>
/// A form's Save refused because the record has been saved since the form opened it (SavedVersionRules). A refusal like any
/// other, shown as written unless the form, having read the record again, puts it otherwise; a type of its own so the screen
/// can read its lists again, and the record opened next is the one that's saved now (RecordScreenState.OnActionFailedAsync).
/// An app derives one for a refusal that says more.
/// </summary>
public class SavedSinceException : BusinessRuleException
{
    public SavedSinceException()
    {
    }

    public SavedSinceException(string message)
        : base(message)
    {
    }

    public SavedSinceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
