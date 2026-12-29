using System.Text;
using Microsoft.AspNetCore.Http.Features;
using ScheduleApp.UseCases.PunchClocks;

namespace ScheduleApp.Server.PunchClocks;

/// <summary>ZKTeco's push protocol, whose paths and plain text are the clock's own (docs/adr/0018).</summary>
internal static class ClockEndpoints
{
    public const string Path = "/iclock";

    // A clock's whole memory is some megabytes of text.
    private const long LargestUpload = 32 * 1024 * 1024;

    public static void MapPunchClocksUploads(this IEndpointRouteBuilder endpoints)
    {
        var clock = endpoints.MapGroup(Path).AllowAnonymous();
        clock.MapGet("/cdata", (string? sn, PunchUploads uploads) => Results.Text(uploads.Hello(sn)));
        clock.MapPost("/cdata", async (string? sn, string? table, HttpRequest request, PunchUploads uploads, CancellationToken ct) =>
            Results.Text(await uploads.ReceiveAsync(sn, table, await TextOfAsync(request, ct), ct)));
        clock.MapGet("/getrequest", (string? sn, PunchUploads uploads) => Results.Text(uploads.NextCommand(sn)));
        clock.MapPost("/devicecmd", async (string? sn, HttpRequest request, PunchUploads uploads, CancellationToken ct) =>
            Results.Text(uploads.CommandDone(sn, await TextOfAsync(request, ct))));

        // Faces and fingerprints: taken, so the clock doesn't send them for ever, and not kept.
        clock.MapPost("/fdata", async (HttpRequest request, CancellationToken ct) =>
        {
            Allow(request);
            await request.Body.CopyToAsync(Stream.Null, ct);
            return Results.Text("OK\r\n");
        });
        clock.MapGet("/ping", () => Results.Text("OK\r\n"));
    }

    private static async Task<string> TextOfAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        Allow(request);
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static void Allow(HttpRequest request)
    {
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = LargestUpload;
        }
    }
}
