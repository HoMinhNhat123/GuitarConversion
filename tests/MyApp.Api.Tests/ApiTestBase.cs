using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyApp.Api.Tests;

public abstract class ApiTestBase : IDisposable
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    protected ApiTestBase()
    {
        Factory = new ApiFactory();
        Client = Factory.CreateClient();
    }

    protected ApiFactory Factory { get; }

    protected HttpClient Client { get; }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }

    protected async Task<string> CreateProjectAsync(string name = "Test project")
    {
        var response = await Client.PostAsJsonAsync("/api/newProject", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("projectId").GetString()!;
    }

    protected async Task<HttpResponseMessage> UploadAsync(string projectId, byte[] content, string fileName, string route = "newScore")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        return await Client.PostAsync($"/api/fileHandling/{projectId}/{route}", form);
    }

    protected async Task<string> UploadSampleAsync(string projectId, string sample = "ode-to-joy-piano.musicxml")
    {
        var response = await UploadAsync(projectId, Samples.Read(sample), sample, sample.EndsWith(".pdf", StringComparison.Ordinal) ? "newPdf" : "newScore");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fileId").GetString()!;
    }

    protected async Task<JsonElement> ConvertAndWaitAsync(string projectId, string sheetId, object? settings = null)
    {
        var start = await Client.PostAsJsonAsync($"/api/conversions/{projectId}", new { sheetId, settings });
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var job = await start.Content.ReadFromJsonAsync<JsonElement>();
        var id = job.GetProperty("conversionId").GetString();

        for (var attempt = 0; attempt < 200; attempt++)
        {
            job = await Client.GetFromJsonAsync<JsonElement>($"/api/conversions/{projectId}/{id}");
            if (job.GetProperty("status").GetString() is "completed" or "failed")
            {
                return job;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The conversion did not finish.");
    }
}
