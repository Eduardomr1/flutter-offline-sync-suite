using FieldSync.Application.Contracts;
using FieldSync.Domain.Enums;
using FluentValidation;

namespace FieldSync.Application.Validators;

public sealed class SyncPushRequestValidator : AbstractValidator<SyncPushRequest>
{
    public SyncPushRequestValidator()
    {
        RuleFor(x => x.DeviceId)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.DefaultConflictStrategy)
            .IsInEnum();

        RuleFor(x => x.Mutations)
            .NotNull()
            .NotEmpty()
            .WithMessage("At least one mutation is required in a sync push batch.")
            .Must(m => m is null || m.Count <= 250)
            .WithMessage("A single sync push batch cannot exceed 250 mutations.");

        RuleForEach(x => x.Mutations).SetValidator(new SyncMutationItemValidator());
    }
}

public sealed class SyncMutationItemValidator : AbstractValidator<SyncMutationItemDto>
{
    public SyncMutationItemValidator()
    {
        RuleFor(x => x.ClientMutationId)
            .NotEmpty()
            .MaximumLength(128);

        RuleFor(x => x.EntityId)
            .NotEmpty();

        RuleFor(x => x.Operation)
            .IsInEnum();

        RuleFor(x => x.BaseVersion)
            .GreaterThanOrEqualTo(0);

        RuleFor(x => x.Status)
            .IsInEnum();

        RuleFor(x => x.Priority)
            .IsInEnum();

        RuleFor(x => x.ConflictStrategy)
            .IsInEnum()
            .When(x => x.ConflictStrategy.HasValue);

        When(x => x.Operation == SyncOperationType.Create, () =>
        {
            RuleFor(x => x.OrderCode).NotEmpty().MaximumLength(40);
            RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(160);
            RuleFor(x => x.SiteAddress).NotEmpty().MaximumLength(300);
            RuleFor(x => x.TechnicianName).NotEmpty().MaximumLength(120);
        });

        When(x => x.Operation == SyncOperationType.Update, () =>
        {
            RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(160);
            RuleFor(x => x.SiteAddress).NotEmpty().MaximumLength(300);
            RuleFor(x => x.TechnicianName).NotEmpty().MaximumLength(120);
        });

        RuleFor(x => x.Notes)
            .MaximumLength(4000);

        RuleFor(x => x.Latitude)
            .InclusiveBetween(-90m, 90m)
            .When(x => x.Latitude.HasValue);

        RuleFor(x => x.Longitude)
            .InclusiveBetween(-180m, 180m)
            .When(x => x.Longitude.HasValue);
    }
}

public sealed class CreateWorkOrderRequestValidator : AbstractValidator<CreateWorkOrderRequest>
{
    public CreateWorkOrderRequestValidator()
    {
        RuleFor(x => x.OrderCode).NotEmpty().MaximumLength(40);
        RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SiteAddress).NotEmpty().MaximumLength(300);
        RuleFor(x => x.TechnicianName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.Notes).MaximumLength(4000);
        RuleFor(x => x.ClientMutationId).MaximumLength(128);
        RuleFor(x => x.Latitude).InclusiveBetween(-90m, 90m).When(x => x.Latitude.HasValue);
        RuleFor(x => x.Longitude).InclusiveBetween(-180m, 180m).When(x => x.Longitude.HasValue);
    }
}

public sealed class UpdateWorkOrderRequestValidator : AbstractValidator<UpdateWorkOrderRequest>
{
    public UpdateWorkOrderRequestValidator()
    {
        RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SiteAddress).NotEmpty().MaximumLength(300);
        RuleFor(x => x.TechnicianName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(4000);
        RuleFor(x => x.ClientMutationId).MaximumLength(128);
        RuleFor(x => x.Latitude).InclusiveBetween(-90m, 90m).When(x => x.Latitude.HasValue);
        RuleFor(x => x.Longitude).InclusiveBetween(-180m, 180m).When(x => x.Longitude.HasValue);
    }
}
