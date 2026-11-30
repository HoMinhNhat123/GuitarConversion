using guitarConversionNamespace.Services;

namespace guitarConversionNamespace.Api;

public static class fileHandler
{
    public static void MapFileEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/fileHandling");

        /*
          Upload a sheet. PDFs are checked by their %PDF header, MusicXML by actually parsing it.
          Returns an opaque fileId the frontend keeps for the sheet.
         */
        group.MapPost("/{projectId}/newPdf", Upload).DisableAntiforgery().RequireRateLimiting(RateLimits.Uploads);
        group.MapPost("/{projectId}/newScore", Upload).DisableAntiforgery().RequireRateLimiting(RateLimits.Uploads);

        /*
          Every sheet in the project, with its original file name.
         */
        group.MapGet("/getSheets/{projectId}", (string projectId, ProjectStore store) =>
            store.ProjectExists(projectId) ? Results.Ok(store.ListSheets(projectId)) : Results.NotFound());

        /*
          The PDF ids of a project, kept for older clients.
         */
        group.MapGet("/getPdfArray/{projectId}", (string projectId, ProjectStore store) =>
            store.ProjectExists(projectId)
                ? Results.Ok(store.ListSheets(projectId).Where(s => s.Kind == SheetKind.Pdf).Select(s => s.FileId))
                : Results.NotFound());

        /*
          The stored file itself. Ids are validated as GUIDs, so paths cannot be steered by the request.
          PDFs are served inline for the viewer; MusicXML is always a download, so a crafted XML file can never run script on this origin.
         */
        group.MapGet("/{projectId}/{fileId}", (string projectId, string fileId, ProjectStore store, HttpContext http) =>
        {
            var sheet = store.GetSheet(projectId, fileId);
            if (sheet is null)
            {
                return Results.NotFound();
            }

            var path = store.SheetPath(projectId, fileId)!;
            if (sheet.Kind == SheetKind.Pdf)
            {
                return Results.File(path, "application/pdf", enableRangeProcessing: true);
            }

            http.Response.Headers.ContentSecurityPolicy = "sandbox";
            var contentType = fileId.EndsWith(".mxl", StringComparison.Ordinal) ? "application/vnd.recordare.musicxml" : "application/vnd.recordare.musicxml+xml";
            return Results.File(path, contentType, sheet.FileName);
        });
    }

    private static async Task<IResult> Upload(string projectId, IFormFile? file, ProjectStore store)
    {
        if (!store.ProjectExists(projectId))
        {
            return Results.NotFound();
        }

        if (file is null || file.Length == 0)
        {
            return Results.Problem("No file provided.", statusCode: StatusCodes.Status400BadRequest);
        }

        await using var stream = file.OpenReadStream();
        var sheet = await store.AddSheetAsync(projectId, file.FileName, stream, file.Length);
        return Results.Ok(new { fileId = sheet.FileId, sheet });
    }
}
