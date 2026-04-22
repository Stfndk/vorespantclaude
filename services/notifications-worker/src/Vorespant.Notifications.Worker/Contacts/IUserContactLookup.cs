namespace Vorespant.Notifications.Worker.Contacts;

/// <summary>
/// Resolves a user's email + phone number for channel delivery. Reads from
/// <c>vp.UserContact</c> — the authoritative contact table separate from <c>vp.[User]</c>.
/// </summary>
/// <remarks>
/// Returns <c>null</c> when the user has no row in <c>vp.UserContact</c>, or when both email
/// and phone are unset. Channel senders short-circuit when this returns null — we'd rather
/// log a "no-contact-on-file" outcome than attempt a send with an empty address.
///
/// Verification state is returned alongside the value so senders can optionally gate on it:
/// <c>AcsEmailSender</c> sends to unverified addresses in staging (useful for testing the
/// onboarding flow) but refuses in production. That gate is enforced in the senders, not here.
/// </remarks>
public interface IUserContactLookup
{
    /// <summary>
    /// Loads the contact record for <paramref name="userId"/>. Returns <c>null</c> when no row
    /// exists — the caller treats that as "channel unreachable" rather than an error.
    /// </summary>
    Task<UserContact?> GetAsync(string userId, CancellationToken ct = default);
}

/// <summary>Raw projection of a <c>vp.UserContact</c> row.</summary>
/// <param name="Email">Null or the user's email address. Verified flag below.</param>
/// <param name="EmailVerified"><c>true</c> once the user clicked the verification link.</param>
/// <param name="PhoneE164">Null or E.164-normalised phone number (e.g. <c>+4522334455</c>).</param>
/// <param name="PhoneVerified"><c>true</c> once the SMS OTP was confirmed.</param>
public sealed record UserContact(
    string? Email,
    bool EmailVerified,
    string? PhoneE164,
    bool PhoneVerified);
