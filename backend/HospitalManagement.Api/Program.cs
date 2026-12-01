using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using HospitalManagement.Api.Health;
using HospitalManagement.Api.Middleware;
using HospitalManagement.Application;
using HospitalManagement.Application.Auth.Interfaces;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Infrastructure;
using HospitalManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();

builder.Host.UseSerilog();

// Add services to the container
builder.Services.Configure<RouteOptions>(options =>
{
    options.LowercaseUrls = true;
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
builder.Services.AddHttpContextAccessor();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHostedService<TokenCleanupHostedService>();

// Configure JWT Authentication
const string devJwtPlaceholder = "CareFlow_Super_Secret_JWT_Signing_Key_2026_Minimum_32_Bytes!";
var configuredJwtSecret = builder.Configuration["JwtSettings:Secret"];
if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(configuredJwtSecret) ||
     Encoding.UTF8.GetByteCount(configuredJwtSecret) < 32 ||
     string.Equals(configuredJwtSecret, devJwtPlaceholder, StringComparison.Ordinal)))
{
    throw new InvalidOperationException(
        "JwtSettings:Secret must be configured via environment variables or secure secrets storage with at least 32 bytes in non-development environments.");
}

var jwtSecret = string.IsNullOrWhiteSpace(configuredJwtSecret) ? devJwtPlaceholder : configuredJwtSecret;
var jwtIssuer = builder.Configuration["JwtSettings:Issuer"] ?? "CareFlowHMS";
var jwtAudience = builder.Configuration["JwtSettings:Audience"] ?? "CareFlowHMSClient";

var configuredCsrfSecret = builder.Configuration["CsrfSettings:Secret"];
if (!builder.Environment.IsDevelopment() &&
    !string.IsNullOrWhiteSpace(configuredCsrfSecret) &&
    Encoding.UTF8.GetByteCount(configuredCsrfSecret) < 32)
{
    throw new InvalidOperationException("CsrfSettings:Secret must be at least 32 bytes when configured.");
}

var configuredCorsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var allowedOrigins = configuredCorsOrigins
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Select(o => o.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (allowedOrigins.Length == 0 && builder.Environment.IsDevelopment())
{
    allowedOrigins = ["http://localhost:5173", "https://localhost:5173", "http://localhost:4200", "https://localhost:4200"];
}

builder.Services.Configure<CookieSettings>(options =>
{
    var section = builder.Configuration.GetSection(CookieSettings.SectionName);
    options.SameSite = section["SameSite"] ?? "Lax";
    options.RequireSecure = bool.TryParse(section["RequireSecure"], out var explicitSecure)
        ? explicitSecure
        : !builder.Environment.IsDevelopment();
});
builder.Services.Configure<CorsSettings>(options =>
{
    options.AllowedOrigins = allowedOrigins;
});

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            if (string.IsNullOrEmpty(context.Token) &&
                !context.Request.Headers.ContainsKey("Authorization") &&
                context.Request.Cookies.TryGetValue(AuthSecurityDefaults.AccessTokenCookie, out var cookieToken) &&
                !string.IsNullOrWhiteSpace(cookieToken))
            {
                context.Token = cookieToken;
            }

            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var revocationService = context.HttpContext.RequestServices.GetService<ITokenRevocationService>();
            var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
            if (revocationService is not null &&
                !string.IsNullOrWhiteSpace(jti) &&
                await revocationService.IsAccessTokenRevokedAsync(jti, context.HttpContext.RequestAborted))
            {
                context.Fail("Access token has been revoked.");
                return;
            }

            var sessionId = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sid)?.Value;
            if (revocationService is not null)
            {
                if (string.IsNullOrWhiteSpace(sessionId))
                {
                    context.Fail("Missing session identifier.");
                    return;
                }

                if (!await revocationService.IsSessionActiveAsync(sessionId, context.HttpContext.RequestAborted))
                {
                    context.Fail("Session has expired or been revoked.");
                    return;
                }
            }

            var userRepository = context.HttpContext.RequestServices.GetService<IUserRepository>();
            var userIdClaim = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (userRepository is not null && int.TryParse(userIdClaim, out var userId))
            {
                var user = await userRepository.GetByIdAsync(userId, context.HttpContext.RequestAborted);
                if (user is null || !user.IsActive)
                {
                    context.Fail("User account is inactive.");
                }
            }
        }
    };
});

// Configure Swagger / OpenAPI documentation
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CareFlow HMS Developer Portal",
        Version = "v1",
        Description = """
            ### 🏥 CareFlow Hospital Management System — Developer Portal
            **Production-grade REST API for Clinical Operations, Patient Records & Healthcare Workflows**

            `API Version: v1` &nbsp;|&nbsp; `OpenAPI: 3.0` &nbsp;|&nbsp; `Auth: JWT Bearer` &nbsp;|&nbsp; `Environment: Development / Local`

            ---

            ### 📋 Core HMS Modules & Capabilities

            | Module | Capabilities & Workflows | Canonical Endpoints |
            | :--- | :--- | :--- |
            | **🧑‍⚕️ Patients** | Patient Registration, Demographics, Blood Group, Medical Record Tracking | `/api/v1/patients` |
            | **📅 Appointments** | Scheduling, Availability Slots, Conflict Detection & Status Workflows | `/api/v1/appointments` |
            | **🩺 Doctors** | Clinical Profiles, Specialties, Weekly Availability & Schedule Exceptions | `/api/v1/doctors` |
            | **🏢 Departments** | Hospital Organizational Units, Specialty Allocation & Staff Directory | `/api/v1/doctors/departments` |
            | **🔐 Authentication** | JWT Bearer Tokens, Role Claims, Password Management & Profile Updates | `/api/v1/auth` |
            | **👥 Admin Users** | Direct Account Management, Role Elevation & Staff Status Activation | `/api/v1/admin/users` |
            | **📋 Staff Onboarding** | Self-Service Registration, Invitation Validation & Approvals | `/api/v1/staff-registration` |

            ---

            ### 🔐 Authentication & Security Guidance
            - **Quick Staff Login**: Click the green/blue **Authorize** button in the header navigation to authenticate with hospital credentials.
            - **Supported Roles**: `Admin`, `HospitalManager`, `Doctor`, `Nurse`, `Receptionist`, `Pharmacist`, `LabTechnician`, `Patient`.
            - **Session Isolation**: JWT tokens are retained strictly in client memory during the session and are cleared automatically upon logout or tab closure.
            """,
        Contact = new OpenApiContact
        {
            Name = "CareFlow Engineering Team",
            Email = "support@careflow.local"
        }
    });

    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT Bearer token"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// Add Clean Architecture layers
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(configuredJwtSecret))
{
    builder.Services.PostConfigure<JwtSettings>(options =>
    {
        if (string.IsNullOrWhiteSpace(options.Secret))
        {
            options.Secret = devJwtPlaceholder;
        }
    });
}

// Configure CORS for configured trusted Frontend origins
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.SetIsOriginAllowed(_ => false);
        }
    });
});

// Configure Rate Limiting for Auth, Admin, and General API Endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddFixedWindowLimiter("AuthPolicy", opt =>
    {
        opt.PermitLimit = 60;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });

    options.AddFixedWindowLimiter("ApiPolicy", opt =>
    {
        opt.PermitLimit = 120;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });
});

// Configure Observability Health Checks
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database_sqlserver");

var app = builder.Build();

// Trust TLS-terminating reverse proxy scheme/IP headers when deployed behind a proxy.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// Phase 9: Security, Observability & Tracing Middleware Pipeline
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<RequestPerformanceMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();

app.UseSerilogRequestLogging();

app.UseStaticFiles();

// Enable Swagger UI middleware
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "CareFlow HMS API v1");
    options.RoutePrefix = "swagger";
    options.DocumentTitle = "CareFlow HMS Developer Portal";

    options.InjectStylesheet("/swagger-ui/careflow.css");
    options.InjectStylesheet("/swagger-ui/custom-auth.css");
    options.InjectJavascript("/swagger-ui/custom-auth.js");

    options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.List);
    options.DefaultModelsExpandDepth(-1);
    options.DisplayRequestDuration();
    options.EnableFilter();
});

app.UseCors("AllowFrontend");
app.UseRateLimiter();

app.UseAuthentication();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseAuthorization();

var detailedHealthCheckOptions = new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var result = JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            totalDuration = $"{report.TotalDuration.TotalMilliseconds:F2}ms",
            entries = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
                duration = $"{e.Value.Duration.TotalMilliseconds:F2}ms",
                data = e.Value.Data
            })
        }, new JsonSerializerOptions { WriteIndented = true });

        await context.Response.WriteAsync(result);
    }
};

app.MapHealthChecks("/health", detailedHealthCheckOptions);
app.MapHealthChecks("/api/v1/health", detailedHealthCheckOptions);

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Name == "database_sqlserver"
});

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

// Ensure EF Core migrations & development-only seed data on startup
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var dbContext = services.GetRequiredService<HospitalDbContext>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher>();
        var logger = services.GetRequiredService<ILogger<Program>>();

        if (dbContext.Database.IsSqlServer() && await dbContext.Database.CanConnectAsync())
        {
            var connection = dbContext.Database.GetDbConnection();
            await connection.OpenAsync();
            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                    SELECT
                        CASE WHEN OBJECT_ID(N'[dbo].[Users]', N'U') IS NOT NULL THEN 1 ELSE 0 END,
                        CASE WHEN OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL THEN 1 ELSE 0 END
                    """;
                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var hasUsersTable = reader.GetInt32(0) == 1;
                    var hasMigrationHistory = reader.GetInt32(1) == 1;
                    if (hasUsersTable && !hasMigrationHistory)
                    {
                        await reader.CloseAsync();
                        if (!app.Environment.IsDevelopment())
                        {
                            throw new InvalidOperationException(
                                "Database has existing tables without __EFMigrationsHistory. Apply EF Core migrations manually before starting in non-development environments.");
                        }

                        // Transition legacy EnsureCreated() development LocalDB onto tracked EF Core migrations.
                        await dbContext.Database.EnsureDeletedAsync();
                    }
                }
            }
            finally
            {
                await connection.CloseAsync();
            }
        }

        await dbContext.Database.MigrateAsync();

        if (app.Environment.IsDevelopment())
        {
            await DbInitializer.SeedAsync(dbContext, passwordHasher, logger, isDevelopment: true);
        }
    }
    catch (Exception ex)
    {
        Log.Error(ex, "An error occurred while initializing the database.");
        if (!app.Environment.IsDevelopment())
        {
            throw;
        }
    }
}

app.Run();
