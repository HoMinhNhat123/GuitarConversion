using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Tests;

internal static class TestScores
{
    public static GuitarArrangement Arrange(ScoreBuilder builder, ArrangementOptions? options = null) =>
        GuitarArranger.Arrange(MusicXmlReader.Read(builder.Bytes()), options ?? new ArrangementOptions());

    public static byte[] Sample(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Samples", name));

    /// <summary>A random but musically shaped score: a melody over a bass line with occasional chords.</summary>
    public static ParsedScore Random(int seed, int measures = 8)
    {
        var random = new Random(seed);
        const int tpq = 4;
        var notes = new List<SourceNote>();
        var melody = 64 + random.Next(-5, 8);
        var measureInfos = new List<MeasureInfo>();
        for (var m = 0; m < measures; m++)
        {
            var start = m * 4L * tpq;
            measureInfos.Add(new MeasureInfo(m, (m + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), start, 4 * tpq, 4, 4, 0));
            var t = start;
            while (t < start + (4 * tpq))
            {
                var duration = new[] { 2L, 4, 4, 8 }[random.Next(4)];
                duration = Math.Min(duration, start + (4 * tpq) - t);
                melody = Math.Clamp(melody + random.Next(-4, 5), 50, 86);
                notes.Add(new SourceNote(melody, t, duration, 0, 1, 1));
                if (random.NextDouble() < 0.25)
                {
                    notes.Add(new SourceNote(melody - random.Next(3, 9), t, duration, 0, 1, 1));
                }

                t += duration;
            }

            var bass = 36 + random.Next(0, 14);
            notes.Add(new SourceNote(bass, start, 8, 0, 2, 2));
            notes.Add(new SourceNote(bass + 7, start + 8, 8, 0, 2, 2));
            if (random.NextDouble() < 0.5)
            {
                notes.Add(new SourceNote(bass + 16, start + 8, 8, 0, 2, 2));
            }
        }

        notes.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Midi.CompareTo(b.Midi));
        return new ParsedScore("Random", tpq, 100, measureInfos, notes, []);
    }
}
