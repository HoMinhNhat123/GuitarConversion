using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using guitarConversionNamespace.Services;

namespace MyApp.Api.Tests;

public class ConversionApiTests : ApiTestBase
{
    [Fact]
    public async Task Converting_musicxml_produces_playable_guitar_tab()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId);

        var job = await ConvertAndWaitAsync(projectId, sheetId, new { difficulty = "beginner" });
        var id = job.GetProperty("conversionId").GetString();
        var musicXml = await Client.GetStringAsync($"/api/conversions/{projectId}/{id}/musicxml");
        var tab = await Client.GetStringAsync($"/api/conversions/{projectId}/{id}/tab");

        Assert.Equal("completed", job.GetProperty("status").GetString());
        var report = job.GetProperty("report");
        Assert.Equal(100, report.GetProperty("stats").GetProperty("melodyRetainedPercent").GetDouble());
        Assert.Empty(report.GetProperty("playabilityIssues").EnumerateArray());
        Assert.Contains("<technical>", musicXml, StringComparison.Ordinal);
        Assert.Contains("e|", tab, StringComparison.Ordinal);
        Assert.Equal(0, Factory.Omr.Calls);
    }

    [Fact]
    public async Task Converting_a_pdf_runs_recognition_first()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId, "ode-to-joy-piano.pdf");
        Factory.Omr.Recognize = _ => new OmrResult(Samples.Read("ode-to-joy-piano.musicxml"), ["The PDF was recognised as 2 separate movements; only the first was converted."]);

        var job = await ConvertAndWaitAsync(projectId, sheetId);

        Assert.Equal("completed", job.GetProperty("status").GetString());
        Assert.Equal(1, Factory.Omr.Calls);
        Assert.Contains(job.GetProperty("report").GetProperty("warnings").EnumerateArray(), w => w.GetProperty("code").GetString() == "omr");
    }

    [Fact]
    public async Task A_recognition_failure_is_reported_on_the_job()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId, "ode-to-joy-piano.pdf");
        Factory.Omr.Recognize = _ => throw new OmrException("No music could be recognised in this PDF.");

        var job = await ConvertAndWaitAsync(projectId, sheetId);

        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal("No music could be recognised in this PDF.", job.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Pdf_conversion_is_refused_up_front_when_recognition_is_unavailable()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId, "ode-to-joy-piano.pdf");
        Factory.Omr.IsAvailable = false;

        var response = await Client.PostAsJsonAsync($"/api/conversions/{projectId}", new { sheetId });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("Audiveris", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"capo\": 20}", "Capo")]
    [InlineData("{\"tuning\": \"banjo\"}", "tuning")]
    [InlineData("{\"difficulty\": \"impossible\"}", "difficulty")]
    [InlineData("{\"transpose\": 40}", "Transposition")]
    public async Task Invalid_settings_are_rejected_before_queueing(string settings, string expected)
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId);
        using var body = new StringContent($"{{\"sheetId\": \"{sheetId}\", \"settings\": {settings}}}", System.Text.Encoding.UTF8, "application/json");

        var response = await Client.PostAsync($"/api/conversions/{projectId}", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expected, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(await Client.GetFromJsonAsync<JsonElement[]>($"/api/conversions/{projectId}") ?? []);
    }

    [Fact]
    public async Task Converting_a_sheet_from_another_project_is_refused()
    {
        var first = await CreateProjectAsync();
        var second = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(first);

        var response = await Client.PostAsJsonAsync($"/api/conversions/{second}", new { sheetId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Conversions_are_listed_newest_first_with_their_settings()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId);
        await ConvertAndWaitAsync(projectId, sheetId, new { difficulty = "beginner" });
        await ConvertAndWaitAsync(projectId, sheetId, new { difficulty = "advanced", tuning = "drop-d" });

        var jobs = await Client.GetFromJsonAsync<JsonElement>($"/api/conversions/{projectId}");

        Assert.Equal(["advanced", "beginner"], jobs.EnumerateArray().Select(j => j.GetProperty("settings").GetProperty("difficulty").GetString()));
    }

    [Fact]
    public async Task Jobs_left_unfinished_by_a_restart_are_marked_failed()
    {
        var projectId = await CreateProjectAsync();
        var sheetId = await UploadSampleAsync(projectId);
        var store = (ProjectStore)Factory.Services.GetService(typeof(ProjectStore))!;
        var sheet = store.GetSheet(projectId, sheetId)!;
        var stuck = await store.CreateJobAsync(projectId, sheet, new ConversionSettings());

        var worker = (ConversionWorker)Factory.Services.GetService(typeof(ConversionWorker))!;
        await worker.StartAsync(CancellationToken.None);
        var job = await Client.GetFromJsonAsync<JsonElement>($"/api/conversions/{projectId}/{stuck.ConversionId}");

        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Contains("restarted", job.GetProperty("error").GetString(), StringComparison.Ordinal);
        await worker.StopAsync(CancellationToken.None);
    }
}
