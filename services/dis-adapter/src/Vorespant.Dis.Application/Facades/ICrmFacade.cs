namespace Vorespant.Dis.Application.Facades;

/// <summary>
/// Facade over DRS's CRM system: contacts, preferences, communications history.
/// Stubbed until DIS publishes the real contract (GAP-005).
/// </summary>
public interface ICrmFacade
{
    Task<Contact?> GetContactAsync(string contactId, CancellationToken ct = default);
    Task<IReadOnlyList<Contact>> GetContactsForStoreAsync(string storeId, CancellationToken ct = default);
    Task<ContactPreferences?> GetPreferencesAsync(string contactId, CancellationToken ct = default);
    Task UpsertPreferencesAsync(string contactId, ContactPreferences preferences, CancellationToken ct = default);
}

public sealed record Contact(
    string Id,
    string DisplayName,
    string Role,
    string? Email,
    string? Phone,
    string? StoreId,
    bool IsActive);

public sealed record ContactPreferences(
    bool EmailEnabled,
    bool SmsEnabled,
    bool PushEnabled,
    IReadOnlyList<string> MutedCategories,
    TimeSpan? QuietHoursStart,
    TimeSpan? QuietHoursEnd);
