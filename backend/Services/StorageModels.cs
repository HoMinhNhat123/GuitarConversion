using System.Text.Json.Serialization;
using GuitarConversion.Engine;

namespace guitarConversionNamespace.Services;

public sealed class StorageOptions
{
    /// <summary>Where projects are kept. Relative paths are resolved against the content root.</summary>
    public string Root { get; set; } = "../.GuitarConversion";

    public long MaxUploadBytes { get; set; } = 25 * 1024 * 1024;
}

public sealed record Project(string ProjectId, string Name, DateTimeOffset? CreatedAt = null);

[JsonConverter(typeof(JsonStringEnumConverter<SheetKind>))]
public enum SheetKind
{
    Pdf,
    MusicXml,
}

public sealed record Sheet(string FileId, string FileName, SheetKind Kind, long Size, DateTimeOffset? UploadedAt);

[JsonConverter(typeof(JsonStringEnumConverter<ConversionStatus>))]
public enum ConversionStatus
{
    Queued,
    Recognizing,
    Arranging,
    Completed,
    Failed,
}

public sealed record ConversionSettings(
    string Tuning = "standard",
    int Capo = 0,
    string Difficulty = "intermediate",
    int? Transpose = null,
    bool AllowKeyChange = false);

public sealed record ConversionJob(
    string ConversionId,
    string ProjectId,
    string SheetId,
    string SheetName,
    ConversionSettings Settings,
    ConversionStatus Status,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ConversionReport? Report = null)
{
    public bool IsFinished => Status is ConversionStatus.Completed or ConversionStatus.Failed;
}

/// <summary>A problem with the user's input. The message is written for end users.</summary>
public sealed class UserInputException(string message) : Exception(message);
