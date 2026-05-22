namespace BlazorChatApp.Models;

public class UserStatusInfo
{
    public string UserName { get; set; } = "";

    public string Status { get; set; } = "online";

    public string? ProfileImageUrl { get; set; }

    public DateTime LastActiveAt { get; set; } = DateTime.Now;
}