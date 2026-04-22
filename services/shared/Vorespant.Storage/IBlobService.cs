namespace Vorespant.Storage;

/// <summary>
/// Abstraction over Azure Blob Storage used by the API and workers.
/// </summary>
/// <remarks>
/// <para>
/// The implementation authenticates to storage with the container app's
/// managed identity (no shared keys) and issues short-lived User Delegation
/// SAS URIs so mobile and web clients can upload and download payloads
/// directly without routing bytes through the API compute.
/// </para>
/// <para>
/// SAS URIs are always protocol-bound to HTTPS. Default TTLs live on
/// <see cref="StorageOptions.DefaultReadSasTtl"/> (5 min) and
/// <see cref="StorageOptions.DefaultWriteSasTtl"/> (30 min). Callers that pass
/// a custom TTL longer than <see cref="StorageOptions.MaxSasTtl"/> (1 hour
/// by default) get an <see cref="ArgumentOutOfRangeException"/> — the contract
/// is "short-lived, one-off URLs", not "long-lived keys".
/// </para>
/// </remarks>
public interface IBlobService
{
    /// <summary>
    /// Stream a blob into storage directly from the API process. Used by
    /// server-side writers (e.g. export jobs). For user-initiated uploads
    /// prefer <see cref="GenerateWriteSasAsync"/> and client-direct upload.
    /// </summary>
    /// <param name="container">Container name. Must already exist.</param>
    /// <param name="blobPath">Relative path inside the container.</param>
    /// <param name="content">Bytes to upload. Read to EOF.</param>
    /// <param name="contentType">MIME content type recorded on the blob.</param>
    /// <param name="overwrite">Whether to replace an existing blob at that path.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The absolute blob URI once the upload succeeds.</returns>
    /// <exception cref="ArgumentException">Container or path is empty.</exception>
    /// <exception cref="Azure.RequestFailedException">Storage rejected the request.</exception>
    Task<Uri> UploadAsync(
        string container,
        string blobPath,
        Stream content,
        string contentType,
        bool overwrite = false,
        CancellationToken ct = default);

    /// <summary>
    /// Download a blob's content into a caller-provided stream. Used by
    /// server-side consumers (e.g. integration tests, virus-scan callbacks).
    /// Clients should use <see cref="GenerateReadSasAsync"/> instead so the
    /// bytes never traverse the API.
    /// </summary>
    /// <returns>The blob's content metadata (size + content type), or <c>null</c> if the blob does not exist.</returns>
    Task<BlobDownloadInfo?> DownloadAsync(
        string container,
        string blobPath,
        Stream destination,
        CancellationToken ct = default);

    /// <summary>
    /// Issue a short-lived User Delegation SAS URI granting read access to
    /// a single blob. Defaults to 5 minutes; caller TTL is clamped to
    /// <see cref="StorageOptions.MaxSasTtl"/>.
    /// </summary>
    Task<Uri> GenerateReadSasAsync(
        string container,
        string blobPath,
        TimeSpan ttl = default,
        CancellationToken ct = default);

    /// <summary>
    /// Issue a short-lived User Delegation SAS URI granting write + create
    /// permission on a single blob path. Defaults to 30 minutes; caller TTL
    /// is clamped to <see cref="StorageOptions.MaxSasTtl"/>.
    /// </summary>
    /// <remarks>
    /// The caller is responsible for validating the content type and the
    /// final size *after* the client upload completes — the SAS itself cannot
    /// enforce either. Clients confirm the upload via the API confirmation
    /// endpoint which runs <see cref="GetPropertiesAsync"/> and rejects
    /// oversize or wrong-MIME blobs.
    /// </remarks>
    Task<Uri> GenerateWriteSasAsync(
        string container,
        string blobPath,
        TimeSpan ttl = default,
        CancellationToken ct = default);

    /// <summary>
    /// Fetch the server-recorded metadata (size + MIME) for an already-uploaded
    /// blob. Returns <c>null</c> if the blob does not exist.
    /// </summary>
    Task<BlobProperties?> GetPropertiesAsync(
        string container,
        string blobPath,
        CancellationToken ct = default);

    /// <summary>
    /// Delete a blob idempotently. No-op if the blob does not exist.
    /// </summary>
    Task DeleteAsync(string container, string blobPath, CancellationToken ct = default);
}

/// <summary>Lightweight projection of a blob's key properties.</summary>
public sealed record BlobProperties(long SizeBytes, string ContentType);

/// <summary>Return value from <see cref="IBlobService.DownloadAsync"/>.</summary>
public sealed record BlobDownloadInfo(long SizeBytes, string ContentType);
