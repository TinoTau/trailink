using Microsoft.EntityFrameworkCore;
using Trailink.Api.Models;

namespace Trailink.Api.Data;

public class TrailinkDbContext(DbContextOptions<TrailinkDbContext> options) : DbContext(options)
{
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<DriverNote> DriverNotes => Set<DriverNote>();
    public DbSet<DispatcherNote> DispatcherNotes => Set<DispatcherNote>();
    public DbSet<CompanyNote> CompanyNotes => Set<CompanyNote>();
    public DbSet<OrderNote> OrderNotes => Set<OrderNote>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderClaim> OrderClaims => Set<OrderClaim>();
    public DbSet<ItineraryDay> ItineraryDays => Set<ItineraryDay>();
    public DbSet<OrderActivity> OrderActivities => Set<OrderActivity>();
    public DbSet<OrderFile> OrderFiles => Set<OrderFile>();
    public DbSet<OrderRouteRecognition> OrderRouteRecognitions => Set<OrderRouteRecognition>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<User> Users => Set<User>();
    public DbSet<CompanyMember> CompanyMembers => Set<CompanyMember>();
    public DbSet<DispatcherApplication> DispatcherApplications => Set<DispatcherApplication>();
    public DbSet<DriverApplication> DriverApplications => Set<DriverApplication>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehiclePhoto> VehiclePhotos => Set<VehiclePhoto>();
    public DbSet<DriverLicensePhoto> DriverLicensePhotos => Set<DriverLicensePhoto>();
    public DbSet<Destination> Destinations => Set<Destination>();
    public DbSet<LibraryActivity> LibraryActivities => Set<LibraryActivity>();
    public DbSet<LibraryActivityDestination> LibraryActivityDestinations => Set<LibraryActivityDestination>();
    public DbSet<LibraryActivityPhoto> LibraryActivityPhotos => Set<LibraryActivityPhoto>();
    public DbSet<LibraryActivityRating> LibraryActivityRatings => Set<LibraryActivityRating>();
    public DbSet<UserActivityOrder> UserActivityOrders => Set<UserActivityOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Driver>(entity =>
        {
            entity.ToTable("drivers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(50);
        });

        modelBuilder.Entity<DriverNote>(entity =>
        {
            entity.ToTable("driver_notes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.DriverId).HasColumnName("driver_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Notes).HasColumnName("notes").IsRequired();
            entity.Property(x => x.Hidden).HasColumnName("hidden").HasDefaultValue(false);
            entity.HasIndex(x => new { x.DriverId, x.UserId }).IsUnique();

            entity.HasOne(x => x.Driver)
                .WithMany(x => x.ViewerNotes)
                .HasForeignKey(x => x.DriverId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.User)
                .WithMany(x => x.DriverNotes)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Company>(entity =>
        {
            entity.ToTable("companies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Contact).HasColumnName("contact").HasMaxLength(200);
            entity.Property(x => x.QrPath).HasColumnName("qr_path").HasMaxLength(500);
            entity.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<CompanyMember>(entity =>
        {
            entity.ToTable("company_members");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
            entity.HasIndex(x => new { x.UserId, x.CompanyId }).IsUnique();

            entity.HasOne(x => x.User)
                .WithMany(x => x.Memberships)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Company)
                .WithMany(x => x.Members)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Username).HasColumnName("username").HasMaxLength(50).IsRequired();
            entity.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Contact).HasColumnName("contact").HasMaxLength(200);
            entity.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.DriverId).HasColumnName("driver_id");
            entity.Property(x => x.AvatarPath).HasColumnName("avatar_path").HasMaxLength(500);
            entity.Property(x => x.AssignedColor).HasColumnName("assigned_color").HasMaxLength(7);
            entity.HasIndex(x => x.Username).IsUnique();

            entity.HasOne(x => x.Company)
                .WithMany(x => x.Users)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.Driver)
                .WithMany()
                .HasForeignKey(x => x.DriverId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DispatcherApplication>(entity =>
        {
            entity.ToTable("dispatcher_applications");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.UserId, x.CompanyId }).IsUnique();

            entity.HasOne(x => x.User)
                .WithMany(x => x.Applications)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Company)
                .WithMany(x => x.Applications)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DriverApplication>(entity =>
        {
            entity.ToTable("driver_applications");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.DispatcherUserId).HasColumnName("dispatcher_user_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.ApprovedAt).HasColumnName("approved_at");
            entity.HasIndex(x => new { x.UserId, x.DispatcherUserId }).IsUnique();

            entity.HasOne(x => x.User)
                .WithMany(x => x.DriverApplications)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Dispatcher)
                .WithMany(x => x.IncomingDriverApplications)
                .HasForeignKey(x => x.DispatcherUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderNo).HasColumnName("order_no").HasMaxLength(40).IsRequired();
            entity.Property(x => x.PlatformOrderNo).HasColumnName("platform_order_no").HasMaxLength(100);
            entity.Property(x => x.StartDate).HasColumnName("start_date");
            entity.Property(x => x.GuestCount).HasColumnName("guest_count");
            entity.Property(x => x.VehicleType).HasColumnName("vehicle_type").HasMaxLength(OrderIslands.VehicleTypeMaxLength);
            entity.Property(x => x.Island).HasColumnName("island").HasMaxLength(10);
            entity.Property(x => x.DriverNotes).HasColumnName("driver_notes");
            entity.Property(x => x.SharedNotes).HasColumnName("shared_notes");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(x => x.AssignedDispatcherUserId).HasColumnName("assigned_dispatcher_user_id");
            entity.Property(x => x.ShareLevel).HasColumnName("share_level").HasDefaultValue(OrderShareLevels.Own);
            entity.HasIndex(x => x.OrderNo).IsUnique();

            entity.HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.CreatedBy)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.AssignedDispatcher)
                .WithMany()
                .HasForeignKey(x => x.AssignedDispatcherUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DispatcherNote>(entity =>
        {
            entity.ToTable("dispatcher_notes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.DispatcherUserId).HasColumnName("dispatcher_user_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Notes).HasColumnName("notes").IsRequired();
            entity.Property(x => x.Hidden).HasColumnName("hidden").HasDefaultValue(false);
            entity.HasIndex(x => new { x.DispatcherUserId, x.UserId }).IsUnique();

            entity.HasOne(x => x.Dispatcher)
                .WithMany(x => x.IncomingDispatcherNotes)
                .HasForeignKey(x => x.DispatcherUserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.User)
                .WithMany(x => x.WrittenDispatcherNotes)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompanyNote>(entity =>
        {
            entity.ToTable("company_notes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(20).IsRequired();
            entity.HasIndex(x => new { x.CompanyId, x.UserId }).IsUnique();

            entity.HasOne(x => x.Company)
                .WithMany(x => x.Notes)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.User)
                .WithMany(x => x.CompanyNotes)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderNote>(entity =>
        {
            entity.ToTable("order_notes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Notes).HasColumnName("notes").IsRequired();
            entity.HasIndex(x => new { x.OrderId, x.UserId }).IsUnique();

            entity.HasOne(x => x.Order)
                .WithMany(x => x.ViewerNotes)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.User)
                .WithMany(x => x.OrderNotes)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ItineraryDay>(entity =>
        {
            entity.ToTable("itinerary_days");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.ServiceDate).HasColumnName("service_date");
            entity.Property(x => x.Description).HasColumnName("description");
            entity.Property(x => x.EndLocation).HasColumnName("end_location").HasMaxLength(200);
            entity.Property(x => x.DriverId).HasColumnName("driver_id");
            entity.Property(x => x.AssignedByUserId).HasColumnName("assigned_by_user_id");
            entity.Property(x => x.VehicleId).HasColumnName("vehicle_id");
            entity.HasIndex(x => new { x.OrderId, x.ServiceDate }).IsUnique();

            entity.HasOne(x => x.Order)
                .WithMany(x => x.Days)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Driver)
                .WithMany(x => x.ItineraryDays)
                .HasForeignKey(x => x.DriverId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.AssignedBy)
                .WithMany()
                .HasForeignKey(x => x.AssignedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.Vehicle)
                .WithMany(x => x.ItineraryDays)
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.ToTable("vehicles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OwnerUserId).HasColumnName("owner_user_id");
            entity.Property(x => x.Plate).HasColumnName("plate").HasMaxLength(20).IsRequired();
            entity.Property(x => x.SharedNotes).HasColumnName("shared_notes");
            entity.Property(x => x.Info).HasColumnName("info");
            entity.Property(x => x.Available).HasColumnName("available");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.OwnerUserId, x.Plate }).IsUnique();

            entity.HasOne(x => x.Owner)
                .WithMany()
                .HasForeignKey(x => x.OwnerUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<VehiclePhoto>(entity =>
        {
            entity.ToTable("vehicle_photos");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.VehicleId).HasColumnName("vehicle_id");
            entity.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(x => x.FilePath).HasColumnName("file_path").IsRequired();
            entity.Property(x => x.SortOrder).HasColumnName("sort_order");

            entity.HasOne(x => x.Vehicle)
                .WithMany(x => x.Photos)
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DriverLicensePhoto>(entity =>
        {
            entity.ToTable("driver_license_photos");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(x => x.FilePath).HasColumnName("file_path").IsRequired();
            entity.Property(x => x.Side).HasColumnName("side");
            entity.HasIndex(x => new { x.UserId, x.Side }).IsUnique();

            entity.HasOne(x => x.User)
                .WithMany(x => x.LicensePhotos)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderActivity>(entity =>
        {
            entity.ToTable("order_activities");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ItineraryDayId).HasColumnName("itinerary_day_id");
            entity.Property(x => x.Content).HasColumnName("content").IsRequired();
            entity.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(200);
            entity.Property(x => x.BookingTime).HasColumnName("booking_time").HasColumnType("timestamp without time zone");
            entity.Property(x => x.CheckinTime).HasColumnName("checkin_time").HasColumnType("timestamp without time zone");
            entity.Property(x => x.TicketPath).HasColumnName("ticket_path");
            entity.Property(x => x.SortOrder).HasColumnName("sort_order");
            entity.Property(x => x.LibraryActivityId).HasColumnName("library_activity_id");

            entity.HasOne(x => x.ItineraryDay)
                .WithMany(x => x.Activities)
                .HasForeignKey(x => x.ItineraryDayId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.LibraryActivity)
                .WithMany()
                .HasForeignKey(x => x.LibraryActivityId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrderFile>(entity =>
        {
            entity.ToTable("order_files");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(x => x.FilePath).HasColumnName("file_path").IsRequired();

            entity.HasOne(x => x.Order)
                .WithMany(x => x.Files)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderRouteRecognition>(entity =>
        {
            entity.ToTable("order_routes");
            entity.HasKey(x => x.OrderId);
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.SourceHash).HasColumnName("source_hash").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Result).HasColumnName("result").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.Model).HasColumnName("model").HasMaxLength(60).IsRequired();
            entity.Property(x => x.InputTokens).HasColumnName("input_tokens");
            entity.Property(x => x.OutputTokens).HasColumnName("output_tokens");
            entity.Property(x => x.RecognizedAt).HasColumnName("recognized_at");
            entity.Property(x => x.RecognizedByUserId).HasColumnName("recognized_by_user_id");

            entity.HasOne(x => x.Order)
                .WithOne()
                .HasForeignKey<OrderRouteRecognition>(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        ConfigureActivityLibrary(modelBuilder);

        modelBuilder.Entity<OrderClaim>(entity =>
        {
            entity.ToTable("order_claims");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.DriverId).HasColumnName("driver_id");
            entity.Property(x => x.ShareLevel).HasColumnName("share_level");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.OrderId, x.UserId }).IsUnique();
            entity.HasIndex(x => x.DriverId);
            entity.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureActivityLibrary(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Destination>(entity =>
        {
            entity.ToTable("destinations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.NameZh).HasColumnName("name_zh").HasMaxLength(60);
            entity.Property(x => x.NameEn).HasColumnName("name_en").HasMaxLength(100);
            entity.Property(x => x.Mark).HasColumnName("mark").HasMaxLength(4);
            entity.Property(x => x.Latitude).HasColumnName("latitude").HasPrecision(8, 5);
            entity.Property(x => x.Longitude).HasColumnName("longitude").HasPrecision(8, 5);
            entity.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => x.Mark).IsUnique();
            entity.HasData(Services.Weather.Places.All.Select(place => new Destination
            {
                Id = place.Id,
                NameZh = place.Name,
                NameEn = place.NameEn,
                Mark = place.Mark,
                CreatedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)
            }));
        });

        modelBuilder.Entity<LibraryActivity>(entity =>
        {
            entity.ToTable("library_activities");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.NameZh).HasColumnName("name_zh").HasMaxLength(100);
            entity.Property(x => x.NameEn).HasColumnName("name_en").HasMaxLength(150);
            entity.Property(x => x.SharedNotes).HasColumnName("shared_notes");
            entity.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<LibraryActivityDestination>(entity =>
        {
            entity.ToTable("library_activity_destinations");
            entity.HasKey(x => new { x.ActivityId, x.DestinationId });
            entity.Property(x => x.ActivityId).HasColumnName("activity_id");
            entity.Property(x => x.DestinationId).HasColumnName("destination_id");
            entity.HasIndex(x => x.DestinationId);

            entity.HasOne(x => x.Activity)
                .WithMany(x => x.Destinations)
                .HasForeignKey(x => x.ActivityId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Destination)
                .WithMany(x => x.Activities)
                .HasForeignKey(x => x.DestinationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LibraryActivityPhoto>(entity =>
        {
            entity.ToTable("library_activity_photos");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ActivityId).HasColumnName("activity_id");
            entity.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(x => x.FilePath).HasColumnName("file_path").IsRequired();
            entity.Property(x => x.SortOrder).HasColumnName("sort_order");

            entity.HasOne(x => x.Activity)
                .WithMany(x => x.Photos)
                .HasForeignKey(x => x.ActivityId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LibraryActivityRating>(entity =>
        {
            entity.ToTable("library_activity_ratings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ActivityId).HasColumnName("activity_id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Score).HasColumnName("score");
            entity.Property(x => x.Comment).HasColumnName("comment");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.ActivityId, x.UserId }).IsUnique();
            entity.ToTable(table => table.HasCheckConstraint("ck_library_activity_ratings_score", "score BETWEEN 1 AND 5"));

            entity.HasOne(x => x.Activity)
                .WithMany(x => x.Ratings)
                .HasForeignKey(x => x.ActivityId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserActivityOrder>(entity =>
        {
            entity.ToTable("user_activity_orders");
            entity.HasKey(x => new { x.UserId, x.DestinationId, x.ActivityId });
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.DestinationId).HasColumnName("destination_id");
            entity.Property(x => x.ActivityId).HasColumnName("activity_id");
            entity.Property(x => x.Position).HasColumnName("position");

            entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Destination>().WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<LibraryActivity>().WithMany().HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
