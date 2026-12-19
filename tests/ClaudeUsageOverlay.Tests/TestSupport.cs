using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A throwaway directory pair for data and Claude config, deleted on dispose.</summary>
internal sealed class TempDirectories : IDisposable
{
    public TempDirectories()
    {
        Root = Path.Combine(Path.GetTempPath(), "cuo-tests", Guid.NewGuid().ToString("N"));
        Paths = new AppPaths(Path.Combine(Root, "data"), Path.Combine(Root, "claude"));
        Directory.CreateDirectory(Paths.DataDirectory);
        Directory.CreateDirectory(Paths.ClaudeDirectory);
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort; the OS cleans the temp folder eventually.
        }
    }
}

/// <summary>A trimmed <c>.claude.json</c>: the account object plus unrelated state the reader must ignore.</summary>
internal static class ClaudeState
{
    public const string OrganizationId = "11111111-2222-3333-4444-555555555555";
    public const string AccountId = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    public static string Json(string organizationUuid = OrganizationId, string? plan = "Ultra", string? organization = "Test Org", bool withOrganizationUuid = true) =>
        "{\"numStartups\": 42, \"projects\": {\"D:\\\\Repos\\\\x\": {\"history\": [{\"display\": \"a prompt that must stay unread\"}]}},"
        + $" \"oauthAccount\": {{\"accountUuid\": \"{AccountId}\", \"emailAddress\": \"user@example.com\","
        + (withOrganizationUuid ? $" \"organizationUuid\": \"{organizationUuid}\"," : "")
        + (plan is null ? "" : $" \"planDisplayName\": \"{plan}\",")
        + (organization is null ? "" : $" \"organizationName\": \"{organization}\",")
        + " \"organizationRole\": \"admin\"}, \"userID\": \"x\"}";

    public static void Write(AppPaths paths, string organizationUuid = OrganizationId, string? plan = "Ultra", string? organization = "Test Org") =>
        File.WriteAllText(paths.ClaudeStateFile, Json(organizationUuid, plan, organization));
}

internal static class Fixtures
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
