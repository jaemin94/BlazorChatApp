namespace BlazorChatApp.Models;

public class ChatRoomMember
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public int UserId { get; set; }
    public bool IsBlocked { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.Now;
}
