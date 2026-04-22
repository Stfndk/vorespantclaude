namespace Vorespant.Storage;

/// <summary>
/// Strongly-typed configuration for <see cref="BlobService"/>. Bound from the
/// <c>Storage</c> section of <c>IConfiguration</c> or equivalent env-var overrides.
/// </summary>
/// <remarks>
/// <para>
/// In real Azure environments the service authenticates to the storage account
/// using <see cref="Azure.Identity.DefaultAzureCredential"/> — the container app's
/// user-assigned managed identity — and only <see cref="AccountName"/> is
/// populated. The account must not have shared-key access enabled (it is
/// disabled by <c>storage.bicep</c>, TASK-001).
/// </para>
/// <para>
/// For local development and integration tests we fall back to
/// <see cref="ConnectionString"/> which can point at Azurite
/// (<c>UseDevelopmentStorage=true</c>) or an account with shared-key enabled.
/// If both are set, <see cref="ConnectionString"/> wins — mirror the
/// logic used by the data layer so behaviour is predictable.
/// </para>
/// </remarks>
public sealed class StorageOptions
{
    /// <summary>Configuration section name for binding: <c>Storage</c>.</summary>
    public const string SectionName = "Storage";

    /// <summary>Storage account short name (e.g. <c>stvorespantdevwe</c>). Required in Azure.</summary>
    public string? AccountName { get; init; }

    /// <summary>Full connection string. Only used when <see cref="AccountName"/> is empty (local dev / Azurite).</summary>
    public string? ConnectionString { get; init; }

    /// <summary>Default TTL for a read SAS URL. Defaults to 5 minutes per COMP-011 TASK-002.</summary>
    public TimeSpan DefaultReadSasTtl { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Default TTL for a write SAS URL. Defaults to 30 minutes per COMP-011 TASK-002.</summary>
    public TimeSpan DefaultWriteSasTtl { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Hard size cap for an attachment upload. Defaults to 20 MB per COMP-011 TASK-002.</summary>
    public long MaxAttachmentBytes { get; init; } = 20L * 1024 * 1024;

    /// <summary>Upper bound on any SAS TTL, regardless of caller input, to keep blast radius bounded.</summary>
    public TimeSpan MaxSasTtl { get; init; } = TimeSpan.FromHours(1);

    /// <summary>
    /// MIME types the API will accept for case attachments. Narrow allow-list;
    /// everything else gets rejected by the confirmation endpoint.
    /// </summary>
    public IReadOnlyCollection<string> AllowedAttachmentContentTypes { get; init; } = new[]
    {
        "image/jpeg",
        "image/png",
        "image/heic",
        "image/webp",
        "application/pdf",
    };
}
