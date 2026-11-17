using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<SpotifyStation> SpotifyStations => Set<SpotifyStation>();
    public DbSet<PlayHistoryEntry> PlayHistory => Set<PlayHistoryEntry>();
    public DbSet<YouTubeStation> YouTubeStations => Set<YouTubeStation>();
    public DbSet<UserSecurity> UserSecurity => Set<UserSecurity>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.Property(u => u.Email).HasMaxLength(254).IsRequired();
            e.Property(u => u.DisplayName).HasMaxLength(40).IsRequired();
            e.Property(u => u.PasswordHash).IsRequired();
            // Regla de negocio: el correo debe ser único.
            e.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<Favorite>(e =>
        {
            e.ToTable("favorites");
            e.Property(f => f.StationId).HasMaxLength(64).IsRequired();
            e.Property(f => f.Name).HasMaxLength(200).IsRequired();
            e.Property(f => f.StreamUrl).HasMaxLength(1000).IsRequired();
            e.Property(f => f.FaviconUrl).HasMaxLength(1000);
            e.Property(f => f.Tags).HasMaxLength(500);
            e.Property(f => f.Country).HasMaxLength(100);

            // Un favorito pertenece a un usuario existente...
            e.HasOne(f => f.User)
             .WithMany(u => u.Favorites)
             .HasForeignKey(f => f.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            // ...y no puede duplicarse para ese usuario.
            e.HasIndex(f => new { f.UserId, f.StationId }).IsUnique();
        });

        modelBuilder.Entity<SpotifyStation>(e =>
        {
            e.ToTable("spotify_stations");
            e.Property(s => s.Kind).HasMaxLength(16).IsRequired();
            e.Property(s => s.SpotifyId).HasMaxLength(32).IsRequired();
            e.Property(s => s.Name).HasMaxLength(200).IsRequired();
            e.Property(s => s.ImageUrl).HasMaxLength(1000);

            e.HasOne(s => s.User)
             .WithMany(u => u.SpotifyStations)
             .HasForeignKey(s => s.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            // La misma playlist no se puede añadir dos veces al mismo usuario.
            e.HasIndex(s => new { s.UserId, s.Kind, s.SpotifyId }).IsUnique();
        });

        modelBuilder.Entity<PlayHistoryEntry>(e =>
        {
            e.ToTable("play_history");
            e.Property(h => h.Kind).HasMaxLength(16).IsRequired();
            e.Property(h => h.ItemId).HasMaxLength(80).IsRequired();
            e.Property(h => h.Name).HasMaxLength(200).IsRequired();
            e.Property(h => h.Subtitle).HasMaxLength(200);
            e.Property(h => h.ImageUrl).HasMaxLength(1000);
            e.Property(h => h.PlayUrl).HasMaxLength(1000).IsRequired();

            e.HasOne(h => h.User)
             .WithMany(u => u.History)
             .HasForeignKey(h => h.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            // Una fila por emisora y usuario; se consulta ordenando por última escucha.
            e.HasIndex(h => new { h.UserId, h.Kind, h.ItemId }).IsUnique();
            e.HasIndex(h => new { h.UserId, h.LastPlayedAt });
        });

        modelBuilder.Entity<YouTubeStation>(e =>
        {
            e.ToTable("youtube_stations");
            e.Property(s => s.Kind).HasMaxLength(16).IsRequired();
            e.Property(s => s.YouTubeId).HasMaxLength(64).IsRequired();
            e.Property(s => s.Name).HasMaxLength(200).IsRequired();
            e.Property(s => s.ImageUrl).HasMaxLength(1000);

            e.HasOne(s => s.User)
             .WithMany(u => u.YouTubeStations)
             .HasForeignKey(s => s.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(s => new { s.UserId, s.Kind, s.YouTubeId }).IsUnique();
        });

        modelBuilder.Entity<UserSecurity>(e =>
        {
            e.ToTable("user_security");
            e.HasKey(s => s.UserId);
            e.HasOne(s => s.User)
             .WithOne()
             .HasForeignKey<UserSecurity>(s => s.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SecurityEvent>(e =>
        {
            e.ToTable("security_events");
            e.Property(x => x.Type).HasMaxLength(32).IsRequired();
            e.Property(x => x.Device).HasMaxLength(120);
            e.Property(x => x.IpMasked).HasMaxLength(64);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
