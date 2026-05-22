namespace BlazorChatApp.Models;

public class ChatMessage
{
    public int Id { get; set; }

    public string RoomName { get; set; } = "";

    public string UserName { get; set; } = "";

    public string Message { get; set; } = "";

    public string? FileUrl { get; set; }

    public string? FileName { get; set; }

    public string MessageType { get; set; } = "text";

    public int? ReplyToMessageId { get; set; }

    public bool IsDeleted { get; set; } = false;

    public DateTime? EditedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}