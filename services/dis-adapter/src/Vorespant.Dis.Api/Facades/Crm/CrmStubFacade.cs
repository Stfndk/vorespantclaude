using System.Collections.Concurrent;
using Vorespant.Dis.Api.Stubs;
using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Facades.Crm;

/// <summary>
/// Stub implementation of <see cref="ICrmFacade"/>. Contacts come from <see cref="SampleData"/>.
/// Preferences round-trip through an in-memory dictionary so the upsert flow is observable during local dev.
/// </summary>
internal sealed class CrmStubFacade : ICrmFacade
{
    private static readonly ConcurrentDictionary<string, ContactPreferences> Preferences = new();
    private static readonly ContactPreferences Default = new(
        EmailEnabled: true,
        SmsEnabled: true,
        PushEnabled: true,
        MutedCategories: Array.Empty<string>(),
        QuietHoursStart: null,
        QuietHoursEnd: null);

    public Task<Contact?> GetContactAsync(string contactId, CancellationToken ct = default)
        => Task.FromResult(SampleData.Contacts.FirstOrDefault(c => c.Id == contactId));

    public Task<IReadOnlyList<Contact>> GetContactsForStoreAsync(string storeId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Contact>>(SampleData.Contacts.Where(c => c.StoreId == storeId).ToArray());

    public Task<ContactPreferences?> GetPreferencesAsync(string contactId, CancellationToken ct = default)
    {
        if (Preferences.TryGetValue(contactId, out var prefs))
            return Task.FromResult<ContactPreferences?>(prefs);

        // Return default preferences for known contacts; null for unknown.
        var contact = SampleData.Contacts.FirstOrDefault(c => c.Id == contactId);
        return Task.FromResult<ContactPreferences?>(contact is null ? null : Default);
    }

    public Task UpsertPreferencesAsync(string contactId, ContactPreferences preferences, CancellationToken ct = default)
    {
        Preferences[contactId] = preferences;
        return Task.CompletedTask;
    }
}
