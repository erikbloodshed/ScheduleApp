using ScheduleApp.Presentation.Payroll;

namespace ScheduleApp.Components.Pages.Payroll;

/// <summary>The payslips being previewed for printing (PayslipDialog, over the window). One per page the window loads.</summary>
public sealed class PayslipPreview
{
    /// <summary>Raised when the preview opens or closes.</summary>
    public event Action? Changed;

    /// <summary>What's previewed; null while it's closed.</summary>
    public PayslipPrint? Print { get; private set; }

    public void Show(PayslipPrint print)
    {
        Print = print;
        Changed?.Invoke();
    }

    /// <summary>Closes it: its ✕ or Esc, the window locking, or a move to another address.</summary>
    public void Close()
    {
        if (Print is not null)
        {
            Print = null;
            Changed?.Invoke();
        }
    }
}
