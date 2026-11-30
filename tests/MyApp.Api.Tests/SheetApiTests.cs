using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MyApp.Api.Tests;

public class SheetApiTests : ApiTestBase
{
    [Fact]
    public async Task A_pdf_can_be_uploaded_listed_and_viewed_inline()
    {
        var projectId = await CreateProjectAsync();

        var fileId = await UploadSampleAsync(projectId, "ode-to-joy-piano.pdf");
        var sheets = await Client.GetFromJsonAsync<JsonElement>($"/api/fileHandling/getSheets/{projectId}");
        var pdfIds = await Client.GetFromJsonAsync<string[]>($"/api/fileHandling/getPdfArray/{projectId}") ?? [];
        var file = await Client.GetAsync($"/api/fileHandling/{projectId}/{fileId}");

        var sheet = Assert.Single(sheets.EnumerateArray());
        Assert.Equal("ode-to-joy-piano.pdf", sheet.GetProperty("fileName").GetString());
        Assert.Equal("pdf", sheet.GetProperty("kind").GetString());
        Assert.Equal([fileId], pdfIds);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Null(file.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task MusicXml_uploads_are_validated_and_served_only_as_downloads()
    {
        var projectId = await CreateProjectAsync();

        var fileId = await UploadSampleAsync(projectId);
        var file = await Client.GetAsync($"/api/fileHandling/{projectId}/{fileId}");

        Assert.EndsWith(".musicxml", fileId, StringComparison.Ordinal);
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("sandbox", file.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Theory]
    [InlineData("notes.pdf", "just some text, not a PDF")]
    [InlineData("page.musicxml", "<html><script>alert(1)</script></html>")]
    [InlineData("song.mp3", "ID3 audio")]
    public async Task Files_that_are_not_sheet_music_are_rejected_with_a_reason(string fileName, string content)
    {
        var projectId = await CreateProjectAsync();

        var response = await UploadAsync(projectId, Encoding.UTF8.GetBytes(content), fileName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("detail").GetString()));
        Assert.Empty(await Client.GetFromJsonAsync<JsonElement[]>($"/api/fileHandling/getSheets/{projectId}") ?? []);
    }

    [Fact]
    public async Task Uploading_to_a_missing_project_is_not_found()
    {
        var response = await UploadAsync(Guid.NewGuid().ToString(), Samples.Read("ode-to-joy-piano.pdf"), "x.pdf", "newPdf");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("..%2Fpackage.json")]
    [InlineData("package.json")]
    [InlineData("00000000-0000-0000-0000-000000000000.exe")]
    public async Task Only_ids_the_server_issued_can_be_fetched(string fileId)
    {
        var projectId = await CreateProjectAsync();

        var response = await Client.GetAsync(new Uri($"/api/fileHandling/{projectId}/{fileId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Pdfs_uploaded_before_metadata_existed_are_still_listed()
    {
        var projectId = await CreateProjectAsync();
        var legacyId = Guid.NewGuid() + ".pdf";
        var folder = Path.Combine(Factory.StorageRoot, projectId, "pdf_files");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, legacyId), Samples.Read("ode-to-joy-piano.pdf"));

        var sheets = await Client.GetFromJsonAsync<JsonElement>($"/api/fileHandling/getSheets/{projectId}");

        var sheet = Assert.Single(sheets.EnumerateArray());
        Assert.Equal(legacyId, sheet.GetProperty("fileId").GetString());
    }
}
