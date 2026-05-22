namespace BlazorChatApp.Models;

public class ChatRoom
{
    public int Id { get; set; }

    public string RoomName { get; set; } = "";

    public string PasswordHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime LastMessageAt { get; set; } = DateTime.Now;
}