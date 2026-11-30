using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GuitarConversion.Engine.Music;

/// <summary>
/// Reads partwise or timewise MusicXML, plain or compressed (.mxl), into a <see cref="ParsedScore"/>.
/// Input is untrusted, and OMR output is often imperfect, so structural problems become warnings
/// wherever a usable score can still be produced.
/// </summary>
public static class MusicXmlReader
{
    private const long MaxDecompressedBytes = 64 * 1024 * 1024;
    private const int MaxArchiveEntries = 256;
    private const long MaxTicksPerQuarter = 1_000_000;
    private const double DefaultTempo = 100;

    public static ParsedScore Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Parse(IsZip(content) ? ExtractFromMxl(content) : content);
    }

    private static bool IsZip(byte[] content) =>
        content.Length > 4 && content[0] == 'P' && content[1] == 'K' && content[2] == 3 && content[3] == 4;

    private static byte[] ExtractFromMxl(byte[] content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            if (archive.Entries.Count > MaxArchiveEntries)
            {
                throw new ScoreFormatException("The .mxl archive contains too many files.");
            }

            var entry = FindRootEntry(archive)
                ?? throw new ScoreFormatException("The .mxl archive does not contain a MusicXML score.");
            return ReadLimited(entry);
        }
        catch (InvalidDataException ex)
        {
            throw new ScoreFormatException("The .mxl file is not a valid archive.", ex);
        }
    }

    private static ZipArchiveEntry? FindRootEntry(ZipArchive archive)
    {
        var container = archive.GetEntry("META-INF/container.xml");
        if (container is not null)
        {
            var document = LoadXml(ReadLimited(container));
            var fullPath = document.Descendants("rootfile").FirstOrDefault()?.Attribute("full-path")?.Value;
            if (fullPath is not null && archive.GetEntry(fullPath) is { } root)
            {
                return root;
            }
        }

        return archive.Entries.FirstOrDefault(e =>
            !e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
            (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
             e.FullName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Reads a zip entry, enforcing the limit on real output so a forged header cannot bypass it.</summary>
    private static byte[] ReadLimited(ZipArchiveEntry entry)
    {
        using var input = entry.Open();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > MaxDecompressedBytes)
            {
                throw new ScoreFormatException("The .mxl archive is too large once decompressed.");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private static XDocument LoadXml(byte[] content)
    {
        // MusicXML files normally carry a DOCTYPE, so DTDs cannot be rejected outright.
        // Ignoring them with no resolver blocks external entities (XXE) and entity expansion.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = MaxDecompressedBytes,
        };

        try
        {
            using var stream = new MemoryStream(content);
            using var reader = XmlReader.Create(stream, settings);
            return XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new ScoreFormatException("The file is not valid MusicXML.", ex);
        }
    }

    private static ParsedScore Parse(byte[] content)
    {
        var root = LoadXml(content).Root ?? throw new ScoreFormatException("The file is empty.");
        var parts = ReadPartMeasures(root);
        if (parts.Count == 0 || parts.All(p => p.Count == 0))
        {
            throw new ScoreFormatException("The score does not contain any measures.");
        }

        var ticksPerQuarter = ComputeTicksPerQuarter(parts);
        var warnings = new List<ScoreWarning>();
        var parsedParts = parts.Select(p => WalkPart(p, ticksPerQuarter, warnings)).ToList();
        var measures = BuildMeasures(parsedParts, ticksPerQuarter);
        var notes = PlaceNotes(parsedParts, measures, warnings);

        return new ParsedScore(
            ReadTitle(root),
            ticksPerQuarter,
            ReadTempo(root),
            measures,
            notes,
            warnings);
    }

    private static List<List<XElement>> ReadPartMeasures(XElement root)
    {
        switch (root.Name.LocalName)
        {
            case "score-partwise":
                return root.Elements("part").Select(p => p.Elements("measure").ToList()).ToList();

            case "score-timewise":
                var byPart = new Dictionary<string, List<XElement>>();
                var order = new List<string>();
                foreach (var part in root.Elements("measure").SelectMany(m => m.Elements("part").Select(p => (m, p))))
                {
                    var id = part.p.Attribute("id")?.Value ?? string.Empty;
                    if (!byPart.TryGetValue(id, out var list))
                    {
                        byPart[id] = list = [];
                        order.Add(id);
                    }

                    // Keep the measure attributes on a shape that matches the partwise form.
                    var measure = new XElement("measure", part.m.Attributes(), part.p.Elements());
                    list.Add(measure);
                }

                return order.Select(id => byPart[id]).ToList();

            default:
                throw new ScoreFormatException("The file is not a MusicXML score.");
        }
    }

    private static int ComputeTicksPerQuarter(List<List<XElement>> parts)
    {
        BigInteger lcm = 1;
        foreach (var value in parts.SelectMany(p => p).SelectMany(m => m.Descendants("divisions")))
        {
            if (int.TryParse(value.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var divisions) && divisions > 0)
            {
                lcm = lcm * divisions / BigInteger.GreatestCommonDivisor(lcm, divisions);
                if (lcm > MaxTicksPerQuarter)
                {
                    throw new ScoreFormatException("The score uses an unsupported rhythmic resolution.");
                }
            }
        }

        return (int)lcm;
    }

    private sealed record RawNote(int Midi, long Offset, long Duration, int Part, int Staff, int Voice, bool TieStart, bool TieStop);

    private sealed class ParsedMeasure
    {
        public required string Number { get; init; }
        public bool Implicit { get; init; }
        public long Extent { get; set; }
        public int? Beats { get; set; }
        public int? BeatType { get; set; }
        public int? Fifths { get; set; }
        public bool RepeatForward { get; set; }
        public int? RepeatBackwardTimes { get; set; }
        public string? EndingNumber { get; set; }
        public string? EndingStopType { get; set; }
        public List<RawNote> Notes { get; } = [];
    }

    private static List<ParsedMeasure> WalkPart(List<XElement> measures, int ticksPerQuarter, List<ScoreWarning> warnings)
    {
        var result = new List<ParsedMeasure>(measures.Count);
        var divisions = 1L;
        var chromatic = 0;
        var pendingGrace = 0;

        for (var index = 0; index < measures.Count; index++)
        {
            var element = measures[index];
            var measure = new ParsedMeasure
            {
                Number = element.Attribute("number")?.Value ?? (index + 1).ToString(CultureInfo.InvariantCulture),
                Implicit = element.Attribute("implicit")?.Value == "yes",
            };

            long cursor = 0;
            long previousOnset = 0;
            foreach (var child in element.Elements())
            {
                switch (child.Name.LocalName)
                {
                    case "attributes":
                        divisions = ReadPositiveInt(child.Element("divisions")) ?? divisions;
                        chromatic = ReadTranspose(child) ?? chromatic;
                        ReadTimeAndKey(child, measure, chromatic);
                        break;

                    case "note":
                        if (child.Element("grace") is not null)
                        {
                            pendingGrace++;
                            break;
                        }

                        if (child.Element("cue") is not null)
                        {
                            break;
                        }

                        var duration = ReadTicks(child, divisions, ticksPerQuarter);
                        var isChordTone = child.Element("chord") is not null;
                        var onset = isChordTone ? previousOnset : cursor;
                        var midi = ReadMidi(child);
                        if (midi is not null && duration > 0)
                        {
                            var ties = child.Elements("tie").Select(t => t.Attribute("type")?.Value).ToList();
                            measure.Notes.Add(new RawNote(
                                midi.Value + chromatic,
                                onset,
                                duration,
                                0,
                                ReadPositiveInt(child.Element("staff")) ?? 1,
                                ReadPositiveInt(child.Element("voice")) ?? 1,
                                ties.Contains("start"),
                                ties.Contains("stop")));
                        }

                        if (!isChordTone)
                        {
                            previousOnset = cursor;
                            cursor += duration;
                        }

                        measure.Extent = Math.Max(measure.Extent, onset + duration);
                        break;

                    case "backup":
                        cursor = Math.Max(0, cursor - ReadTicks(child, divisions, ticksPerQuarter));
                        break;

                    case "forward":
                        cursor += ReadTicks(child, divisions, ticksPerQuarter);
                        break;

                    case "barline":
                        ReadBarline(child, measure);
                        break;
                }
            }

            result.Add(measure);
        }

        if (pendingGrace > 0)
        {
            warnings.Add(new ScoreWarning("grace-notes-removed", $"{pendingGrace} grace note(s) were left out of the arrangement."));
        }

        return result;
    }

    private static long ReadTicks(XElement element, long divisions, int ticksPerQuarter)
    {
        var raw = element.Element("duration")?.Value;
        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var duration) || duration <= 0)
        {
            return 0;
        }

        return (long)Math.Round(duration * ticksPerQuarter / divisions);
    }

    private static int? ReadTranspose(XElement attributes)
    {
        var transpose = attributes.Element("transpose");
        if (transpose is null)
        {
            return null;
        }

        var chromatic = ReadInt(transpose.Element("chromatic")) ?? 0;
        var octaves = ReadInt(transpose.Element("octave-change")) ?? 0;
        return chromatic + (octaves * 12);
    }

    private static void ReadTimeAndKey(XElement attributes, ParsedMeasure measure, int chromatic)
    {
        var fifths = ReadInt(attributes.Element("key")?.Element("fifths"));
        if (fifths is not null)
        {
            measure.Fifths = chromatic == 0 ? fifths : PitchSpeller.TransposeFifths(fifths.Value, chromatic);
        }

        var time = attributes.Element("time");
        if (time is null)
        {
            return;
        }

        // Additive signatures such as 3+2 are legal in <beats>.
        var beats = time.Elements("beats")
            .SelectMany(b => b.Value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Sum();
        var beatType = ReadPositiveInt(time.Element("beat-type"));
        if (beats > 0 && beatType is not null)
        {
            measure.Beats = beats;
            measure.BeatType = beatType;
        }
    }

    private static void ReadBarline(XElement barline, ParsedMeasure measure)
    {
        var repeat = barline.Element("repeat");
        switch (repeat?.Attribute("direction")?.Value)
        {
            case "forward":
                measure.RepeatForward = true;
                break;
            case "backward":
                var times = repeat.Attribute("times")?.Value;
                measure.RepeatBackwardTimes = int.TryParse(times, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 2;
                break;
        }

        var ending = barline.Element("ending");
        if (ending is null)
        {
            return;
        }

        var type = ending.Attribute("type")?.Value;
        if (type == "start")
        {
            measure.EndingNumber = ending.Attribute("number")?.Value;
        }
        else if (type is "stop" or "discontinue")
        {
            measure.EndingStopType = type;
        }
    }

    private static int? ReadMidi(XElement note)
    {
        if (note.Element("rest") is not null || note.Element("unpitched") is not null)
        {
            return null;
        }

        var pitch = note.Element("pitch");
        var stepText = pitch?.Element("step")?.Value;
        var octave = ReadInt(pitch?.Element("octave"));
        if (stepText is not { Length: 1 } || octave is null || !"CDEFGAB".Contains(stepText[0]))
        {
            return null;
        }

        var alterText = pitch!.Element("alter")?.Value;
        var alter = double.TryParse(alterText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? (int)Math.Round(parsed)
            : 0;
        return ((octave.Value + 1) * 12) + PitchSpeller.StepToSemitone(stepText[0]) + alter;
    }

    private static List<MeasureInfo> BuildMeasures(List<List<ParsedMeasure>> parts, int ticksPerQuarter)
    {
        var count = parts.Max(p => p.Count);
        var measures = new List<MeasureInfo>(count);
        var beats = 4;
        var beatType = 4;
        var fifths = 0;
        long start = 0;

        for (var i = 0; i < count; i++)
        {
            var slices = parts.Where(p => i < p.Count).Select(p => p[i]).ToList();
            beats = slices.Select(s => s.Beats).FirstOrDefault(b => b is not null) ?? beats;
            beatType = slices.Select(s => s.BeatType).FirstOrDefault(b => b is not null) ?? beatType;
            fifths = slices.Select(s => s.Fifths).FirstOrDefault(f => f is not null) ?? fifths;

            var nominal = beats * 4L * ticksPerQuarter / beatType;
            var extent = slices.Max(s => s.Extent);
            var length = slices.Any(s => s.Implicit) && extent > 0 && extent < nominal ? extent : nominal;

            measures.Add(new MeasureInfo(
                i,
                slices[0].Number,
                start,
                length,
                beats,
                beatType,
                fifths,
                slices.Any(s => s.RepeatForward),
                slices.Select(s => s.RepeatBackwardTimes).FirstOrDefault(t => t is not null),
                slices.Select(s => s.EndingNumber).FirstOrDefault(e => e is not null),
                slices.Select(s => s.EndingStopType).FirstOrDefault(e => e is not null)));
            start += length;
        }

        return measures;
    }

    private static List<SourceNote> PlaceNotes(List<List<ParsedMeasure>> parts, List<MeasureInfo> measures, List<ScoreWarning> warnings)
    {
        var notes = new List<SourceNote>();
        for (var partIndex = 0; partIndex < parts.Count; partIndex++)
        {
            var open = new Dictionary<int, int>();
            for (var m = 0; m < parts[partIndex].Count; m++)
            {
                var info = measures[m];
                var overflow = 0;
                foreach (var raw in parts[partIndex][m].Notes.OrderBy(n => n.Offset))
                {
                    if (raw.Offset >= info.Length)
                    {
                        overflow++;
                        continue;
                    }

                    var start = info.Start + raw.Offset;
                    var duration = Math.Min(raw.Duration, info.Length - raw.Offset);

                    if (raw.TieStop && open.TryGetValue(raw.Midi, out var tiedIndex) && notes[tiedIndex].Start + notes[tiedIndex].Duration == start)
                    {
                        notes[tiedIndex] = notes[tiedIndex] with { Duration = notes[tiedIndex].Duration + duration };
                        if (!raw.TieStart)
                        {
                            open.Remove(raw.Midi);
                        }

                        continue;
                    }

                    notes.Add(new SourceNote(raw.Midi, start, duration, partIndex, raw.Staff, raw.Voice));
                    if (raw.TieStart)
                    {
                        open[raw.Midi] = notes.Count - 1;
                    }
                }

                if (overflow > 0)
                {
                    warnings.Add(new ScoreWarning(
                        "measure-overflow",
                        $"Measure {info.Number}: {overflow} note(s) did not fit the time signature and were left out. This usually means a rhythm was misread.",
                        info.Index));
                }
            }
        }

        notes.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Midi.CompareTo(b.Midi));
        return notes;
    }

    private static string ReadTitle(XElement root)
    {
        var title = root.Element("work")?.Element("work-title")?.Value
            ?? root.Element("movement-title")?.Value
            ?? root.Element("credit")?.Element("credit-words")?.Value;
        var normalized = new StringBuilder();
        foreach (var c in title?.Trim() ?? string.Empty)
        {
            if (!char.IsControl(c))
            {
                normalized.Append(c);
            }
        }

        return normalized.Length > 0 ? normalized.ToString() : "Untitled";
    }

    private static double ReadTempo(XElement root)
    {
        var sound = root.Descendants("sound").Select(s => s.Attribute("tempo")?.Value).FirstOrDefault(v => v is not null);
        var perMinute = root.Descendants("per-minute").Select(e => e.Value).FirstOrDefault();
        foreach (var candidate in new[] { sound, perMinute })
        {
            if (double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out var tempo) && tempo is >= 10 and <= 400)
            {
                return tempo;
            }
        }

        return DefaultTempo;
    }

    private static int? ReadInt(XElement? element) =>
        int.TryParse(element?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static int? ReadPositiveInt(XElement? element) => ReadInt(element) is > 0 and var value ? value : null;
}
