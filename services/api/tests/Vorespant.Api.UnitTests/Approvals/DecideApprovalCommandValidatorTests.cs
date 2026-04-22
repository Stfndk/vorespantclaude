using FluentValidation.TestHelper;
using Vorespant.Application.Approvals.Commands;
using Xunit;

namespace Vorespant.Api.UnitTests.Approvals;

/// <summary>
/// FluentValidation rules for <see cref="DecideApprovalCommand"/> and
/// <see cref="WithdrawApprovalCommand"/>. Notes are optional, 500-char ceiling.
/// </summary>
public class DecideApprovalCommandValidatorTests
{
    private readonly DecideApprovalCommandValidator _decideValidator = new();
    private readonly WithdrawApprovalCommandValidator _withdrawValidator = new();

    [Fact]
    public void Empty_approval_id_is_rejected()
    {
        var result = _decideValidator.TestValidate(
            new DecideApprovalCommand(Guid.Empty, ApprovalDecisionKind.Approve, null));
        result.ShouldHaveValidationErrorFor(c => c.ApprovalId);
    }

    [Fact]
    public void Out_of_range_decision_enum_is_rejected()
    {
        var result = _decideValidator.TestValidate(
            new DecideApprovalCommand(Guid.NewGuid(), (ApprovalDecisionKind)99, null));
        result.ShouldHaveValidationErrorFor(c => c.Decision);
    }

    [Fact]
    public void Null_note_is_accepted()
    {
        var result = _decideValidator.TestValidate(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Approve, null));
        result.ShouldNotHaveValidationErrorFor(c => c.Note);
    }

    [Fact]
    public void Note_at_500_chars_is_accepted()
    {
        var note = new string('x', 500);
        var result = _decideValidator.TestValidate(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Approve, note));
        result.ShouldNotHaveValidationErrorFor(c => c.Note);
    }

    [Fact]
    public void Note_longer_than_500_chars_is_rejected()
    {
        var note = new string('x', 501);
        var result = _decideValidator.TestValidate(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Reject, note));
        result.ShouldHaveValidationErrorFor(c => c.Note);
    }

    [Fact]
    public void Withdraw_empty_id_is_rejected()
    {
        var result = _withdrawValidator.TestValidate(new WithdrawApprovalCommand(Guid.Empty, null));
        result.ShouldHaveValidationErrorFor(c => c.ApprovalId);
    }

    [Fact]
    public void Withdraw_note_longer_than_500_chars_is_rejected()
    {
        var result = _withdrawValidator.TestValidate(
            new WithdrawApprovalCommand(Guid.NewGuid(), new string('y', 501)));
        result.ShouldHaveValidationErrorFor(c => c.Note);
    }
}
