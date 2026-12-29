using System.Reflection;
using System.Runtime.CompilerServices;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Presentation.Screens;

namespace ScheduleApp.Components.Tests.Architecture;

/// <summary>
/// What the architecture tests read: the repository's folder, the app's own assemblies by layer, and the types written by
/// hand in them (docs/adr/0010-layers-and-use-cases.md).
/// </summary>
internal static class Codebase
{
    public static readonly Assembly SharedCore = typeof(IUnitOfWork).Assembly;
    public static readonly Assembly SharedPostgres = typeof(PostgresTools).Assembly;
    public static readonly Assembly Domain = System.Reflection.Assembly.Load("ScheduleApp.Domain");
    public static readonly Assembly ApplicationCore = System.Reflection.Assembly.Load("ScheduleApp.ApplicationCore");
    public static readonly Assembly Infrastructure = System.Reflection.Assembly.Load("ScheduleApp.Infrastructure");
    public static readonly Assembly UseCases = System.Reflection.Assembly.Load("ScheduleApp.UseCases");
    public static readonly Assembly Client = System.Reflection.Assembly.Load("ScheduleApp.Client");
    public static readonly Assembly Presentation = typeof(Presentation.App.MainWindowState).Assembly;

    /// <summary>What the screens' states are built on, which the apps share: held to what the app's own are.</summary>
    public static readonly Assembly SharedPresentation = typeof(ScreenState).Assembly;

    public static readonly Assembly Components = typeof(ServiceRegistration).Assembly;

    /// <summary>The components the apps share: held to what the app's own are.</summary>
    public static readonly Assembly SharedComponents = typeof(Tinapayan.Shared.Components.App.SharedComponents).Assembly;

    /// <summary>The layers below the screens, which hold no double and round with a named mode (docs/adr/0013).</summary>
    public static readonly Assembly[] BelowTheScreens = [Domain, ApplicationCore, Infrastructure, UseCases, Client, Presentation, SharedPresentation];

    /// <summary>The folder holding ScheduleApp.slnx.</summary>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ScheduleApp.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The tests aren't running under the repository's folder.");
    }

    /// <summary>The types of <paramref name="assembly"/> someone wrote: not a closure, an iterator or a Razor builder's.</summary>
    public static IEnumerable<Type> WrittenTypes(Assembly assembly) =>
        assembly.GetTypes().Where(type => !IsGenerated(type));

    private static bool IsGenerated(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
        || type.Name.Contains('<', StringComparison.Ordinal)
        || (type.DeclaringType is { } outer && IsGenerated(outer));

    /// <summary>A type and every type it's built from: <c>IDbContextFactory&lt;ScheduleAppDbContext&gt;</c> is both.</summary>
    public static IEnumerable<Type> Unwrapped(Type type)
    {
        yield return type;
        if (type.HasElementType)
        {
            foreach (var inner in Unwrapped(type.GetElementType()!))
            {
                yield return inner;
            }
        }

        if (type.IsGenericType)
        {
            foreach (var inner in type.GetGenericArguments().SelectMany(Unwrapped))
            {
                yield return inner;
            }
        }
    }
}
