namespace BlazorChatApp.Models;

public class MessageReport
{
    public int Id { get; set; }
    public int MessageId { get; set; }
    public string ReporterUserName { get; set; } = "";
    public string TargetUserName { get; set; } = "";
    public string RoomName { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool IsResolved { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
