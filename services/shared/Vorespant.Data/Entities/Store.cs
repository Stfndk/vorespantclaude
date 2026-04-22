namespace Vorespant.Data.Entities;

/// <summary>
/// A retail store that participates in the Vores Pant deposit scheme.
/// Mirrors the <c>vp.Store</c> table declared by V0001.
/// </summary>
/// <remarks>
/// Store is the aggregate root for everything pickup-adjacent: visits,
/// RVM service cases, reschedule requests, and KPI snapshots all hang off
/// <see cref="Id"/>. The external <see cref="ExternalStoreCode"/> is the
/// DRS-assigned contract id and is the natural key used by Navision.
/// </remarks>
public sealed record Store : DataEntity
{
    /// <summary>DRS-assigned store code — e.g. "DK-CPH-0042".</summary>
    public string ExternalStoreCode { get; init; } = string.Empty;

    /// <summary>Display name shown in the mobile + web apps.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Street + number.</summary>
    public string AddressLine1 { get; init; } = string.Empty;

    /// <summary>Optional second address line (e.g. "st.", "1. sal").</summary>
    public string? AddressLine2 { get; init; }

    /// <summary>Four-digit Danish postal code.</summary>
    public string PostalCode { get; init; } = string.Empty;

    /// <summary>Municipality or city.</summary>
    public string City { get; init; } = string.Empty;

    /// <summary>ISO-3166-1 alpha-2 country code (defaults to DK in the DB).</summary>
    public string CountryCode { get; init; } = "DK";

    /// <summary>Preferred contact phone number (E.164).</summary>
    public string? ContactPhone { get; init; }

    /// <summary>Preferred contact email address.</summary>
    public string? ContactEmail { get; init; }

    /// <summary>
    /// Preferred pickup weekday (1=Monday .. 7=Sunday), used by the scheduler
    /// to seed the next month's visit calendar.
    /// </summary>
    public byte? PreferredPickupWeekday { get; init; }

    /// <summary>
    /// Active flag. When <see langword="false"/>, the store is still visible
    /// for historical lookups but is excluded from scheduling + notifications.
    /// </summary>
    public bool IsActive { get; init; } = true;
}
