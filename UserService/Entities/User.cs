namespace UserService.Entities;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsEmailConfirmed { get; set; } = false;
    public string? GoogleId { get; set; }
    public bool IsPro { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}