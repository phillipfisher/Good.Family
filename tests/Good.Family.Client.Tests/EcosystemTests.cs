using System.Reflection;
using Good.Family.Core;

namespace Good.Family.Client.Tests;

public class EcosystemTests
{
    /// <summary>Good.Frame consumes these packages, so a reference back would be circular.</summary>
    [Fact]
    public void Family_packages_never_depend_on_good_frame()
    {
        var pending = new Queue<Assembly>([typeof(FamilyClient).Assembly]);
        var seen = new HashSet<string>();
        while (pending.TryDequeue(out var assembly))
        {
            foreach (var name in assembly.GetReferencedAssemblies())
            {
                Assert.False(name.Name!.StartsWith("Good.Frame", StringComparison.Ordinal), $"{assembly.GetName().Name} references {name.Name}.");
                if (name.Name.StartsWith("Good.", StringComparison.Ordinal) && seen.Add(name.Name))
                {
                    pending.Enqueue(Assembly.Load(name));
                }
            }
        }

        Assert.Equal(["Good.Family.Core", "Good.Family.Storage"], seen.Order(StringComparer.Ordinal));
    }

    /// <summary>Changing one of these disconnects installed games from the family. They are permanent.</summary>
    [Fact]
    public void Shared_platform_identifiers_are_permanent()
    {
        Assert.Equal("com.phillipfisher.goodfamily", FamilyPlatform.AndroidPackage);
        Assert.Equal("com.phillipfisher.goodfamily.provider", FamilyPlatform.AndroidAuthority);
        Assert.Equal("com.phillipfisher.goodfamily.permission.ACCESS_FAMILY", FamilyPlatform.AndroidPermission);
        Assert.Equal("group.com.phillipfisher.goodgames", FamilyPlatform.AppGroup);
        Assert.Equal("goodfamily", FamilyPlatform.UrlScheme);
    }

    /// <summary>Good Family manages games; it is not one, so it must never appear as something to restrict.</summary>
    [Fact]
    public void Bundled_catalog_lists_games_only() =>
        Assert.DoesNotContain(CatalogParser.Bundled().Games, g => g.Id == "good-family");
}
