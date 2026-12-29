namespace Tinapayan.Shared.Setup;

/// <summary>The exit codes setup ends with, as Windows Installer's, which IT's tools know.</summary>
public static class ExitCodes
{
    public const int Success = 0;

    /// <summary>ERROR_INSTALL_USEREXIT: cancelled, and put back as it was.</summary>
    public const int Cancelled = 1602;

    /// <summary>ERROR_SUCCESS_REBOOT_REQUIRED.</summary>
    public const int RestartNeeded = 3010;

    /// <summary>ERROR_INSTALL_FAILURE: failed, and put back as it was (or said what's left to put back).</summary>
    public const int Failed = 1603;

    /// <summary>ERROR_INVALID_PARAMETER: a test's --fail-after named a point the run never reached; put back as it was.</summary>
    public const int FaultNotReached = 87;
}
