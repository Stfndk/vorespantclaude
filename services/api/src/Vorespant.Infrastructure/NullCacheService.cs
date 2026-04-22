using Vorespant.Cache;

namespace Vorespant.Infrastructure;

/// <summary>
/// No-op cache used in dev when Redis is unavailable. Always misses; writes
/// succeed silently; the read-through factory is invoked every time.
/// </summary>
/// <remarks>
/// The method-argument order on <see cref="GetOrSetAsync{T}"/> mirrors
/// <see cref="ICacheService.GetOrSetAsync{T}"/> exactly — <c>(key, ttl, factory, ct)</c>.
/// An older version of this file had <c>factory</c> and <c>ttl</c> swapped; that
/// shape no longer matches the interface and any call site would not compile.
/// </remarks>
internal sealed class NullCacheService : ICacheService
{
    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) => Task.FromResult<T?>(default);
    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) => Task.CompletedTask;
    public async Task<T> GetOrSetAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken ct = default) => await factory(ct).ConfigureAwait(false);
    public Task RemoveAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
    public Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan ttl, CancellationToken ct = default) => Task.FromResult(true);
    public Task<bool> PingAsync(CancellationToken ct = default) => Task.FromResult(true);
    public string BuildKey(string scopedKey) => scopedKey;
}
