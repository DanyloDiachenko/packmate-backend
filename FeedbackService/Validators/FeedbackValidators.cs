using FeedbackService.DTOs;
using FluentValidation;

namespace FeedbackService.Validators;

public class ReportIssueRequestValidator : AbstractValidator<ReportIssueRequest>
{
    public ReportIssueRequestValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty().WithMessage("Message is required.")
            .MinimumLength(10).WithMessage("Message must be at least 10 characters.")
            .MaximumLength(5000).WithMessage("Message must not exceed 5000 characters.");

        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("Invalid email format.")
            .When(x => !string.IsNullOrWhiteSpace(x.Email));

        RuleFor(x => x.AppVersion)
            .MaximumLength(32)
            .When(x => !string.IsNullOrWhiteSpace(x.AppVersion));

        RuleFor(x => x.Rating)
            .InclusiveBetween(1, 5).WithMessage("Rating must be between 1 and 5.")
            .When(x => x.Rating.HasValue);
    }
}
