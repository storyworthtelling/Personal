using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Authentication;
using Storyworthtelling.Cast;
using Storyworthtelling.Things;

namespace Binding.Infrastructure.Things;

/// <summary>A Google speaker, Hub or TV as one of the house's things: whether it answers, and how quickly. It has no off.</summary>
public sealed class CastSpeaker(Speaker speaker) : IThing
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    public async Task<ThingAnswer> ReadAsync(CancellationToken cancel)
    {
        var began = Stopwatch.GetTimestamp();
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        wait.CancelAfter(Patience);
        try
        {
            return new ThingAnswer(ThingOutcome.Answered, await CastSession.AnswersInAsync(speaker, wait.Token));
        }
        catch (Exception e) when (!cancel.IsCancellationRequested
            && (e is SocketException or IOException or AuthenticationException or TimeoutException or OperationCanceledException))
        {
            return new ThingAnswer(ThingOutcome.Silent, Stopwatch.GetElapsedTime(began));
        }
    }

    public Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel) =>
        throw new NotSupportedException("A speaker can't be switched on or off.");

    /// <summary>A speaker heard on the Wi-Fi as a thing. Null for a group, which is the speakers in it and nothing of its own.</summary>
    public static FoundThing? Heard(Speaker speaker) => Kind(speaker.Kind) is { } kind
        ? new FoundThing(speaker.Id, ThingRoad.Cast, kind, speaker.Host, Name: speaker.Name)
        : null;

    private static ThingKind? Kind(SpeakerKind kind) => kind switch
    {
        SpeakerKind.Speaker => ThingKind.Speaker,
        SpeakerKind.Display => ThingKind.Display,
        SpeakerKind.Television => ThingKind.Television,
        _ => null,
    };
}
