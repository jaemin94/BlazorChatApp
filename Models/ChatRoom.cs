namespace BlazorChatApp.Models;

public class ChatRoom
{
    public int Id { get; set; }
    public string RoomName { get; set; } = "";
    public string RoomPasswordHash { get; set; } = "";
    public int OwnerUserId { get; set; }
    public bool IsPrivate { get; set; }
    public string InviteCode { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime LastMessageAt { get; set; } = DateTime.Now;
}
