using System.Globalization;
using System.Text;
using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Output;

/// <summary>Writes plain-text tablature, the format guitarists paste into forums and chat.</summary>
public static class AsciiTabWriter
{
    private const int MeasuresPerLine = 4;

    public static string Write(GuitarArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var options = arrangement.Options;
        var strings = arrangement.StringCount;
        var output = new StringBuilder();
        output.AppendLine(arrangement.Source.Title == "Untitled" ? "Guitar arrangement" : arrangement.Source.Title);
        output.AppendLine(CultureInfo.InvariantCulture, $"Tuning: {options.Tuning.Name}{(options.Capo > 0 ? $", capo {options.Capo}" : string.Empty)}");
        output.AppendLine();

        var names = Enumerable.Range(1, strings)
            .Select(s => PitchSpeller.Spell(options.Tuning.Strings[strings - s], 0))
            .Select(p => p.Step.ToString() + (p.Alter < 0 ? "b" : p.Alter > 0 ? "#" : string.Empty))
            .Select((n, i) => i == 0 ? n.ToLowerInvariant() : n)
            .ToArray();
        var width = names.Max(n => n.Length);

        foreach (var line in arrangement.Source.Measures.Chunk(MeasuresPerLine))
        {
            var rows = names.Select(n => new StringBuilder(n.PadRight(width) + "|")).ToArray();
            foreach (var measure in line)
            {
                var end = measure.Start + measure.Length;
                foreach (var onset in arrangement.Notes.Where(n => n.Start >= measure.Start && n.Start < end).GroupBy(n => n.Start).OrderBy(g => g.Key))
                {
                    var column = onset.Max(n => n.Fret.ToString(CultureInfo.InvariantCulture).Length);
                    for (var s = 0; s < strings; s++)
                    {
                        var note = onset.FirstOrDefault(n => n.String == s + 1);
                        var text = note is null ? new string('-', column) : note.Fret.ToString(CultureInfo.InvariantCulture).PadLeft(column, '-');
                        rows[s].Append('-').Append(text);
                    }
                }

                foreach (var row in rows)
                {
                    row.Append("-|");
                }
            }

            foreach (var row in rows)
            {
                output.AppendLine(row.ToString());
            }

            output.AppendLine();
        }

        return output.ToString();
    }
}
