using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using BlazorChatApp.Data;
using BlazorChatApp.Models;

namespace BlazorChatApp.Hubs;

public class ChatHub : Hub
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    private static readonly Dictionary<string, string> ConnectionUsers = new();
    private static readonly Dictionary<string, string> UserConnections = new();
    private static readonly Dictionary<string, string> UserRooms = new();
    private static readonly Dictionary<string, string> UserStatuses = new();

    public ChatHub(IDbContextFactory<AppDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task Register(string userName, string password)
    {
        userName = Normalize(userName);

        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            await Clients.Caller.SendAsync("AuthResult", new AuthResult { Success = false, Message = "닉네임과 비밀번호를 입력하세요." });
            return;
        }

        if (userName.Length > 30)
        {
            await Clients.Caller.SendAsync("AuthResult", new AuthResult { Success = false, Message = "닉네임은 30자 이하만 가능합니다." });
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();

        if (await db.UserAccounts.AnyAsync(x => x.UserName == userName))
        {
            await Clients.Caller.SendAsync("AuthResult", new AuthResult { Success = false, Message = "이미 존재하는 닉네임입니다." });
            return;
        }

        var isFirstUser = !await db.UserAccounts.AnyAsync();

        var user = new UserAccount
        {
            UserName = userName,
            IsAdmin = isFirstUser,
            PasswordHash = Hash(password),
            CreatedAt = DateTime.Now,
            LastLoginAt = DateTime.Now
        };

        db.UserAccounts.Add(user);
        await db.SaveChangesAsync();

        SetOnline(user.UserName);

        await Clients.Caller.SendAsync("AuthResult", new AuthResult
        {
            Success = true,
            Message = isFirstUser ? "회원가입 완료. 첫 계정은 관리자입니다." : "회원가입 완료",
            UserName = user.UserName,
            ProfileImageUrl = user.ProfileImageUrl,
            IsAdmin = user.IsAdmin
        });

        await GetRoomList();
    }

    public async Task Login(string userName, string password)
    {
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);

        if (user == null || user.PasswordHash != Hash(password))
        {
            await Clients.Caller.SendAsync("AuthResult", new AuthResult { Success = false, Message = "닉네임 또는 비밀번호가 다릅니다." });
            return;
        }

        if (user.IsBlocked)
        {
            await Clients.Caller.SendAsync("AuthResult", new AuthResult { Success = false, Message = "차단된 계정입니다." });
            return;
        }

        user.LastLoginAt = DateTime.Now;
        await db.SaveChangesAsync();

        SetOnline(user.UserName);

        await Clients.Caller.SendAsync("AuthResult", new AuthResult
        {
            Success = true,
            Message = "로그인 완료",
            UserName = user.UserName,
            ProfileImageUrl = user.ProfileImageUrl,
            IsAdmin = user.IsAdmin
        });

        await GetRoomList();

        if (UserRooms.TryGetValue(user.UserName, out var roomName))
        {
            await BroadcastRoomUsers(roomName);
        }
    }

    public async Task Logout(string userName)
    {
        userName = Normalize(userName);
        await LeaveRoomByUser(userName, true);
        RemoveOnline(userName);
        await Clients.Caller.SendAsync("LoggedOut");
    }

    public async Task GetUserProfile(string userName)
    {
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);

        await Clients.Caller.SendAsync("ReceiveUserProfile", user == null ? null : new UserProfile
        {
            UserName = user.UserName,
            ProfileImageUrl = user.ProfileImageUrl
        });
    }

    public async Task SaveUserProfile(string userName, string profileImageUrl)
    {
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);

        if (user == null)
            return;

        user.ProfileImageUrl = profileImageUrl;
        await db.SaveChangesAsync();

        await Clients.All.SendAsync("ReceiveUserProfile", new UserProfile
        {
            UserName = user.UserName,
            ProfileImageUrl = user.ProfileImageUrl
        });

        if (UserRooms.TryGetValue(userName, out var roomName))
        {
            await BroadcastRoomUsers(roomName);
        }
    }

    public async Task JoinRoom(string roomName, string userName, string roomPassword)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        if (string.IsNullOrWhiteSpace(roomName) || string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(roomPassword))
        {
            await Clients.Caller.SendAsync("JoinFailed", "방 이름, 닉네임, 비밀번호를 입력하세요.");
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        if (user == null)
        {
            await Clients.Caller.SendAsync("JoinFailed", "로그인 후 이용하세요.");
            return;
        }

        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (room == null)
        {
            room = new ChatRoom
            {
                RoomName = roomName,
                RoomPasswordHash = Hash(roomPassword),
                OwnerUserId = user.Id,
                IsPrivate = false,
                InviteCode = NewInviteCode(),
                CreatedAt = DateTime.Now,
                LastMessageAt = DateTime.Now
            };

            db.ChatRooms.Add(room);
            await db.SaveChangesAsync();

            db.RoomInvites.Add(new RoomInvite
            {
                RoomId = room.Id,
                InviteCode = room.InviteCode,
                CreatedByUserName = userName
            });
            await db.SaveChangesAsync();
        }
        else if (room.RoomPasswordHash != Hash(roomPassword))
        {
            await Clients.Caller.SendAsync("JoinFailed", "방 비밀번호가 다릅니다.");
            return;
        }

        var member = await db.ChatRoomMembers.FirstOrDefaultAsync(x => x.RoomId == room.Id && x.UserId == user.Id);
        if (member?.IsBlocked == true)
        {
            await Clients.Caller.SendAsync("JoinFailed", "이 방에서 차단된 사용자입니다.");
            return;
        }

        if (member == null)
        {
            db.ChatRoomMembers.Add(new ChatRoomMember
            {
                RoomId = room.Id,
                UserId = user.Id,
                JoinedAt = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        await LeaveRoomByUser(userName, false);

        await Groups.AddToGroupAsync(Context.ConnectionId, roomName);
        ConnectionUsers[Context.ConnectionId] = userName;
        UserConnections[userName] = Context.ConnectionId;
        UserRooms[userName] = roomName;
        UserStatuses[userName] = "online";

        await Clients.Caller.SendAsync("JoinSuccess", roomName, userName);

        await Clients.Group(roomName).SendAsync("ReceiveSystemMessage", $"{userName}님이 입장했습니다.");

        var messages = await db.ChatMessages
            .Where(x => x.RoomName == roomName)
            .OrderByDescending(x => x.Id)
            .Take(50)
            .OrderBy(x => x.Id)
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadMessages", messages);

        await MarkRoomAsRead(roomName, userName);
        await BroadcastRoomUsers(roomName);
        await BroadcastRoomList();
    }



    public async Task JoinByInvite(string inviteCode, string userName)
    {
        inviteCode = Normalize(inviteCode);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var invite = await db.RoomInvites.FirstOrDefaultAsync(x => x.InviteCode == inviteCode && x.IsActive);

        if (user == null || invite == null)
        {
            await Clients.Caller.SendAsync("JoinFailed", "초대 코드가 올바르지 않습니다.");
            return;
        }

        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.Id == invite.RoomId);
        if (room == null)
        {
            await Clients.Caller.SendAsync("JoinFailed", "방을 찾을 수 없습니다.");
            return;
        }

        var member = await db.ChatRoomMembers.FirstOrDefaultAsync(x => x.RoomId == room.Id && x.UserId == user.Id);
        if (member?.IsBlocked == true)
        {
            await Clients.Caller.SendAsync("JoinFailed", "이 방에서 차단된 사용자입니다.");
            return;
        }

        if (member == null)
        {
            db.ChatRoomMembers.Add(new ChatRoomMember
            {
                RoomId = room.Id,
                UserId = user.Id,
                JoinedAt = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, room.RoomName);
        ConnectionUsers[Context.ConnectionId] = userName;
        UserConnections[userName] = Context.ConnectionId;
        UserRooms[userName] = room.RoomName;
        UserStatuses[userName] = "online";

        await Clients.Caller.SendAsync("JoinSuccess", room.RoomName, userName);
        await Clients.Group(room.RoomName).SendAsync("ReceiveSystemMessage", $"{userName}님이 초대 코드로 입장했습니다.");

        var messages = await db.ChatMessages
            .Where(x => x.RoomName == room.RoomName)
            .OrderByDescending(x => x.Id)
            .Take(50)
            .OrderBy(x => x.Id)
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadMessages", messages);
        await MarkRoomAsRead(room.RoomName, userName);
        await BroadcastRoomUsers(room.RoomName);
        await BroadcastRoomList();
    }


    public async Task LeaveRoom(string roomName, string userName)
    {
        userName = Normalize(userName);
        await LeaveRoomByUser(userName, true);
        await BroadcastRoomList();
    }

    public async Task SendMessage(string roomName, string userName, string message, int? replyToMessageId)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        if (string.IsNullOrWhiteSpace(message))
            return;

        message = message.Trim();

        if (message.Length > 2000)
        {
            await Clients.Caller.SendAsync("SendFailed", "메시지는 2000자 이하만 가능합니다.");
            return;
        }

        if (ContainsBlockedWord(message))
        {
            await Clients.Caller.SendAsync("SendFailed", "금지어가 포함되어 있습니다.");
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();

        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);
        if (room == null)
            return;

        var chat = new ChatMessage
        {
            RoomName = roomName,
            UserName = userName,
            Message = message,
            MessageType = "text",
            ReplyToMessageId = replyToMessageId,
            CreatedAt = DateTime.Now
        };

        room.LastMessageAt = DateTime.Now;
        db.ChatMessages.Add(chat);
        await db.SaveChangesAsync();

        await Clients.Group(roomName).SendAsync("ReceiveMessage", chat);
        await MarkRoomAsRead(roomName, userName);
        await BroadcastRoomList();
        await BroadcastReadCounts(roomName);
    }

    public async Task SendFileMessage(string roomName, string userName, string fileName, string fileUrl, string messageType, int? replyToMessageId)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);
        if (room == null)
            return;

        var chat = new ChatMessage
        {
            RoomName = roomName,
            UserName = userName,
            Message = messageType == "image" ? "이미지" : fileName,
            FileName = fileName,
            FileUrl = fileUrl,
            MessageType = messageType,
            ReplyToMessageId = replyToMessageId,
            CreatedAt = DateTime.Now
        };

        room.LastMessageAt = DateTime.Now;
        db.ChatMessages.Add(chat);
        await db.SaveChangesAsync();

        await Clients.Group(roomName).SendAsync("ReceiveMessage", chat);
        await MarkRoomAsRead(roomName, userName);
        await BroadcastRoomList();
        await BroadcastReadCounts(roomName);
    }

    public async Task EditMessage(int messageId, string roomName, string userName, string newText)
    {
        userName = Normalize(userName);
        newText = newText.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var msg = await db.ChatMessages.FirstOrDefaultAsync(x => x.Id == messageId);

        if (msg == null || msg.UserName != userName || msg.IsDeleted || msg.MessageType != "text")
            return;

        msg.Message = newText;
        msg.EditedAt = DateTime.Now;
        await db.SaveChangesAsync();

        await Clients.Group(msg.RoomName).SendAsync("MessageEdited", msg.Id, msg.Message, msg.EditedAt);
    }

    public async Task DeleteMessage(int messageId, string roomName, string userName)
    {
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var msg = await db.ChatMessages.FirstOrDefaultAsync(x => x.Id == messageId);

        if (msg == null)
            return;

        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == msg.RoomName);
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var isOwner = room != null && user != null && room.OwnerUserId == user.Id;

        if (msg.UserName != userName && !isOwner)
            return;

        msg.IsDeleted = true;
        msg.Message = "삭제된 메시지입니다.";
        msg.FileName = null;
        msg.FileUrl = null;
        msg.MessageType = "text";
        await db.SaveChangesAsync();

        await Clients.Group(msg.RoomName).SendAsync("MessageDeleted", msg.Id);
    }

    public async Task LoadMoreMessages(string roomName, int oldestId)
    {
        roomName = NormalizeRoom(roomName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var oldMessages = await db.ChatMessages
            .Where(x => x.RoomName == roomName && x.Id < oldestId)
            .OrderByDescending(x => x.Id)
            .Take(50)
            .OrderBy(x => x.Id)
            .ToListAsync();

        await Clients.Caller.SendAsync("PrependMessages", oldMessages);
    }

    public async Task SearchMessages(string roomName, string keyword)
    {
        roomName = NormalizeRoom(roomName);

        if (string.IsNullOrWhiteSpace(keyword))
        {
            await Clients.Caller.SendAsync("SearchResults", new List<ChatMessage>());
            return;
        }

        keyword = keyword.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();

        var results = await db.ChatMessages
            .Where(x => x.RoomName == roomName && !x.IsDeleted && x.Message.Contains(keyword))
            .OrderByDescending(x => x.Id)
            .Take(30)
            .ToListAsync();

        await Clients.Caller.SendAsync("SearchResults", results);
    }

    public async Task MarkRoomAsRead(string roomName, string userName)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var unreadIds = await db.ChatMessages
            .Where(x => x.RoomName == roomName && x.UserName != userName && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync();

        foreach (var id in unreadIds)
        {
            var exists = await db.ChatMessageReads.AnyAsync(x => x.MessageId == id && x.UserName == userName);
            if (!exists)
            {
                db.ChatMessageReads.Add(new ChatMessageRead
                {
                    MessageId = id,
                    UserName = userName,
                    ReadAt = DateTime.Now
                });
            }
        }

        await db.SaveChangesAsync();
        await BroadcastReadCounts(roomName);
    }

    public async Task GetRoomList()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        string? userName = null;
        if (ConnectionUsers.TryGetValue(Context.ConnectionId, out var connectedUser))
            userName = connectedUser;

        var currentUser = userName == null
            ? null
            : await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);

        var rooms = await db.ChatRooms
            .OrderByDescending(x => x.LastMessageAt)
            .Select(x => new ChatRoomInfo
            {
                RoomName = x.RoomName,
                LastMessageAt = x.LastMessageAt,
                IsOwner = currentUser != null && x.OwnerUserId == currentUser.Id,
                UnreadCount = 0
            })
            .ToListAsync();

        await Clients.Caller.SendAsync("UpdateRoomList", rooms);
    }

    public async Task GetRoomUsers(string roomName)
    {
        await BroadcastRoomUsers(NormalizeRoom(roomName));
    }

    public async Task SetAway(string roomName, string userName)
    {
        userName = Normalize(userName);
        if (UserStatuses.ContainsKey(userName))
            UserStatuses[userName] = "away";

        await BroadcastRoomUsers(NormalizeRoom(roomName));
    }

    public async Task SetOnline(string roomName, string userName)
    {
        userName = Normalize(userName);
        if (UserStatuses.ContainsKey(userName))
            UserStatuses[userName] = "online";

        await BroadcastRoomUsers(NormalizeRoom(roomName));
    }

    public async Task ChangeRoomPassword(string roomName, string userName, string newPassword)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        if (string.IsNullOrWhiteSpace(newPassword))
            return;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (user == null || room == null || room.OwnerUserId != user.Id)
        {
            await Clients.Caller.SendAsync("ReceiveSystemMessage", "방장만 비밀번호를 변경할 수 있습니다.");
            return;
        }

        room.RoomPasswordHash = Hash(newPassword);
        await db.SaveChangesAsync();
        await Clients.Caller.SendAsync("ReceiveSystemMessage", "방 비밀번호가 변경되었습니다.");
    }

    public async Task KickUser(string roomName, string ownerName, string targetUserName)
    {
        roomName = NormalizeRoom(roomName);
        ownerName = Normalize(ownerName);
        targetUserName = Normalize(targetUserName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var owner = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == ownerName);
        var target = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == targetUserName);
        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (owner == null || target == null || room == null || room.OwnerUserId != owner.Id)
            return;

        var member = await db.ChatRoomMembers.FirstOrDefaultAsync(x => x.RoomId == room.Id && x.UserId == target.Id);
        if (member == null)
            return;

        member.IsBlocked = true;
        await db.SaveChangesAsync();

        if (UserConnections.TryGetValue(targetUserName, out var connectionId))
        {
            await Clients.Client(connectionId).SendAsync("KickedFromRoom", roomName);
        }

        await LeaveRoomByUser(targetUserName, true);
    }

    public async Task DeleteRoom(string roomName, string userName)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (user == null || room == null || room.OwnerUserId != user.Id)
        {
            await Clients.Caller.SendAsync("ReceiveSystemMessage", "방장만 방을 삭제할 수 있습니다.");
            return;
        }

        var messages = db.ChatMessages.Where(x => x.RoomName == roomName);
        db.ChatMessages.RemoveRange(messages);

        var members = db.ChatRoomMembers.Where(x => x.RoomId == room.Id);
        db.ChatRoomMembers.RemoveRange(members);

        db.ChatRooms.Remove(room);
        await db.SaveChangesAsync();

        await Clients.Group(roomName).SendAsync("RoomDeleted", roomName);

        var usersInRoom = UserRooms.Where(x => x.Value == roomName).Select(x => x.Key).ToList();
        foreach (var target in usersInRoom)
        {
            await LeaveRoomByUser(target, false);
        }

        await BroadcastRoomList();
    }



    public async Task ToggleRoomPrivate(string roomName, string userName)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (user == null || room == null || (room.OwnerUserId != user.Id && !user.IsAdmin))
        {
            await Clients.Caller.SendAsync("ReceiveSystemMessage", "방장만 공개/비공개를 변경할 수 있습니다.");
            return;
        }

        room.IsPrivate = !room.IsPrivate;
        await db.SaveChangesAsync();
        await Clients.Caller.SendAsync("ReceiveSystemMessage", room.IsPrivate ? "비공개 방으로 변경되었습니다." : "공개 방으로 변경되었습니다.");
        await BroadcastRoomList();
    }

    public async Task<string> ResetInviteCode(string roomName, string userName)
    {
        roomName = NormalizeRoom(roomName);
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        var room = await db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (user == null || room == null || (room.OwnerUserId != user.Id && !user.IsAdmin))
            return "";

        room.InviteCode = NewInviteCode();
        db.RoomInvites.Add(new RoomInvite
        {
            RoomId = room.Id,
            InviteCode = room.InviteCode,
            CreatedByUserName = userName
        });

        await db.SaveChangesAsync();
        await BroadcastRoomList();
        return room.InviteCode;
    }

    public async Task ReportMessage(int messageId, string reporterUserName, string reason)
    {
        reporterUserName = Normalize(reporterUserName);
        reason = Normalize(reason);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var msg = await db.ChatMessages.FirstOrDefaultAsync(x => x.Id == messageId);
        if (msg == null || msg.IsDeleted)
            return;

        var exists = await db.MessageReports.AnyAsync(x => x.MessageId == messageId && x.ReporterUserName == reporterUserName);
        if (exists)
        {
            await Clients.Caller.SendAsync("ReceiveSystemMessage", "이미 신고한 메시지입니다.");
            return;
        }

        db.MessageReports.Add(new MessageReport
        {
            MessageId = msg.Id,
            ReporterUserName = reporterUserName,
            TargetUserName = msg.UserName,
            RoomName = msg.RoomName,
            Reason = string.IsNullOrWhiteSpace(reason) ? "기타" : reason,
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync();
        await Clients.Caller.SendAsync("ReceiveSystemMessage", "신고가 접수되었습니다.");
    }

    public async Task BlockUser(string blockerUserName, string blockedUserName)
    {
        blockerUserName = Normalize(blockerUserName);
        blockedUserName = Normalize(blockedUserName);

        if (blockerUserName == blockedUserName)
            return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var exists = await db.UserBlocks.AnyAsync(x => x.BlockerUserName == blockerUserName && x.BlockedUserName == blockedUserName);
        if (!exists)
        {
            db.UserBlocks.Add(new UserBlock
            {
                BlockerUserName = blockerUserName,
                BlockedUserName = blockedUserName
            });
            await db.SaveChangesAsync();
        }

        await Clients.Caller.SendAsync("ReceiveSystemMessage", $"{blockedUserName}님을 차단했습니다.");
    }

    public async Task GetAdminDashboard(string userName)
    {
        userName = Normalize(userName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var admin = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == userName);
        if (admin?.IsAdmin != true)
        {
            await Clients.Caller.SendAsync("AdminDashboard", new AdminDashboardInfo());
            return;
        }

        var reports = await db.MessageReports
            .OrderByDescending(x => x.Id)
            .Take(50)
            .Select(x => new MessageReportInfo
            {
                ReportId = x.Id,
                MessageId = x.MessageId,
                ReporterUserName = x.ReporterUserName,
                TargetUserName = x.TargetUserName,
                RoomName = x.RoomName,
                Reason = x.Reason,
                IsResolved = x.IsResolved,
                CreatedAt = x.CreatedAt
            })
            .ToListAsync();

        var users = await db.UserAccounts
            .OrderBy(x => x.UserName)
            .Select(x => new UserAdminInfo
            {
                UserName = x.UserName,
                IsAdmin = x.IsAdmin,
                IsBlocked = x.IsBlocked,
                LastLoginAt = x.LastLoginAt
            })
            .ToListAsync();

        await Clients.Caller.SendAsync("AdminDashboard", new AdminDashboardInfo
        {
            UserCount = await db.UserAccounts.CountAsync(),
            RoomCount = await db.ChatRooms.CountAsync(),
            MessageCount = await db.ChatMessages.CountAsync(),
            ReportCount = await db.MessageReports.CountAsync(x => !x.IsResolved),
            Reports = reports,
            Users = users
        });
    }

    public async Task AdminSetUserBlocked(string adminName, string targetUserName, bool blocked)
    {
        adminName = Normalize(adminName);
        targetUserName = Normalize(targetUserName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var admin = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == adminName);
        var target = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == targetUserName);

        if (admin?.IsAdmin != true || target == null)
            return;

        target.IsBlocked = blocked;
        await db.SaveChangesAsync();

        if (blocked && UserConnections.TryGetValue(targetUserName, out var connectionId))
        {
            await Clients.Client(connectionId).SendAsync("LoggedOut");
            RemoveOnline(targetUserName);
        }

        await GetAdminDashboard(adminName);
    }

    public async Task AdminResolveReport(string adminName, int reportId)
    {
        adminName = Normalize(adminName);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var admin = await db.UserAccounts.FirstOrDefaultAsync(x => x.UserName == adminName);
        var report = await db.MessageReports.FirstOrDefaultAsync(x => x.Id == reportId);

        if (admin?.IsAdmin != true || report == null)
            return;

        report.IsResolved = true;
        await db.SaveChangesAsync();
        await GetAdminDashboard(adminName);
    }


    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (ConnectionUsers.TryGetValue(Context.ConnectionId, out var userName))
        {
            await LeaveRoomByUser(userName, true);
            RemoveOnline(userName);
        }

        await base.OnDisconnectedAsync(exception);
    }

    private async Task LeaveRoomByUser(string userName, bool sendSystemMessage)
    {
        userName = Normalize(userName);

        if (!UserRooms.TryGetValue(userName, out var roomName))
            return;

        if (UserConnections.TryGetValue(userName, out var connectionId))
        {
            await Groups.RemoveFromGroupAsync(connectionId, roomName);
        }

        UserRooms.Remove(userName);

        if (sendSystemMessage)
        {
            await Clients.Group(roomName).SendAsync("ReceiveSystemMessage", $"{userName}님이 퇴장했습니다.");
        }

        await BroadcastRoomUsers(roomName);
    }

    private async Task BroadcastRoomUsers(string roomName)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var activeUsers = UserRooms
            .Where(x => x.Value == roomName)
            .Select(x => x.Key)
            .Distinct()
            .ToList();

        var profiles = await db.UserAccounts
            .Where(x => activeUsers.Contains(x.UserName))
            .ToDictionaryAsync(x => x.UserName, x => x.ProfileImageUrl);

        var result = activeUsers.Select(name => new UserStatusInfo
        {
            UserName = name,
            Status = UserStatuses.TryGetValue(name, out var status) ? status : "offline",
            ProfileImageUrl = profiles.TryGetValue(name, out var url) ? url : null
        }).ToList();

        await Clients.Group(roomName).SendAsync("UpdateUserList", result);
    }

    private async Task BroadcastRoomList()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var rooms = await db.ChatRooms
            .OrderByDescending(x => x.LastMessageAt)
            .Select(x => new ChatRoomInfo
            {
                RoomName = x.RoomName,
                LastMessageAt = x.LastMessageAt,
                UnreadCount = 0
            })
            .ToListAsync();

        await Clients.All.SendAsync("UpdateRoomList", rooms);
    }

    private async Task BroadcastReadCounts(string roomName)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var messageIds = await db.ChatMessages
            .Where(x => x.RoomName == roomName)
            .Select(x => x.Id)
            .ToListAsync();

        var counts = await db.ChatMessageReads
            .Where(x => messageIds.Contains(x.MessageId))
            .GroupBy(x => x.MessageId)
            .ToDictionaryAsync(x => x.Key, x => x.Count());

        await Clients.Group(roomName).SendAsync("UpdateReadCounts", counts);
    }

    private void SetOnline(string userName)
    {
        ConnectionUsers[Context.ConnectionId] = userName;
        UserConnections[userName] = Context.ConnectionId;
        UserStatuses[userName] = "online";
    }

    private static void RemoveOnline(string userName)
    {
        var targetConnections = ConnectionUsers.Where(x => x.Value == userName).Select(x => x.Key).ToList();
        foreach (var connectionId in targetConnections)
            ConnectionUsers.Remove(connectionId);

        UserConnections.Remove(userName);
        UserStatuses[userName] = "offline";
    }

    private static bool ContainsBlockedWord(string value)
    {
        var words = new[] { "<script", "</script", "javascript:" };
        return words.Any(w => value.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static string NewInviteCode()
    {
        return Guid.NewGuid().ToString("N")[..10];
    }

    private static string Hash(string value)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes);
    }

    private static string Normalize(string value) => (value ?? "").Trim();

    private static string NormalizeRoom(string value) => (value ?? "").Trim();
}
