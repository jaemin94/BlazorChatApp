namespace BlazorChatApp.Models;

public class ChatMessageRead
{
    public int Id { get; set; }
    public int MessageId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime ReadAt { get; set; } = DateTime.Now;
}
