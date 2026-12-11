using Foreword.Domain.Tasks;

namespace Foreword.Domain.Interfaces;

/// <summary>
/// This install's owner's day shape right now: their own work start and the household's bedtime.
/// Read when a sentence is turned into a task, so the settings may change between mornings.
/// </summary>
public interface IDayShapeSource
{
    DayShape Current();
}
