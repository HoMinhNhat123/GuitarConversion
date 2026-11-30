using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;

namespace guitarConversionNamespace.Services;

public sealed record OmrResult(byte[] MusicXml, IReadOnlyList<string> Warnings);

/// <summary>Optical music recognition failed in a way the user can act on.</summary>
public sealed class OmrException(string message) : Exception(message);

public interface IOmrEngine
{
    bool IsAvailable { get; }

    string? UnavailableReason { get; }

    Task<OmrResult> RecognizeAsync(string pdfPath, string workDirectory, CancellationToken cancellationToken);
}

public sealed class OmrOptions
{
    public string AudiverisPath { get; set; } = "/opt/audiveris/bin/Audiveris";

    public int TimeoutSeconds { get; set; } = 600;
}

/// <summary>
/// Runs Audiveris (https://github.com/Audiveris/audiveris) as a separate process to turn a PDF into MusicXML.
/// Arguments are passed as a list, never through a shell, and the PDF path is always one this server generated.
/// </summary>
public sealed class AudiverisOmrEngine(IOptions<OmrOptions> options, ILogger<AudiverisOmrEngine> logger) : IOmrEngine
{
    private const int MaxLogBytes = 256 * 1024;
    private readonly OmrOptions _options = options.Value;

    public bool IsAvailable => File.Exists(_options.AudiverisPath);

    public string? UnavailableReason => IsAvailable
        ? null
        : "PDF recognition needs Audiveris, which is not installed on this server. Run the app with Docker (docker compose up) or upload a MusicXML file instead.";

    public async Task<OmrResult> RecognizeAsync(string pdfPath, string workDirectory, CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            throw new OmrException(UnavailableReason!);
        }

        var output = Directory.CreateDirectory(Path.Combine(workDirectory, "omr")).FullName;
        var home = Directory.CreateDirectory(Path.Combine(workDirectory, "omr-home")).FullName;
        var start = new ProcessStartInfo(_options.AudiverisPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-batch", "-export", "-output", output, pdfPath })
        {
            start.ArgumentList.Add(argument);
        }

        // Keep Audiveris' settings and caches inside the job folder instead of the service account's home.
        start.Environment["HOME"] = home;
        start.Environment["XDG_CONFIG_HOME"] = Path.Combine(home, "config");
        start.Environment["XDG_DATA_HOME"] = Path.Combine(home, "data");
        start.Environment["XDG_CACHE_HOME"] = Path.Combine(home, "cache");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        using var process = Process.Start(start) ?? throw new OmrException("Audiveris could not be started.");
        var log = new StringBuilder();
        var stdout = Capture(process.StandardOutput, log);
        var stderr = Capture(process.StandardError, log);

        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new OmrException($"Recognition took longer than {_options.TimeoutSeconds / 60} minutes and was stopped. Try a shorter PDF.");
        }
        finally
        {
            await File.WriteAllTextAsync(Path.Combine(workDirectory, "omr.log"), log.ToString(), CancellationToken.None);
        }

        var scores = Directory.EnumerateFiles(output, "*.mxl", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        logger.LogInformation("Audiveris exited with {ExitCode} and produced {Count} score(s) for {Pdf}", process.ExitCode, scores.Count, Path.GetFileName(pdfPath));
        if (scores.Count == 0)
        {
            throw new OmrException("No music could be recognised in this PDF. Clear, printed scores scanned at 300 dpi work best; a MusicXML export from your notation program is the most reliable input.");
        }

        var warnings = new List<string>();
        if (scores.Count > 1)
        {
            warnings.Add($"The PDF was recognised as {scores.Count} separate movements; only the first was converted.");
        }

        return new OmrResult(await File.ReadAllBytesAsync(scores[0], cancellationToken), warnings);
    }

    private static async Task Capture(StreamReader reader, StringBuilder log)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (log)
            {
                if (log.Length < MaxLogBytes)
                {
                    log.AppendLine(line);
                }
            }
        }
    }
}
