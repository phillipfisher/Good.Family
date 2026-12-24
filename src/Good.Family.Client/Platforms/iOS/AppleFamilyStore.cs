using Foundation;
using Good.Family.Core;
using Good.Family.Storage;
using UIKit;

namespace Good.Family.Client;

/// <summary>The shared store in the App Group container. Good Family does not have to be installed.</summary>
public static class AppleFamilyStore
{
    public static SqliteFamilyStore Open()
    {
        // Null means the entitlement or provisioning is wrong. A private store here would silently split the family.
        using var manager = new NSFileManager();
        using var container = manager.GetContainerUrl(FamilyPlatform.AppGroup)
            ?? throw new FamilyStoreException(FamilyStoreError.Misconfigured, "This build is missing the Good Games App Group entitlement.");
        var directory = Path.Combine(container.Path!, "GoodFamily");
        Directory.CreateDirectory(directory);

        // Readable PINs and photos stay on the device; moving them is what the explicit backup is for.
        using var url = NSUrl.CreateFileUrl(directory, true, null);
        url.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(true), out _);
        return new SqliteFamilyStore(Path.Combine(directory, SqliteFamilyStore.FileName), operationScope: () => new BackgroundScope());
    }

    /// <summary>Keeps the app from being suspended while it holds the file lock.</summary>
    private sealed class BackgroundScope : IDisposable
    {
        private readonly nint _id;

        public BackgroundScope() => _id = UIApplication.SharedApplication.BeginBackgroundTask("GoodFamilyStore", null);

        public void Dispose() => UIApplication.SharedApplication.EndBackgroundTask(_id);
    }
}

internal sealed class PlatformStoreLocator : IFamilyStoreLocator
{
    private SqliteFamilyStore? _store;

    // No cross-process notification: the client re-reads the store at every checkpoint, resume and picker visit.
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) => Task.FromResult<IFamilyClientStore?>(_store ??= AppleFamilyStore.Open());
}
