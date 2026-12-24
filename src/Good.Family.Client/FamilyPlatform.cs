namespace Good.Family.Client;

/// <summary>Identifiers that Good Family and every game must agree on. Changing one disconnects released apps.</summary>
public static class FamilyPlatform
{
    public const string AppGroup = "group.com.phillipfisher.goodgames";
    public const string AndroidPackage = "com.phillipfisher.goodfamily";
    public const string AndroidAuthority = "com.phillipfisher.goodfamily.provider";
    public const string AndroidPermission = "com.phillipfisher.goodfamily.permission.ACCESS_FAMILY";
    public const string AndroidPayloadKey = "json";
    public const string UrlScheme = "goodfamily";
}
