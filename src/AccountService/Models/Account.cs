namespace AccountService.Models;

public class Account
{
    public required string AccountId { get; set; }
    public required string Currency { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
