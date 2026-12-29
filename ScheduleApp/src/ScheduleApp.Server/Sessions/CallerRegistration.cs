using Microsoft.AspNetCore.Authentication;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Sessions;

/// <summary>Registers who a request comes from: a person signed in (docs/adr/0004).</summary>
internal static class CallerRegistration
{
    public static IServiceCollection AddCallers(this IServiceCollection services)
    {
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddAuthentication(SessionAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.SchemeName, null);
        services.AddAuthorization();
        return services;
    }
}
