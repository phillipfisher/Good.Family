using Good.Family.App.Pages;
using Good.Family.App.Services;
using Good.Family.Core;
using SkiaSharp.Views.Maui.Controls.Hosting;

namespace Good.Family.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseSkiaSharp();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<AppServices>();
        return builder.Build();
    }
}

/// <summary>Opened lazily, so a store problem becomes a message on the home page instead of a crash at launch.</summary>
public sealed class AppServices(TimeProvider time)
{
    private CatalogService? _catalog;

    public IFamilyAdminStore Store => FamilyStoreHost.Store;

    public CatalogService Catalog => _catalog ??= new CatalogService(Store, new HttpClient(), time);

    public async Task<GameCatalog> GetGamesAsync()
    {
        var catalog = await Catalog.GetAsync();
#if DEBUG
        // Development builds can also manage the Good.Frame sample games, which are not part of the public catalog.
        catalog = catalog with
        {
            Games =
            [
                new CatalogGame("sample-a", "Sample A", "Development sample.", GameStatus.Released, new Dictionary<string, Uri>()),
                new CatalogGame("sample-b", "Sample B", "Development sample.", GameStatus.Released, new Dictionary<string, Uri>()),
                .. catalog.Games,
            ],
        };
#endif
        return catalog;
    }
}
