// api/ProjectEndpoints.cs

using guitarConversionNamespace.Services;

namespace guitarConversionNamespace.Api;

public static class ProjectEndpoints
{
    public sealed record ProjectRequest(string? Name);

    public static void MapProjectEndpoints(this WebApplication app)
    {
        /*
          Create a new project: a UUID v4 folder under .GuitarConversion/ holding package.json.
         */
        app.MapPost("/api/newProject", async (HttpRequest http, ProjectStore store) =>
        {
            // The body is optional: the original client posts with no body at all.
            var request = http.HasJsonContentType() ? await http.ReadFromJsonAsync<ProjectRequest>() : null;
            var project = await store.CreateProjectAsync(request?.Name);
            return Results.Ok(new { projectId = project.ProjectId, name = project.Name, createdAt = project.CreatedAt });
        });

        /*
          Every project's name and id, newest first. Folders that are not valid projects are skipped.
         */
        app.MapGet("/api/getProjects", async (ProjectStore store) => Results.Ok(await store.ListProjectsAsync()));

        /*
          One project's metadata by id.
         */
        app.MapGet("/api/getProject/{projectId}", async (string projectId, ProjectStore store) =>
            await store.GetProjectAsync(projectId) is { } project ? Results.Ok(project) : Results.NotFound());

        app.MapPatch("/api/projects/{projectId}", async (string projectId, ProjectRequest request, ProjectStore store) =>
            await store.RenameProjectAsync(projectId, request.Name) is { } project ? Results.Ok(project) : Results.NotFound());

        app.MapDelete("/api/projects/{projectId}", async (string projectId, ProjectStore store) =>
            await store.DeleteProjectAsync(projectId) ? Results.NoContent() : Results.NotFound());
    }
}
