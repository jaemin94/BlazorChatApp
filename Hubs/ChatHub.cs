using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using BlazorChatApp.Data;
using BlazorChatApp.Models;

namespace BlazorChatApp.Hubs;

public class ChatHub : Hub
{
    private readonly AppDbContext _db;

    private static readonly Dictionary<string, List<UserStatusInfo>> RoomUsers = new();
    private static readonly Dictionary<string, Dictionary<int, HashSet<string>>> ReadUsers = new();

    public ChatHub(AppDbContext db)
    {
        _db = db;
    }

    public async Task GetRoomList()
    {
        var rooms = await _db.ChatRooms
            .OrderByDescending(x => x.LastMessageAt)
            .Select(x => new ChatRoomInfo
            {
                RoomName = x.RoomName,
                LastMessageAt = x.LastMessageAt
            })
            .ToListAsync();

        await Clients.Caller.SendAsync("UpdateRoomList", rooms);
    }

    public async Task GetRoomUsers(string roomName)
    {
        if (RoomUsers.ContainsKey(roomName))
        {
            await Clients.Caller.SendAsync("UpdateUserList", RoomUsers[roomName]);
        }
        else
        {
            await Clients.Caller.SendAsync("UpdateUserList", new List<UserStatusInfo>());
        }
    }

    public async Task GetUserProfile(string userName)
    {
        var profile = await _db.UserProfiles
            .FirstOrDefaultAsync(x => x.UserName == userName);

        await Clients.Caller.SendAsync("ReceiveUserProfile", profile);
    }

    public async Task SaveUserProfile(string userName, string? profileImageUrl)
    {
        var profile = await _db.UserProfiles
            .FirstOrDefaultAsync(x => x.UserName == userName);

        if (profile == null)
        {
            profile = new UserProfile
            {
                UserName = userName,
                ProfileImageUrl = profileImageUrl,
                CreatedAt = DateTime.Now
            };

            _db.UserProfiles.Add(profile);
        }
        else
        {
            profile.ProfileImageUrl = profileImageUrl;
        }

        await _db.SaveChangesAsync();

        foreach (var room in RoomUsers)
        {
            var user = room.Value.FirstOrDefault(x => x.UserName == userName);

            if (user != null)
            {
                user.ProfileImageUrl = profileImageUrl;
                await Clients.Group(room.Key).SendAsync("UpdateUserList", room.Value);
            }
        }
    }

    public async Task JoinRoom(string roomName, string userName, string password)
    {
        roomName = roomName.Trim();
        userName = userName.Trim();
        password = password.Trim();

        if (string.IsNullOrWhiteSpace(roomName))
        {
            await Clients.Caller.SendAsync("JoinFailed", "방 이름을 입력하세요.");
            return;
        }

        if (string.IsNullOrWhiteSpace(userName))
        {
            await Clients.Caller.SendAsync("JoinFailed", "닉네임을 입력하세요.");
            return;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            await Clients.Caller.SendAsync("JoinFailed", "방 비밀번호를 입력하세요.");
            return;
        }

        var room = await _db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);

        if (room == null)
        {
            room = new ChatRoom
            {
                RoomName = roomName,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                CreatedAt = DateTime.Now,
                LastMessageAt = DateTime.Now
            };

            _db.ChatRooms.Add(room);
            await _db.SaveChangesAsync();
        }
        else
        {
            if (!BCrypt.Net.BCrypt.Verify(password, room.PasswordHash))
            {
                await Clients.Caller.SendAsync("JoinFailed", "방 비밀번호가 틀렸습니다.");
                return;
            }
        }

        if (!RoomUsers.ContainsKey(roomName))
            RoomUsers[roomName] = new List<UserStatusInfo>();

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(x => x.UserName == userName);

        var existingUser = RoomUsers[roomName].FirstOrDefault(x => x.UserName == userName);

        if (existingUser != null && existingUser.Status != "offline")
        {
            await Clients.Caller.SendAsync("JoinFailed", "이미 접속 중인 닉네임입니다.");
            return;
        }

        if (existingUser == null)
        {
            RoomUsers[roomName].Add(new UserStatusInfo
            {
                UserName = userName,
                Status = "online",
                ProfileImageUrl = profile?.ProfileImageUrl,
                LastActiveAt = DateTime.Now
            });
        }
        else
        {
            existingUser.Status = "online";
            existingUser.ProfileImageUrl = profile?.ProfileImageUrl;
            existingUser.LastActiveAt = DateTime.Now;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, roomName);

        var oldMessages = await _db.ChatMessages
            .Where(x => x.RoomName == roomName)
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadMessages", oldMessages);
        await Clients.Caller.SendAsync("JoinSuccess", roomName, userName);

        await Clients.Group(roomName).SendAsync("ReceiveSystemMessage", $"{userName}님이 입장했습니다.");
        await Clients.Group(roomName).SendAsync("UpdateUserList", RoomUsers[roomName]);

        await SendRoomListToAll();
        await SendReadCounts(roomName);
    }

    public async Task LoadMoreMessages(string roomName, int oldestMessageId)
    {
        var moreMessages = await _db.ChatMessages
            .Where(x => x.RoomName == roomName && x.Id < oldestMessageId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(30)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();

        await Clients.Caller.SendAsync("PrependMessages", moreMessages);
    }

    public async Task SearchMessages(string roomName, string keyword)
    {
        keyword = keyword.Trim();

        if (string.IsNullOrWhiteSpace(keyword))
        {
            await Clients.Caller.SendAsync("SearchResults", new List<ChatMessage>());
            return;
        }

        var results = await _db.ChatMessages
            .Where(x => x.RoomName == roomName)
            .Where(x => !x.IsDeleted)
            .Where(x => x.Message.Contains(keyword) ||
                        (x.FileName != null && x.FileName.Contains(keyword)))
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .ToListAsync();

        await Clients.Caller.SendAsync("SearchResults", results);
    }

    public async Task SendMessage(string roomName, string userName, string message, int? replyToMessageId)
    {
        SetUserStatus(roomName, userName, "online");

        var chat = new ChatMessage
        {
            RoomName = roomName,
            UserName = userName,
            Message = message,
            MessageType = "text",
            ReplyToMessageId = replyToMessageId,
            CreatedAt = DateTime.Now
        };

        _db.ChatMessages.Add(chat);

        var room = await _db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);
        if (room != null)
            room.LastMessageAt = DateTime.Now;

        await _db.SaveChangesAsync();

        MarkRead(roomName, chat.Id, userName);

        await Clients.Group(roomName).SendAsync("ReceiveMessage", chat);
        await Clients.Group(roomName).SendAsync("UpdateUserList", RoomUsers[roomName]);

        await SendReadCounts(roomName);
        await SendRoomListToAll();
    }

    public async Task SendFileMessage(
        string roomName,
        string userName,
        string fileName,
        string fileUrl,
        string messageType,
        int? replyToMessageId)
    {
        SetUserStatus(roomName, userName, "online");

        var chat = new ChatMessage
        {
            RoomName = roomName,
            UserName = userName,
            Message = fileName,
            FileName = fileName,
            FileUrl = fileUrl,
            MessageType = messageType,
            ReplyToMessageId = replyToMessageId,
            CreatedAt = DateTime.Now
        };

        _db.ChatMessages.Add(chat);

        var room = await _db.ChatRooms.FirstOrDefaultAsync(x => x.RoomName == roomName);
        if (room != null)
            room.LastMessageAt = DateTime.Now;

        await _db.SaveChangesAsync();

        MarkRead(roomName, chat.Id, userName);

        await Clients.Group(roomName).SendAsync("ReceiveMessage", chat);
        await SendReadCounts(roomName);
        await SendRoomListToAll();
    }

    public async Task EditMessage(int messageId, string roomName, string userName, string newMessage)
    {
        var chat = await _db.ChatMessages.FirstOrDefaultAsync(x => x.Id == messageId);

        if (chat == null || chat.UserName != userName || chat.IsDeleted)
            return;

        chat.Message = newMessage;
        chat.EditedAt = DateTime.Now;

        await _db.SaveChangesAsync();

        await Clients.Group(roomName).SendAsync("MessageEdited", chat.Id, chat.Message, chat.EditedAt);
    }

    public async Task DeleteMessage(int messageId, string roomName, string userName)
    {
        var chat = await _db.ChatMessages.FirstOrDefaultAsync(x => x.Id == messageId);

        if (chat == null || chat.UserName != userName)
            return;

        chat.IsDeleted = true;
        chat.Message = "삭제된 메시지입니다.";
        chat.FileUrl = null;
        chat.FileName = null;
        chat.MessageType = "text";

        await _db.SaveChangesAsync();

        await Clients.Group(roomName).SendAsync("MessageDeleted", chat.Id);
    }

    public async Task MarkRoomAsRead(string roomName, string userName)
    {
        var messageIds = await _db.ChatMessages
            .Where(x => x.RoomName == roomName)
            .Select(x => x.Id)
            .ToListAsync();

        foreach (var id in messageIds)
            MarkRead(roomName, id, userName);

        await SendReadCounts(roomName);
    }

    public async Task SetAway(string roomName, string userName)
    {
        SetUserStatus(roomName, userName, "away");

        if (RoomUsers.ContainsKey(roomName))
            await Clients.Group(roomName).SendAsync("UpdateUserList", RoomUsers[roomName]);
    }

    public async Task SetOnline(string roomName, string userName)
    {
        SetUserStatus(roomName, userName, "online");

        if (RoomUsers.ContainsKey(roomName))
            await Clients.Group(roomName).SendAsync("UpdateUserList", RoomUsers[roomName]);
    }

    public async Task LeaveRoom(string roomName, string userName)
    {
        SetUserStatus(roomName, userName, "offline");

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, roomName);

        await Clients.Group(roomName).SendAsync("ReceiveSystemMessage", $"{userName}님이 로그아웃했습니다.");

        if (RoomUsers.ContainsKey(roomName))
            await Clients.Group(roomName).SendAsync("UpdateUserList", RoomUsers[roomName]);
    }

    private void SetUserStatus(string roomName, string userName, string status)
    {
        if (!RoomUsers.ContainsKey(roomName))
            return;

        var user = RoomUsers[roomName].FirstOrDefault(x => x.UserName == userName);

        if (user == null)
            return;

        user.Status = status;
        user.LastActiveAt = DateTime.Now;
    }

    private void MarkRead(string roomName, int messageId, string userName)
    {
        if (!ReadUsers.ContainsKey(roomName))
            ReadUsers[roomName] = new Dictionary<int, HashSet<string>>();

        if (!ReadUsers[roomName].ContainsKey(messageId))
            ReadUsers[roomName][messageId] = new HashSet<string>();

        ReadUsers[roomName][messageId].Add(userName);
    }

    private async Task SendReadCounts(string roomName)
    {
        var counts = new Dictionary<int, int>();

        if (ReadUsers.ContainsKey(roomName))
        {
            counts = ReadUsers[roomName]
                .ToDictionary(x => x.Key, x => x.Value.Count);
        }

        await Clients.Group(roomName).SendAsync("UpdateReadCounts", counts);
    }

    private async Task SendRoomListToAll()
    {
        var rooms = await _db.ChatRooms
            .OrderByDescending(x => x.LastMessageAt)
            .Select(x => new ChatRoomInfo
            {
                RoomName = x.RoomName,
                LastMessageAt = x.LastMessageAt
            })
            .ToListAsync();

        await Clients.All.SendAsync("UpdateRoomList", rooms);
    }
}
