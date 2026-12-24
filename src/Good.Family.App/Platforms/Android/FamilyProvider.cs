using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.OS;
using Good.Family.App.Services;
using Good.Family.Client;
using Good.Family.Storage;
using AndroidUri = Android.Net.Uri;

[assembly: Permission(Name = FamilyPlatform.AndroidPermission, ProtectionLevel = Protection.Signature, Label = "Use Good Family players")]

namespace Good.Family.App;

/// <summary>
/// The only way for another app to reach family data on Android. It answers the client protocol through Call and
/// supports nothing else. Callers must be signed with the same key; both the permission and the code check that.
/// </summary>
[ContentProvider(
    [FamilyPlatform.AndroidAuthority],
    Name = "com.phillipfisher.goodfamily.FamilyProvider",
    Exported = true,
    Permission = FamilyPlatform.AndroidPermission)]
public class FamilyProvider : ContentProvider
{
    private static readonly AndroidUri Root = AndroidUri.Parse($"content://{FamilyPlatform.AndroidAuthority}")!;
    private FamilyProtocolServer? _server;

    public override bool OnCreate()
    {
        var resolver = Context!.ContentResolver!;
        FamilyStoreHost.Store.Changed += (_, _) => resolver.NotifyChange(Root, null);
        _server = new FamilyProtocolServer(FamilyStoreHost.Store);
        return true;
    }

    public override Bundle? Call(string method, string? arg, Bundle? extras)
    {
#pragma warning disable CA1422
        if (Context!.PackageManager!.CheckSignatures(Binder.CallingUid, Process.MyUid()) != SignatureResult.Match)
#pragma warning restore CA1422
        {
            throw new Java.Lang.SecurityException("The calling app is not signed by the same developer.");
        }

        // Binder threads are meant to block for the duration of a call.
        var json = _server!.HandleAsync(method, extras?.GetString(FamilyPlatform.AndroidPayloadKey)).GetAwaiter().GetResult();
        var result = new Bundle();
        result.PutString(FamilyPlatform.AndroidPayloadKey, json);
        return result;
    }

    public override ICursor? Query(AndroidUri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder) => null;

    public override string? GetType(AndroidUri uri) => null;

    public override AndroidUri? Insert(AndroidUri uri, ContentValues? values) => throw new Java.Lang.UnsupportedOperationException();

    public override int Delete(AndroidUri uri, string? selection, string[]? selectionArgs) => throw new Java.Lang.UnsupportedOperationException();

    public override int Update(AndroidUri uri, ContentValues? values, string? selection, string[]? selectionArgs) => throw new Java.Lang.UnsupportedOperationException();
}
