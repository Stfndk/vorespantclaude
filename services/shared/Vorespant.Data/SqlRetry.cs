using Polly;
using Polly.Retry;

namespace Vorespant.Data;

/// <summary>
/// Polly v8 resilience pipeline for transient SQL failures.
/// Retries on Azure SQL transient error numbers only — never on logical errors.
/// </summary>
public static class SqlRetry
{
    // Azure SQL transient error numbers (subset documented by Microsoft).
    // 40501 — service busy / 40613 — db unavailable / 49918-20 — throttling / 4060 — login / 10928-9 — resource limit
    private static readonly HashSet<int> TransientErrors =
    [
        40501, 40613, 40143, 49918, 49919, 49920, 4060, 10928, 10929, 10053, 10054, 10060, 233, -2
    ];

    public static readonly ResiliencePipeline Pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<Microsoft.Data.SqlClient.SqlException>(e => TransientErrors.Contains(e.Number)),
            MaxRetryAttempts = 3,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = TimeSpan.FromMilliseconds(200),
        })
        .Build();
}
