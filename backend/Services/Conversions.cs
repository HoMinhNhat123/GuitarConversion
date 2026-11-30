using System.Threading.Channels;
using GuitarConversion.Engine;
using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;

namespace guitarConversionNamespace.Services;

public sealed record ConversionWorkItem(string ProjectId, string ConversionId);

public sealed class ConversionQueue
{
    private readonly Channel<ConversionWorkItem> _channel = Channel.CreateBounded<ConversionWorkItem>(new BoundedChannelOptions(500)
    {
        FullMode = BoundedChannelFullMode.Wait,
    });

    public ValueTask EnqueueAsync(ConversionWorkItem item, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(item, cancellationToken);

    public IAsyncEnumerable<ConversionWorkItem> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public static class ConversionSettingsMapper
{
    public static ArrangementOptions ToOptions(ConversionSettings settings)
    {
        var tuning = GuitarTuning.Find(settings.Tuning) ?? throw new UserInputException($"Unknown tuning '{settings.Tuning}'.");
        if (!Enum.TryParse<Difficulty>(settings.Difficulty, ignoreCase: true, out var difficulty) || !Enum.IsDefined(difficulty))
        {
            throw new UserInputException($"Unknown difficulty '{settings.Difficulty}'.");
        }

        var options = new ArrangementOptions
        {
            Tuning = tuning,
            Capo = settings.Capo,
            Difficulty = difficulty,
            TransposeSemitones = settings.Transpose,
            AllowKeyChange = settings.AllowKeyChange,
        };

        try
        {
            options.Validate();
        }
        catch (ArgumentException ex)
        {
            throw new UserInputException(ex.Message);
        }

        return options;
    }
}

/// <summary>
/// Runs conversions in the background: recognition (for PDFs) can take minutes, which is far too long to hold an HTTP request open.
/// The job record on disk is the source of truth, and clients poll it.
/// </summary>
public sealed class ConversionWorker(
    ConversionQueue queue,
    ProjectStore store,
    IOmrEngine omr,
    ILogger<ConversionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan ArrangeTimeout = TimeSpan.FromMinutes(2);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // A job that was mid-flight when the process stopped will never finish; say so instead of leaving it spinning.
        foreach (var job in await store.ListUnfinishedJobsAsync())
        {
            await store.SaveJobAsync(job with
            {
                Status = ConversionStatus.Failed,
                Error = "The server restarted before this conversion finished. Please start it again.",
            });
        }

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in queue.ReadAllAsync(stoppingToken))
        {
            await ProcessAsync(item, stoppingToken);
        }
    }

    public async Task ProcessAsync(ConversionWorkItem item, CancellationToken stoppingToken)
    {
        var job = await store.GetJobAsync(item.ProjectId, item.ConversionId);
        if (job is null || job.IsFinished)
        {
            return;
        }

        var directory = store.ConversionDirectory(job.ProjectId, job.ConversionId);
        try
        {
            var options = ConversionSettingsMapper.ToOptions(job.Settings);
            var sheet = store.GetSheet(job.ProjectId, job.SheetId) ?? throw new UserInputException("The sheet for this conversion was deleted.");
            var sheetPath = store.SheetPath(job.ProjectId, job.SheetId)!;

            byte[] musicXml;
            var extraWarnings = new List<string>();
            if (sheet.Kind == SheetKind.Pdf)
            {
                job = await UpdateAsync(job with { Status = ConversionStatus.Recognizing });
                var recognised = await omr.RecognizeAsync(sheetPath, directory, stoppingToken);
                musicXml = recognised.MusicXml;
                extraWarnings.AddRange(recognised.Warnings);
                await File.WriteAllBytesAsync(Path.Combine(directory, "recognized.mxl"), musicXml, stoppingToken);
            }
            else
            {
                musicXml = await File.ReadAllBytesAsync(sheetPath, stoppingToken);
            }

            job = await UpdateAsync(job with { Status = ConversionStatus.Arranging });
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(ArrangeTimeout);
            var output = await Task.Run(() => GuitarConverter.Convert(musicXml, options, timeout.Token), timeout.Token);

            await File.WriteAllTextAsync(Path.Combine(directory, ProjectStore.ResultMusicXml), output.MusicXml, stoppingToken);
            await File.WriteAllTextAsync(Path.Combine(directory, ProjectStore.ResultTab), output.AsciiTab, stoppingToken);

            var report = output.Report with
            {
                Warnings = [.. extraWarnings.Select(w => new ScoreWarning("omr", w)), .. output.Report.Warnings],
            };
            await UpdateAsync(job with { Status = ConversionStatus.Completed, Report = report });
            logger.LogInformation("Conversion {ConversionId} completed: {Notes} notes", job.ConversionId, report.Stats.ArrangedNotes);
        }
        catch (Exception ex) when (ex is UserInputException or OmrException or ScoreFormatException)
        {
            await UpdateAsync(job with { Status = ConversionStatus.Failed, Error = ex.Message });
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            await UpdateAsync(job with { Status = ConversionStatus.Failed, Error = "Arranging took too long and was stopped. Try a shorter score or a lower difficulty." });
        }
        catch (OperationCanceledException)
        {
            // Shutting down; StartAsync marks the job as interrupted on the next run.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Conversion {ConversionId} failed unexpectedly", job.ConversionId);
            await UpdateAsync(job with { Status = ConversionStatus.Failed, Error = "Something went wrong while converting this sheet. Please try again." });
        }
    }

    private async Task<ConversionJob> UpdateAsync(ConversionJob job)
    {
        await store.SaveJobAsync(job);
        return job;
    }
}
