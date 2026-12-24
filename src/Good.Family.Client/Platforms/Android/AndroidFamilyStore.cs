using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.OS;
using Good.Family.Core;
using Good.Family.Storage;
using AndroidUri = Android.Net.Uri;

namespace Good.Family.Client;

/// <summary>
/// Talks to the provider inside the Good Family app. "Not installed" is the only condition that returns null;
/// a provider that is disabled, signed differently or failing is always an error.
/// </summary>
internal sealed class PlatformStoreLocator : IFamilyStoreLocator
{
    private const int Attempts = 3;
    private static readonly AndroidUri Uri = AndroidUri.Parse($"content://{FamilyPlatform.AndroidAuthority}")!;
    private readonly Context _context = Android.App.Application.Context;
    private FamilyProtocolClient? _client;
    private Observer? _observer;

    public event EventHandler? Changed;

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken)
    {
        if (!IsInstalled())
        {
            _client = null;
            if (_observer is not null)
            {
                _context.ContentResolver!.UnregisterContentObserver(_observer);
                _observer = null;
            }

            return Task.FromResult<IFamilyClientStore?>(null);
        }

        if (_client is null)
        {
#pragma warning disable CA1422 // CheckSignatures is the simplest correct check for "same signing key" on every supported level.
            if (_context.PackageManager!.CheckSignatures(_context.PackageName!, FamilyPlatform.AndroidPackage) != SignatureResult.Match)
#pragma warning restore CA1422
            {
                throw new FamilyStoreException(FamilyStoreError.AccessDenied, "The installed Good Family app is signed differently from this game.");
            }

            _client = new FamilyProtocolClient(CallAsync);
            Observe();
        }

        return Task.FromResult<IFamilyClientStore?>(_client);
    }

    private void Observe()
    {
        try
        {
            _observer = new Observer(() => Changed?.Invoke(this, EventArgs.Empty));
            _context.ContentResolver!.RegisterContentObserver(Uri, true, _observer);
        }
        catch (Java.Lang.SecurityException)
        {
            // Polling still notices changes, and the first real call reports the access problem properly.
            _observer = null;
        }
    }

    private bool IsInstalled()
    {
        try
        {
            // The package, not the provider: a disabled provider must not look like an uninstalled app.
#pragma warning disable CA1422
            _context.PackageManager!.GetPackageInfo(FamilyPlatform.AndroidPackage, (PackageInfoFlags)0);
#pragma warning restore CA1422
            return true;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return false;
        }
    }

    private Task<string?> CallAsync(string method, string json, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return Call(method, json);
                }
                catch (Java.Lang.SecurityException ex)
                {
                    throw new FamilyStoreException(FamilyStoreError.AccessDenied, "Good Family refused this game.", ex);
                }
                catch (Exception ex) when (ex is RemoteException or Java.Lang.RuntimeException or InvalidOperationException)
                {
                    // Usually the provider process died; it is started again by the next call.
                    if (attempt == Attempts)
                    {
                        throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family is not responding.", ex);
                    }

                    await Task.Delay(150 * attempt, cancellationToken).ConfigureAwait(false);
                }
            }
        },
        cancellationToken);

    private string? Call(string method, string json)
    {
        // An unstable client: if the provider process dies, this game gets an exception instead of being killed too.
        using var client = _context.ContentResolver!.AcquireUnstableContentProviderClient(Uri)
            ?? throw new InvalidOperationException("The provider could not be started.");
        try
        {
            using var extras = new Bundle();
            extras.PutString(FamilyPlatform.AndroidPayloadKey, json);
            using var result = client.Call(method, null, extras);
            return result?.GetString(FamilyPlatform.AndroidPayloadKey);
        }
        finally
        {
            client.Close();
        }
    }

    private sealed class Observer(Action changed) : ContentObserver(new Handler(Looper.MainLooper!))
    {
        public override void OnChange(bool selfChange) => changed();
    }
}
