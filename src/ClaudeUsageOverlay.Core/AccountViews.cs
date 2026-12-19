namespace ClaudeUsageOverlay.Core;

/// <summary>One block of the overlay: an optional title and the snapshot it shows (null: waiting).</summary>
public sealed record AccountBlock(string? Title, UsageSnapshot? Snapshot);

/// <summary>Which accounts the overlay shows, how they are labelled and how the user cycles through them.</summary>
public static class AccountViews
{
    /// <summary>Follow the active session (usage.json).</summary>
    public const string Active = "active";

    /// <summary>One block per known account.</summary>
    public const string All = "all";

    public static bool IsValid(string? view) => view is Active or All || (view is not null && AccountIdentity.IsSafeId(view));

    /// <summary>Custom label from the config, else the plan name, the organisation name or the first 8 characters of the id.</summary>
    public static string Label(OverlayConfig config, AccountInfo account) =>
        config.AccountLabels.TryGetValue(account.Id, out var custom) && !string.IsNullOrWhiteSpace(custom)
            ? custom
            : account.Plan ?? account.Organization ?? Shorten(account.Id);

    /// <summary>Known accounts with their labels, sorted by label.</summary>
    public static IReadOnlyList<(string Id, string Label)> Known(OverlayConfig config, IReadOnlyList<UsageSnapshot> accounts) =>
        accounts
            .Where(snapshot => snapshot.Account is not null)
            .Select(snapshot => (snapshot.Account!.Id, Label: Label(config, snapshot.Account)))
            .OrderBy(entry => entry.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// The blocks to draw. <see cref="Active"/> follows the session's snapshot and gets a title only once more
    /// than one account is known; <see cref="All"/> draws every known account; an id draws that account, or a
    /// waiting block with its label when nothing is cached for it yet.
    /// </summary>
    public static IReadOnlyList<AccountBlock> Resolve(OverlayConfig config, UsageSnapshot? active, IReadOnlyList<UsageSnapshot> accounts)
    {
        var known = Known(config, accounts);
        switch (config.AccountView)
        {
            case All when known.Count > 0:
                return known.Select(entry => new AccountBlock(entry.Label, accounts.First(snapshot => snapshot.Account!.Id == entry.Id))).ToList();
            case Active or All:
                var title = known.Count > 1 && active?.Account is { } account ? Label(config, account) : null;
                return [new AccountBlock(title, active)];
            default:
                var id = config.AccountView;
                var selected = accounts.FirstOrDefault(snapshot => snapshot.Account?.Id == id);
                var label = selected?.Account is { } info ? Label(config, info) : Label(config, new AccountInfo(id, null, null));
                return [new AccountBlock(label, selected)];
        }
    }

    /// <summary>Order for cycling: active, each known account, all, then active again.</summary>
    public static string Next(string current, IReadOnlyList<(string Id, string Label)> known)
    {
        if (known.Count == 0)
        {
            return Active;
        }

        var order = new List<string> { Active };
        order.AddRange(known.Select(entry => entry.Id));
        order.Add(All);
        return order[(order.IndexOf(current) + 1) % order.Count];
    }

    private static string Shorten(string id) => id.Length <= 8 ? id : id[..8];
}
