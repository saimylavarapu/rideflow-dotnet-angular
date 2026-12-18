using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using RideFlow.Api.Data;
using RideFlow.Api.Hubs;
using RideFlow.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSignalR();
builder.Services.AddHttpClient();

// Rate limiting (fixed-window per client IP; relaxed during automated Testing)
var isTesting = builder.Environment.IsEnvironment("Testing");
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        isTesting
            ? RateLimitPartition.GetNoLimiter("testing")
            : RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "local",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
});

// Swagger with JWT Bearer Authorize support
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "RideFlow Web API",
        Version = "v1",
        Description = "ASP.NET Core 8 Web API with EF Core SQLite Migrations, JWT 3-Role RBAC, Scoped SignalR, and OpenStreetMap/OSRM routing."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste your JWT token from POST /api/auth/login (without the 'Bearer ' prefix)."
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// EF Core SQLite database (swap UseSqlite -> UseSqlServer or UseNpgsql for SQL Server / PostgreSQL)
var connString = builder.Configuration.GetConnectionString("RideFlowDb") ?? "Data Source=Data/rideflow.db";
builder.Services.AddDbContext<RideFlowDbContext>(options => options.UseSqlite(connString));

// JWT Bearer Authentication (supports both HTTP headers and SignalR ?access_token= query string)
var jwtKey = JwtTokenService.ResolveSigningKey(builder.Configuration, builder.Environment);
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "RideFlow.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "RideFlow.Web";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1),
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/rides"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Application Services
builder.Services.AddSingleton<IRoutingService, RoutingService>();
builder.Services.AddScoped<IRideStoreService, EfRideStoreService>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<IRazorpayGatewayService, RazorpayGatewayService>();

// CORS for Angular dev server + SignalR WebSockets
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200", "http://127.0.0.1:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDev", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

var app = builder.Build();

// Run EF Core Migrations & optional demo data seeding
var seedDemo = builder.Configuration.GetValue("SeedDemoData", true);
await DbInitializer.InitializeAsync(app.Services, seedDemo);

// Standard HTTP security headers (X-Frame-Options enforced outside Development unless Security:AllowFraming=true)
var allowFraming = builder.Configuration.GetValue("Security:AllowFraming", app.Environment.IsDevelopment());
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    if (!allowFraming)
    {
        context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    }
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

var swaggerEnabled = app.Environment.IsDevelopment() || builder.Configuration.GetValue("Swagger:Enabled", false);
if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AngularDev");
app.UseRateLimiter();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new
{
    ok = true,
    service = "RideFlow.Api",
    database = "SQLite (EF Core 8 Migrations)",
    realtime = "Scoped SignalR (/hubs/rides)",
    auth = "JWT Bearer (Rider, Driver & Admin roles)",
    runtime = ".NET " + Environment.Version,
    timestamp = DateTimeOffset.UtcNow
}));

app.MapControllers();
app.MapHub<RideHub>("/hubs/rides");
app.MapFallbackToFile("index.html");

app.Run();

// Exposed for WebApplicationFactory<Program> in xUnit integration tests
public partial class Program { }
