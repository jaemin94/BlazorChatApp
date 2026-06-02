namespace BlazorChatApp.Models;

public class ChatRoomInfo
{
    public string RoomName { get; set; } = "";
    public DateTime LastMessageAt { get; set; }
    public int UnreadCount { get; set; }
    public bool IsOwner { get; set; }

    public bool IsPrivate { get; set; }

public string InviteCode { get; set; } = "";
}

public class UserStatusInfo
{
    public string UserName { get; set; } = "";
    public string Status { get; set; } = "offline";
    public string? ProfileImageUrl { get; set; }
}

public class UserProfile
{
    public string UserName { get; set; } = "";
    public string? ProfileImageUrl { get; set; }
}

public class AuthResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string UserName { get; set; } = "";
    public string? ProfileImageUrl { get; set; }

    public bool IsAdmin { get; set; }
}
