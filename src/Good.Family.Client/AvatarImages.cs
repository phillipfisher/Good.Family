using Good.Family.Core;

namespace Good.Family.Client;

/// <summary>The predefined illustrations, embedded so that every game has them offline.</summary>
public static class AvatarImages
{
    public static ImageSource Get(string? assetId)
    {
        var name = $"avatars/{AvatarCatalog.Resolve(assetId)}.png";
        return ImageSource.FromStream(() => typeof(AvatarImages).Assembly.GetManifestResourceStream(name)!);
    }

    public static bool Exists(string assetId) => typeof(AvatarImages).Assembly.GetManifestResourceInfo($"avatars/{assetId}.png") is not null;
}
