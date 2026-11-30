using System.IO.Compression;
using System.Text;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Tests;

public class MusicXmlReaderTests
{
    private static ParsedScore Read(string xml) => MusicXmlReader.Read(Encoding.UTF8.GetBytes(xml));

    [Fact]
    public void Reads_pitches_onsets_and_durations()
    {
        var score = Read(new ScoreBuilder().Part("C4:1 D4:1 E4:2").Build());

        Assert.Equal(4, score.TicksPerQuarter);
        Assert.Equal([60, 62, 64], score.Notes.Select(n => n.Midi));
        Assert.Equal([0L, 4, 8], score.Notes.Select(n => n.Start));
        Assert.Equal([4L, 4, 8], score.Notes.Select(n => n.Duration));
    }

    [Fact]
    public void Chord_tones_share_an_onset_and_rests_advance_time()
    {
        var score = Read(new ScoreBuilder().Part("r:1 C4+E4+G4:3").Build());

        Assert.Equal(3, score.Notes.Count);
        Assert.All(score.Notes, n => Assert.Equal(4, n.Start));
    }

    [Fact]
    public void Backup_places_a_second_voice_at_the_start_of_the_bar()
    {
        var score = Read(new ScoreBuilder().Part("E5:2 D5:2; C3:4").Build());

        var bass = Assert.Single(score.Notes, n => n.Midi == 48);
        Assert.Equal(0, bass.Start);
        Assert.Equal(2, bass.Voice);
    }

    [Fact]
    public void Ties_are_merged_across_the_barline()
    {
        const string xml = """
            <score-partwise version="4.0"><part-list><score-part id="P1"/></part-list><part id="P1">
            <measure number="1"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration></note>
              <note><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><tie type="start"/></note></measure>
            <measure number="2">
              <note><pitch><step>G</step><octave>4</octave></pitch><duration>1</duration><tie type="stop"/></note>
              <note><pitch><step>E</step><octave>4</octave></pitch><duration>3</duration></note></measure>
            </part></score-partwise>
            """;

        var score = Read(xml);

        var g = Assert.Single(score.Notes, n => n.Midi == 67);
        Assert.Equal(2, g.Start);
        Assert.Equal(3, g.Duration);
        Assert.Equal(3, score.Notes.Count);
    }

    [Fact]
    public void Transposing_instruments_are_read_at_concert_pitch()
    {
        // A B-flat clarinet written D5 sounds C5.
        var score = Read(new ScoreBuilder().Part("D5:4", "<transpose><diatonic>-1</diatonic><chromatic>-2</chromatic></transpose>").Build());

        Assert.Equal(72, Assert.Single(score.Notes).Midi);
    }

    [Fact]
    public void Different_divisions_in_different_parts_share_one_timeline()
    {
        const string xml = """
            <score-partwise version="4.0"><part-list><score-part id="P1"/><score-part id="P2"/></part-list>
            <part id="P1"><measure number="1"><attributes><divisions>2</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>
              <note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration></note>
              <note><pitch><step>D</step><octave>5</octave></pitch><duration>3</duration></note></measure></part>
            <part id="P2"><measure number="1"><attributes><divisions>3</divisions></attributes>
              <note><pitch><step>C</step><octave>3</octave></pitch><duration>1</duration></note>
              <note><pitch><step>E</step><octave>3</octave></pitch><duration>5</duration></note></measure></part>
            </score-partwise>
            """;

        var score = Read(xml);

        Assert.Equal(6, score.TicksPerQuarter);
        Assert.Equal(3, score.Notes.Single(n => n.Midi == 74).Start);   // an eighth in
        Assert.Equal(2, score.Notes.Single(n => n.Midi == 52).Start);   // a triplet eighth in
        Assert.Equal(12, score.Measures[0].Length);
    }

    [Fact]
    public void Pickup_measures_keep_their_short_length()
    {
        const string xml = """
            <score-partwise version="4.0"><part-list><score-part id="P1"/></part-list><part id="P1">
            <measure number="0" implicit="yes"><attributes><divisions>1</divisions><time><beats>3</beats><beat-type>4</beat-type></time></attributes>
              <note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration></note></measure>
            <measure number="1"><note><pitch><step>G</step><octave>4</octave></pitch><duration>3</duration></note></measure>
            </part></score-partwise>
            """;

        var score = Read(xml);

        Assert.Equal([1L, 3], score.Measures.Select(m => m.Length));
        Assert.Equal(1, score.Notes.Single(n => n.Midi == 67).Start);
    }

    [Fact]
    public void Notes_past_the_end_of_a_bar_are_dropped_with_a_warning()
    {
        // OMR sometimes misreads a rhythm so that a bar holds more than the time signature allows.
        var score = Read(new ScoreBuilder().Part("C4:2 D4:2 E4:2 | F4:4").Build());

        Assert.DoesNotContain(score.Notes, n => n.Midi == 64);
        var warning = Assert.Single(score.Warnings);
        Assert.Equal("measure-overflow", warning.Code);
        Assert.Equal(0, warning.Measure);
    }

    [Fact]
    public void Grace_cue_percussion_and_empty_parts_are_ignored()
    {
        const string xml = """
            <score-partwise version="4.0"><part-list><score-part id="P1"/><score-part id="P2"/></part-list>
            <part id="P1"><measure number="1"><attributes><divisions>1</divisions></attributes>
              <note><grace/><pitch><step>B</step><octave>4</octave></pitch></note>
              <note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration></note>
              <note><cue/><pitch><step>E</step><octave>5</octave></pitch><duration>1</duration></note>
              <note><unpitched><display-step>E</display-step><display-octave>4</display-octave></unpitched><duration>1</duration></note>
              </measure></part>
            <part id="P2"><measure number="1"><attributes><divisions>1</divisions></attributes></measure></part>
            </score-partwise>
            """;

        var score = Read(xml);

        Assert.Equal(72, Assert.Single(score.Notes).Midi);
        Assert.Contains(score.Warnings, w => w.Code == "grace-notes-removed");
    }

    [Fact]
    public void Reads_key_time_tempo_title_and_repeats()
    {
        const string xml = """
            <score-partwise version="4.0"><movement-title>Waltz</movement-title><part-list><score-part id="P1"/></part-list><part id="P1">
            <measure number="1"><barline location="left"><repeat direction="forward"/></barline>
              <attributes><divisions>1</divisions><key><fifths>2</fifths></key><time><beats>3</beats><beat-type>4</beat-type></time></attributes>
              <direction><sound tempo="144"/></direction>
              <note><pitch><step>D</step><octave>4</octave></pitch><duration>3</duration></note>
              <barline location="right"><repeat direction="backward" times="3"/></barline></measure>
            </part></score-partwise>
            """;

        var score = Read(xml);

        Assert.Equal("Waltz", score.Title);
        Assert.Equal(144, score.Tempo);
        var measure = Assert.Single(score.Measures);
        Assert.Equal((3, 4, 2), (measure.Beats, measure.BeatType, measure.Fifths));
        Assert.True(measure.RepeatForward);
        Assert.Equal(3, measure.RepeatBackwardTimes);
    }

    [Fact]
    public void Timewise_scores_are_supported()
    {
        const string xml = """
            <score-timewise version="4.0"><part-list><score-part id="P1"/></part-list>
            <measure number="1"><part id="P1"><attributes><divisions>1</divisions></attributes>
              <note><pitch><step>A</step><octave>4</octave></pitch><duration>4</duration></note></part></measure>
            <measure number="2"><part id="P1"><note><pitch><step>B</step><octave>4</octave></pitch><duration>4</duration></note></part></measure>
            </score-timewise>
            """;

        var score = Read(xml);

        Assert.Equal([69, 71], score.Notes.Select(n => n.Midi));
        Assert.Equal(4, score.Notes[1].Start);
    }

    [Fact]
    public void Compressed_mxl_files_are_read_through_their_container()
    {
        var xml = new ScoreBuilder().Title("Zipped").Part("G4:4").Build();
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "META-INF/container.xml", """<container><rootfiles><rootfile full-path="score/zipped.xml"/></rootfiles></container>""");
            Write(archive, "score/zipped.xml", xml);
        }

        var score = MusicXmlReader.Read(buffer.ToArray());

        Assert.Equal("Zipped", score.Title);
        Assert.Equal(67, Assert.Single(score.Notes).Midi);
    }

    [Fact]
    public void External_entities_are_never_resolved()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE score-partwise [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <score-partwise version="4.0"><work><work-title>&secret;</work-title></work>
            <part-list><score-part id="P1"/></part-list><part id="P1"><measure number="1">
            <attributes><divisions>1</divisions></attributes><note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration></note>
            </measure></part></score-partwise>
            """;

        var error = Assert.Throws<ScoreFormatException>(() => Read(xml));
        Assert.DoesNotContain("root:", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml at all")]
    [InlineData("<html><body>hello</body></html>")]
    [InlineData("<score-partwise version=\"4.0\"><part-list/></score-partwise>")]
    public void Rejects_input_that_is_not_a_score(string content)
    {
        Assert.Throws<ScoreFormatException>(() => Read(content));
    }

    [Fact]
    public void Rejects_a_broken_mxl_archive()
    {
        var bytes = "PK\u0003\u0004 this is not really a zip"u8.ToArray();

        Assert.Throws<ScoreFormatException>(() => MusicXmlReader.Read(bytes));
    }

    private static void Write(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
    }
}
