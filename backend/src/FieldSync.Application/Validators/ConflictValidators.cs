using System.Text.Json;
using FieldSync.Application.Contracts;
using FluentValidation;

namespace FieldSync.Application.Validators;

public sealed class CreateConflictRequestValidator : AbstractValidator<CreateConflictRequest>
{
    public CreateConflictRequestValidator()
    {
        RuleFor(x => x.WorkOrderId)
            .NotEmpty()
            .WithMessage("WorkOrderId must be a valid non-empty GUID.");

        RuleFor(x => x.DeviceId)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ClientPayloadJson)
            .NotEmpty()
            .Must(BeValidJson)
            .WithMessage("ClientPayloadJson must be valid JSON.");

        RuleFor(x => x.ServerSnapshotJson)
            .NotEmpty()
            .Must(BeValidJson)
            .WithMessage("ServerSnapshotJson must be valid JSON.");

        RuleFor(x => x.ConflictReason)
            .NotEmpty()
            .MaximumLength(500);
    }

    private static bool BeValidJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed class ResolveConflictRequestValidator : AbstractValidator<ResolveConflictRequest>
{
    public ResolveConflictRequestValidator()
    {
        RuleFor(x => x.Strategy)
            .IsInEnum();

        RuleFor(x => x.ResolvedBy)
            .NotEmpty()
            .MaximumLength(120);

        RuleFor(x => x.ResolutionNotes)
            .MaximumLength(2000)
            .When(x => x.ResolutionNotes is not null);
    }
}
