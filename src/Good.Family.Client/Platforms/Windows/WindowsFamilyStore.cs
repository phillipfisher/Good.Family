using System.Runtime.InteropServices;
using Good.Family.Core;
using Good.Family.Storage;

namespace Good.Family.Client;

/// <summary>
/// The shared store under the current Windows user. Unpackaged apps share %LOCALAPPDATA% directly.
/// MSIX redirects that folder to a private copy, so packaged apps are refused instead of splitting the family.
/// </summary>
public static partial class WindowsFamilyStore
{
    private const int AppModelErrorNoPackage = 15700;

    public static SqliteFamilyStore Open(string? testDirectory = null)
    {
        if (testDirectory is null && IsPackaged())
        {
            throw new FamilyStoreException(FamilyStoreError.Misconfigured, "MSIX-packaged builds cannot share Good Family data yet.");
        }

        var directory = testDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoodGames", "GoodFamily");
        return new SqliteFamilyStore(Path.Combine(directory, SqliteFamilyStore.FileName));
    }

    private static bool IsPackaged()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, 0) != AppModelErrorNoPackage;
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetCurrentPackageFullName(ref int length, nint name);
}

internal sealed class PlatformStoreLocator : IFamilyStoreLocator
{
    private SqliteFamilyStore? _store;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>Lets development builds use a throwaway store instead of the real family.</summary>
    internal static string? TestDirectory { get; set; }

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IFamilyClientStore?>(_store ??= WindowsFamilyStore.Open(TestDirectory));
}
