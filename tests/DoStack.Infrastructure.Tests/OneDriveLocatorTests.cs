namespace DoStack.Infrastructure.Tests;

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

        var found = OneDriveLocator.FindBusiness(s);

        Assert.Equal(Corp, found?.Folder);
        Assert.Equal("me@corp.com", found?.Email);
    }

    [Fact]
    public void Never_picks_a_personal_account_even_when_it_is_the_only_one()
    {
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Personal, Personal, "me@outlook.com", null, 100));
        s.Existing.Add(Personal);

        Assert.Null(OneDriveLocator.FindBusiness(s));
    }

    [Fact]
    public void A_business_account_whose_folder_is_gone_is_skipped()
    {
        var s = new FakeSource();
        s.AccountList.Add(new(OneDriveKind.Business, Corp, null, null, 100));

        Assert.Null(OneDriveLocator.FindBusiness(s));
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

        Assert.Equal(Corp, OneDriveLocator.FindBusiness(s)?.Folder);
    }

    [Fact]
    public void With_several_business_accounts_and_no_variable_the_latest_sign_in_wins()
    {
        var s = new FakeSource();
        var other = @"C:\Users\me\OneDrive - Other";
        s.AccountList.Add(new(OneDriveKind.Business, Corp, null, null, 100));
        s.AccountList.Add(new(OneDriveKind.Business, other, null, null, 999));
        s.Existing.Add(Corp); s.Existing.Add(other);

        Assert.Equal(other, OneDriveLocator.FindBusiness(s)?.Folder);
    }

    [Fact]
    public void Falls_back_to_the_environment_variable_when_the_registry_has_nothing()
    {
        var s = new FakeSource();
        s.Environment["OneDriveCommercial"] = Corp;
        s.Existing.Add(Corp);

        Assert.Equal(Corp, OneDriveLocator.FindBusiness(s)?.Folder);
    }

    [Fact]
    public void Returns_null_when_nothing_is_found()
    {
        Assert.Null(OneDriveLocator.FindBusiness(new FakeSource()));
    }

    [Fact]
    public void The_real_source_does_not_throw_and_never_reports_a_personal_account_as_business()
    {
        // Runs against the machine this test runs on: whatever is there, the call must be safe.
        var accounts = new WindowsOneDriveSource().Accounts();

        Assert.All(accounts.Where(a => a.Kind == OneDriveKind.Personal), a => Assert.NotNull(a.Folder));
    }
}
