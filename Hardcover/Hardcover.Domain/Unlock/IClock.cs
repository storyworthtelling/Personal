namespace Hardcover.Domain.Unlock;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
