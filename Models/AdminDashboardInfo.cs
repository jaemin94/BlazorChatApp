namespace BlazorChatApp.Models;

public class AdminDashboardInfo
{
    public int UserCount { get; set; }
    public int RoomCount { get; set; }
    public int MessageCount { get; set; }
    public int ReportCount { get; set; }
    public List<MessageReportInfo> Reports { get; set; } = new();
    public List<UserAdminInfo> Users { get; set; } = new();
}

public class MessageReportInfo
{
    public int ReportId { get; set; }
    public int MessageId { get; set; }
    public string ReporterUserName { get; set; } = "";
    public string TargetUserName { get; set; } = "";
    public string RoomName { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool IsResolved { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UserAdminInfo
{
    public string UserName { get; set; } = "";
    public bool IsAdmin { get; set; }
    public bool IsBlocked { get; set; }
    public DateTime LastLoginAt { get; set; }
}
