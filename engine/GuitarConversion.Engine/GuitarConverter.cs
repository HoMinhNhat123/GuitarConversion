using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;
using GuitarConversion.Engine.Output;

namespace GuitarConversion.Engine;

public sealed record ConversionReport(
    string Title,
    string Tuning,
    int Capo,
    string Difficulty,
    int Transposition,
    int Measures,
    ArrangementStats Stats,
    IReadOnlyList<ScoreWarning> Warnings,
    IReadOnlyList<PlayabilityIssue> PlayabilityIssues);

public sealed record ConversionOutput(string MusicXml, string AsciiTab, ConversionReport Report, GuitarArrangement Arrangement);

/// <summary>The engine's single entry point: score in, playable guitar MusicXML and a report out.</summary>
public static class GuitarConverter
{
    public static ConversionOutput Convert(byte[] musicXml, ArrangementOptions options, CancellationToken cancellationToken = default)
    {
        var score = MusicXmlReader.Read(musicXml);
        var arrangement = GuitarArranger.Arrange(score, options, cancellationToken);
        var issues = PlayabilityChecker.Check(arrangement);
        var report = new ConversionReport(
            score.Title,
            options.Tuning.Name,
            options.Capo,
            options.Difficulty.ToString().ToLowerInvariant(),
            arrangement.Transposition,
            score.Measures.Count,
            arrangement.Stats,
            arrangement.Warnings,
            issues);
        return new ConversionOutput(GuitarMusicXmlWriter.Write(arrangement), AsciiTabWriter.Write(arrangement), report, arrangement);
    }
}
