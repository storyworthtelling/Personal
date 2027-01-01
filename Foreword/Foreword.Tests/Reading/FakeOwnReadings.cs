using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;

namespace Foreword.Tests.Reading;

/// <summary>One chapter to read, and what it was told of it.</summary>
public sealed class FakeOwnReadings : IOwnReadings
{
    public OwnReading Today { get; } = new(new ReadingPlace(7, 2), new ReadingPlace(7, 2), new ReadingPlace(7, 2, 2), []);

    public List<DateOnly> LandedOn { get; } = [];

    public List<DateOnly> CheckedOn { get; } = [];

    public Task<OwnReading?> ForAsync(DateOnly date, CancellationToken cancellationToken) => Task.FromResult<OwnReading?>(Today);

    public Task<string?> LineAsync(DateOnly date, CancellationToken cancellationToken) => Task.FromResult<string?>(Today.Place.Line);

    public void Landed(OwnReading reading, DateOnly date) => LandedOn.Add(date);

    public void Checked(DateOnly page) => CheckedOn.Add(page);
}
