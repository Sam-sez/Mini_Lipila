using FastEndpoints;
using FluentValidation;
using MiniLipila.Models.Requests;

namespace MiniLipila.Validation;

public class ChangePasswordRequestValidator : Validator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .Must(p => p.Any(char.IsUpper))
            .WithMessage("Password needs at least one uppercase letter")
            .Must(p => p.Any(char.IsLower))
            .WithMessage("Password needs at least one lowercase letter")
            .Must(p => p.Any(char.IsDigit))
            .WithMessage("Password needs at least one digit")
            .NotEqual(x => x.CurrentPassword)
            .WithMessage("The new password must be different from the current one");
    }
}
