using System.Net;
using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Tasks;
using Microsoft.Extensions.Options;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>Away days (Lapses, the owner's approved boards 1 to 3). Invented trips and tasks.</summary>
public class AwayDaysTests
{
    private static readonly DateOnly Friday = new(2026, 1, 2);
    private static readonly DateOnly Sunday = new(2026, 1, 4);

    private static readonly AwayTrip Lake = AwayTrip.Of("Lake trip", Friday, Sunday, isBooking: false);

    private static AwayPause Away(params AwayTrip[] trips) => new() { Trips = trips };

    private static CalendarEvent AllDay(string title, DateOnly from, DateOnly until) => new()
    {
        Title = title,
        IsAllDay = true,
        Start = from.ToDateTime(TimeOnly.MinValue),
        End = until.AddDays(1).ToDateTime(TimeOnly.MinValue),
    };

    private static ForewordTask Rule(string title, bool? needsHome = null) =>
        new() { Id = title, Title = title, Kind = TaskKind.Rule, Repeat = Repeat.Daily, NeedsHome = needsHome };

    private static readonly ForewordTask Ferns = new()
    {
        Id = "ferns", Title = "Water the ferns", Kind = TaskKind.Rule, Repeat = Repeat.Weekly, Every = 2,
        Days = [DayOfWeek.Sunday], Starts = Sunday, NeedsHome = true,
    };

    // ---- finding trips ----

    [Theory]
    [InlineData("Lake trip")]
    [InlineData("Beach vacation")]
    [InlineData("Regional conference")]
    [InlineData("Camping with the cousins")]
    public void AnAllDayEventOfMoreThanADayThatReadsAsTravelIsATrip(string title)
    {
        var trip = Assert.Single(TripFinder.Find([AllDay(title, Friday, Sunday)], Friday));

        Assert.Equal((Friday, Sunday, false), (trip.From, trip.Until, trip.IsBooking));
    }

    [Theory]
    [InlineData("School holiday")]
    [InlineData("Holiday, office closed")]
    [InlineData("Robin’s field trip")]
    [InlineData("Dental week")]
    [InlineData("Strip the paint")]
    public void WhatIsNotTravelIsNotATrip(string title) =>
        Assert.Empty(TripFinder.Find([AllDay(title, Friday, Sunday)], Friday));

    [Fact]
    public void ADayTripIsNotAnAwayDay() => Assert.Empty(TripFinder.Find([AllDay("Day trip", Friday, Friday)], Friday));

    [Fact]
    public void AHotelBookingCountsFromOneNightTimedOrAllDay()
    {
        var timed = new CalendarEvent { Title = "Harbor Inn", Start = Friday.ToDateTime(new TimeOnly(15, 0)), End = Friday.AddDays(1).ToDateTime(new TimeOnly(11, 0)) };

        var trips = TripFinder.Find([timed, AllDay("Stay at Pine Cottage", Friday.AddDays(9), Friday.AddDays(11))], Friday);

        Assert.Equal([Friday.AddDays(1), Friday.AddDays(11)], trips.Select(trip => trip.Until));
        Assert.All(trips, trip => Assert.True(trip.IsBooking));
    }

    [Fact]
    public void DinnerAtALodgeIsNotANightAway()
    {
        var dinner = new CalendarEvent { Title = "Dinner at the lodge", Start = Friday.ToDateTime(new TimeOnly(18, 0)), End = Friday.ToDateTime(new TimeOnly(20, 0)) };

        Assert.Empty(TripFinder.Find([dinner], Friday));
    }

    [Fact]
    public void ABookingInsideATripIsPartOfItAndOneTripOnTwoCalendarsIsOne()
    {
        var trips = TripFinder.Find(
            [AllDay("Lake trip", Friday, Sunday), AllDay("Lake Trip", Friday, Sunday), AllDay("Harbor Inn", Friday, Sunday)], Friday);

        Assert.Equal("Lake trip", Assert.Single(trips).Title);
    }

    [Fact]
    public void ATripAlreadyOverIsNotFound() =>
        Assert.Empty(TripFinder.Find([AllDay("Lake trip", Friday, Sunday)], Sunday.AddDays(1)));

    // ---- what counts as away ----

    [Fact]
    public void AFoundTripIsAwayUntilItIsLetGoAndNotAwayCanBeTakenBack()
    {
        var away = Away(Lake);
        Assert.True(away.Covers(Friday));

        var home = away.NotAway(Lake.Key);
        Assert.False(home.Covers(Friday));
        Assert.True(home.AwayAfterAll(Lake.Key).Covers(Friday));
    }

    [Fact]
    public void NotAwayHoldsThroughTheNextLookAndIsForgottenWithItsTrip()
    {
        var home = Away(Lake).NotAway(Lake.Key);

        Assert.False(home.WithFound([Lake]).Covers(Friday));
        Assert.Empty(home.WithFound([]).LetGo);
    }

    [Fact]
    public void TripsThatTouchAreOneStretch()
    {
        var away = Away(Lake) with { From = Sunday.AddDays(1), Until = Sunday.AddDays(3) };

        Assert.Equal(Sunday.AddDays(3), away.UntilOn(Friday));
        Assert.Null(away.UntilOn(Friday.AddDays(-1)));
        Assert.Equal("Away until Wed 7 Jan", AwayWords.Status(away, Friday));
    }

    [Fact]
    public void PickingOneDateIsADayAwayRatherThanHalfARange()
    {
        Assert.Equal(1, AwayPause.None.Starting(Friday).Mornings());
        Assert.Equal(3, AwayPause.None.Starting(Friday).Ending(Sunday).Mornings());
        Assert.Equal(1, (AwayPause.None with { From = Friday, Until = Sunday }).Starting(Sunday.AddDays(4)).Mornings());
        Assert.Equal(1, (AwayPause.None with { From = Friday, Until = Sunday }).Ending(Friday.AddDays(-4)).Mornings());
    }

    [Fact]
    public void DatesBehindTodayReadAsNotSet() =>
        Assert.Null((AwayPause.None with { From = Friday, Until = Sunday }).Current(Sunday.AddDays(1)).From);

    /// <summary>A pause stored before trips existed has neither list, and still means what it meant.</summary>
    [Fact]
    public void AnOlderPauseStillReadsAndTripsSurviveTheStore()
    {
        var older = CalendarMappingCodec.Read<AwayPause>("""{"From":"2026-01-02","Until":"2026-01-04","PauseRecurring":true,"PauseWorkBlocks":false,"StillDeliver":true,"Mornings":3}""")!;
        Assert.True(older.Covers(Sunday));
        Assert.False(older.PauseWorkBlocks);

        var kept = CalendarMappingCodec.Read<AwayPause>(CalendarMappingCodec.Write(Away(Lake).NotAway(Lake.Key)))!;
        Assert.Equal(Lake, Assert.Single(kept.Trips));
        Assert.Equal([Lake.Key], kept.LetGo);
    }

    // ---- what waits ----

    [Fact]
    public void OnlyWhatNeedsTheOwnerAtHomeWaits()
    {
        var printed = TaskPlacement.ForToday(
            [Rule("Read", needsHome: false), Rule("Bins", needsHome: true), Rule("Unasked")], Friday, _ => 0, Away(Lake));

        Assert.Equal(["Read"], printed.Select(item => item.Task.Title));
    }

    [Fact]
    public void WaitingListsWhatTheTripMissesAndWhenItIsBack()
    {
        var monthly = new ForewordTask { Id = "m", Title = "Change the filter", Kind = TaskKind.Rule, Repeat = Repeat.Monthly, Starts = new DateOnly(2025, 12, 20) };
        var lawn = new ForewordTask { Id = "l", Title = "Rake", Kind = TaskKind.Smart, Window = TaskWindow.Weekend };

        var waiting = TaskAway.Tasks([Ferns, Rule("Sweep the porch"), Rule("Read", needsHome: false), monthly, lawn], Away(Lake), Friday);

        Assert.Equal(
            ["Sweep the porch · back Mon 5 Jan", "Rake · back Sat 10 Jan", "Water the ferns · back Sun 18 Jan"],
            waiting.Select(item => item.Line));
    }

    [Fact]
    public void NothingWaitsAtHomeOrWhenTasksPrintAnyway()
    {
        Assert.Empty(TaskAway.Tasks([Ferns], Away(Lake), Friday.AddDays(-1)));
        Assert.Empty(TaskAway.Tasks([Ferns], Away(Lake) with { PauseRecurring = false }, Friday));
    }

    [Fact]
    public void TheEditorSaysWhichOfTheNextDaysWaits()
    {
        Assert.Equal("Next: Sun 4 Jan waits · Sun 18 Jan · Sun 1 Feb", Recurrence.NextLine(Ferns, Friday, Away(Lake)));
        Assert.Equal("Next: Sun 4 Jan · Sun 18 Jan · Sun 1 Feb", Recurrence.NextLine(Ferns with { NeedsHome = false }, Friday, Away(Lake)));
        Assert.Equal("While you’re away it waits.", AwayWords.NeedsHome(Ferns));
        Assert.Equal("Foreword’s guess. While you’re away it still prints.", AwayWords.NeedsHome(HomeNeeds.Guessed(Ferns, false)));
    }

    [Fact]
    public void AChoreNobodyAtHomeTookWaitsToo()
    {
        var away = HouseholdAway.Of([KeyValuePair.Create<string, IReadOnlyList<AwayDays>>("alex", [new AwayDays(Friday, Sunday)])]);
        var bins = new SharedChore { Task = Rule("Bins"), AssigneeId = "alex" };
        var call = new SharedChore { Task = Rule("Call the school", needsHome: false), AssigneeId = "alex" };
        var lent = SharedChores.StandIn(bins with { Task = Rule("Recycling") }, "sam", Sunday);

        Assert.Equal(["Bins · back Mon 5 Jan"], TaskAway.Chores([bins, call, lent], away, "alex", Friday).Select(item => item.Line));
        Assert.Empty(TaskAway.Chores([bins], away, "sam", Friday));
    }

    // ---- the guess ----

    [Fact]
    public void AReplyIsReadByNumberAndAnythingElseIsLeftOut()
    {
        var answers = HomeNeeds.Parse("Here: {\"1\": true, \"2\": \"maybe\", \"3\": false, \"9\": true}", asked: 3);

        Assert.Equal([(0, true), (2, false)], answers.OrderBy(a => a.Key).Select(a => (a.Key, a.Value)));
        Assert.Empty(HomeNeeds.Parse("no idea", 3));
        Assert.Empty(HomeNeeds.Parse("{\"1\": tr}", 3));
    }

    private sealed class Store(params ForewordTask[] tasks) : ITaskStore
    {
        private readonly Dictionary<string, ForewordTask> held = tasks.ToDictionary(task => task.Id);
        public IReadOnlyList<ForewordTask> All() => [.. held.Values];
        public void Save(ForewordTask task) => held[task.Id] = task;
        public void Delete(string id) => held.Remove(id);
        public AwayPause Away { get; set; } = AwayPause.None;
        public bool GoogleAbsorbed { get; set; } = true;
    }

    private sealed class Reader(Dictionary<int, bool> answers) : IHomeNeedReader
    {
        public IReadOnlyList<string>? Asked { get; private set; }

        public Task<IReadOnlyDictionary<int, bool>> ReadAsync(IReadOnlyList<string> titles, CancellationToken cancellationToken)
        {
            Asked = titles;
            return Task.FromResult<IReadOnlyDictionary<int, bool>>(answers);
        }
    }

    [Fact]
    public async Task OnlyRepeatingTasksNobodyAnsweredForAreAskedAbout()
    {
        var store = new Store(Rule("Read"), Rule("Bins", needsHome: true), new ForewordTask { Id = "o", Title = "Once", Kind = TaskKind.Once }, Rule("Hum"));
        var reader = new Reader(new() { [0] = false });

        var run = await new HomeNeedGuesses(store, reader).RunAsync(null, default);

        Assert.Equal(["Read", "Hum"], reader.Asked);
        Assert.Equal((2, 1), (run!.Asked, run.Answered));
        Assert.Equal((false, true), (store.All().Single(t => t.Title == "Read").NeedsHome, store.All().Single(t => t.Title == "Read").NeedsHomeGuessed));
        Assert.Null(store.All().Single(t => t.Title == "Hum").NeedsHome);
        Assert.DoesNotContain("Read", run.LogLine());
    }

    [Fact]
    public async Task WithNothingToAskClaudeIsNotCalled()
    {
        var reader = new Reader([]);

        Assert.Null(await new HomeNeedGuesses(new Store(Rule("Bins", needsHome: true)), reader).RunAsync(null, default));
        Assert.Null(reader.Asked);
    }

    [Fact]
    public async Task ARefusedCallAnswersNothing()
    {
        var reader = new ClaudeHomeNeedReader(new HttpClient(new Refusing()), Options.Create(new AnthropicOptions { ApiKey = "key" }));

        Assert.Empty(await reader.ReadAsync(["Bins"], default));
    }

    private sealed class Refusing : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("{}") });
    }
}
