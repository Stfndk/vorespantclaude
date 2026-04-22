using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Vorespant.Storage;

/// <summary>
/// <see cref="IBlobService"/> implementation backed by <c>Azure.Storage.Blobs</c>.
/// Always issues <b>User Delegation</b> SAS (not Account SAS) so access is tied
/// to the managed identity's role assignment — remove the role and every SAS
/// minted from that identity stops working.
/// </summary>
/// <remarks>
/// <para>
/// User Delegation Keys are cached by the SDK for up to 7 days; we request new
/// keys per SAS mint to keep rollover simple. The key request itself is one
/// round-trip to the <c>?restype=service&amp;comp=userdelegationkey</c> endpoint
/// so the cost is negligible next to the client upload that follows.
/// </para>
/// <para>
/// All SAS URIs are pinned to <see cref="SasProtocol.Https"/>. TTLs are clamped
/// to <see cref="StorageOptions.MaxSasTtl"/> — a caller passing 24h gets 1h
/// with an <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// </remarks>
public sealed class BlobService : IBlobService
{
    private readonly BlobServiceClient _client;
    private readonly StorageOptions _options;
    private readonly ILogger<BlobService> _log;

    public BlobService(IOptions<StorageOptions> options, ILogger<BlobService> log)
        : this(options, log, tokenCredentialFactory: null)
    {
    }

    /// <summary>Test seam — lets integration tests inject a pre-built <see cref="BlobServiceClient"/>.</summary>
    internal BlobService(
        IOptions<StorageOptions> options,
        ILogger<BlobService> log,
        Func<Uri, BlobServiceClient>? tokenCredentialFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));

        if (!string.IsNullOrWhiteSpace(_options.ConnectionString))
        {
            _client = new BlobServiceClient(_options.ConnectionString);
        }
        else if (!string.IsNullOrWhiteSpace(_options.AccountName))
        {
            var uri = new Uri($"https://{_options.AccountName}.blob.core.windows.net");
            _client = tokenCredentialFactory is null
                ? new BlobServiceClient(uri, new DefaultAzureCredential())
                : tokenCredentialFactory(uri);
        }
        else
        {
            throw new InvalidOperationException(
                "Storage configuration is incomplete. Set Storage:AccountName (production) or Storage:ConnectionString (local).");
        }
    }

    /// <inheritdoc />
    public async Task<Uri> UploadAsync(
        string container,
        string blobPath,
        Stream content,
        string contentType,
        bool overwrite = false,
        CancellationToken ct = default)
    {
        ValidateContainer(container);
        ValidateBlobPath(blobPath);
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Content type is required.", nameof(contentType));
        }

        var blob = _client.GetBlobContainerClient(container).GetBlobClient(blobPath);
        var httpHeaders = new BlobHttpHeaders { ContentType = contentType };

        try
        {
            await blob.UploadAsync(
                content,
                new BlobUploadOptions
                {
                    HttpHeaders = httpHeaders,
                    Conditions = overwrite ? null : new BlobRequestConditions { IfNoneMatch = Azure.ETag.All },
                },
                ct).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (ex.Status == 409)
        {
            _log.LogWarning("Blob {Container}/{Path} already exists and overwrite=false", container, blobPath);
            throw;
        }

        _log.LogInformation(
            "Uploaded blob {Container}/{Path} ({ContentType})", container, blobPath, contentType);
        return blob.Uri;
    }

    /// <inheritdoc />
    public async Task<BlobDownloadInfo?> DownloadAsync(
        string container,
        string blobPath,
        Stream destination,
        CancellationToken ct = default)
    {
        ValidateContainer(container);
        ValidateBlobPath(blobPath);
        ArgumentNullException.ThrowIfNull(destination);

        var blob = _client.GetBlobContainerClient(container).GetBlobClient(blobPath);
        try
        {
            var download = await blob.DownloadStreamingAsync(cancellationToken: ct).ConfigureAwait(false);
            await download.Value.Content.CopyToAsync(destination, ct).ConfigureAwait(false);
            return new BlobDownloadInfo(
                download.Value.Details.ContentLength,
                download.Value.Details.ContentType ?? "application/octet-stream");
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public Task<Uri> GenerateReadSasAsync(
        string container,
        string blobPath,
        TimeSpan ttl = default,
        CancellationToken ct = default)
        => BuildSasAsync(
            container,
            blobPath,
            BlobSasPermissions.Read,
            ttl == default ? _options.DefaultReadSasTtl : ttl,
            ct);

    /// <inheritdoc />
    public Task<Uri> GenerateWriteSasAsync(
        string container,
        string blobPath,
        TimeSpan ttl = default,
        CancellationToken ct = default)
        => BuildSasAsync(
            container,
            blobPath,
            BlobSasPermissions.Write | BlobSasPermissions.Create,
            ttl == default ? _options.DefaultWriteSasTtl : ttl,
            ct);

    /// <inheritdoc />
    public async Task<BlobProperties?> GetPropertiesAsync(
        string container,
        string blobPath,
        CancellationToken ct = default)
    {
        ValidateContainer(container);
        ValidateBlobPath(blobPath);

        var blob = _client.GetBlobContainerClient(container).GetBlobClient(blobPath);
        try
        {
            var props = await blob.GetPropertiesAsync(cancellationToken: ct).ConfigureAwait(false);
            return new BlobProperties(props.Value.ContentLength, props.Value.ContentType ?? "application/octet-stream");
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string container, string blobPath, CancellationToken ct = default)
    {
        ValidateContainer(container);
        ValidateBlobPath(blobPath);

        var containerClient = _client.GetBlobContainerClient(container);
        var response = await containerClient.GetBlobClient(blobPath)
            .DeleteIfExistsAsync(cancellationToken: ct)
            .ConfigureAwait(false);

        if (response.Value)
        {
            _log.LogInformation("Deleted blob {Container}/{Path}", container, blobPath);
        }
    }

    private async Task<Uri> BuildSasAsync(
        string container,
        string blobPath,
        BlobSasPermissions permissions,
        TimeSpan ttl,
        CancellationToken ct)
    {
        ValidateContainer(container);
        ValidateBlobPath(blobPath);
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "SAS TTL must be positive.");
        }
        if (ttl > _options.MaxSasTtl)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ttl),
                $"SAS TTL {ttl} exceeds the maximum allowed {_options.MaxSasTtl}.");
        }

        var start = DateTimeOffset.UtcNow.AddMinutes(-5); // clock-skew buffer
        var expires = DateTimeOffset.UtcNow.Add(ttl);

        var userKey = await _client
            .GetUserDelegationKeyAsync(start, expires, ct)
            .ConfigureAwait(false);

        var builder = new BlobSasBuilder(permissions, expires)
        {
            BlobContainerName = container,
            BlobName = blobPath,
            Protocol = SasProtocol.Https,
            StartsOn = start,
        };
        builder.SetPermissions(permissions);

        var sasToken = builder
            .ToSasQueryParameters(userKey.Value, _client.AccountName)
            .ToString();

        _log.LogDebug(
            "Minted {Permissions} SAS for {Container}/{Path} expires={Expires:o}",
            permissions, container, blobPath, expires);

        return new Uri($"{_client.Uri}{container}/{blobPath}?{sasToken}");
    }

    private static void ValidateContainer(string container)
    {
        if (string.IsNullOrWhiteSpace(container))
        {
            throw new ArgumentException("Container name is required.", nameof(container));
        }
        if (container.Length is < 3 or > 63)
        {
            throw new ArgumentException("Container name must be 3-63 characters.", nameof(container));
        }
    }

    private static void ValidateBlobPath(string blobPath)
    {
        if (string.IsNullOrWhiteSpace(blobPath))
        {
            throw new ArgumentException("Blob path is required.", nameof(blobPath));
        }
        if (blobPath.Length > 1024)
        {
            throw new ArgumentException("Blob path exceeds 1024 characters.", nameof(blobPath));
        }
        // Azure allows these but they are nearly always bugs coming from user input.
        if (blobPath.Contains("..") || blobPath.StartsWith('/') || blobPath.StartsWith('\\'))
        {
            throw new ArgumentException("Blob path must be a sanitised relative path.", nameof(blobPath));
        }
    }
}
