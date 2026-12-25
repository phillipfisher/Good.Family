using Good.Family.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Good.Family.Client;

public static class FamilyClientServices
{
    /// <summary>Registers the client for one game. The game must also register an <see cref="IGameProfileHost"/>.</summary>
    public static IServiceCollection AddGoodFamilyClient(this IServiceCollection services, string gameId)
    {
        GameIds.Require(gameId);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IFamilyDispatcher, MainThreadDispatcher>();
        services.TryAddSingleton<IFamilyAppLauncher, FamilyAppLauncher>();
        services.TryAddSingleton(new FamilyStrings());
#if ANDROID || IOS || WINDOWS
        services.TryAddSingleton<IFamilyStoreLocator, PlatformStoreLocator>();
#endif
        services.TryAddSingleton(p => new FamilyClient(
            new FamilyClientOptions(gameId, Path.Combine(FileSystem.Current.AppDataDirectory, "good-family-client.json")),
            p.GetRequiredService<IFamilyStoreLocator>(),
            p.GetRequiredService<IGameProfileHost>(),
            p.GetRequiredService<IFamilyDispatcher>(),
            p.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<Views.FamilyDeleteGuard>();
        return services;
    }

#if WINDOWS
    /// <summary>Development only: uses a throwaway shared folder instead of the signed-in user's real family.</summary>
    public static void UseTestStore(string directory) => PlatformStoreLocator.TestDirectory = directory;
#endif

    private sealed class MainThreadDispatcher : IFamilyDispatcher
    {
        public Task InvokeAsync(Func<Task> action) => MainThread.InvokeOnMainThreadAsync(action);
    }
}
