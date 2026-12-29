using System.Reflection;

namespace ScheduleApp.UseCases.Status;

/// <summary>A build's version, without the commit a published one has after it: setup's (1.0.205), or in development 1.0 or 1.0.0.</summary>
public static class BuildVersion
{
    public static string Of(Assembly? assembly) =>
        assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
}
