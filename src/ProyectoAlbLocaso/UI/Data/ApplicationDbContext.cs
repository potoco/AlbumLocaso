namespace FrontUI.Data;

using FrontUI.Models.Cloud;
using FrontUI.Models.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;


public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<CloudConnection> CloudConnections => Set<CloudConnection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CloudConnection>(entity =>
        {
            entity.ToTable("CloudConnections");

            entity.HasKey(x => x.Id);

            entity.HasOne<ApplicationUser>()
                .WithMany(x => x.CloudConnections)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);


            entity.Property(x => x.UserId)
                .HasMaxLength(450)
                .IsRequired();

            entity.Property(x => x.Provider)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(x => x.ProviderAccountId)
                .HasMaxLength(255);

            entity.Property(x => x.AccountEmail)
                .HasMaxLength(320);

            entity.Property(x => x.AccessToken)
                .HasColumnType("nvarchar(max)")
                .IsRequired();

            entity.Property(x => x.RefreshToken)
                .HasColumnType("nvarchar(max)");

            entity.Property(x => x.ExpiresAt)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .IsRequired();

            entity.HasIndex(x => new
            {
                x.UserId,
                x.Provider
            });
        });
    }
}