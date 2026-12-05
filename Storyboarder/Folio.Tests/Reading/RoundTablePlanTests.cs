using Folio.Domain.Analysis;
using Folio.Domain.Reading;
using Folio.Domain.Text;
using Xunit;

namespace Folio.Tests.Reading;

// The round table (release H, R28–R33, R40): the rules that decide whose turn it is, what is owed and when
// the show closes. The model chooses what is said; these choose who may say it.
public class RoundTablePlanTests
{
    private static Review Read(string persona, int score) =>
        new(persona, "v", "a", ["s"], ["w"], "c") { Score = score, ScoreReason = "r" };

    // Hugo Hook (agent) at 8 and Nick Picker (critic) at 3 are five apart; everyone else is close.
    private static readonly IReadOnlyList<Review> Panel =
    [
        Read("developmental-editor", 6), Read("agent", 8), Read("acquiring-editor", 6),
        Read("genre-fan", 7), Read("harsh-critic", 3), Read("literature-professor", 6), Read("fellow-writer", 6),
    ];

    // The agenda (owner's ruling): overall thoughts, characters, then each chapter (each scene of a short
    // story), then themes and thesis. Each part runs until a round brings nothing new, or its round cap.

    private static readonly IReadOnlyList<SectionRead> Sections =
    [
        new("structure", "The middle sags.", []),
        new("theme-hierarchy", "Grief leads; duty follows.", []),
    ];

    private static readonly IReadOnlyList<RoundTableUnit> Units =
    [
        new("Chapter One", 0, 100), new("The Gate", 100, 250), new("Chapter 3", 250, 400),
    ];

    private static RoundTable Begun() => RoundTablePlan.Begin(RoundTableAgenda.For(Sections, Units));

    private static RoundTable Raise(RoundTable table, IReadOnlyList<Review> panel, string speaker = "agent") =>
        RoundTablePlan.Apply(table, new HostMove("Next.", speaker, "Go.", "", false), panel);

    // Everyone in the round who is offered a chance either speaks or passes.
    private static RoundTable FinishRound(RoundTable table, IReadOnlyList<Review> panel, bool othersSpeak)
    {
        table = RoundTablePlan.Spoken(table, "My view.");
        while (RoundTablePlan.Next(table, panel) is { Kind: RoundTableStepKind.ReaderTurn } step)
            table = RoundTablePlan.Spoken(table with { Next = step.Cue }, othersSpeak || !step.Cue!.MayPass ? "A view." : "");
        return table;
    }

    private static readonly IReadOnlyList<Review> Agreeing =
        [Read("agent", 7), Read("harsh-critic", 6), Read("literature-professor", 7), Read("fellow-writer", 6)];

    [Fact]
    public void TheAgendaRunsOverallThoughtsCharactersEachUnitThenThemesAndThesis()
    {
        var agenda = RoundTableAgenda.For(Sections, Units);

        Assert.Equal(["Overall thoughts", "Characters", "Chapter One", "The Gate", "Chapter 3", "Themes and thesis"],
            agenda.Select(item => item.Topic));
        Assert.Equal(
            [AgendaKind.Overall, AgendaKind.Characters, AgendaKind.Unit, AgendaKind.Unit, AgendaKind.Unit, AgendaKind.Themes],
            agenda.Select(item => item.Kind));
        Assert.Equal("The middle sags.", agenda[0].Why);
        Assert.Equal("Grief leads; duty follows.", agenda[^1].Why);
        Assert.Equal((100, 250), (agenda[3].Start, agenda[3].End));
    }

    [Fact]
    public void ARepeatedUnitLabelIsMadeUniqueSoEachCountsOnce()
    {
        var agenda = RoundTableAgenda.For([], [new("Interlude", 0, 5), new("interlude", 5, 9), new("Characters", 9, 12)]);

        Assert.Equal(agenda.Count, agenda.Select(item => item.Topic.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void AShortStoryIsDiscussedByItsScenesAndANovelByItsChapters()
    {
        var chapters = new[] { new RoundTableUnit("One", 0, 10), new RoundTableUnit("Two", 10, 20) };
        var scenes = new[] { new RoundTableUnit("Scene 1", 0, 5), new RoundTableUnit("Scene 2", 5, 20) };

        Assert.Equal(scenes, RoundTableAgenda.UnitsFor(StoryLength.ShortStory, chapters, scenes));
        Assert.Equal(chapters, RoundTableAgenda.UnitsFor(StoryLength.Novel, chapters, scenes));
        Assert.Equal(chapters, RoundTableAgenda.UnitsFor(StoryLength.Novella, chapters, scenes));
        // A novel with no chapter breaks falls back to its scenes; a single scene is simply the story.
        Assert.Equal(scenes, RoundTableAgenda.UnitsFor(StoryLength.Novel, [chapters[0]], scenes));
        Assert.Equal("The story", Assert.Single(RoundTableAgenda.UnitsFor(StoryLength.ShortStory, [], [scenes[0]])).Label);
    }

    [Fact]
    public void TheHostOpensTheShowOnTheOverallThoughts()
    {
        Assert.Equal(RoundTableStepKind.HostTurn, RoundTablePlan.Next(Begun(), Agreeing).Kind);

        var table = RoundTablePlan.Apply(Begun(), new HostMove("Welcome. Hugo, you loved it.", "agent", "What sold you?", "", false), Agreeing);

        Assert.Equal(new RoundTableTurn(RoundTablePlan.HostId, "Welcome. Hugo, you loved it.") { Topic = "Overall thoughts" },
            Assert.Single(table.Turns));
        Assert.Equal(["Overall thoughts"], table.Covered);
        Assert.Equal("agent", table.Next!.Speaker);
        Assert.Equal(RoundTableStepKind.ReaderTurn, RoundTablePlan.Next(table, Agreeing).Kind);
    }

    [Fact]
    public void AReaderSpeaksToTheCueAndRecordsWhomItAnswered()
    {
        var table = RoundTablePlan.Apply(Begun(), new HostMove("Nick?", "harsh-critic", "Answer Hugo.", "agent", false), Panel);

        table = RoundTablePlan.Spoken(table, "Hugo is wrong about the opening.");

        Assert.Equal("harsh-critic", table.Turns[^1].Speaker);
        Assert.Equal("agent", table.Turns[^1].Answering);
        Assert.Null(table.Next);
    }

    [Fact]
    public void ACueToSomeoneNotOnThePanelGoesToTheQuietestReader()
    {
        var table = Raise(Begun(), Panel);
        table = RoundTablePlan.Spoken(table, "I loved it.");

        table = RoundTablePlan.Apply(table, new HostMove("And?", "Somebody Else", "Go on.", "nobody", false), Panel);

        Assert.NotEqual("agent", table.Next!.Speaker);
        Assert.Contains(Panel, review => review.PersonaId == table.Next.Speaker);
        Assert.Equal(string.Empty, table.Next.Answering);
    }

    [Fact]
    public void ASilentHostStillTakesATurn()
    {
        var table = RoundTablePlan.Apply(Begun(), new HostMove("  ", "agent", "Go on.", "", false), Agreeing);

        Assert.Equal("Over to you, Hugo Hook.", Assert.Single(table.Turns).Words);
    }

    /// <summary>A part with something still being said goes on into another round, up to its cap.</summary>
    [Fact]
    public void APartGoesOnWhileEveryRoundBringsSomethingNew()
    {
        var table = Raise(Begun(), Agreeing);          // Overall thoughts, round 1
        table = FinishRound(table, Agreeing, othersSpeak: true);
        Assert.Equal(RoundTableStepKind.HostTurn, RoundTablePlan.Next(table, Agreeing).Kind);

        table = Raise(table, Agreeing);                // the host keeps the part going

        Assert.Equal(["Overall thoughts"], table.Covered);
        Assert.Equal(2, RoundTablePlan.RoundsOn(table, "Overall thoughts"));
        Assert.Equal(1, RoundTablePlan.RoundsLeft(table));
    }

    /// <summary>Owner's ruling: it ends when nobody has anything that would not be repetitive.</summary>
    [Fact]
    public void ARoundInWhichEveryoneButTheOpenerPassesEndsThePart()
    {
        var table = Raise(Begun(), Agreeing);
        table = FinishRound(table, Agreeing, othersSpeak: false);

        Assert.True(RoundTablePlan.PartIsDone(table, Agreeing));
        Assert.Equal("Characters", RoundTablePlan.Direction(table, Agreeing).Raise!.Topic);

        // The host is not asked about it: the next part is raised whatever the host chose, with its own ask.
        table = RoundTablePlan.Apply(table, new HostMove("More on that.", "agent", "Anything else?", "", false), Agreeing);

        Assert.Equal(["Overall thoughts", "Characters"], table.Covered);
        Assert.Equal("Characters", table.Turns[^1].Topic);
        Assert.Contains("character", table.Next!.Ask, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void APartEndsAtItsRoundCapHoweverMuchIsStillBeingSaid()
    {
        var table = Begun();
        for (var round = 0; round < RoundTablePlan.PartRoundCap; round++)
        {
            Assert.False(RoundTablePlan.PartIsDone(table, Agreeing));
            table = FinishRound(Raise(table, Agreeing), Agreeing, othersSpeak: true);
        }

        Assert.True(RoundTablePlan.PartIsDone(table, Agreeing));
        Assert.Equal(0, RoundTablePlan.RoundsLeft(table));
        Assert.Equal("Characters", RoundTablePlan.Direction(table, Agreeing).Raise!.Topic);
    }

    [Fact]
    public void TheHostMayNameTheNextPartToMoveOnEarly()
    {
        var table = Raise(Begun(), Agreeing);
        table = FinishRound(table, Agreeing, othersSpeak: true);

        table = RoundTablePlan.Apply(table,
            new HostMove("On to the people.", "agent", "Hugo?", "", false) { Topic = "characters" }, Agreeing);

        Assert.Equal(["Overall thoughts", "Characters"], table.Covered);
        Assert.Equal("On to the people.", table.Turns[^1].Words);
    }

    /// <summary>A close while parts remain is not a goodbye: its words are dropped and the next part is raised.</summary>
    [Fact]
    public void ACloseWhilePartsRemainRaisesTheNextPartAndDropsTheGoodbye()
    {
        var table = Raise(Begun(), Agreeing);
        table = FinishRound(table, Agreeing, othersSpeak: true);

        table = RoundTablePlan.Apply(table,
            new HostMove("That’s our show, thanks for listening.", "", "", "", Close: true), Agreeing);

        Assert.False(table.CloseAsked);
        Assert.Equal("Characters", table.Covered[^1]);
        Assert.DoesNotContain("thanks for listening", table.Turns[^1].Words, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Characters", table.Turns[^1].Topic);
    }

    [Fact]
    public void ThePartsRunInOrderAndNoneIsSkipped()
    {
        var table = Begun();
        var raised = new List<string>();
        while (RoundTablePlan.Next(table, Agreeing).Kind == RoundTableStepKind.HostTurn)
        {
            table = Raise(table, Agreeing);
            raised.Add(table.Covered[^1]);
            table = FinishRound(table, Agreeing, othersSpeak: false);
        }

        Assert.Equal(["Overall thoughts", "Characters", "Chapter One", "The Gate", "Chapter 3", "Themes and thesis"], raised);
        Assert.Equal(RoundTableStepKind.Close, RoundTablePlan.Next(table, Agreeing).Kind);
    }

    [Fact]
    public void ACloseBeforeTheShowHasBegunOpensItInstead()
    {
        var table = RoundTablePlan.Apply(Begun(), new HostMove("Bye.", "", "", "", Close: true), Agreeing);

        Assert.False(table.CloseAsked);
        Assert.Equal(["Overall thoughts"], table.Covered);
    }

    [Fact]
    public void OnTheLastPartTheHostMayCloseOnceItsRoundIsDone()
    {
        var table = Begun() with { Covered = [.. RoundTableAgenda.For(Sections, Units).Select(item => item.Topic)] };
        table = table with { Turns = [new RoundTableTurn(RoundTablePlan.HostId, "Last.") { Topic = "Themes and thesis" }] };

        table = RoundTablePlan.Apply(table, new HostMove("Bye.", "", "", "", Close: true), Agreeing);

        Assert.True(table.CloseAsked);
        Assert.DoesNotContain(table.Turns, turn => turn.Words == "Bye.");
        Assert.Equal(RoundTableStepKind.Close, RoundTablePlan.Next(table, Agreeing).Kind);
        table = RoundTablePlan.Closed(table, "Goodnight.", new RoundTableSummary(["The prose"], ["The ending"]));
        Assert.Equal(RoundTableStepKind.Done, RoundTablePlan.Next(table, Agreeing).Kind);
        Assert.Equal("Goodnight.", table.Turns[^1].Words);
    }

    // Score splits (R30) are owed inside the overall thoughts: the opening cannot end before they are answered.

    [Fact]
    public void ASplitIsTwoScoredReadersThreeOrMoreApart()
    {
        Assert.Equal(6, RoundTablePlan.Splits(Panel).Count);
        Assert.Empty(RoundTablePlan.Splits([Read("agent", 8), Read("harsh-critic", 0)]));
    }

    [Fact]
    public void TheHostCannotCloseOrMoveOnWhileARebuttalIsOwed()
    {
        var table = Raise(Begun(), Panel);
        table = FinishRound(table, Panel, othersSpeak: false);

        var moved = RoundTablePlan.Apply(table, new HostMove("On we go.", "", "", "", Close: true), Panel);

        Assert.Equal(["Overall thoughts"], moved.Covered);
        Assert.False(moved.CloseAsked);
        Assert.NotEqual(string.Empty, moved.Next!.Answering);
        Assert.Null(RoundTablePlan.Direction(table, Panel).Raise);
    }

    [Fact]
    public void PastTheCapOnTheOpeningOwedRebuttalsAreCuedStraightThenTheShowMovesOn()
    {
        var panel = new[] { Read("agent", 8), Read("harsh-critic", 3) };
        var table = Begun() with
        {
            Covered = ["Overall thoughts"],
            Turns = [.. Enumerable.Range(0, RoundTablePlan.PartRoundCap)
                .Select(_ => new RoundTableTurn(RoundTablePlan.HostId, "Chatter.") { Topic = "Overall thoughts" })],
        };

        for (var owed = 0; owed < 2; owed++)
        {
            var step = RoundTablePlan.Next(table, panel);
            Assert.Equal(RoundTableStepKind.ReaderTurn, step.Kind);
            table = RoundTablePlan.Spoken(table with { Next = step.Cue }, "Answer.");
        }

        Assert.Equal(RoundTableStepKind.HostTurn, RoundTablePlan.Next(table, panel).Kind);
        Assert.Equal("Characters", RoundTablePlan.Direction(table, panel).Raise!.Topic);
    }

    [Fact]
    public void AfterTheHostSpeaksEveryReaderGetsAChanceBeforeTheHostSpeaksAgain()
    {
        var table = Raise(Begun(), Agreeing);

        var spoke = new List<string>();
        while (RoundTablePlan.Next(table, Agreeing) is { Kind: RoundTableStepKind.ReaderTurn } step)
        {
            spoke.Add(step.Cue!.Speaker);
            table = RoundTablePlan.Spoken(table with { Next = step.Cue }, "My take.");
        }

        Assert.Equal(Agreeing.Select(review => review.PersonaId).Order(), spoke.Order());
        Assert.Equal("agent", spoke[0]);
        Assert.Equal(RoundTableStepKind.HostTurn, RoundTablePlan.Next(table, Agreeing).Kind);
    }

    [Fact]
    public void AReaderNamedInTheLastLineComesInNext()
    {
        var table = Raise(Begun(), Agreeing);
        table = RoundTablePlan.Spoken(table, "I liked it, but Ina will tell you the ending is rushed.");

        var step = RoundTablePlan.Next(table, Agreeing);

        Assert.Equal("fellow-writer", step.Cue!.Speaker);
        Assert.True(step.Cue.MayPass);
    }

    [Fact]
    public void AReaderWhoOwesARebuttalIsCuedToAnswerAndMayNotPass()
    {
        var panel = new[] { Read("agent", 8), Read("harsh-critic", 3), Read("fellow-writer", 6) };
        var table = Raise(Begun(), panel);
        table = RoundTablePlan.Spoken(table, "I loved it.");

        var step = RoundTablePlan.Next(table, panel);

        Assert.Equal("harsh-critic", step.Cue!.Speaker);
        Assert.Equal("agent", step.Cue.Answering);
        Assert.False(step.Cue.MayPass);
    }

    [Fact]
    public void AReaderWithNothingToAddPassesAndLeavesNoLine()
    {
        var table = Raise(Begun(), Agreeing);
        table = RoundTablePlan.Spoken(table, "I liked it.");
        var step = RoundTablePlan.Next(table, Agreeing);

        table = RoundTablePlan.Spoken(table with { Next = step.Cue }, "");

        Assert.Equal(2, table.Turns.Count);
        Assert.DoesNotContain(step.Cue!.Speaker, table.Waiting);
    }

    [Fact]
    public void AReaderTheHostAskedDirectlyMayNotPass()
    {
        var table = Raise(Begun(), Agreeing);

        Assert.False(table.Next!.MayPass);
        Assert.Throws<InvalidOperationException>(() => RoundTablePlan.Spoken(table, "  "));
    }

    [Fact]
    public void SpeakersAreNamedByTheirReaderNamesAndTheHostAsTaeBoll()
    {
        Assert.Equal("Tae Boll", RoundTablePlan.Name(RoundTablePlan.HostId));
        Assert.Equal("Hugo Hook", RoundTablePlan.Name("agent"));
    }

    [Fact]
    public void TheTableRoundTripsAndDamageIsAnEmptyTable()
    {
        var table = Raise(Begun(), Panel);
        table = RoundTablePlan.Spoken(table, "I loved it.");
        table = RoundTablePlan.Closed(table, "Bye.", new RoundTableSummary(["a"], ["b"]));

        var read = RoundTableCodec.Read(RoundTableCodec.Write(table));

        Assert.Equal(table.Turns, read.Turns);
        Assert.Equal(table.Agenda, read.Agenda);
        Assert.Equal(AgendaKind.Unit, read.Agenda[3].Kind);
        Assert.Equal(["a"], read.Summary!.Agreed);
        Assert.Equal(["b"], read.Summary.StillDiffer);
        Assert.Empty(RoundTableCodec.Read("garbage").Turns);
        Assert.Empty(RoundTableCodec.Read(null).Turns);
    }
}
