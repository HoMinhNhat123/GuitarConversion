using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Tests;

public class GuitarArrangerTests
{
    [Fact]
    public void A_melody_in_range_keeps_every_note_at_its_pitch()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("E4:1 G4:1 A4:1 B4:1 | C5:2 B4:2"));

        Assert.Equal(0, arrangement.Transposition);
        Assert.Equal([64, 67, 69, 71, 72, 71], arrangement.Notes.Select(n => n.Midi));
        Assert.Equal(100, arrangement.Stats.MelodyRetainedPercent);
        Assert.Empty(PlayabilityChecker.Check(arrangement));
    }

    [Fact]
    public void A_scale_in_open_position_stays_in_open_position()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("C3:1 D3:1 E3:1 F3:1 | G3:1 A3:1 B3:1 C4:1"));

        // Every note of C major from C3 to C4 lies within the first three frets.
        Assert.Equal(0, arrangement.Transposition);
        Assert.All(arrangement.Notes, n => Assert.InRange(n.Fret, 0, 3));
    }

    [Fact]
    public void Repeated_notes_are_played_in_the_same_place()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("A4:1 A4:1 A4:1 A4:1"));

        Assert.Single(arrangement.Notes.Select(n => (n.String, n.Fret)).Distinct());
    }

    [Fact]
    public void A_melody_too_high_for_the_guitar_moves_down_by_whole_octaves()
    {
        // C6 to G6 is far above a beginner's ninth fret; two octaves down it lies in open position.
        var arrangement = TestScores.Arrange(
            new ScoreBuilder().Part("C6:1 E6:1 G6:1 E6:1"),
            new ArrangementOptions { Difficulty = Difficulty.Beginner });

        Assert.Equal(-24, arrangement.Transposition);
        Assert.Equal(0, arrangement.Stats.NotesOctaveShifted);
        Assert.All(arrangement.Notes, n => Assert.InRange(n.Fret, 0, 9));
    }

    [Fact]
    public void Notes_below_the_low_string_are_folded_up_an_octave()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("E4:2 C4:2; C2:4"), new ArrangementOptions { TransposeSemitones = 0 });

        Assert.Contains(arrangement.Notes, n => n.Midi == 48); // C2 played as C3
        Assert.Equal(1, arrangement.Stats.NotesOctaveShifted);
        Assert.Contains(arrangement.Warnings, w => w.Code == "octave-shifted");
    }

    [Fact]
    public void Melody_and_bass_survive_while_dense_chords_are_thinned()
    {
        // Seven-note piano chords under a melody: far too many for a beginner's two notes per beat.
        var arrangement = TestScores.Arrange(
            new ScoreBuilder().Part("G4:2 A4:2; C3+E3+G3+C4+E4+G4+B3:4"),
            new ArrangementOptions { Difficulty = Difficulty.Beginner });

        Assert.Contains(arrangement.Notes, n => n.Role == NoteRole.Melody && n.Midi == 67);
        Assert.Contains(arrangement.Notes, n => n.Role == NoteRole.Bass && n.Midi == 48);
        Assert.All(arrangement.Notes.GroupBy(n => n.Start), g => Assert.True(g.Count() <= 2));
        Assert.True(arrangement.Stats.NotesDropped > 0);
        Assert.Empty(PlayabilityChecker.Check(arrangement));
    }

    [Fact]
    public void Advanced_players_keep_more_of_the_harmony()
    {
        var builder = new ScoreBuilder().Part("G4:4; C3+E3+G3+C4:4");

        var beginner = TestScores.Arrange(builder, new ArrangementOptions { Difficulty = Difficulty.Beginner });
        var advanced = TestScores.Arrange(builder, new ArrangementOptions { Difficulty = Difficulty.Advanced });

        Assert.True(advanced.Notes.Count > beginner.Notes.Count);
    }

    [Fact]
    public void Frets_are_counted_from_the_capo()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("B4:1 C#5:1 D5:1 E5:1"), new ArrangementOptions { Capo = 2, TransposeSemitones = 0 });

        Assert.All(arrangement.Notes, n => Assert.Equal(n.Midi, arrangement.OpenPitch(n.String) + n.Fret));
        // With a capo on 2 the top string sounds F#4, so C#5 is the 7th fret above the capo, not the 9th.
        Assert.Contains(arrangement.Notes, n => n.Midi == 73 && n.String == 1 && n.Fret == 7);
        Assert.Empty(PlayabilityChecker.Check(arrangement));
    }

    [Fact]
    public void An_explicit_transposition_is_applied()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("C4:4"), new ArrangementOptions { TransposeSemitones = 2 });

        Assert.Equal(2, arrangement.Transposition);
        Assert.Equal(62, Assert.Single(arrangement.Notes).Midi);
    }

    [Fact]
    public void Alternate_tunings_are_honoured()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("D2:4"), new ArrangementOptions { Tuning = GuitarTuning.DropD, TransposeSemitones = 0 });

        var note = Assert.Single(arrangement.Notes);
        Assert.Equal((6, 0), (note.String, note.Fret)); // the dropped low string, open
    }

    [Fact]
    public void A_sustained_bass_is_held_under_a_moving_melody_when_possible()
    {
        var arrangement = TestScores.Arrange(new ScoreBuilder().Part("E4:1 G4:1 B4:1 G4:1; E2:4"), new ArrangementOptions { TransposeSemitones = 0 });

        var bass = Assert.Single(arrangement.Notes, n => n.Midi == 40);
        Assert.Equal(16, bass.Duration);
        Assert.Equal(0, arrangement.Stats.NotesShortened);
    }

    [Fact]
    public void Rejects_a_score_without_notes()
    {
        var score = new ParsedScore("Empty", 4, 100, [new MeasureInfo(0, "1", 0, 16, 4, 4, 0)], [], []);

        Assert.Throws<ScoreFormatException>(() => GuitarArranger.Arrange(score, new ArrangementOptions()));
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(10, null)]
    [InlineData(0, 13)]
    public void Rejects_invalid_options(int capo, int? transpose)
    {
        var score = MusicXmlReader.Read(new ScoreBuilder().Part("C4:4").Bytes());

        Assert.Throws<ArgumentException>(() =>
            GuitarArranger.Arrange(score, new ArrangementOptions { Capo = capo, TransposeSemitones = transpose }));
    }

    public static TheoryData<int, Difficulty, string> RandomCases()
    {
        var data = new TheoryData<int, Difficulty, string>();
        var tunings = GuitarTuning.All.Select(t => t.Id).ToArray();
        for (var seed = 1; seed <= 30; seed++)
        {
            data.Add(seed, (Difficulty)(seed % 3), tunings[seed % tunings.Length]);
        }

        return data;
    }

    /// <summary>
    /// The core promise, checked on random music: whatever goes in, everything that comes out can be
    /// played, and the melody survives.
    /// </summary>
    [Theory]
    [MemberData(nameof(RandomCases))]
    public void Random_scores_always_produce_playable_arrangements(int seed, Difficulty difficulty, string tuning)
    {
        var options = new ArrangementOptions { Difficulty = difficulty, Tuning = GuitarTuning.Find(tuning)!, Capo = seed % 4 };

        var arrangement = GuitarArranger.Arrange(TestScores.Random(seed), options);

        Assert.Empty(PlayabilityChecker.Check(arrangement));
        Assert.Equal(100, arrangement.Stats.MelodyRetainedPercent);
        Assert.All(arrangement.Notes.GroupBy(n => n.Start), g => Assert.True(g.Count() <= options.Profile.MaxNotes));
    }

    [Fact]
    public void Arranging_is_deterministic()
    {
        var first = GuitarArranger.Arrange(TestScores.Random(7), new ArrangementOptions());
        var second = GuitarArranger.Arrange(TestScores.Random(7), new ArrangementOptions());

        Assert.Equal(first.Notes, second.Notes);
    }
}
