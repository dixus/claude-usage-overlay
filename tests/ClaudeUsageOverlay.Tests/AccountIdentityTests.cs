using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class AccountIdentityTests
{
    [Fact]
    public void ReadsOrganisationPlanAndName_FromTheStateFile()
    {
        using var directories = new TempDirectories();
        ClaudeState.Write(directories.Paths, plan: "Ultra", organization: "Holgers Org");

        Assert.Equal(new AccountInfo(ClaudeState.OrganizationId, "Ultra", "Holgers Org"), AccountIdentity.TryRead(directories.Paths.ClaudeStateFile));
    }

    [Fact]
    public void WithoutOrganisation_FallsBackToTheAccountUuid()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeStateFile, ClaudeState.Json(withOrganizationUuid: false, plan: null, organization: null));

        Assert.Equal(new AccountInfo(ClaudeState.AccountId, null, null), AccountIdentity.TryRead(directories.Paths.ClaudeStateFile));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{\"oauthAccount\": {\"organizationUuid\": \"11")]
    [InlineData("{\"numStartups\": 1}")]
    [InlineData("{\"oauthAccount\": null}")]
    [InlineData("{\"oauthAccount\": {\"organizationUuid\": \"../escape\"}}")]
    [InlineData("{\"oauthAccount\": {\"organizationUuid\": \"\"}}")]
    public void MissingOrUnusableStateFile_IsNull(string? content)
    {
        using var directories = new TempDirectories();
        if (content is not null)
        {
            File.WriteAllText(directories.Paths.ClaudeStateFile, content);
        }

        Assert.Null(AccountIdentity.TryRead(directories.Paths.ClaudeStateFile));
    }

    [Fact]
    public void StateFile_DefaultsIntoTheClaudeDirectory_AndCanBePlacedExplicitly()
    {
        Assert.Equal(Path.Combine("cfg", ".claude.json"), new AppPaths("data", "cfg").ClaudeStateFile);
        Assert.Equal(Path.Combine("home", ".claude.json"), new AppPaths("data", Path.Combine("home", ".claude"), Path.Combine("home", ".claude.json")).ClaudeStateFile);
    }
}
