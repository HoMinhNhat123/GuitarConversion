using System.Globalization;
using System.Text;

namespace GuitarConversion.Engine.Tests;

/// <summary>
/// Builds small MusicXML documents for tests. Notes are written as "pitch:duration" in quarter-note
/// units (divisions = 4), e.g. "C4:1 E4:0.5"; chords join pitches with '+', and "r" is a rest.
/// </summary>
internal sealed class ScoreBuilder
{
    private readonly List<string> _parts = [];
    private string _title = "Test";
    private int _fifths;
    private int _beats = 4;
    private int _beatType = 4;
    private double? _tempo;

    public ScoreBuilder Title(string title) { _title = title; return this; }

    public ScoreBuilder Key(int fifths) { _fifths = fifths; return this; }

    public ScoreBuilder Time(int beats, int beatType) { _beats = beats; _beatType = beatType; return this; }

    public ScoreBuilder Tempo(double bpm) { _tempo = bpm; return this; }

    /// <summary>Adds a part. Measures are separated by '|'; voices within a measure by ';'.</summary>
    public ScoreBuilder Part(string measures, string? attributesExtra = null)
    {
        var xml = new StringBuilder();
        var measureTexts = measures.Split('|', StringSplitOptions.TrimEntries);
        for (var m = 0; m < measureTexts.Length; m++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<measure number=\"{m + 1}\">");
            if (m == 0)
            {
                xml.Append(CultureInfo.InvariantCulture,
                    $"<attributes><divisions>4</divisions><key><fifths>{_fifths}</fifths></key><time><beats>{_beats}</beats><beat-type>{_beatType}</beat-type></time>{attributesExtra}</attributes>");
                if (_tempo is { } tempo)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<direction><sound tempo=\"{tempo}\"/></direction>");
                }
            }

            var voices = measureTexts[m].Split(';', StringSplitOptions.TrimEntries);
            for (var v = 0; v < voices.Length; v++)
            {
                var length = 0;
                foreach (var token in voices[v].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var (pitches, duration) = ParseToken(token);
                    length += duration;
                    for (var i = 0; i < pitches.Length; i++)
                    {
                        xml.Append("<note>");
                        if (i > 0)
                        {
                            xml.Append("<chord/>");
                        }

                        xml.Append(pitches[i] == "r" ? "<rest/>" : PitchXml(pitches[i]));
                        xml.Append(CultureInfo.InvariantCulture, $"<duration>{duration}</duration><voice>{v + 1}</voice></note>");
                    }
                }

                if (v < voices.Length - 1)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<backup><duration>{length}</duration></backup>");
                }
            }

            xml.Append("</measure>");
        }

        _parts.Add(xml.ToString());
        return this;
    }

    public string Build()
    {
        var partList = string.Concat(_parts.Select((_, i) => $"<score-part id=\"P{i + 1}\"><part-name>Part {i + 1}</part-name></score-part>"));
        var parts = string.Concat(_parts.Select((p, i) => $"<part id=\"P{i + 1}\">{p}</part>"));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
               "<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 4.0 Partwise//EN\" \"http://www.musicxml.org/dtds/partwise.dtd\">\n" +
               $"<score-partwise version=\"4.0\"><work><work-title>{_title}</work-title></work><part-list>{partList}</part-list>{parts}</score-partwise>";
    }

    public byte[] Bytes() => Encoding.UTF8.GetBytes(Build());

    private static (string[] Pitches, int Duration) ParseToken(string token)
    {
        var colon = token.LastIndexOf(':');
        var quarters = double.Parse(token[(colon + 1)..], CultureInfo.InvariantCulture);
        return (token[..colon].Split('+'), (int)Math.Round(quarters * 4));
    }

    private static string PitchXml(string name)
    {
        var step = name[0];
        var accidentals = name[1..].TakeWhile(c => c is '#' or 'b').ToArray();
        var alter = accidentals.Count(c => c == '#') - accidentals.Count(c => c == 'b');
        var octave = name[(1 + accidentals.Length)..];
        var alterXml = alter != 0 ? $"<alter>{alter}</alter>" : string.Empty;
        return $"<pitch><step>{step}</step>{alterXml}<octave>{octave}</octave></pitch>";
    }

    /// <summary>MIDI number for a name such as "C4", "F#3" or "Bb2".</summary>
    public static int Midi(string name)
    {
        var steps = new Dictionary<char, int> { ['C'] = 0, ['D'] = 2, ['E'] = 4, ['F'] = 5, ['G'] = 7, ['A'] = 9, ['B'] = 11 };
        var accidentals = name[1..].TakeWhile(c => c is '#' or 'b').ToArray();
        var alter = accidentals.Count(c => c == '#') - accidentals.Count(c => c == 'b');
        var octave = int.Parse(name[(1 + accidentals.Length)..], CultureInfo.InvariantCulture);
        return ((octave + 1) * 12) + steps[name[0]] + alter;
    }
}
