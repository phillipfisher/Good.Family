using Good.Family.Storage;

namespace Good.Family.App.Services;

/// <summary>The one administrative store instance, also used by the Android provider before any page exists.</summary>
public static class FamilyStoreHost
{
    private static readonly Lazy<SqliteFamilyStore> Instance = new(Open);

    public static SqliteFamilyStore Store => Instance.Value;

    private static SqliteFamilyStore Open()
    {
#if ANDROID
        return new SqliteFamilyStore(Path.Combine(Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath, SqliteFamilyStore.FileName));
#elif IOS
        return Good.Family.Client.AppleFamilyStore.Open();
#elif WINDOWS
        string? test = null;
#if DEBUG
        test = Environment.GetEnvironmentVariable("GOODFAMILY_TEST_STORE");
#endif
        return Good.Family.Client.WindowsFamilyStore.Open(test);
#endif
    }
}
