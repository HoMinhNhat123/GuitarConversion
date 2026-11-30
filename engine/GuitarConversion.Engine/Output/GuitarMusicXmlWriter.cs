using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Output;

/// <summary>
/// Writes an arrangement as MusicXML: one guitar staff (treble clef, sounding an octave lower)
/// carrying the tuning, and an explicit string and fret on every note.
/// alphaTab, MuseScore and Guitar Pro all read that as notation with linked tablature.
/// </summary>
public static class GuitarMusicXmlWriter
{
    private const string Software = "GuitarConversion";

    public static string Write(GuitarArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var score = arrangement.Source;
        var part = new XElement("part", new XAttribute("id", "P1"));

        int? previousFifths = null;
        (int, int)? previousTime = null;
        foreach (var measure in score.Measures)
        {
            var fifths = arrangement.Transposition % 12 == 0
                ? measure.Fifths
                : PitchSpeller.TransposeFifths(measure.Fifths, arrangement.Transposition);
            var element = new XElement("measure", new XAttribute("number", measure.Number));
            if (measure.Index == 0 && measure.Length < measure.Beats * 4L * score.TicksPerQuarter / measure.BeatType)
            {
                element.Add(new XAttribute("implicit", "yes"));
            }

            AddLeftBarline(element, measure);
            if (measure.Index == 0 || fifths != previousFifths || (measure.Beats, measure.BeatType) != previousTime)
            {
                element.Add(Attributes(arrangement, measure, fifths, first: measure.Index == 0));
            }

            if (measure.Index == 0)
            {
                element.Add(Tempo(score.Tempo));
            }

            AddVoices(element, arrangement, measure, fifths);
            AddRightBarline(element, measure);
            part.Add(element);
            previousFifths = fifths;
            previousTime = (measure.Beats, measure.BeatType);
        }

        var title = score.Title == "Untitled" ? "Guitar arrangement" : $"{score.Title} (guitar)";
        var document = new XDocument(
            new XDocumentType("score-partwise", "-//Recordare//DTD MusicXML 4.0 Partwise//EN", "http://www.musicxml.org/dtds/partwise.dtd", null),
            new XElement("score-partwise",
                new XAttribute("version", "4.0"),
                new XElement("work", new XElement("work-title", title)),
                new XElement("identification", new XElement("encoding", new XElement("software", Software))),
                new XElement("part-list",
                    new XElement("score-part",
                        new XAttribute("id", "P1"),
                        new XElement("part-name", "Guitar"),
                        new XElement("score-instrument", new XAttribute("id", "P1-I1"), new XElement("instrument-name", "Acoustic Guitar (nylon)")),
                        new XElement("midi-instrument",
                            new XAttribute("id", "P1-I1"),
                            new XElement("midi-channel", 1),
                            new XElement("midi-program", 25)))),
                part));

        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static XElement Attributes(GuitarArrangement arrangement, MeasureInfo measure, int fifths, bool first)
    {
        var attributes = new XElement("attributes");
        if (first)
        {
            attributes.Add(new XElement("divisions", arrangement.Source.TicksPerQuarter));
        }

        attributes.Add(new XElement("key", new XElement("fifths", fifths)));
        attributes.Add(new XElement("time", new XElement("beats", measure.Beats), new XElement("beat-type", measure.BeatType)));
        if (!first)
        {
            return attributes;
        }

        attributes.Add(new XElement("clef",
            new XElement("sign", "G"),
            new XElement("line", 2),
            new XElement("clef-octave-change", -1)));

        // One line per string: importers such as alphaTab map staff-tuning lines onto the tab using this count.
        var strings = arrangement.Options.Tuning.Strings;
        var details = new XElement("staff-details", new XElement("staff-lines", strings.Count));
        for (var i = 0; i < strings.Count; i++)
        {
            var spelled = PitchSpeller.Spell(strings[i], 0);
            var tuning = new XElement("staff-tuning", new XAttribute("line", i + 1), new XElement("tuning-step", spelled.Step.ToString()));
            if (spelled.Alter != 0)
            {
                tuning.Add(new XElement("tuning-alter", spelled.Alter));
            }

            tuning.Add(new XElement("tuning-octave", spelled.Octave));
            details.Add(tuning);
        }

        if (arrangement.Options.Capo > 0)
        {
            details.Add(new XElement("capo", arrangement.Options.Capo));
        }

        attributes.Add(details);
        return attributes;
    }

    private static XElement Tempo(double tempo)
    {
        var bpm = Math.Round(tempo).ToString(CultureInfo.InvariantCulture);
        return new XElement("direction",
            new XAttribute("placement", "above"),
            new XElement("direction-type",
                new XElement("metronome",
                    new XElement("beat-unit", "quarter"),
                    new XElement("per-minute", bpm))),
            new XElement("sound", new XAttribute("tempo", bpm)));
    }

    private static void AddLeftBarline(XElement element, MeasureInfo measure)
    {
        if (!measure.RepeatForward && measure.EndingNumber is null)
        {
            return;
        }

        var barline = new XElement("barline", new XAttribute("location", "left"));
        if (measure.RepeatForward)
        {
            barline.Add(new XElement("bar-style", "heavy-light"));
        }

        if (measure.EndingNumber is not null)
        {
            barline.Add(new XElement("ending", new XAttribute("number", measure.EndingNumber), new XAttribute("type", "start")));
        }

        if (measure.RepeatForward)
        {
            barline.Add(new XElement("repeat", new XAttribute("direction", "forward")));
        }

        element.Add(barline);
    }

    private static void AddRightBarline(XElement element, MeasureInfo measure)
    {
        if (measure.RepeatBackwardTimes is null && measure.EndingStopType is null)
        {
            return;
        }

        var barline = new XElement("barline", new XAttribute("location", "right"));
        if (measure.RepeatBackwardTimes is not null)
        {
            barline.Add(new XElement("bar-style", "light-heavy"));
        }

        if (measure.EndingStopType is not null)
        {
            barline.Add(new XElement("ending", new XAttribute("number", measure.EndingNumber ?? "1"), new XAttribute("type", measure.EndingStopType)));
        }

        if (measure.RepeatBackwardTimes is { } times)
        {
            barline.Add(new XElement("repeat", new XAttribute("direction", "backward"), new XAttribute("times", times)));
        }

        element.Add(barline);
    }

    private sealed record Piece(GuitarNote Note, long Start, long End, bool TiedFromBefore, bool TiedAfter);

    private sealed record Group(long Start, long End, IReadOnlyList<Piece> Pieces)
    {
        public bool HasMelody => Pieces.Any(p => p.Note.Role == NoteRole.Melody);
    }

    private static void AddVoices(XElement element, GuitarArrangement arrangement, MeasureInfo measure, int fifths)
    {
        var measureEnd = measure.Start + measure.Length;
        var groups = arrangement.Notes
            .Where(n => n.Start < measureEnd && n.End > measure.Start)
            .Select(n => new Piece(n, Math.Max(n.Start, measure.Start), Math.Min(n.End, measureEnd), n.Start < measure.Start, n.End > measureEnd))
            .GroupBy(p => (p.Start, p.End))
            .Select(g => new Group(g.Key.Start, g.Key.End, g.OrderByDescending(p => p.Note.Midi).ToList()))
            .OrderBy(g => g.Start)
            .ThenBy(g => g.HasMelody ? 0 : 1)
            .ToList();

        // Voice 1 carries the melody; other lines go to voices 2, 3... whenever their rhythm differs.
        var measureHasMelody = groups.Any(g => g.HasMelody);
        var voices = new List<List<Group>> { new() };
        var voiceEnds = new List<long> { measure.Start };
        foreach (var group in groups)
        {
            var order = Enumerable.Range(0, voices.Count).ToList();
            if (measureHasMelody && !group.HasMelody)
            {
                order = order.Skip(1).Append(0).ToList();
            }

            var target = order.FirstOrDefault(v => voiceEnds[v] <= group.Start, -1);
            if (target < 0)
            {
                voices.Add([]);
                voiceEnds.Add(measure.Start);
                target = voices.Count - 1;
            }

            voices[target].Add(group);
            voiceEnds[target] = group.End;
        }

        var multiVoice = voices.Count(v => v.Count > 0) > 1;
        long position = 0;
        for (var v = 0; v < voices.Count; v++)
        {
            if (v > 0 && voices[v].Count == 0)
            {
                continue;
            }

            if (position > 0)
            {
                element.Add(new XElement("backup", new XElement("duration", position)));
            }

            position = WriteVoice(element, arrangement, measure, voices[v], v + 1, fifths, multiVoice);
        }
    }

    /// <summary>Writes one voice and returns how far into the measure it reached.</summary>
    private static long WriteVoice(XElement element, GuitarArrangement arrangement, MeasureInfo measure, List<Group> groups, int voice, int fifths, bool multiVoice)
    {
        var tpq = arrangement.Source.TicksPerQuarter;
        var stem = !multiVoice ? null : voice == 1 ? "up" : "down";
        if (groups.Count == 0)
        {
            element.Add(new XElement("note",
                new XElement("rest", new XAttribute("measure", "yes")),
                new XElement("duration", measure.Length),
                new XElement("voice", voice)));
            return measure.Length;
        }

        var cursor = measure.Start;
        foreach (var group in groups)
        {
            if (group.Start > cursor)
            {
                AddRests(element, group.Start - cursor, tpq, voice);
            }

            var values = NoteValues.Decompose(group.End - group.Start, tpq);
            for (var i = 0; i < values.Count; i++)
            {
                for (var n = 0; n < group.Pieces.Count; n++)
                {
                    var piece = group.Pieces[n];
                    var tieStop = i > 0 || piece.TiedFromBefore;
                    var tieStart = i < values.Count - 1 || piece.TiedAfter;
                    element.Add(Note(piece.Note, values[i], voice, fifths, chord: n > 0, tieStop, tieStart, stem));
                }
            }

            cursor = group.End;
        }

        // The first voice always fills the bar, which keeps every importer's measure arithmetic happy.
        var measureEnd = measure.Start + measure.Length;
        if (voice == 1 && cursor < measureEnd)
        {
            AddRests(element, measureEnd - cursor, tpq, voice);
            cursor = measureEnd;
        }

        return cursor - measure.Start;
    }

    private static void AddRests(XElement element, long ticks, int ticksPerQuarter, int voice)
    {
        foreach (var value in NoteValues.Decompose(ticks, ticksPerQuarter))
        {
            var rest = new XElement("note", new XElement("rest"), new XElement("duration", value.Ticks), new XElement("voice", voice));
            AddValue(rest, value);
            element.Add(rest);
        }
    }

    private static XElement Note(GuitarNote note, NoteValue value, int voice, int fifths, bool chord, bool tieStop, bool tieStart, string? stem)
    {
        var spelled = PitchSpeller.Spell(note.Midi, fifths);
        var pitch = new XElement("pitch", new XElement("step", spelled.Step.ToString()));
        if (spelled.Alter != 0)
        {
            pitch.Add(new XElement("alter", spelled.Alter));
        }

        pitch.Add(new XElement("octave", spelled.Octave));

        var element = new XElement("note");
        if (chord)
        {
            element.Add(new XElement("chord"));
        }

        element.Add(pitch, new XElement("duration", value.Ticks));
        if (tieStop)
        {
            element.Add(new XElement("tie", new XAttribute("type", "stop")));
        }

        if (tieStart)
        {
            element.Add(new XElement("tie", new XAttribute("type", "start")));
        }

        element.Add(new XElement("voice", voice));
        AddValue(element, value);
        if (stem is not null)
        {
            element.Add(new XElement("stem", stem));
        }

        var notations = new XElement("notations");
        if (tieStop)
        {
            notations.Add(new XElement("tied", new XAttribute("type", "stop")));
        }

        if (tieStart)
        {
            notations.Add(new XElement("tied", new XAttribute("type", "start")));
        }

        notations.Add(new XElement("technical", new XElement("string", note.String), new XElement("fret", note.Fret)));
        element.Add(notations);
        return element;
    }

    private static void AddValue(XElement note, NoteValue value)
    {
        note.Add(new XElement("type", value.Type));
        for (var d = 0; d < value.Dots; d++)
        {
            note.Add(new XElement("dot"));
        }

        if (value.IsTuplet)
        {
            note.Add(new XElement("time-modification",
                new XElement("actual-notes", value.ActualNotes),
                new XElement("normal-notes", value.NormalNotes)));
        }
    }
}
