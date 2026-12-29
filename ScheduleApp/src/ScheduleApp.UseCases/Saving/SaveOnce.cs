using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Saving;

/// <summary>
/// A new record's save, made once however often it's sent (docs/adr/0021). The network can fail after ScheduleApp Server has saved and
/// before the app hears of it: the user saves again, and a second line would be paid twice. The form gives a new record a
/// key and sends it with each try; the key is kept in the save's own transaction, so one stands exactly when the other
/// does. The writes take turns (IUnitOfWork), so a try sent while the first is still running waits for it.
/// </summary>
internal sealed class SaveOnce(IUnitOfWork unitOfWork, ISaveKeyRepository keys)
{
    public const string ChangedSinceText = "Already saved, without your last changes. Open it from the list.";

    /// <summary>Runs <paramref name="save"/> in one transaction, or tells the id it made when it was sent before.</summary>
    /// <param name="key">The new record's; null for a saved one, which there's only one of.</param>
    /// <param name="what">What's being saved, so a key means one thing.</param>
    /// <param name="exists">Whether the record of that id is still there: one deleted since is saved anew.</param>
    public Task<int> RunAsync<TRequest>(
        Guid? key, string what, TRequest request, JsonTypeInfo<TRequest> type, Func<int, Task<bool>> exists, Func<Task<int>> save,
        CancellationToken cancellationToken) =>
        unitOfWork.RunAsync(
            async () =>
            {
                var contents = SHA256.HashData([.. Encoding.UTF8.GetBytes(what), 0, .. JsonSerializer.SerializeToUtf8Bytes(request, type)]);
                if (key is { } sent && await keys.FindAsync(sent, cancellationToken) is { } first)
                {
                    var made = int.Parse(first.Result, CultureInfo.InvariantCulture);
                    if (await exists(made))
                    {
                        return first.Contents.AsSpan().SequenceEqual(contents) ? made : throw new SavedSinceException(ChangedSinceText);
                    }
                }

                var id = await save();
                if (key is { } given)
                {
                    await keys.KeepAsync(new SaveKey { Key = given, Contents = contents, Result = id.ToString(CultureInfo.InvariantCulture) }, cancellationToken);
                }

                return id;
            },
            cancellationToken);
}
