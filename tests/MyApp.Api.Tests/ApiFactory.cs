using guitarConversionNamespace.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MyApp.Api.Tests;

/// <summary>Hosts the real API in memory, with its own empty storage folder and a scriptable OMR engine.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "gc-tests-" + Guid.NewGuid().ToString("N"));

    public FakeOmrEngine Omr { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(StorageRoot);
        builder.UseEnvironment("Testing");
        builder.UseSetting("Storage:Root", StorageRoot);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IOmrEngine>();
            services.AddSingleton<IOmrEngine>(Omr);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }
}

public sealed class FakeOmrEngine : IOmrEngine
{
    public bool IsAvailable { get; set; } = true;

    public string? UnavailableReason => IsAvailable ? null : "Audiveris is not installed in this test.";

    public Func<string, OmrResult> Recognize { get; set; } = _ => new OmrResult(Samples.Read("ode-to-joy-piano.musicxml"), []);

    public int Calls { get; private set; }

    public Task<OmrResult> RecognizeAsync(string pdfPath, string workDirectory, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Recognize(pdfPath));
    }
}

public static class Samples
{
    public static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Samples", name));
}
