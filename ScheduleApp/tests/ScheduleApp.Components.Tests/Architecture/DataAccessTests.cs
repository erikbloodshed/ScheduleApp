using System.Data;
using System.Data.Common;
using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Components.Tests.Architecture;

/// <summary>
/// The app reaches the database only through the use cases' interfaces, over the wire to ScheduleApp Server (docs/adr/0002,
/// docs/adr/0010): no type of the screens (Presentation, Components) or of the Client holds a repository, the unit of work,
/// the DbContext or a service built on them, and none of their methods, but the composition root's
/// (<see cref="ServiceRegistration"/>), reaches one without holding it: resolved from the services, made, cast to or called.
/// The list starts empty, and stays so.
/// </summary>
public class DataAccessTests
{
    /// <summary>Types that still hold a data-access type, with how many: none, and the list only shrinks.</summary>
    private static readonly Dictionary<string, int> StillReaching = new(StringComparer.Ordinal)
    {
    };

    /// <summary>
    /// Ports Infrastructure implements that aren't the database: the window's view state is a file of the user's. Before
    /// <see cref="DataAccess"/>, which reads it as it's made.
    /// </summary>
    private static readonly HashSet<Type> NotTheDatabase = [typeof(IViewStateStore)];

    [Test]
    public void The_app_holds_no_data_access_type()
    {
        var reaching = Codebase.WrittenTypes(Codebase.Presentation).Concat(Codebase.WrittenTypes(Codebase.SharedPresentation)).Concat(Codebase.WrittenTypes(Codebase.Components)).Concat(Codebase.WrittenTypes(Codebase.SharedComponents)).Concat(Codebase.WrittenTypes(Codebase.Client))
            .Select(type => (Name: type.FullName!, Holds: DataAccessHeldBy(type).Order(StringComparer.Ordinal).ToList()))
            .Where(type => type.Holds.Count > 0)
            .ToDictionary(type => type.Name, type => type.Holds, StringComparer.Ordinal);

        var problems = new List<string>();
        foreach (var (name, holds) in reaching.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var listed = StillReaching.GetValueOrDefault(name);
            if (holds.Count > listed)
            {
                problems.Add($"{name} holds {holds.Count} data-access types where {listed} are allowed ({string.Join(", ", holds)}): reach the database through a use case (docs/adr/0010)");
            }
            else if (holds.Count < listed)
            {
                problems.Add($"{name} holds {holds.Count} data-access types now: lower StillReaching to {holds.Count}");
            }
        }

        problems.AddRange(StillReaching.Keys
            .Where(name => !reaching.ContainsKey(name))
            .Select(name => $"{name} holds no data-access type now: take it out of StillReaching"));

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }

    [Test]
    public void No_screen_method_reaches_the_database_outside_the_composition_root()
    {
        var reaching = Codebase.Presentation.GetTypes().Concat(Codebase.SharedPresentation.GetTypes()).Concat(Codebase.Components.GetTypes()).Concat(Codebase.SharedComponents.GetTypes()).Concat(Codebase.Client.GetTypes())
            .Where(type => Outermost(type) != typeof(ServiceRegistration))
            .SelectMany(IlReader.Bodies)
            .SelectMany(method => DataAccessUsedBy(method).Select(used => $"{method.DeclaringType!.FullName}.{method.Name} uses {used}"))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        string.Join(Environment.NewLine, reaching).Should().BeEmpty("the app reaches the database only through a use case's interface, over the wire (docs/adr/0002)");
    }

    [Test]
    [Arguments(nameof(Planted.Resolved))]
    [Arguments(nameof(Planted.ResolvedByType))]
    [Arguments(nameof(Planted.ResolvedAfterAnAwait))]
    [Arguments(nameof(Planted.ContextMade))]
    [Arguments(nameof(Planted.SharedPortResolved))]
    [Arguments(nameof(Planted.SharedToolsMade))]
    [Arguments(nameof(Planted.ResolvedByATypeInAVariable))]
    [Arguments(nameof(Planted.MadeByATypeInAVariable))]
    public void Data_access_reached_without_being_held_is_found(string method) =>
        DataAccessUsedBy(typeof(Planted).GetMethod(method)!).Should().NotBeEmpty();

    [Test]
    public void A_use_case_resolved_by_its_interface_is_let_through() =>
        DataAccessUsedBy(typeof(Planted).GetMethod(nameof(Planted.UseCaseResolved))!).Should().BeEmpty();

    [Test]
    public void A_context_a_connection_or_a_unit_of_work_held_is_found() =>
        DataAccessHeldBy(typeof(Planted.Holder)).Should().BeEquivalentTo(
            nameof(DbContext), nameof(DbConnection), nameof(IUnitOfWork));

    private static class Planted
    {
        public static object Resolved(IServiceProvider services) =>
            services.GetRequiredService<ApplicationCore.Interfaces.IUserRepository>();

        public static object? ResolvedByType(IServiceProvider services) =>
            services.GetService(typeof(ApplicationCore.Interfaces.IUserRepository));

        // Runtime async keeps an async method's body in the method, with no state machine to look in.
        public static async Task<object> ResolvedAfterAnAwait(IServiceProvider services)
        {
            await Task.Yield();
            return services.GetRequiredService<ApplicationCore.Interfaces.IUserRepository>();
        }

        public static DbContext ContextMade(DbContextOptions options) => new(options);

        // The shared projects' own: a port in Tinapayan.Shared.Core, and a class of Tinapayan.Shared.Postgres.
        public static object SharedPortResolved(IServiceProvider services) => services.GetRequiredService<IUnitOfWork>();

        public static PostgresTools SharedToolsMade() => new PostgresTools("Planted", null);

        // What a Type in a variable names can't be read: a screen asks by a type argument, which can.
        public static object? ResolvedByATypeInAVariable(IServiceProvider services, Type type) => services.GetService(type);

        public static object MadeByATypeInAVariable(IServiceProvider services, Type type) =>
            ActivatorUtilities.CreateInstance(services, type);

        public static object UseCaseResolved(IServiceProvider services) =>
            services.GetRequiredService<UseCases.Accounts.IUserEditor>();

        public sealed class Holder(DbContext context, DbConnection connection, IUnitOfWork unitOfWork)
        {
            public object[] All => [context, connection, unitOfWork];
        }
    }

    private static Type Outermost(Type type) => type.DeclaringType is { } outer ? Outermost(outer) : type;

    /// <summary>
    /// The data-access types <paramref name="method"/>'s IL names. A service's static method is a calculation unless it's
    /// Infrastructure's or EF Core's own.
    /// </summary>
    private static IEnumerable<string> DataAccessUsedBy(MethodBase method)
    {
        var used = IlReader.UsedBy(method).ToList();
        return used.SelectMany(TypesNamedBy).Where(IsDataAccess).Select(found => found.Name)
            .Concat(used.OfType<MethodBase>().Where(ResolvesByAType).Select(called => $"{called.Name} with a Type, which could be anything"))
            .Distinct();
    }

    /// <summary>
    /// A call that asks the services for one, or makes one with them, by a <see cref="Type"/>: whatever it names, the IL
    /// shows only a variable. Asked for by a type argument (GetRequiredService&lt;T&gt;) or an [Inject] property, it's read.
    /// </summary>
    private static bool ResolvesByAType(MethodBase called) =>
        called.DeclaringType is { } declaring
        && ServiceResolution.Contains(declaring)
        && called.GetParameters().Any(parameter => parameter.ParameterType == typeof(Type));

    private static readonly HashSet<Type> ServiceResolution =
    [
        typeof(IServiceProvider), typeof(IKeyedServiceProvider), typeof(ISupportRequiredService),
        typeof(ServiceProviderServiceExtensions), typeof(ServiceProviderKeyedServiceExtensions), typeof(ActivatorUtilities),
    ];

    private static IEnumerable<Type> TypesNamedBy(MemberInfo member)
    {
        if (member is Type type)
        {
            return Codebase.Unwrapped(type);
        }

        var named = new List<Type>();
        if (member.DeclaringType is { } declaring)
        {
            var isStatic = member is MethodInfo { IsStatic: true } or FieldInfo { IsStatic: true };
            named.AddRange(Codebase.Unwrapped(declaring).Where(found => found != declaring || !isStatic || IsDatabaseLibrary(found)));
        }

        if (member is MethodInfo { IsGenericMethod: true } generic)
        {
            named.AddRange(generic.GetGenericArguments().SelectMany(Codebase.Unwrapped));
        }

        return named;
    }

    /// <summary>The data-access types <paramref name="type"/> holds: in a field, or taken by its constructor or an [Inject] property.</summary>
    private static IEnumerable<string> DataAccessHeldBy(Type type)
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var held = type.GetFields(declared).Select(field => field.FieldType)
            .Concat(type.GetConstructors(declared).SelectMany(constructor => constructor.GetParameters()).Select(parameter => parameter.ParameterType))
            .Concat(type.GetProperties(declared).Where(property => property.IsDefined(typeof(InjectAttribute))).Select(property => property.PropertyType));

        return held.SelectMany(Codebase.Unwrapped).Where(IsDataAccess).Select(found => found.Name).Distinct();
    }

    /// <summary>
    /// What <see cref="DataAccess"/> found, anything of a database library's but its exceptions (which a screen may read), and
    /// ADO.NET's own connection, command or data source, whoever's it is.
    /// </summary>
    private static bool IsDataAccess(Type type) =>
        DataAccess.Contains(type)
        || (IsDatabaseLibrary(type) && !type.IsAssignableTo(typeof(Exception)))
        || type.IsAssignableTo(typeof(IDbConnection))
        || type.IsAssignableTo(typeof(IDbCommand))
        || type.IsAssignableTo(typeof(DbDataSource));

    /// <summary>Infrastructure's, the shared PostgreSQL project's, EF Core's, Npgsql's or Dapper's.</summary>
    private static bool IsDatabaseLibrary(Type type) =>
        type.Assembly == Codebase.Infrastructure
        || type.Assembly == Codebase.SharedPostgres
        || (type.Assembly.GetName().Name is { } name
            && (name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || name.StartsWith("Npgsql", StringComparison.Ordinal)
                || name == "Dapper"));

    /// <summary>
    /// What reaches the database: the DbContext and anything of Infrastructure's or EF Core's; the ports Infrastructure
    /// implements (the repositories, the unit of work, the cloner, the backups); and a service below the screens built on
    /// any of those (a use case's own class, UserEditor: the app holds its interface, which the Client implements).
    /// </summary>
    private static readonly HashSet<Type> DataAccess = FindDataAccess();

    private static HashSet<Type> FindDataAccess()
    {
        var implemented = Codebase.Infrastructure.GetTypes().SelectMany(type => type.GetInterfaces()).ToHashSet();
        var found = Codebase.ApplicationCore.GetTypes()
            .Concat(Codebase.SharedCore.GetTypes())
            .Where(type => type.IsInterface && implemented.Contains(type) && !NotTheDatabase.Contains(type))
            .Concat(Codebase.WrittenTypes(Codebase.Infrastructure).Where(type => type.IsPublic || type.IsNestedPublic))
            .ToHashSet();

        // Services built on those, as far as they go: a reader that takes a repository, a save that takes that reader.
        var services = Codebase.WrittenTypes(Codebase.ApplicationCore)
            .Concat(Codebase.WrittenTypes(Codebase.UseCases))
            .Where(type => type.IsClass && !type.IsAbstract)
            .ToList();
        bool grew;
        do
        {
            grew = false;
            foreach (var service in services.Where(service => !found.Contains(service)))
            {
                if (service.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                    .SelectMany(parameter => Codebase.Unwrapped(parameter.ParameterType))
                    .Any(type => found.Contains(type) || type.Namespace?.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) == true))
                {
                    grew |= found.Add(service);
                }
            }
        }
        while (grew);

        return found;
    }
}
