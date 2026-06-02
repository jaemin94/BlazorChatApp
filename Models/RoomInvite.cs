namespace BlazorChatApp.Models;

public class RoomInvite
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public string InviteCode { get; set; } = "";
    public string CreatedByUserName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
