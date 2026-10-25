using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Favorite> Favorites => Set<Favorite>();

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
    }
}
