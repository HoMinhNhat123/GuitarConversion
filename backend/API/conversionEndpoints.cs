using GuitarConversion.Engine.Guitar;
using guitarConversionNamespace.Services;

namespace guitarConversionNamespace.Api;

public static class ConversionEndpoints
{
    public sealed record StartConversionRequest(string SheetId, ConversionSettings? Settings);

    public static void MapConversionEndpoints(this WebApplication app)
    {
        /*
          What this server can do, so the UI can offer the right options.
         */
        app.MapGet("/api/capabilities", (IOmrEngine omr, ProjectStore store) => Results.Ok(new
        {
            omrAvailable = omr.IsAvailable,
            omrUnavailableReason = omr.UnavailableReason,
            maxUploadMegabytes = store.Options.MaxUploadBytes / (1024 * 1024),
            tunings = GuitarTuning.All.Select(t => new { id = t.Id, name = t.Name }),
            difficulties = Enum.GetNames<Difficulty>().Select(d => d.ToLowerInvariant()),
            maxCapo = ArrangementOptions.MaxCapo,
        }));

        var group = app.MapGroup("/api/conversions/{projectId}");

        /*
          Start converting a sheet. Returns 202 at once; poll the job until it is completed or failed.
         */
        group.MapPost("/", async (string projectId, StartConversionRequest request, ProjectStore store, ConversionQueue queue, IOmrEngine omr) =>
        {
            if (!store.ProjectExists(projectId))
            {
                return Results.NotFound();
            }

            var sheet = store.GetSheet(projectId, request.SheetId ?? string.Empty);
            if (sheet is null)
            {
                return Results.Problem("That sheet does not exist in this project.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (sheet.Kind == SheetKind.Pdf && !omr.IsAvailable)
            {
                return Results.Problem(omr.UnavailableReason, statusCode: StatusCodes.Status422UnprocessableEntity);
            }

            var settings = request.Settings ?? new ConversionSettings();
            ConversionSettingsMapper.ToOptions(settings); // validates before anything is queued
            var job = await store.CreateJobAsync(projectId, sheet, settings);
            await queue.EnqueueAsync(new ConversionWorkItem(projectId, job.ConversionId));
            return Results.Accepted($"/api/conversions/{projectId}/{job.ConversionId}", job);
        }).RequireRateLimiting(RateLimits.Conversions);

        group.MapGet("/", async (string projectId, ProjectStore store) =>
            store.ProjectExists(projectId) ? Results.Ok(await store.ListJobsAsync(projectId)) : Results.NotFound());

        group.MapGet("/{conversionId}", async (string projectId, string conversionId, ProjectStore store) =>
            await store.GetJobAsync(projectId, conversionId) is { } job ? Results.Ok(job) : Results.NotFound());

        /*
          The arranged guitar score as MusicXML (notation plus tab), and the same as plain-text tab.
         */
        group.MapGet("/{conversionId}/musicxml", (string projectId, string conversionId, ProjectStore store) =>
            Result(store, projectId, conversionId, ProjectStore.ResultMusicXml, "application/vnd.recordare.musicxml+xml"));

        group.MapGet("/{conversionId}/tab", (string projectId, string conversionId, ProjectStore store) =>
            Result(store, projectId, conversionId, ProjectStore.ResultTab, "text/plain; charset=utf-8"));
    }

    private static IResult Result(ProjectStore store, string projectId, string conversionId, string fileName, string contentType)
    {
        if (!store.ProjectExists(projectId) || !Guid.TryParse(conversionId, out _))
        {
            return Results.NotFound();
        }

        var path = Path.Combine(store.ConversionDirectory(projectId, conversionId), fileName);
        return File.Exists(path) ? Results.File(path, contentType) : Results.NotFound();
    }
}
