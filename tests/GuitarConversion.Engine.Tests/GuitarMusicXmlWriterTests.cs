using System.Text;
using System.Xml.Linq;
using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;
using GuitarConversion.Engine.Output;

namespace GuitarConversion.Engine.Tests;

public class GuitarMusicXmlWriterTests
{
    private static (GuitarArrangement Arrangement, XDocument Document) WriteAndParse(ScoreBuilder builder, ArrangementOptions? options = null)
    {
        var arrangement = TestScores.Arrange(builder, options);
        var xml = GuitarMusicXmlWriter.Write(arrangement);
        return (arrangement, XDocument.Parse(xml.Replace("<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 4.0 Partwise//EN\" \"http://www.musicxml.org/dtds/partwise.dtd\">", string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public void Every_note_carries_its_string_and_fret()
    {
        var (arrangement, document) = WriteAndParse(new ScoreBuilder().Part("E4:1 G4:1 A4:2; C3:4"));

        var technical = document.Descendants("technical").Select(t => ((int)t.Element("string")!, (int)t.Element("fret")!)).ToList();
        Assert.Equal(arrangement.Notes.Count, technical.Count);
        Assert.All(arrangement.Notes, n => Assert.Contains((n.String, n.Fret), technical));
    }

    [Fact]
    public void The_staff_declares_the_tuning_capo_and_octave_clef()
    {
        var (_, document) = WriteAndParse(new ScoreBuilder().Part("E4:4"), new ArrangementOptions { Tuning = GuitarTuning.DropD, Capo = 3 });

        var details = document.Descendants("staff-details").Single();
        var tuning = details.Elements("staff-tuning").Select(t => $"{t.Element("tuning-step")!.Value}{t.Element("tuning-octave")!.Value}");
        Assert.Equal(["D2", "A2", "D3", "G3", "B3", "E4"], tuning);
        Assert.Equal("6", details.Element("staff-lines")!.Value);
        Assert.Equal("3", details.Element("capo")!.Value);
        Assert.Equal("-1", document.Descendants("clef-octave-change").Single().Value);
    }

    [Fact]
    public void Output_reads_back_as_the_same_music()
    {
        var builder = new ScoreBuilder().Tempo(120).Part("E5:1 D5:0.5 C5:0.5 D5:2 | C5:3 r:1; C3+G3:2 E3:2 | A2:4");
        var (arrangement, _) = WriteAndParse(builder);

        var reread = MusicXmlReader.Read(Encoding.UTF8.GetBytes(GuitarMusicXmlWriter.Write(arrangement)));

        Assert.Equal(arrangement.Source.Measures.Count, reread.Measures.Count);
        Assert.Equal(120, reread.Tempo);
        var expected = arrangement.Notes.Select(n => (n.Midi, n.Start, n.Duration)).Order().ToList();
        var actual = reread.Notes.Select(n => (n.Midi, n.Start, n.Duration)).Order().ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Notes_that_cross_a_barline_are_split_and_tied()
    {
        // Stretch the last note of bar 1 so it rings through half of bar 2.
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("C4:3 E4:1 | r:4"));
        var ringing = arrangement with { Notes = [.. arrangement.Notes.Select(n => n.Midi == 64 ? n with { Duration = 12 } : n)] };

        var document = XDocument.Parse(StripDoctype(GuitarMusicXmlWriter.Write(ringing)));

        var e4 = document.Descendants("note").Where(n => n.Element("pitch")?.Element("step")?.Value == "E").ToList();
        Assert.Equal(2, e4.Count);
        Assert.Equal(["start"], e4[0].Elements("tie").Select(t => t.Attribute("type")!.Value));
        Assert.Equal(["stop"], e4[1].Elements("tie").Select(t => t.Attribute("type")!.Value));
        Assert.Equal([4L, 8L], e4.Select(n => (long)n.Element("duration")!));
    }

    [Fact]
    public void Voice_one_fills_every_measure_exactly()
    {
        var (arrangement, document) = WriteAndParse(new ScoreBuilder().Part("E4:0.5 F4:0.5 G4:1 r:2 | G4:4; C3:2 | r:4"));

        foreach (var measure in document.Descendants("measure"))
        {
            var voiceOne = measure.Elements("note")
                .Where(n => n.Element("voice")?.Value == "1" && n.Element("chord") is null)
                .Sum(n => (long)n.Element("duration")!);
            Assert.Equal(arrangement.Source.Measures[0].Length, voiceOne);
        }
    }

    [Fact]
    public void Key_signature_follows_a_key_change_transposition()
    {
        var (_, document) = WriteAndParse(new ScoreBuilder().Key(0).Part("C4:4"), new ArrangementOptions { TransposeSemitones = 2 });

        Assert.Equal("2", document.Descendants("fifths").First().Value);
        var pitch = document.Descendants("pitch").Single();
        Assert.Equal(("D", "4"), (pitch.Element("step")!.Value, pitch.Element("octave")!.Value));
    }

    private static string StripDoctype(string xml)
    {
        var start = xml.IndexOf("<!DOCTYPE", StringComparison.Ordinal);
        var end = xml.IndexOf('>', start);
        return xml.Remove(start, end - start + 1);
    }
}
