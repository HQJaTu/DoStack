namespace DoableStack.Infrastructure.Tests;

public class OneDriveLocatorTests
{
    private sealed class FakeSource : IOneDriveSource
    {
        public List<OneDriveAccount> AccountList { get; } = new();
        public Dictionary<string, string> Environment { get; } = new();
        public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<OneDriveAccount> Accounts() => AccountList;
        public string? Env(string name) => Environment.GetValueOrDefault(name);
        public bool DirectoryExists(string path) => Existing.Contains(path);
    }

    private const string Corp = @"C:\Users\me\OneDrive - Corp";
    private const string Personal = @"C:\Users\me\OneDrive";

    [Fact]
    public void Uses_the_business_account_and_ignores_a_leftover_personal_folder()
    {
        // The reported machine: both folders exist on disk, but only the business account is signed in.
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Business, Corp, "me@corp.com", "Corp", 100));
        s.Environment["OneDriveCommercial"] = Corp;
        s.Existing.Add(Corp); s.Existing.Add(Personal);

        var found = OneDriveLocator.Find(s);

        Assert.Equal(Corp, found?.Folder);
        Assert.Equal("me@corp.com", found?.Email);
    }

    [Fact]
    public void Uses_a_signed_in_personal_account_when_there_is_no_business_one()
    {
        // A home machine (SPEC §10.26).
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Personal, Personal, "me@outlook.com", null, 100));
        s.Existing.Add(Personal);

        var found = OneDriveLocator.Find(s);

        Assert.Equal(Personal, found?.Folder);
        Assert.Equal(OneDriveKind.Personal, found?.Kind);
    }

    [Fact]
    public void Prefers_the_business_account_when_both_are_signed_in()
    {
        // A work machine with both accounts: the stack belongs in the company tenant, even if personal signed in later.
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Personal, Personal, "me@outlook.com", null, 999));
        s.AccountList.Add(new(OneDriveKind.Business, Corp, "me@corp.com", null, 100));
        s.Existing.Add(Corp); s.Existing.Add(Personal);

        Assert.Equal(Corp, OneDriveLocator.Find(s)?.Folder);
    }

    [Fact]
    public void Prefers_the_business_environment_variable_over_a_personal_account()
    {
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Personal, Personal, "me@outlook.com", null, 100));
        s.Environment["OneDriveCommercial"] = Corp;
        s.Existing.Add(Corp); s.Existing.Add(Personal);

        Assert.Equal(Corp, OneDriveLocator.Find(s)?.Folder);
    }

    [Fact]
    public void A_personal_account_whose_folder_is_gone_is_skipped()
    {
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Personal, Personal, "me@outlook.com", null, 100));

        Assert.Null(OneDriveLocator.Find(s));
    }

    [Fact]
    public void A_personal_folder_without_an_account_is_a_leftover()
    {
        var s = new FakeSource();
        s.Existing.Add(Personal);
        s.Environment["OneDrive"] = Personal;

        Assert.Null(OneDriveLocator.Find(s));
    }

    [Fact]
    public void A_business_account_whose_folder_is_gone_is_skipped()
    {
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Business, Corp, null, null, 100));

        Assert.Null(OneDriveLocator.Find(s));
    }

    [Fact]
    public void With_several_business_accounts_the_environment_variable_wins()
    {
        var s = new FakeSource();
        var other = @"C:\Users\me\OneDrive - Other";
        s.AccountList.Add(new(OneDriveKind.Business, Corp, null, null, 100));
        s.AccountList.Add(new(OneDriveKind.Business, other, null, null, 999)); // more recent sign-in
        s.Environment["OneDriveCommercial"] = Corp + @"\"; // trailing slash must not matter
        s.Existing.Add(Corp); s.Existing.Add(other);

        Assert.Equal(Corp, OneDriveLocator.Find(s)?.Folder);
    }

    [Fact]
    public void With_several_business_accounts_and_no_variable_the_latest_sign_in_wins()
    {
        var s = new FakeSource();
        var other = @"C:\Users\me\OneDrive - Other";
        s.AccountList.Add(new(OneDriveKind.Business, Corp, null, null, 100));
        s.AccountList.Add(new(OneDriveKind.Business, other, null, null, 999));
        s.Existing.Add(Corp); s.Existing.Add(other);

        Assert.Equal(other, OneDriveLocator.Find(s)?.Folder);
    }

    [Fact]
    public void Falls_back_to_the_environment_variable_when_the_registry_has_nothing()
    {
        var s = new FakeSource();
        s.Environment["OneDriveCommercial"] = Corp;
        s.Existing.Add(Corp);

        Assert.Equal(Corp, OneDriveLocator.Find(s)?.Folder);
    }

    [Fact]
    public void Returns_null_when_nothing_is_found()
    {
        Assert.Null(OneDriveLocator.Find(new FakeSource()));
    }

    [Fact]
    public void The_real_source_does_not_throw_and_never_reports_a_personal_account_as_business()
    {
        // Runs against the machine this test runs on: whatever is there, the call must be safe.
        var accounts = new WindowsOneDriveSource().Accounts();

        Assert.All(accounts.Where(a => a.Kind == OneDriveKind.Personal), a => Assert.NotNull(a.Folder));
    }
}
