using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Post's half of the car. Android Auto passes over a notice missing any of these, and says nothing, so each is held here.
/// Read by content, so it runs with no Android workload.
/// </summary>
public class PostInTheCarGuardTests
{
    private const string Post = "FocusPhone/Post.Android";

    private static string Code(string relative) =>
        Regex.Replace(LogLoopSource.File($"{Post}/{relative}"), @"///.*|// .*", string.Empty);

    [Fact]
    public void TheCarIsToldPostsTextsMayBeRead()
    {
        Assert.Contains("\"com.google.android.gms.car.application\", Resource = \"@xml/automotive_app_desc\"", LogLoopSource.File($"{Post}/PostApplication.cs"), StringComparison.Ordinal);
        Assert.Contains("<uses name=\"notification\" />", LogLoopSource.File($"{Post}/Resources/xml/automotive_app_desc.xml"), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryNoticeTheCarReadsCanBeAnsweredAndMarkedReadWithNothingOpening()
    {
        var notices = Code("Car/CarNotices.cs");

        Assert.Contains("SemanticActionReply)", notices, StringComparison.Ordinal);
        Assert.Contains("SemanticActionMarkAsRead)", notices, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(notices, @"SetShowsUserInterface\(false\)").Count);
        Assert.Single(Regex.Matches(notices, @"AddRemoteInput\("));
        // Both of the ways a notice is made go through the one that adds the two acts.
        Assert.Equal(2, Regex.Matches(notices, @"Answerable\(context, builder, threadKey, [^;]*\)\.SetStyle\(style\);").Count);
    }

    [Fact]
    public void OnlyTheReplyMayBeFilledInAndOnlyPostHearsIt()
    {
        var notices = Code("Car/CarNotices.cs");
        var receiver = Code("Car/CarReplyReceiver.cs");

        Assert.Single(Regex.Matches(notices, @"PendingIntentFlags\.Mutable"));
        Assert.Contains("CarReplyReceiver.ReplyAction, threadKey, to, conversationId, PendingIntentFlags.Mutable", notices, StringComparison.Ordinal);
        Assert.Contains("Exported = false", receiver, StringComparison.Ordinal);
        Assert.DoesNotContain("IntentFilter", receiver, StringComparison.Ordinal);
        Assert.Contains("SetClass(context, typeof(CarReplyReceiver))", receiver, StringComparison.Ordinal);
        // One intent a correspondence, or a reply could go to whoever wrote last.
        Assert.Contains("SetData(Android.Net.Uri.FromParts(\"post-car\", threadKey, null))", receiver, StringComparison.Ordinal);
    }

    [Fact]
    public void PostTakesOverFromMessagesOnlyInTheCarAndOnlyWhenItCanBeHeard()
    {
        var listener = Code("MessagesNotificationListener.cs");

        Assert.Single(Regex.Matches(listener, @"CancelNotification\("));
        Assert.Matches(@"if \(InTheCar\.Now\(this\) && [\w.]*NotificationManagerCompat\.From\(this\)!\.AreNotificationsEnabled\(\)\)\s*\{\s*CancelNotification\(sbn\.Key\);", listener);
        // Read first: a notice taken down before it is read is a text lost.
        Assert.True(listener.IndexOf("new MessagingNotice(", StringComparison.Ordinal) < listener.IndexOf("QuietInTheCar(sbn);", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCarIsAskedAboutOnlyAfterSpam()
    {
        var notifications = Code("SmsNotifications.cs");

        Assert.Single(Regex.Matches(notifications, @"CarNotices\.Speak\("));
        Assert.Matches(@"if \(driving\)\s*\{\s*CarNotices\.Speak\(context, builder, threadKey, title, sender, arriving\);", notifications);
        Assert.Contains("WristArrivals.Tell(context, arriving, driving);", notifications, StringComparison.Ordinal);
    }

    [Fact]
    public void AReplyThatDoesntGoIsSaidAndKept()
    {
        var receiver = Code("Car/CarReplyReceiver.cs");

        Assert.Equal(3, Regex.Matches(receiver, @"CarNotices\.Lost\(").Count);
        Assert.Contains("CarNotices.TakeLost(Host)", Code("MailboxArea.cs"), StringComparison.Ordinal);
    }

    // A log line is fixed words, a count or the road taken; never a name, a number or a word of a text.
    [Fact]
    public void NothingSaidIsWrittenDown()
    {
        var calls = LogLoopSource.Sources($"{Post}/Car")
            .SelectMany(source => Regex.Matches(source.Text, @"HeadLog\.(?:Info|Warn)\(InTheCar\.Tag, (?<words>[^;]*)\);").Select(match => match.Groups["words"].Value))
            .ToList();

        Assert.NotEmpty(calls);
        foreach (var secret in new[] { "threadKey", "words", "Words", "sender", "Sender", "title", " to", "arriving" })
        {
            Assert.All(calls, call => Assert.DoesNotMatch($@"\{{[^}}]*{secret}", call));
        }
        Assert.DoesNotContain("PostDiagnostics", string.Concat(LogLoopSource.Sources($"{Post}/Car").Select(source => source.Text)), StringComparison.Ordinal);
    }
}
