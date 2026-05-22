using Microsoft.EntityFrameworkCore;
using BlazorChatApp.Models;

namespace BlazorChatApp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<ChatMessage> ChatMessages { get; set; }

    public DbSet<ChatRoom> ChatRooms { get; set; }

    public DbSet<UserProfile> UserProfiles { get; set; }
}