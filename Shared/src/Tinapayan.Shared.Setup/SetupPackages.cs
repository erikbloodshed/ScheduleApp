namespace Tinapayan.Shared.Setup;

/// <summary>
/// The prerequisites setup installs where a PC lacks them, by their ids in Shared/installer/prerequisites.json, in the order
/// they're installed, with the names setup shows (the repository's docs/adr/0003).
/// </summary>
public static class SetupPackages
{
    public const string WebView2 = "WebView2";
    public const string DotNetRuntime = "DotNetRuntime";
    public const string AspNetCoreRuntime = "AspNetCoreRuntime";
    public const string PostgreSql = "PostgreSql";

    /// <summary>PostgreSQL's command-line tools alone, from the same installer, where the database is another PC's.</summary>
    public const string PostgreSqlTools = "PostgreSqlTools";

    /// <summary>The prerequisite's id in the list: the tools come out of PostgreSQL's own installer.</summary>
    public static string ListedAs(string packageId) => packageId == PostgreSqlTools ? PostgreSql : packageId;

    public static string NameOf(string packageId) => packageId switch
    {
        WebView2 => "Microsoft Edge WebView2 Runtime",
        DotNetRuntime => ".NET Runtime 11",
        AspNetCoreRuntime => "ASP.NET Core Runtime 11",
        PostgreSql => "PostgreSQL 19 and pgAdmin",
        PostgreSqlTools => "PostgreSQL 19's command-line tools",
        _ => packageId,
    };
}
