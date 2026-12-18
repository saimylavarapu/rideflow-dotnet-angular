using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RideFlow.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialRideFlowSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverPayouts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    DriverUserId = table.Column<string>(type: "TEXT", nullable: false),
                    DriverName = table.Column<string>(type: "TEXT", nullable: false),
                    UpiId = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    SettledBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverPayouts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DriverProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Vehicle = table.Column<string>(type: "TEXT", nullable: false),
                    Plate = table.Column<string>(type: "TEXT", nullable: false),
                    UpiId = table.Column<string>(type: "TEXT", nullable: false),
                    Rating = table.Column<double>(type: "REAL", nullable: false),
                    Online = table.Column<bool>(type: "INTEGER", nullable: false),
                    AccountStatus = table.Column<string>(type: "TEXT", nullable: false),
                    EarningsToday = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    WalletBalance = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    TotalSettledPayouts = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    TripsToday = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    RideId = table.Column<string>(type: "TEXT", nullable: false),
                    RiderUserId = table.Column<string>(type: "TEXT", nullable: false),
                    RiderName = table.Column<string>(type: "TEXT", nullable: false),
                    DriverUserId = table.Column<string>(type: "TEXT", nullable: true),
                    DriverName = table.Column<string>(type: "TEXT", nullable: false),
                    RouteLabel = table.Column<string>(type: "TEXT", nullable: false),
                    PaymentMethod = table.Column<string>(type: "TEXT", nullable: false),
                    GatewayRef = table.Column<string>(type: "TEXT", nullable: false),
                    GrossAmount = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    CommissionPercent = table.Column<decimal>(type: "TEXT", precision: 5, scale: 2, nullable: false),
                    PlatformCommission = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    DriverShare = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    TipAmount = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    DriverWalletDelta = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CommissionPercent = table.Column<decimal>(type: "TEXT", precision: 5, scale: 2, nullable: false),
                    HelplinePhone = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    SupportEmail = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    EmergencyNumber = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    UpdatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Rides",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    RiderUserId = table.Column<string>(type: "TEXT", nullable: false),
                    DriverUserId = table.Column<string>(type: "TEXT", nullable: true),
                    Otp = table.Column<string>(type: "TEXT", nullable: false),
                    OtpAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    OtpExpiresAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    PickupId = table.Column<string>(type: "TEXT", nullable: false),
                    PickupName = table.Column<string>(type: "TEXT", nullable: false),
                    PickupLat = table.Column<double>(type: "REAL", nullable: true),
                    PickupLng = table.Column<double>(type: "REAL", nullable: true),
                    DropoffId = table.Column<string>(type: "TEXT", nullable: false),
                    DropoffName = table.Column<string>(type: "TEXT", nullable: false),
                    DropoffLat = table.Column<double>(type: "REAL", nullable: true),
                    DropoffLng = table.Column<double>(type: "REAL", nullable: true),
                    TierId = table.Column<string>(type: "TEXT", nullable: false),
                    TierName = table.Column<string>(type: "TEXT", nullable: false),
                    DistanceKm = table.Column<double>(type: "REAL", nullable: false),
                    DurationMin = table.Column<int>(type: "INTEGER", nullable: false),
                    RawFare = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Discount = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Fare = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Tip = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    PaymentMethod = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Rating = table.Column<int>(type: "INTEGER", nullable: true),
                    DriverName = table.Column<string>(type: "TEXT", nullable: false),
                    DriverRating = table.Column<double>(type: "REAL", nullable: false),
                    DriverVehicle = table.Column<string>(type: "TEXT", nullable: false),
                    DriverPlate = table.Column<string>(type: "TEXT", nullable: false),
                    DriverControlled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rides", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTickets",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    RiderUserId = table.Column<string>(type: "TEXT", nullable: false),
                    RiderName = table.Column<string>(type: "TEXT", nullable: false),
                    RiderEmail = table.Column<string>(type: "TEXT", nullable: false),
                    RideId = table.Column<string>(type: "TEXT", nullable: true),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    Priority = table.Column<string>(type: "TEXT", nullable: false),
                    Subject = table.Column<string>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    AdminNote = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTickets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    FullName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Email = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    PasswordHash = table.Column<string>(type: "TEXT", nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverPayouts_CreatedAt",
                table: "DriverPayouts",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_DriverProfiles_UserId",
                table: "DriverProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_CreatedAt",
                table: "PaymentTransactions",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_RideId",
                table: "PaymentTransactions",
                column: "RideId");

            migrationBuilder.CreateIndex(
                name: "IX_Rides_CreatedAt",
                table: "Rides",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_CreatedAt",
                table: "SupportTickets",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverPayouts");

            migrationBuilder.DropTable(
                name: "DriverProfiles");

            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "PlatformSettings");

            migrationBuilder.DropTable(
                name: "Rides");

            migrationBuilder.DropTable(
                name: "SupportTickets");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
