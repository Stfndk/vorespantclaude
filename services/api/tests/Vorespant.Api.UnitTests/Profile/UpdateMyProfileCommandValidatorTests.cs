using FluentAssertions;
using FluentValidation.TestHelper;
using Vorespant.Application.Profile.Commands;
using Xunit;

namespace Vorespant.Api.UnitTests.Profile;

/// <summary>
/// Unit tests for <see cref="UpdateMyProfileCommandValidator"/> — locks the
/// locale allow-list + display-name length rule against regressions.
/// </summary>
public class UpdateMyProfileCommandValidatorTests
{
    private readonly UpdateMyProfileCommandValidator _sut = new();

    [Fact]
    public void Valid_command_with_all_fields_passes()
    {
        var cmd = new UpdateMyProfileCommand("Nanna N.", "da-DK", "S-1");
        _sut.TestValidate(cmd).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Valid_command_with_all_fields_null_passes()
    {
        // No-op patch is legal — caller is allowed to send {} as a keepalive.
        var cmd = new UpdateMyProfileCommand(null, null, null);
        _sut.TestValidate(cmd).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Empty_DisplayName_fails_when_provided()
    {
        var cmd = new UpdateMyProfileCommand("", null, null);
        _sut.TestValidate(cmd).ShouldHaveValidationErrorFor(c => c.DisplayName);
    }

    [Fact]
    public void DisplayName_over_100_chars_fails()
    {
        var cmd = new UpdateMyProfileCommand(new string('x', 101), null, null);
        _sut.TestValidate(cmd).ShouldHaveValidationErrorFor(c => c.DisplayName);
    }

    [Theory]
    [InlineData("da-DK")]
    [InlineData("en-GB")]
    [InlineData("en-US")]
    public void Supported_locales_pass(string locale)
    {
        var cmd = new UpdateMyProfileCommand(null, locale, null);
        _sut.TestValidate(cmd).ShouldNotHaveValidationErrorFor(c => c.PreferredLocale);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-DE")]
    [InlineData("en")]
    [InlineData("")]
    public void Unsupported_locales_fail(string locale)
    {
        var cmd = new UpdateMyProfileCommand(null, locale, null);
        _sut.TestValidate(cmd).ShouldHaveValidationErrorFor(c => c.PreferredLocale);
    }

    [Fact]
    public void Blank_DefaultStoreId_fails_when_provided()
    {
        var cmd = new UpdateMyProfileCommand(null, null, "   ");
        _sut.TestValidate(cmd).ShouldHaveValidationErrorFor(c => c.DefaultStoreId);
    }

    [Fact]
    public void Supported_locales_list_is_exactly_three_entries()
    {
        // Guards against accidental additions that break the web/mobile i18n
        // bundles — extending the list is a coordinated change.
        UpdateMyProfileCommandValidator.SupportedLocales
            .Should().BeEquivalentTo(new[] { "da-DK", "en-GB", "en-US" });
    }
}
