using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Rabbent.Api.Configuration;
using Rabbent.Api.Data;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Services;
using Rabbent.Api.Services.Storage;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var dataProtectionPath = Environment.GetEnvironmentVariable("RABBENT_DATA_PROTECTION_PATH");
if (!string.IsNullOrWhiteSpace(dataProtectionPath))
{
    Directory.CreateDirectory(dataProtectionPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));
}

builder.Services.AddControllersWithViews().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "RABBENT Fashion E-Commerce API",
        Version = "v1",
        Description = "Complete backend API for the RABBENT fashion e-commerce platform."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter the JWT token returned by the login endpoint."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string 'DefaultConnection' is not configured. " +
        "Set it using user-secrets or the environment variable ConnectionStrings__DefaultConnection.");
}

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "JWT key is not configured or is too short. Set Jwt:Key using user-secrets or the environment variable Jwt__Key " +
        "(at least 32 characters).");
}

var jwtIssuer = jwtSection["Issuer"] ?? "Rabbent.Api";
var jwtAudience = jwtSection["Audience"] ?? "Rabbent.Client";
var jwtExpiryMinutes = int.TryParse(jwtSection["ExpiryMinutes"], out var expiry) ? expiry : 60;
if (jwtExpiryMinutes is < 5 or > 1440)
{
    throw new InvalidOperationException("Jwt:ExpiryMinutes must be between 5 and 1440 minutes.");
}

builder.Services.Configure<JwtOptions>(options =>
{
    options.Key = jwtKey;
    options.Issuer = jwtIssuer;
    options.Audience = jwtAudience;
    options.ExpiryMinutes = jwtExpiryMinutes;
});

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            // A disabled, deleted or demoted account loses access at once instead of when its token expires.
            OnTokenValidated = async context =>
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var role = context.Principal?.FindFirstValue(ClaimTypes.Role);
                if (!int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                    || !await db.Users.AnyAsync(u => u.Id == userId && u.IsActive && u.Role == role))
                    context.Fail("The account is no longer active.");
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Sign-in is limited by address. When customers sign in through Rabbent.Web, every request arrives from that
    // server, which applies its own limit per customer, so raise RateLimits:Authentication there.
    AddPerMinuteLimit("Authentication", 10, context => context.Connection.RemoteIpAddress?.ToString());
    AddPerMinuteLimit("Uploads", 30, UserOrAddress);
    AddPerMinuteLimit("Orders", 30, UserOrAddress);
    AddPerMinuteLimit("Coupons", 20, UserOrAddress);
    AddPerMinuteLimit("Geocoding", 30, UserOrAddress);

    static string? UserOrAddress(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString();

    void AddPerMinuteLimit(string name, int defaultLimit, Func<HttpContext, string?> partition)
    {
        var limit = Math.Max(1, builder.Configuration.GetValue($"RateLimits:{name}", defaultLimit));
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(partition(context) ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }
});

builder.Services.Configure<WhatsAppOptions>(builder.Configuration.GetSection("WhatsApp"));
builder.Services.Configure<MapOptions>(builder.Configuration.GetSection("Map"));
builder.Services.AddFileStorage(builder.Configuration);
builder.Services.AddHttpClient<IGeocodingService, GeoapifyGeocodingService>(client => client.Timeout = TimeSpan.FromSeconds(6))
    .RemoveAllLoggers(); // The default request log would include the provider key.
builder.Services.AddScoped<IProductImageService, ProductImageService>();
builder.Services.AddScoped<IPasswordHasherService, PasswordHasherService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderFactory, OrderFactory>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IOrderService, OrderService>();

builder.Services.AddCors(options =>
{
    var allowedOrigins = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? [];

    options.AddPolicy("Frontend", policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            policy.SetIsOriginAllowed(_ => false);
            return;
        }

        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();
ReportConfiguration(app);

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ErrorHandlingMiddleware>();

if (app.Environment.IsProduction())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// The API description is a map for attackers, so production hides it unless it is switched on deliberately.
if (app.Configuration.GetValue("Swagger:Enabled", !app.Environment.IsProduction()))
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "RABBENT API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "RABBENT API";
    });
}

app.UseRouting();
app.UseCors("Frontend");
app.UseStaticFiles();

app.UseAuthentication();
app.UseRateLimiter(); // After authentication, because most limits count per signed-in user.
app.UseAuthorization();

app.MapControllers();

await DatabaseStartup.PrepareAsync(app.Services, app.Configuration, app.Environment, app.Logger);

app.Run();

// Says in the log which optional features are off and why, without printing any secret.
static void ReportConfiguration(WebApplication app)
{
    var whatsApp = app.Configuration["WhatsApp:SupportNumber"];
    if (WhatsAppNumber.Normalize(whatsApp) is null)
        app.Logger.LogWarning("WhatsApp support is hidden: WhatsApp:SupportNumber is {State}.",
            string.IsNullOrWhiteSpace(whatsApp) ? "not set" : "not a valid international number");

    var map = app.Configuration.GetSection("Map").Get<MapOptions>() ?? new MapOptions();
    if (!map.TilesConfigured) app.Logger.LogWarning("The delivery map is off: set Map:TileUrl and Map:TileApiKey. Checkout uses the manual address form.");
    if (!map.GeocodingConfigured) app.Logger.LogWarning("Map address lookup is off: Map:GeocodingApiKey is not set.");
    if (app.Environment.IsProduction() && map.UsesPublicOpenStreetMap)
        throw new InvalidOperationException("Map settings point to the public openstreetmap.org servers, which are not a production service. Use a map provider account.");

    if (app.Environment.IsProduction() && (app.Configuration["Storage:Provider"] ?? StorageOptions.Local).Equals(StorageOptions.Local, StringComparison.OrdinalIgnoreCase))
        app.Logger.LogWarning("Uploads are stored on this server's disk. Make sure Storage:LocalPath is persistent and backed up, or use Storage:Provider=AzureBlob.");
}

