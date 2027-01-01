using Storyworthtelling.Voice.Secrets;

namespace Index.Infrastructure.Vault;

/// <summary>
/// How an install folds its Plaid section into the shared vault. A Save merges; it never replaces.
///
/// <para>An install that holds no Plaid credentials of its own — hers, always; the owner's before
/// restore has run — has nothing in this section to say. Writing its blank values would erase the
/// owner's client id, secret and every bank access token from the vault, which is the only copy that
/// survives a factory reset. So with no local credentials the section is returned untouched. With
/// credentials the section is written as before, except that a blank field never overwrites a
/// non-blank one already in the vault.</para>
///
/// <para>A bank leaves the vault only because the owner removed it, never because this phone doesn't hold it:
/// after a reset whose restore failed, the phone's own list is empty and the vault's is the only copy of keys
/// Plaid will not hand out twice.</para>
/// </summary>
public static class PlaidVaultMerge
{
    public static SecretsVault Apply(
        SecretsVault vault, string localClientId, string localSecret, string environment,
        IReadOnlyList<PlaidItem> localItems, IReadOnlyCollection<string>? removedItemIds = null)
    {
        if (string.IsNullOrEmpty(localClientId) && string.IsNullOrEmpty(localSecret))
        {
            return vault;
        }

        var existing = vault.Plaid;
        return vault with
        {
            Plaid = new PlaidSecrets(
                string.IsNullOrEmpty(localClientId) ? existing.ClientId : localClientId,
                string.IsNullOrEmpty(localSecret) ? existing.Secret : localSecret,
                environment)
            {
                Items = Items(existing.Items, localItems, removedItemIds ?? []),
            },
        };
    }

    /// <summary>The vault's banks this install may bring back: all but the ones the owner removed here, which stay
    /// listed until a save has taken them off.</summary>
    public static IReadOnlyList<PlaidItem> ToRestore(PlaidSecrets plaid, IReadOnlyCollection<string> removedItemIds) =>
        plaid.Items.Where(item => !removedItemIds.Contains(item.ItemId)).ToList();

    // This phone's banks in the owner's order, then the vault's others. A hand-entered bank has no key to keep.
    private static IReadOnlyList<PlaidItem> Items(
        IReadOnlyList<PlaidItem> inVault, IReadOnlyList<PlaidItem> local, IReadOnlyCollection<string> removed) =>
        local.Concat(inVault)
            .Where(item => !string.IsNullOrEmpty(item.ItemId) && !removed.Contains(item.ItemId))
            .DistinctBy(item => item.ItemId)
            .ToList();
}
