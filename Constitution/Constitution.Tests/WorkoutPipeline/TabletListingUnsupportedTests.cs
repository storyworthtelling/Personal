using System.Net;
using Constitution.Domain.Delivery;
using Constitution.Domain.Workouts.Pipeline;
using Constitution.Infrastructure.Delivery;
using Constitution.Infrastructure.Meals;
using Constitution.Infrastructure.Workouts;
using Storyworthtelling.Paper;
using static Constitution.Tests.Calendar.InventedFamily;

namespace Constitution.Tests.WorkoutPipeline;

/// <summary>
/// The reMarkable cloud answered the listing call with 405 (MethodNotAllowed), so every delivery that looked the title up first uploaded nothing,
/// while Foreword, which uploads straight away, kept delivering. A tablet that cannot be listed is not one that cannot be uploaded to: a first send
/// has nothing it knows to be there and goes ahead; a replacement or a withdrawal cannot see what it would take off, so it leaves the page where it
/// is (never a second document, never a page with ink on it taken away).
/// </summary>
public class TabletListingUnsupportedTests
{
    private static readonly DateOnly Day = new(2026, 12, 6);
    private static readonly byte[] Pages = [1, 2, 3];
    private static readonly string Name = DeliveredName.For(DeliveryKind.Workout, Day, Sam);

    private static HttpRequestException NotAllowed() => new("reMarkable list failed: 405 (MethodNotAllowed)", null, HttpStatusCode.MethodNotAllowed);

    private static (WorkoutDocumentDelivery Workouts, MealDocumentDelivery Meals, FakeTablet Tablet) Make(Exception? listFails)
    {
        var tablet = new FakeTablet { ListFails = listFails };
        var service = new DeliveryService(new PaperDelivery(tablet), new Access(), () => Est(12, 6, 6));
        return (new WorkoutDocumentDelivery(service, tablet, new FakeInkProbe()), new MealDocumentDelivery(service, tablet, new FakeInkProbe()), tablet);
    }

    [Theory]
    [InlineData(HttpStatusCode.MethodNotAllowed, true)]
    [InlineData(HttpStatusCode.NotImplemented, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public void OnlyAnAnswerThatSaysListingIsNotOfferedCountsAsUnsupported(HttpStatusCode status, bool expected) =>
        Assert.Equal(expected, TabletListing.IsUnsupported(new HttpRequestException("x", null, status)));

    [Fact]
    public void NoStatusOrAnotherFailureIsNotUnsupported()
    {
        Assert.False(TabletListing.IsUnsupported(new HttpRequestException("no network")));
        Assert.False(TabletListing.IsUnsupported(new TimeoutException()));
        Assert.False(TabletListing.IsUnsupported(null));
    }

    [Fact]
    public async Task AFirstWorkoutSendUploadsWhenTheTabletCannotBeListed()
    {
        var (workouts, _, tablet) = Make(NotAllowed());

        var sent = await workouts.SendAsync(Day, Sam, Pages);

        Assert.True(sent.Delivered);
        Assert.Equal(["list", "upload:" + Name], tablet.Calls);
    }

    [Fact]
    public async Task AWorkoutReplacementLeavesThePageWhenTheTabletCannotBeListed()
    {
        var (workouts, _, tablet) = Make(NotAllowed());

        var sent = await workouts.ReplaceAsync(Day, Sam, Pages);

        Assert.False(sent.Delivered);
        Assert.Null(sent.Failure);
        Assert.Equal(PageInk.Unknown, sent.Kept!.Ink);
        Assert.IsType<HttpRequestException>(sent.Kept.Failure);
        Assert.Equal(["list"], tablet.Calls);
    }

    [Fact]
    public async Task AWorkoutWithdrawalLeavesThePageWhenTheTabletCannotBeListed()
    {
        var (workouts, _, tablet) = Make(NotAllowed());

        var withdrawn = await workouts.WithdrawAsync(Day, Sam);

        Assert.Null(withdrawn.Failure);
        Assert.Equal(PageInk.Unknown, withdrawn.Kept!.Ink);
        Assert.Equal(["list"], tablet.Calls);
    }

    [Fact]
    public async Task AFirstMealSendUploadsAndAReplacementLeavesThePageWhenTheTabletCannotBeListed()
    {
        var (_, meals, tablet) = Make(NotAllowed());
        var name = DeliveredName.For(DeliveryKind.Workout, Day, Sam);

        var first = await meals.SendAsync(DeliveryKind.Workout, Day, Sam, Pages, mayReplaceBlank: true, CancellationToken.None);
        var replaced = await meals.ReplaceAsync(DeliveryKind.Workout, Day, Sam, Pages, CancellationToken.None);

        Assert.True(first.Delivered);
        Assert.Equal(["list", "upload:" + name, "list"], tablet.Calls);
        Assert.False(replaced.Delivered);
        Assert.Equal(PageInk.Unknown, replaced.Kept!.Ink);
    }

    [Fact]
    public async Task AnyOtherListingFailureStillUploadsNothing()
    {
        var (workouts, _, tablet) = Make(new HttpRequestException("no network"));

        var sent = await workouts.SendAsync(Day, Sam, Pages);

        Assert.False(sent.Delivered);
        Assert.NotNull(sent.Failure);
        Assert.Equal(["list"], tablet.Calls);
    }
}
