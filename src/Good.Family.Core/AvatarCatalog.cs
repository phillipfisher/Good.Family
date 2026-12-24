namespace Good.Family.Core;

public sealed record AvatarIllustration(string Id, string Name);

/// <summary>Permanent IDs of the predefined illustrations. Every one is always available; none are unlockable.</summary>
public static class AvatarCatalog
{
    public const string DefaultId = "fox";

    public static IReadOnlyList<AvatarIllustration> All { get; } =
    [
        new("fox", "Fox"), new("bear", "Bear"), new("panda", "Panda"), new("cat", "Cat"),
        new("dog", "Dog"), new("rabbit", "Rabbit"), new("koala", "Koala"), new("lion", "Lion"),
        new("tiger", "Tiger"), new("mouse", "Mouse"), new("pig", "Pig"), new("frog", "Frog"),
        new("owl", "Owl"), new("penguin", "Penguin"), new("chick", "Chick"), new("whale", "Whale"),
        new("octopus", "Octopus"), new("turtle", "Turtle"), new("bee", "Bee"), new("ladybug", "Ladybug"),
        new("cactus", "Cactus"), new("sunflower", "Sunflower"), new("tulip", "Tulip"), new("mushroom", "Mushroom"),
        new("sprout", "Sprout"), new("sun", "Sun"), new("moon", "Moon"), new("cloud", "Cloud"),
        new("mountain", "Mountain"), new("robot", "Robot"), new("rocket", "Rocket"), new("friendly-ghost", "Friendly ghost"),
    ];

    private static readonly HashSet<string> Ids = All.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>Unknown IDs (for example from a newer version) resolve to the default illustration.</summary>
    public static string Resolve(string? id) => id is not null && Ids.Contains(id) ? id : DefaultId;

    /// <summary>Stored IDs only need to be well formed, so newer IDs survive in older versions.</summary>
    public static bool IsWellFormed(string? id) => GameIds.IsValid(id);
}
