namespace BlazorChatApp.Models;

public class UserBlock
{
    public int Id { get; set; }
    public string BlockerUserName { get; set; } = "";
    public string BlockedUserName { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
