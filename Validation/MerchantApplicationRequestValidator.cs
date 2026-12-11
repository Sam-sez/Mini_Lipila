using FastEndpoints;
using FluentValidation;
using MiniLipila.Models.Requests;

namespace MiniLipila.Validation;

public class MerchantApplicationRequestValidator : Validator<MerchantApplicationRequest>
{
    public MerchantApplicationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Length(2, 100);
        RuleFor(x => x.AccountNumber).NotEmpty();
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Type).NotNull().IsInEnum();

        // the owner's account: same strength rules Identity will enforce
        RuleFor(x => x.OwnerEmail).NotEmpty().EmailAddress();
        RuleFor(x => x.OwnerFullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.OwnerPassword)
            .NotEmpty()
            .MinimumLength(8)
            .Must(p => p.Any(char.IsUpper))
            .WithMessage("Password needs at least one uppercase letter")
            .Must(p => p.Any(char.IsLower))
            .WithMessage("Password needs at least one lowercase letter")
            .Must(p => p.Any(char.IsDigit))
            .WithMessage("Password needs at least one digit");
    }
}
