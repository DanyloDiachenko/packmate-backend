namespace UserService.DTOs;

public record SignUpRequest(string FirstName, string LastName, string Email, string Password);
public record SignInRequest(string Email, string Password);
public record AuthResponse(string Token, Guid UserId, string Email);
public record UserProfileResponse(Guid UserId, string FirstName, string LastName, string Email, bool IsPro, DateTime CreatedAt, AiQuotaDto? AiQuota = null);
public record AiQuotaDto(string Tier, int MonthlyCredits, int CreditsUsed, int CreditsRemaining, DateTime ResetsAt);
public record UpdateProfileRequest(string FirstName, string LastName);
public record LoginTwoFactorResponse(bool RequiresTwoFactor, string Email, string Message);
public record ConfirmEmailRequest(string Email, string Code);
public record VerifyLoginRequest(string Email, string Code);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Code, string NewPassword);
public record ResendCodeRequest(string Email, string Purpose);
public record GoogleSignInRequest(string IdToken);
public record AiQuotaServiceResponse(string Tier, int MonthlyCredits, int CreditsUsed, int CreditsRemaining, int RequestsPerMinute, int RequestsPerHour, DateTime ResetsAt, Dictionary<string, int>? FeatureCosts);
