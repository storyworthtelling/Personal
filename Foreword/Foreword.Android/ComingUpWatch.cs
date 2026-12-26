using Android.Content.PM;
using Android.Provider;
using Foreword.Domain.ComingUp;
using Foreword.Infrastructure.Chores;
using Foreword.Infrastructure.ComingUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android;

/// <summary>
/// The morning's look at what is coming up (Lapses, the owner's approved boards 4 to 6), before the chores are planned so a
/// shared gift is somebody's the same morning. Never throws: a look that fails leaves the last one's list. Counts only in the log.
/// </summary>
internal static class ComingUpWatch
{
    public static async Task RunAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        try
        {
            // The other phone may have asked for the same gift already.
            await services.GetRequiredService<ChoreFile>().SyncAsync(cancellationToken);
            var result = await services.GetRequiredService<ComingUpRun>().RunAsync(today, cancellationToken);
            MauiLog.Current?.Write("ComingUp", result is { ReadAll: true, ContactsRead: true } ? LogLevel.Information : LogLevel.Warning, result.LogLine(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("ComingUp", LogLevel.Warning, "What is coming up wasn’t looked at", exception);
        }
    }
}

/// <summary>The birthdays in this phone's contacts. Null when the phone won't let Foreword read them.</summary>
internal static class ContactBirthdays
{
    public static IReadOnlyList<ContactBirthday>? Read()
    {
        var context = global::Android.App.Application.Context;
        if (context.CheckSelfPermission(global::Android.Manifest.Permission.ReadContacts) != Permission.Granted)
        {
            return null;
        }

        var found = new List<ContactBirthday>();

        // "vnd.android.cursor.item/contact_event" is Event.CONTENT_ITEM_TYPE, "data1" its date and "data2" its type, 3 being a birthday.
        using var cursor = context.ContentResolver?.Query(
            ContactsContract.Data.ContentUri!, ["display_name", "data1", "starred"], // not copy: column names
            "mimetype = ? AND data2 = 3", ["vnd.android.cursor.item/contact_event"], null); // not copy: a query
        while (cursor is not null && cursor.MoveToNext())
        {
            if (ContactBirthday.Read(cursor.GetString(0), cursor.GetString(1), cursor.GetInt(2) != 0) is { } birthday)
            {
                found.Add(birthday);
            }
        }

        return cursor is null ? null : found;
    }
}
