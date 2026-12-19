using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class AccountViewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);
    private static readonly UsageSnapshot Ultra = Snapshot("org-private", "Ultra", "x's Organization", 80);
    private static readonly UsageSnapshot Team = Snapshot("org-company", "Team", "Firma GmbH", 20);
    private static readonly OverlayConfig Defaults = new();

    private static UsageSnapshot Snapshot(string id, string? plan, string? organization, double sevenDay) =>
        new(1, "statusline", Now, null, new UsageWindow(sevenDay, Now.AddDays(1)), new AccountInfo(id, plan, organization));

    [Fact]
    public void Label_PrefersCustomThenPlanThenOrganisationThenIdPrefix()
    {
        var config = new OverlayConfig { AccountLabels = new() { ["org-private"] = "Privat", ["org-company"] = " " } };

        Assert.Equal("Privat", AccountViews.Label(config, Ultra.Account!));
        Assert.Equal("Team", AccountViews.Label(config, Team.Account!));
        Assert.Equal("Firma GmbH", AccountViews.Label(Defaults, new AccountInfo("org-company", null, "Firma GmbH")));
        Assert.Equal("0123abcd", AccountViews.Label(Defaults, new AccountInfo("0123abcd-ffff", null, null)));
    }

    [Fact]
    public void Active_WithOneKnownAccount_LooksLikeBefore()
    {
        Assert.Equal([new AccountBlock(null, Ultra)], AccountViews.Resolve(Defaults, Ultra, [Ultra]));
        Assert.Equal([new AccountBlock(null, null)], AccountViews.Resolve(Defaults, null, []));
    }

    [Fact]
    public void Active_WithSeveralKnownAccounts_TitlesTheActiveOne()
    {
        Assert.Equal([new AccountBlock("Ultra", Ultra)], AccountViews.Resolve(Defaults, Ultra, [Team, Ultra]));
    }

    [Fact]
    public void All_ListsEveryAccountSortedByLabel()
    {
        var config = Defaults with { AccountView = AccountViews.All };

        Assert.Equal([new AccountBlock("Team", Team), new AccountBlock("Ultra", Ultra)], AccountViews.Resolve(config, Ultra, [Ultra, Team]));
        Assert.Equal([new AccountBlock(null, Ultra)], AccountViews.Resolve(config, Ultra, []));
    }

    [Fact]
    public void SpecificAccount_ShowsItsSnapshotOrWaitsUnderItsLabel()
    {
        Assert.Equal([new AccountBlock("Team", Team)], AccountViews.Resolve(Defaults with { AccountView = "org-company" }, Ultra, [Ultra, Team]));
        Assert.Equal([new AccountBlock("Firma", null)], AccountViews.Resolve(Defaults with { AccountView = "org-company", AccountLabels = new() { ["org-company"] = "Firma" } }, Ultra, [Ultra]));
        Assert.Equal([new AccountBlock("org-comp", null)], AccountViews.Resolve(Defaults with { AccountView = "org-company" }, Ultra, [Ultra]));
    }

    [Fact]
    public void Next_CyclesActiveAccountsAllAndBack()
    {
        var known = AccountViews.Known(Defaults, [Ultra, Team]);

        Assert.Equal([("org-company", "Team"), ("org-private", "Ultra")], known);
        Assert.Equal("org-company", AccountViews.Next(AccountViews.Active, known));
        Assert.Equal("org-private", AccountViews.Next("org-company", known));
        Assert.Equal(AccountViews.All, AccountViews.Next("org-private", known));
        Assert.Equal(AccountViews.Active, AccountViews.Next(AccountViews.All, known));
        Assert.Equal(AccountViews.Active, AccountViews.Next("gone", known));
        Assert.Equal(AccountViews.Active, AccountViews.Next(AccountViews.All, []));
    }
}
