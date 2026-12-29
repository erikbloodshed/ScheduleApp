using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// The Windows user setup sets PostgreSQL up for (the repository's docs/adr/0003): the one signed in at the PC it runs on, who opens the
/// app. Setup runs as them where they're an administrator; where they aren't, Windows' prompt took an administrator's
/// name and password, and setup runs as that administrator, whose own pgpass.conf the app, opened as the user, never
/// reads. Run with nobody signed in (the recovery task, a remote tool), the user setup runs as.
/// </summary>
public static partial class SignedInUser
{
    private const int UserNameInfo = 5;
    private const int DomainNameInfo = 7;

    /// <summary>The user's pgpass.conf, which the app, psql and pg_dump read as them.</summary>
    public static string PassFile => PassFileFor(SessionUser(), WindowsIdentity.GetCurrent().User,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf"), ProfileOf);

    /// <summary>The signed-in user's name, where setup runs as someone else (an administrator's, typed at Windows' prompt); else null.</summary>
    public static string? OtherThanSetups => SessionUser() is { } user && !Equals(user, WindowsIdentity.GetCurrent().User) ? NameOf(user) : null;

    /// <summary>
    /// The pgpass.conf of <paramref name="signedIn"/>: <paramref name="own"/> (setup's user's) where it's setup's user, or
    /// nobody's signed in, or theirs can't be found; else the one in their profile's roaming application data.
    /// </summary>
    internal static string PassFileFor(SecurityIdentifier? signedIn, SecurityIdentifier? running, string own, Func<SecurityIdentifier, string?> profileOf) =>
        signedIn is null || Equals(signedIn, running) || profileOf(signedIn) is not { Length: > 0 } profile
            ? own
            : Path.Combine(profile, "AppData", "Roaming", "postgresql", "pgpass.conf");

    // The user signed in at the session setup runs in, by Remote Desktop Services' record of it; null in session 0.
    private static SecurityIdentifier? SessionUser()
    {
        var session = (uint)System.Diagnostics.Process.GetCurrentProcess().SessionId;
        var name = SessionText(session, UserNameInfo);
        var domain = SessionText(session, DomainNameInfo);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        try
        {
            return (SecurityIdentifier)new NTAccount(domain ?? "", name).Translate(typeof(SecurityIdentifier));
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }

    private static string? SessionText(uint session, int info)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, session, info, out var buffer, out _))
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    // Where Windows keeps the user's profile (ProfileList), its environment variables expanded.
    private static string? ProfileOf(SecurityIdentifier user)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var profile = machine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{user.Value}");
        return profile?.GetValue("ProfileImagePath") as string;
    }

    private static string NameOf(SecurityIdentifier user)
    {
        try
        {
            return user.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return user.Value;
        }
    }

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(IntPtr server, uint session, int info, out IntPtr buffer, out uint bytes);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(IntPtr memory);
}
