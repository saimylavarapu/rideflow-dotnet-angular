using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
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

// Swagger with JWT Bearer Authorize support
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "RideFlow Web API",
        Version = "v1",
        Description = "ASP.NET Core 8 Web API with EF Core SQLite, JWT Role Auth, and SignalR powering the RideFlow Angular app."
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

// EF Core SQLite database
var connString = builder.Configuration.GetConnectionString("RideFlowDb") ?? "Data Source=Data/rideflow.db";
builder.Services.AddDbContext<RideFlowDbContext>(options => options.UseSqlite(connString));

// JWT Bearer Authentication (supports both HTTP headers and SignalR ?access_token= query string)
var jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key missing.");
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

// CORS for Angular dev server + SignalR WebSockets
builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDev", policy =>
        policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

var app = builder.Build();

// Initialize SQLite database and seed demo Rider/Driver accounts
await DbInitializer.InitializeAsync(app.Services);

app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("AngularDev");

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new
{
    ok = true,
    service = "RideFlow.Api",
    database = "SQLite (EF Core 8)",
    realtime = "SignalR (/hubs/rides)",
    auth = "JWT Bearer (Rider & Driver roles)",
    runtime = ".NET " + Environment.Version,
    timestamp = DateTimeOffset.UtcNow
}));

app.MapControllers();
app.MapHub<RideHub>("/hubs/rides");
app.MapFallbackToFile("index.html");

app.Run();
