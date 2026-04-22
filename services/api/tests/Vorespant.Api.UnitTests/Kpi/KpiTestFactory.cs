using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Application.Kpi;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Ports;
using Vorespant.Cache;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Shared fakes + factory helpers for the KPI handler tests. Keeps the
/// per-test assembly small and avoids copy-pasting dependency wiring.
/// </summary>
internal static class KpiTestFactory
{
    /// <summary>
    /// Default options: 10 min TTL, 50 * 31 row cap, 2 concurrent PDFs, 366 day window.
    /// </summary>
    public static IOptions<KpiOptions> DefaultOptions() =>
        Options.Create(new KpiOptions());

    /// <summary>
    /// Transparent cache — runs the factory on every call and returns its result.
    /// Proves that handler projection logic is exercised without a real Redis.
    /// Also records the last <c>BuildKey</c> input so tests can assert the key shape.
    /// </summary>
    public static TransparentCacheService TransparentCache() => new();

    /// <summary>Simple Købmand user bound to a single store.</summary>
    public static IUserContext KobmandWithStores(params Guid[] storeIds)
    {
        var user = Substitute.For<IUserContext>();
        user.UserId.Returns(Guid.NewGuid().ToString("N"));
        user.Role.Returns(Vorespant.Domain.VoresPantRole.Kobmand);
        user.IsDrsStaff.Returns(false);
        user.IsAuthenticated.Returns(true);
        user.StoreIds.Returns(storeIds.Select(g => g.ToString()).ToArray());
        user.CanAccessStore(Arg.Any<string>())
            .Returns(call => storeIds.Any(s => s.ToString().Equals(call.Arg<string>(), StringComparison.OrdinalIgnoreCase)));
        return user;
    }

    /// <summary>DRS staff user — sees everything.</summary>
    public static IUserContext DrsStaff()
    {
        var user = Substitute.For<IUserContext>();
        user.UserId.Returns(Guid.NewGuid().ToString("N"));
        user.Role.Returns(Vorespant.Domain.VoresPantRole.DrsKs);
        user.IsDrsStaff.Returns(true);
        user.IsAuthenticated.Returns(true);
        user.StoreIds.Returns(Array.Empty<string>());
        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        return user;
    }

    /// <summary>Distriktchef with explicit store binding (simulates region token).</summary>
    public static IUserContext Distriktchef(params Guid[] storeIds)
    {
        var user = Substitute.For<IUserContext>();
        user.UserId.Returns(Guid.NewGuid().ToString("N"));
        user.Role.Returns(Vorespant.Domain.VoresPantRole.Distriktchef);
        user.IsDrsStaff.Returns(false);
        user.IsAuthenticated.Returns(true);
        user.StoreIds.Returns(storeIds.Select(g => g.ToString()).ToArray());
        user.CanAccessStore(Arg.Any<string>())
            .Returns(call => storeIds.Any(s => s.ToString().Equals(call.Arg<string>(), StringComparison.OrdinalIgnoreCase)));
        return user;
    }

    /// <summary>Hovedkontor user — chain-scoped but not DRS staff.</summary>
    public static IUserContext Hovedkontor()
    {
        var user = Substitute.For<IUserContext>();
        user.UserId.Returns(Guid.NewGuid().ToString("N"));
        user.Role.Returns(Vorespant.Domain.VoresPantRole.Hovedkontor);
        user.IsDrsStaff.Returns(false);
        user.IsAuthenticated.Returns(true);
        user.StoreIds.Returns(Array.Empty<string>());
        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        return user;
    }

    /// <summary>Null-logger shortcut for whatever handler type the test needs.</summary>
    public static Microsoft.Extensions.Logging.ILogger<T> Logger<T>() => NullLogger<T>.Instance;
}

/// <summary>
/// In-memory cache that always invokes the factory — proves handlers call the
/// repository + directory as expected. Records the last key handed to
/// <see cref="BuildKey"/> so a test can assert the cache key shape.
/// </summary>
internal sealed class TransparentCacheService : ICacheService
{
    public string? LastBuiltKey { get; private set; }
    public int GetOrSetCalls { get; private set; }

    public string BuildKey(string scopedKey)
    {
        LastBuiltKey = scopedKey;
        return "vp:test:" + scopedKey;
    }

    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) =>
        Task.FromResult<T?>(default);

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) =>
        Task.CompletedTask;

    public async Task<T> GetOrSetAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default)
    {
        GetOrSetCalls++;
        return await factory(ct).ConfigureAwait(false);
    }

    public Task RemoveAsync(string key, CancellationToken ct = default) => Task.CompletedTask;

    public Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan ttl, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> PingAsync(CancellationToken ct = default) => Task.FromResult(true);
}
