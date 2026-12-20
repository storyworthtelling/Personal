using Xunit;
using Codex.Domain.Post;

namespace Codex.Tests.Post;

/// <summary>
/// Release 2's "messages become work" (the owner's approved boards 8 and 9): a long press on a piece offers it as a task, an
/// event or a chore, Claude reads it back, and the owner changes anything before it goes to Foreword or the calendar.
/// </summary>
public class MessageWorkTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 23);

    [Fact]
    public void ATaskReadsItsWordsDayBandAndMinutes()
    {
        var reading = MessageWork.Read(WorkKind.Task,
            """{"title":"Pick up the cake from Hollis Bakery","day":"2026-12-25","time":"17:00","band":"day","minutes":20}""",
            "Can you grab the cake on Friday?", Wednesday);

        Assert.Equal("Pick up the cake from Hollis Bakery", reading.Title);
        Assert.Equal(new DateOnly(2026, 12, 25), reading.Day);
        Assert.Equal(new TimeOnly(17, 0), reading.At);
        Assert.Equal(WorkBand.Day, reading.Band);
        Assert.Equal(20, reading.Minutes);
        Assert.True(reading.Read);
    }

    [Fact]
    public void AReplyThatWontReadFallsBackToTheMessagesOwnWords()
    {
        var reading = MessageWork.Read(WorkKind.Task, "not json", "  Bring the folding table.\nThanks!  ", Wednesday);

        Assert.Equal("Bring the folding table.", reading.Title);
        Assert.Null(reading.Day);
        Assert.False(reading.Read);
    }

    [Fact]
    public void ADayInThePastOrNonsenseIsDropped()
    {
        var reading = MessageWork.Read(WorkKind.Task,
            """{"title":"Call back","day":"2025-01-01","minutes":900,"band":"noon"}""", "x", Wednesday);

        Assert.Null(reading.Day);
        Assert.Null(reading.Band);
        Assert.Null(reading.Minutes);
    }

    [Fact]
    public void ALongTitleIsCutBetweenWords()
    {
        var words = string.Join(' ', Enumerable.Repeat("word", 60));

        var reading = MessageWork.Read(WorkKind.Task, null, words, Wednesday);

        Assert.True(reading.Title.Length <= MessageWork.MostTitle);
        Assert.EndsWith("…", reading.Title);
        Assert.DoesNotContain("wor…", reading.Title);
    }

    [Fact]
    public void TheReadBackOfATaskSaysTheDayAndTheBandInWords()
    {
        var reading = new WorkReading(WorkKind.Task, "Pick up the cake", new DateOnly(2026, 12, 25), new TimeOnly(17, 0), WorkBand.Day, 20);

        var rows = MessageWork.Rows(reading, Wednesday);

        Assert.Equal(
            [("Task", "Pick up the cake"), ("Day", "Friday"), ("When", "During the day, before 5:00 pm"), ("Minutes", "20")],
            rows);
    }

    [Fact]
    public void TheReadBackOfAnEventSaysItsTime()
    {
        var reading = new WorkReading(WorkKind.Event, "Dinner with Owen", Wednesday.AddDays(1), new TimeOnly(19, 0), null, null);

        Assert.Equal([("Event", "Dinner with Owen"), ("Day", "Tomorrow"), ("Time", "7:00 pm")], MessageWork.Rows(reading, Wednesday));
    }

    [Fact]
    public void AnEventWithNoTimeIsAllDayAndOneWithNoDayCantBeAdded()
    {
        Assert.Equal("All day", MessageWork.Rows(new WorkReading(WorkKind.Event, "Fair", Wednesday, null, null, null), Wednesday)[2].Value);
        Assert.Null(MessageWork.AsEvent(new WorkReading(WorkKind.Event, "Fair", null, null, null, null)));
        Assert.Equal(new ProposedEvent("Fair", Wednesday, null), MessageWork.AsEvent(new WorkReading(WorkKind.Event, "Fair", Wednesday, null, null, null)));
    }

    [Fact]
    public void AChoreSaysOnlyItsWordsAndMinutes()
    {
        var reading = new WorkReading(WorkKind.Chore, "Clear the gutters", null, null, null, 45);

        Assert.Equal([("Chore", "Clear the gutters"), ("Minutes", "45")], MessageWork.Rows(reading, Wednesday));
    }

    [Fact]
    public void ADayFarOffIsItsDateAndNoDaySaysSo()
    {
        Assert.Equal("Today", MessageWork.DayWords(Wednesday, Wednesday));
        Assert.Equal("Monday", MessageWork.DayWords(new DateOnly(2026, 12, 28), Wednesday));
        Assert.Equal("Jan 8, 2027", MessageWork.DayWords(new DateOnly(2027, 1, 8), Wednesday));
        Assert.Equal("No day", MessageWork.DayWords(null, Wednesday));
    }

    [Fact]
    public void TheDaysOnOfferAreTheNextWeekAndNoDay()
    {
        var days = MessageWork.DaysOnOffer(Wednesday);

        Assert.Equal(8, days.Count);
        Assert.Equal(Wednesday, days[0]);
        Assert.Null(days[^1]);
    }

    [Theory]
    [InlineData("7pm", 19, 0)]
    [InlineData("7:30 PM", 19, 30)]
    [InlineData("09:15", 9, 15)]
    [InlineData("noon", 12, 0)]
    public void ATypedTimeReads(string typed, int hour, int minute) =>
        Assert.Equal(new TimeOnly(hour, minute), MessageWork.ParseTime(typed));

    [Fact]
    public void ATimeThatWontReadIsNull() => Assert.Null(MessageWork.ParseTime("later"));

    [Fact]
    public void WhatCrossesToForewordIsADigestNeverTheSourceId()
    {
        var reading = new WorkReading(WorkKind.Task, "Pick up the cake", new DateOnly(2026, 12, 25), null, WorkBand.Morning, 20);

        var payload = MessageWork.Payload(reading, "sms:12345");

        Assert.Equal(16, payload.Id.Length);
        Assert.DoesNotContain("12345", payload.Id);
        Assert.Equal("task", payload.Kind);
        Assert.Equal("2026-12-25", payload.Day);
        Assert.Equal("morning", payload.Band);
        Assert.Equal(20, payload.Minutes);
        Assert.NotEqual(payload.Id, MessageWork.Payload(reading with { Kind = WorkKind.Chore }, "sms:12345").Id);
    }

    [Fact]
    public void AnEventNeverCrossesToForeword() =>
        Assert.Throws<ArgumentException>(() => MessageWork.Payload(new WorkReading(WorkKind.Event, "x", Wednesday, null, null, null), "s"));

    [Fact]
    public void ThePromptCarriesTheDayAndTheWordsButNoNumberOfTheSender()
    {
        var prompt = MessageWork.Prompt(WorkKind.Task, "Marta", "Can you grab the cake on Friday?", Wednesday);

        Assert.Contains("Wednesday, 2026-12-23", prompt);
        Assert.Contains("Can you grab the cake on Friday?", prompt);
        Assert.Contains("Marta", prompt);
    }

    [Fact]
    public void AMailsWordsAreItsSubjectOverItsBody()
    {
        var mail = new Codex.Domain.Timeline.TimelineItem(Codex.Domain.Timeline.TimelineItemKind.Email, "m@example.com", DateTimeOffset.UnixEpoch, "snip", true, "e1")
        {
            Subject = "Bake sale",
            Body = "Bring the table",
        };

        Assert.Equal("Bake sale\nBring the table", MessageWork.WordsOf(mail));
        Assert.Null(MessageWork.WordsOf(new Codex.Domain.Timeline.TimelineItem(Codex.Domain.Timeline.TimelineItemKind.Call, "c", DateTimeOffset.UnixEpoch, null, true, "c1")));
    }
}
