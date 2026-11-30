using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyApp.Api.Tests;

public class ProjectApiTests : ApiTestBase
{
    [Fact]
    public async Task Projects_can_be_created_listed_and_read()
    {
        var id = await CreateProjectAsync("Ode practice");

        var list = await Client.GetFromJsonAsync<JsonElement>("/api/getProjects");
        var project = await Client.GetFromJsonAsync<JsonElement>($"/api/getProject/{id}");

        Assert.Contains(list.EnumerateArray(), p => p.GetProperty("projectId").GetString() == id);
        Assert.Equal("Ode practice", project.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_project_created_without_a_name_gets_a_default()
    {
        var response = await Client.PostAsync("/api/newProject", null);

        response.EnsureSuccessStatusCode();
        Assert.Equal("Untitled project", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Projects_can_be_renamed_and_deleted()
    {
        var id = await CreateProjectAsync();

        var renamed = await Client.PatchAsJsonAsync($"/api/projects/{id}", new { name = "  Minuet\u0007 " });
        var deleted = await Client.DeleteAsync($"/api/projects/{id}");
        var afterwards = await Client.GetAsync($"/api/getProject/{id}");

        Assert.Equal("Minuet", (await renamed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterwards.StatusCode);
    }

    [Fact]
    public async Task Renaming_to_an_empty_name_is_a_bad_request()
    {
        var id = await CreateProjectAsync();

        var response = await Client.PatchAsJsonAsync($"/api/projects/{id}", new { name = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("cannot be empty", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Broken_or_foreign_folders_in_storage_do_not_break_the_project_list()
    {
        // Mirrors real data seen in development: a non-GUID folder and an empty package.json.
        Directory.CreateDirectory(Path.Combine(Factory.StorageRoot, "222"));
        await File.WriteAllTextAsync(Path.Combine(Factory.StorageRoot, "222", "package.json"), string.Empty);
        var broken = Path.Combine(Factory.StorageRoot, Guid.NewGuid().ToString());
        Directory.CreateDirectory(broken);
        await File.WriteAllTextAsync(Path.Combine(broken, "package.json"), "{ not json");
        var good = await CreateProjectAsync("Survivor");

        var list = await Client.GetFromJsonAsync<JsonElement>("/api/getProjects");

        Assert.Equal([good], list.EnumerateArray().Select(p => p.GetProperty("projectId").GetString()));
    }

    [Fact]
    public async Task Projects_written_by_the_original_version_are_still_readable()
    {
        var id = Guid.NewGuid().ToString();
        Directory.CreateDirectory(Path.Combine(Factory.StorageRoot, id));
        await File.WriteAllTextAsync(Path.Combine(Factory.StorageRoot, id, "package.json"), $$"""{"ProjectId":"{{id}}","Name":"Default project"}""");

        var project = await Client.GetFromJsonAsync<JsonElement>($"/api/getProject/{id}");

        Assert.Equal("Default project", project.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("/api/getProject/not-a-guid")]
    [InlineData("/api/getProject/..%2F..%2Fetc")]
    [InlineData("/api/fileHandling/getSheets/..")]
    [InlineData("/api/conversions/00000000-0000-0000-0000-000000000000")]
    public async Task Unknown_or_malformed_ids_are_not_found(string url)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(new Uri(url, UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Unknown_api_routes_are_404_problem_details_not_the_web_app()
    {
        var response = await Client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Health_check_and_security_headers()
    {
        var response = await Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Capabilities_describe_tunings_difficulties_and_omr()
    {
        Factory.Omr.IsAvailable = false;

        var capabilities = await Client.GetFromJsonAsync<JsonElement>("/api/capabilities");

        Assert.False(capabilities.GetProperty("omrAvailable").GetBoolean());
        Assert.Contains(capabilities.GetProperty("tunings").EnumerateArray(), t => t.GetProperty("id").GetString() == "drop-d");
        Assert.Equal(["beginner", "intermediate", "advanced"], capabilities.GetProperty("difficulties").EnumerateArray().Select(d => d.GetString()));
    }
}
