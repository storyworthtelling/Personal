using Foreword.Domain.Calendar;

namespace Foreword.Domain.Interfaces;

/// <summary>Claude's half of the month's picture: the month's entries in, a few plain subjects out; none on any failure.</summary>
public interface IMonthSubjectReader
{
    Task<IReadOnlyList<string>> Read(DateOnly today, IReadOnlyList<string> titles, CancellationToken cancellationToken);
}

/// <summary>Gemini's half: a prompt in, a picture or the reason there is none.</summary>
public interface IMonthPainter
{
    Task<MonthPainting> Paint(string prompt, CancellationToken cancellationToken);
}

/// <summary>Where each month's picture is backed up (Drive), so a reset phone takes it back rather than painting again.</summary>
public interface IMonthPictureBackup
{
    Task<byte[]?> Find(string month, CancellationToken cancellationToken);

    Task Keep(string month, byte[] picture, CancellationToken cancellationToken);
}
