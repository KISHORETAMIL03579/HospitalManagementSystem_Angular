using HospitalManagement.Application.Appointments.Interfaces;
using HospitalManagement.Application.Auth.Interfaces;
using HospitalManagement.Application.Common.Audit;
using HospitalManagement.Application.Common.Email;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Application.Doctors.Interfaces;
using HospitalManagement.Application.Patients.Interfaces;
using HospitalManagement.Infrastructure.Persistence;
using HospitalManagement.Infrastructure.Repositories;
using HospitalManagement.Infrastructure.Security;
using HospitalManagement.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        DatabaseProviderSelection database)
    {
        services.Configure<JwtSettings>(options =>
        {
            var section = configuration.GetSection(JwtSettings.SectionName);
            if (section.Exists())
            {
                options.Secret = section["Secret"] ?? options.Secret;
                options.Issuer = section["Issuer"] ?? options.Issuer;
                options.Audience = section["Audience"] ?? options.Audience;
                if (int.TryParse(section["ExpiryMinutes"], out var expiryMinutes) && expiryMinutes > 0)
                {
                    options.ExpiryMinutes = expiryMinutes;
                }
                if (int.TryParse(section["RefreshTokenExpiryDays"], out var refreshDays) && refreshDays > 0)
                {
                    options.RefreshTokenExpiryDays = refreshDays;
                }
                if (int.TryParse(section["AbsoluteSessionExpiryDays"], out var absoluteDays) && absoluteDays > 0)
                {
                    options.AbsoluteSessionExpiryDays = absoluteDays;
                }
            }
        });

        services.Configure<CsrfSettings>(options =>
        {
            var section = configuration.GetSection(CsrfSettings.SectionName);
            if (section.Exists())
            {
                options.Secret = section["Secret"] ?? options.Secret;
                options.PreviousSecret = section["PreviousSecret"];
            }
        });

        services.AddDbContext<HospitalDbContext>(options =>
        {
            if (database.Provider == DatabaseProviderKind.PostgreSql)
            {
                options.UseNpgsql(
                    database.ConnectionString,
                    npgsql => npgsql.MigrationsAssembly("HospitalManagement.PostgreSqlMigrations"));
            }
            else
            {
                options.UseSqlServer(
                    database.ConnectionString,
                    sqlServer => sqlServer.MigrationsAssembly("HospitalManagement.Infrastructure"));
            }
        });

        services.Configure<SmtpSettings>(options =>
        {
            var section = configuration.GetSection("SmtpSettings");
            if (section.Exists())
            {
                options.Server = section["Server"] ?? options.Server;
                if (int.TryParse(section["Port"], out var port)) options.Port = port;
                options.SenderName = section["SenderName"] ?? options.SenderName;
                options.SenderEmail = section["SenderEmail"] ?? options.SenderEmail;
                options.Username = section["Username"] ?? options.Username;
                options.Password = section["Password"] ?? options.Password;
                if (bool.TryParse(section["EnableSsl"], out var ssl)) options.EnableSsl = ssl;
                if (bool.TryParse(section["EnableRealDelivery"], out var realDelivery)) options.EnableRealDelivery = realDelivery;
                options.FrontendBaseUrl = section["FrontendBaseUrl"] ?? options.FrontendBaseUrl;
                options.SupportEmail = section["SupportEmail"] ?? options.SupportEmail;
                options.SupportUrl = section["SupportUrl"] ?? options.SupportUrl;
            }
        });

        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IDoctorRepository, DoctorRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<ICsrfTokenService, HmacCsrfTokenService>();
        services.AddScoped<ITokenRevocationService, SqlTokenRevocationService>();
        services.AddSingleton<IEmailTemplateService, EmailTemplateService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditService, AuditService>();

        return services;
    }
}
