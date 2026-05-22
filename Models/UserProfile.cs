namespace BlazorChatApp.Models;

public class UserProfile
{
    public int Id { get; set; }

    public string UserName { get; set; } = "";

    public string? ProfileImageUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}