using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GuitarConversion.Engine.Music;
using Microsoft.Extensions.Options;

namespace guitarConversionNamespace.Services;

/// <summary>
/// File-system storage, compatible with the original layout:
/// <c>{root}/{projectId}/package.json</c> plus <c>pdf_files/</c>, <c>score_files/</c> and <c>conversions/</c>.
/// Every id that reaches a path is parsed as a GUID first, so request input can never steer a path.
/// </summary>
public sealed partial class ProjectStore
{
    public const string ProjectFile = "package.json";
    private const string PdfFolder = "pdf_files";
    private const string ScoreFolder = "score_files";
    private const string ConversionFolder = "conversions";
    private const string JobFile = "job.json";
    public const string ResultMusicXml = "result.musicxml";
    public const string ResultTab = "result.txt";
    public const int MaxNameLength = 80;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private readonly ILogger<ProjectStore> _logger;

    public ProjectStore(IOptions<StorageOptions> options, IHostEnvironment environment, ILogger<ProjectStore> logger)
    {
        _logger = logger;
        Options = options.Value;
        Root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, Options.Root));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public StorageOptions Options { get; }

    // ---------- projects ----------

    public async Task<Project> CreateProjectAsync(string? name)
    {
        var id = Guid.NewGuid().ToString();
        var project = new Project(id, CleanName(name) ?? "Untitled project", DateTimeOffset.UtcNow);
        Directory.CreateDirectory(ProjectDirectory(id));
        await WriteAtomicAsync(Path.Combine(ProjectDirectory(id), ProjectFile), JsonSerializer.Serialize(project, Json));
        return project;
    }

    public async Task<IReadOnlyList<Project>> ListProjectsAsync()
    {
        var projects = new List<Project>();
        foreach (var folder in Directory.EnumerateDirectories(Root))
        {
            // Folders that are not valid projects (old experiments, stray files) are skipped rather than failing the whole list.
            if (Guid.TryParse(Path.GetFileName(folder), out var id) && await GetProjectAsync(id.ToString()) is { } project)
            {
                projects.Add(project);
            }
        }

        return projects.OrderByDescending(p => p.CreatedAt ?? DateTimeOffset.MinValue).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<Project?> GetProjectAsync(string projectId)
    {
        if (!TryProjectDirectory(projectId, out var directory))
        {
            return null;
        }

        var file = Path.Combine(directory, ProjectFile);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            var project = JsonSerializer.Deserialize<Project>(await File.ReadAllTextAsync(file), Json);
            return project is null ? null : project with { ProjectId = Path.GetFileName(directory) };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Skipping project {ProjectId}: its metadata is not valid JSON", projectId);
            return null;
        }
    }

    public async Task<Project?> RenameProjectAsync(string projectId, string? name)
    {
        var clean = CleanName(name) ?? throw new UserInputException("A project name cannot be empty.");
        using var _ = await LockAsync(projectId);
        var project = await GetProjectAsync(projectId);
        if (project is null)
        {
            return null;
        }

        var renamed = project with { Name = clean };
        await WriteAtomicAsync(Path.Combine(ProjectDirectory(project.ProjectId), ProjectFile), JsonSerializer.Serialize(renamed, Json));
        return renamed;
    }

    public async Task<bool> DeleteProjectAsync(string projectId)
    {
        if (await GetProjectAsync(projectId) is not { } project)
        {
            return false;
        }

        Directory.Delete(ProjectDirectory(project.ProjectId), recursive: true);
        return true;
    }

    // ---------- sheets ----------

    public async Task<Sheet> AddSheetAsync(string projectId, string? originalName, Stream content, long length)
    {
        if (length <= 0)
        {
            throw new UserInputException("The file is empty.");
        }

        if (length > Options.MaxUploadBytes)
        {
            throw new UserInputException($"Files can be at most {Options.MaxUploadBytes / (1024 * 1024)} MB.");
        }

        var bytes = new byte[length];
        await content.ReadExactlyAsync(bytes);
        var kind = DetectKind(originalName, bytes);
        var extension = kind == SheetKind.Pdf ? ".pdf" : IsZip(bytes) ? ".mxl" : ".musicxml";

        if (kind == SheetKind.MusicXml)
        {
            try
            {
                // Reject anything the converter could not use now, rather than at conversion time.
                MusicXmlReader.Read(bytes);
            }
            catch (ScoreFormatException ex)
            {
                throw new UserInputException(ex.Message);
            }
        }

        var fileId = Guid.NewGuid() + extension;
        var folder = Path.Combine(ProjectDirectory(projectId), kind == SheetKind.Pdf ? PdfFolder : ScoreFolder);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, fileId), bytes);

        var sheet = new Sheet(fileId, CleanFileName(originalName) ?? fileId, kind, length, DateTimeOffset.UtcNow);
        await WriteAtomicAsync(Path.Combine(folder, fileId + ".json"), JsonSerializer.Serialize(sheet, Json));
        return sheet;
    }

    public IReadOnlyList<Sheet> ListSheets(string projectId)
    {
        var sheets = new List<Sheet>();
        foreach (var folder in new[] { PdfFolder, ScoreFolder })
        {
            var directory = Path.Combine(ProjectDirectory(projectId), folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (GetSheet(projectId, Path.GetFileName(file)) is { } sheet)
                {
                    sheets.Add(sheet);
                }
            }
        }

        return sheets.OrderByDescending(s => s.UploadedAt ?? DateTimeOffset.MinValue).ToList();
    }

    public Sheet? GetSheet(string projectId, string fileId)
    {
        var path = SheetPath(projectId, fileId);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        var kind = fileId.EndsWith(".pdf", StringComparison.Ordinal) ? SheetKind.Pdf : SheetKind.MusicXml;
        var metadata = path + ".json";
        if (File.Exists(metadata))
        {
            try
            {
                if (JsonSerializer.Deserialize<Sheet>(File.ReadAllText(metadata), Json) is { } saved)
                {
                    return saved with { FileId = fileId, Kind = kind };
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Ignoring unreadable metadata for sheet {FileId}", fileId);
            }
        }

        // PDFs uploaded before metadata existed.
        var info = new FileInfo(path);
        return new Sheet(fileId, $"Sheet {fileId[..8]}{Path.GetExtension(fileId)}", kind, info.Length, info.LastWriteTimeUtc);
    }

    /// <summary>The path of a stored sheet, or null when the id is not one this store could have issued.</summary>
    public string? SheetPath(string projectId, string fileId)
    {
        if (!TryProjectDirectory(projectId, out var directory))
        {
            return null;
        }

        var match = SheetIdPattern().Match(fileId);
        if (!match.Success || !Guid.TryParse(match.Groups["id"].Value, out _))
        {
            return null;
        }

        var folder = match.Groups["ext"].Value == "pdf" ? PdfFolder : ScoreFolder;
        return Path.Combine(directory, folder, fileId);
    }

    // ---------- conversions ----------

    public async Task<ConversionJob> CreateJobAsync(string projectId, Sheet sheet, ConversionSettings settings)
    {
        var now = DateTimeOffset.UtcNow;
        var job = new ConversionJob(Guid.NewGuid().ToString(), projectId, sheet.FileId, sheet.FileName, settings, ConversionStatus.Queued, null, now, now);
        Directory.CreateDirectory(ConversionDirectory(projectId, job.ConversionId));
        await SaveJobAsync(job);
        return job;
    }

    public async Task SaveJobAsync(ConversionJob job)
    {
        var path = Path.Combine(ConversionDirectory(job.ProjectId, job.ConversionId), JobFile);
        await WriteAtomicAsync(path, JsonSerializer.Serialize(job with { UpdatedAt = DateTimeOffset.UtcNow }, Json));
    }

    public async Task<ConversionJob?> GetJobAsync(string projectId, string conversionId)
    {
        if (!TryProjectDirectory(projectId, out _) || !Guid.TryParse(conversionId, out var id))
        {
            return null;
        }

        var path = Path.Combine(ConversionDirectory(projectId, id.ToString()), JobFile);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ConversionJob>(await File.ReadAllTextAsync(path), Json);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Unreadable conversion record {ConversionId}", conversionId);
            return null;
        }
    }

    public async Task<IReadOnlyList<ConversionJob>> ListJobsAsync(string projectId)
    {
        var directory = Path.Combine(ProjectDirectory(projectId), ConversionFolder);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var jobs = new List<ConversionJob>();
        foreach (var folder in Directory.EnumerateDirectories(directory))
        {
            if (await GetJobAsync(projectId, Path.GetFileName(folder)) is { } job)
            {
                jobs.Add(job);
            }
        }

        return jobs.OrderByDescending(j => j.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<ConversionJob>> ListUnfinishedJobsAsync()
    {
        var unfinished = new List<ConversionJob>();
        foreach (var project in await ListProjectsAsync())
        {
            unfinished.AddRange((await ListJobsAsync(project.ProjectId)).Where(j => !j.IsFinished));
        }

        return unfinished;
    }

    public string ConversionDirectory(string projectId, string conversionId) =>
        Path.Combine(ProjectDirectory(projectId), ConversionFolder, Guid.Parse(conversionId).ToString());

    // ---------- helpers ----------

    public bool ProjectExists(string projectId) =>
        TryProjectDirectory(projectId, out var directory) && File.Exists(Path.Combine(directory, ProjectFile));

    private string ProjectDirectory(string projectId) => Path.Combine(Root, Guid.Parse(projectId).ToString());

    private bool TryProjectDirectory(string projectId, out string directory)
    {
        directory = string.Empty;
        if (!Guid.TryParse(projectId, out var id))
        {
            return false;
        }

        directory = Path.Combine(Root, id.ToString());
        return Directory.Exists(directory);
    }

    private async Task<IDisposable> LockAsync(string key)
    {
        var semaphore = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync();
        return new Releaser(semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }

    /// <summary>Writes to a temporary file and renames it, so readers never see half a file.</summary>
    private static async Task WriteAtomicAsync(string path, string content)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllTextAsync(temporary, content, new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    private static SheetKind DetectKind(string? fileName, byte[] bytes)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
        if (head.Contains("%PDF-", StringComparison.Ordinal))
        {
            return SheetKind.Pdf;
        }

        if (extension is ".mxl" or ".musicxml" or ".xml" && (IsZip(bytes) || LooksLikeXml(bytes)))
        {
            return SheetKind.MusicXml;
        }

        throw new UserInputException("Upload a PDF of sheet music or a MusicXML file (.musicxml, .xml or .mxl).");
    }

    private static bool IsZip(byte[] bytes) => bytes.Length > 4 && bytes[0] == 'P' && bytes[1] == 'K' && bytes[2] == 3 && bytes[3] == 4;

    private static bool LooksLikeXml(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256)).TrimStart('﻿', ' ', '\t', '\r', '\n');
        return text.StartsWith('<');
    }

    public static string? CleanName(string? name)
    {
        var cleaned = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? null : cleaned.Length > MaxNameLength ? cleaned[..MaxNameLength] : cleaned;
    }

    private static string? CleanFileName(string? name) => CleanName(Path.GetFileName(name ?? string.Empty));

    [GeneratedRegex("^(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\\.(?<ext>pdf|musicxml|mxl)$")]
    private static partial Regex SheetIdPattern();
}
