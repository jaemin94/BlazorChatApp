using BlazorChatApp.Models;
using Microsoft.EntityFrameworkCore;

namespace BlazorChatApp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<ChatRoom> ChatRooms => Set<ChatRoom>();
    public DbSet<ChatRoomMember> ChatRoomMembers => Set<ChatRoomMember>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatMessageRead> ChatMessageReads => Set<ChatMessageRead>();
    public DbSet<MessageReport> MessageReports => Set<MessageReport>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<RoomInvite> RoomInvites => Set<RoomInvite>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<UserAccount>().HasIndex(x => x.UserName).IsUnique();
        modelBuilder.Entity<ChatRoom>().HasIndex(x => x.RoomName).IsUnique();
        modelBuilder.Entity<ChatRoom>().HasIndex(x => x.InviteCode).IsUnique();
        modelBuilder.Entity<ChatRoomMember>().HasIndex(x => new { x.RoomId, x.UserId }).IsUnique();
        modelBuilder.Entity<ChatMessageRead>().HasIndex(x => new { x.MessageId, x.UserName }).IsUnique();
        modelBuilder.Entity<UserBlock>().HasIndex(x => new { x.BlockerUserName, x.BlockedUserName }).IsUnique();
        modelBuilder.Entity<RoomInvite>().HasIndex(x => x.InviteCode).IsUnique();
    }
}
