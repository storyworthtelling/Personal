namespace Foreword.Domain.ComingUp;

/// <summary>Asking whether titles on the family's calendars are school events. The answer is read as the at-home one is.</summary>
public static class SchoolReading
{
    // not copy: the model's instruction
    public const string Instruction =
        "You are given a numbered list of event titles from a family’s calendar. For each one say whether it is a one-time event " +
        "that a child’s school, class or club is holding and a parent would want to hear about a week ahead. A concert, play, fair, " +
        "field trip, picture day, open house, conference with a teacher, themed dress day or a day school is closed is true. An " +
        "appointment, a doctor or dentist, an ordinary lesson or practice, church, travel, a meal, a birthday or anything for a " +
        "grown-up is false. Reply with only JSON of the form {\"1\": true, \"2\": false}, using the numbers given.";
}
