using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HospitalManagement.Api.Middleware;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HospitalManagement.Tests;

public class CsrfProtectionMiddlewareTests
{
    private static readonly ICsrfTokenService CsrfService = new HmacCsrfTokenService(
        Options.Create(new JwtSettings { Secret = "CareFlow_Test_Secret_Key_2026_AtLeast_32_Bytes!!" }));

    private static CsrfProtectionMiddleware CreateMiddleware(string[]? allowedOrigins = null)
    {
        RequestDelegate next = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };

        return new CsrfProtectionMiddleware(
            next,
            NullLogger<CsrfProtectionMiddleware>.Instance,
            Options.Create(new CorsSettings
            {
                AllowedOrigins = allowedOrigins ?? ["http://localhost:5173"]
            }),
            CsrfService);
    }

    [Fact]
    public async Task InvokeAsync_RejectsUntrustedOriginOnUnsafeRequest()
    {
        var middleware = CreateMiddleware(["https://app.careflow.example"]);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("api.careflow.example");
        context.Request.Headers.Origin = "https://evil.attacker.example";

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_RejectsUnsignedInjectedCookieEvenWhenHeaderMatches()
    {
        var middleware = CreateMiddleware(["http://localhost:5173"]);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Put;
        context.Request.Path = "/api/v1/auth/profile";
        context.Request.Headers.Origin = "http://localhost:5173";
        context.Request.Headers.Cookie = "hms_access_token=jwt; XSRF-TOKEN=injected-forged-token";
        context.Request.Headers[AuthSecurityDefaults.XsrfHeader] = "injected-forged-token";

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_RejectsCookieAuthenticatedRequestMissingCsrfHeader()
    {
        var middleware = CreateMiddleware(["http://localhost:5173"]);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/patients";
        context.Request.Headers.Origin = "http://localhost:5173";
        context.Request.Headers.Cookie = "hms_access_token=jwt; XSRF-TOKEN=abc123";

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_RejectsSessionMismatchOrRevokedSessionToken()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var session1 = await revocationService.CreateSessionAsync(1, "hash1", DateTime.UtcNow.AddDays(1), cancellationToken: TestContext.Current.CancellationToken);
        var session2 = await revocationService.CreateSessionAsync(1, "hash2", DateTime.UtcNow.AddDays(1), cancellationToken: TestContext.Current.CancellationToken);
        var csrfForSession1 = CsrfService.GenerateSessionToken(session1);

        var services = new ServiceCollection()
            .AddSingleton<ITokenRevocationService>(revocationService)
            .BuildServiceProvider();

        var middleware = CreateMiddleware(["http://localhost:5173"]);

        // Authenticated under session2 presenting session1's CSRF token -> 403
        var mismatchCtx = new DefaultHttpContext { RequestServices = services };
        mismatchCtx.Request.Method = HttpMethods.Put;
        mismatchCtx.Request.Path = "/api/v1/auth/profile";
        mismatchCtx.Request.Headers.Origin = "http://localhost:5173";
        mismatchCtx.Request.Headers.Cookie = $"hms_access_token=jwt; XSRF-TOKEN={csrfForSession1}";
        mismatchCtx.Request.Headers[AuthSecurityDefaults.XsrfHeader] = csrfForSession1;
        mismatchCtx.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(JwtRegisteredClaimNames.Sid, session2)],
            "TestAuth"));

        await middleware.InvokeAsync(mismatchCtx);
        Assert.Equal(StatusCodes.Status403Forbidden, mismatchCtx.Response.StatusCode);

        // Revoked session -> 403 even on refresh
        await revocationService.RevokeSessionAsync(session1, TestContext.Current.CancellationToken);
        var revokedCtx = new DefaultHttpContext { RequestServices = services };
        revokedCtx.Request.Method = HttpMethods.Post;
        revokedCtx.Request.Path = "/api/v1/auth/refresh";
        revokedCtx.Request.Headers.Origin = "http://localhost:5173";
        revokedCtx.Request.Headers.Cookie = $"hms_refresh_token=rt1; XSRF-TOKEN={csrfForSession1}";
        revokedCtx.Request.Headers[AuthSecurityDefaults.XsrfHeader] = csrfForSession1;

        await middleware.InvokeAsync(revokedCtx);
        Assert.Equal(StatusCodes.Status403Forbidden, revokedCtx.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_AllowsMatchingOriginAndActiveSessionBoundCsrfToken()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var sessionId = await revocationService.CreateSessionAsync(1, "hash1", DateTime.UtcNow.AddDays(1), cancellationToken: TestContext.Current.CancellationToken);
        var csrfToken = CsrfService.GenerateSessionToken(sessionId);

        var services = new ServiceCollection()
            .AddSingleton<ITokenRevocationService>(revocationService)
            .BuildServiceProvider();

        var middleware = CreateMiddleware(["http://localhost:5173"]);
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Put;
        context.Request.Path = "/api/v1/auth/profile";
        context.Request.Headers.Origin = "http://localhost:5173";
        context.Request.Headers.Cookie = $"hms_access_token=jwt; XSRF-TOKEN={csrfToken}";
        context.Request.Headers[AuthSecurityDefaults.XsrfHeader] = csrfToken;
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(JwtRegisteredClaimNames.Sid, sessionId)],
            "TestAuth"));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_AllowsStatelessBearerRequestWithoutSessionCookies()
    {
        var middleware = CreateMiddleware(["http://localhost:5173"]);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/patients";
        context.Request.Headers.Authorization = "Bearer valid.jwt.token";

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_SupportsCsrfKeyRotationViaPreviousSecret()
    {
        var oldKeyService = new HmacCsrfTokenService(
            Options.Create(new JwtSettings { Secret = "Old_Rotation_Secret_Key_2026_AtLeast_32_Bytes!!" }));

        var rotatedKeyService = new HmacCsrfTokenService(
            Options.Create(new JwtSettings { Secret = "New_Rotation_Secret_Key_2026_AtLeast_32_Bytes!!" }),
            Options.Create(new CsrfSettings { PreviousSecret = "Old_Rotation_Secret_Key_2026_AtLeast_32_Bytes!!" }));

        var revocationService = new InMemoryTokenRevocationService();
        var sessionId = await revocationService.CreateSessionAsync(1, "hash1", DateTime.UtcNow.AddDays(1), cancellationToken: TestContext.Current.CancellationToken);
        var tokenFromOldKey = oldKeyService.GenerateSessionToken(sessionId);

        var services = new ServiceCollection()
            .AddSingleton<ITokenRevocationService>(revocationService)
            .BuildServiceProvider();

        var middleware = new CsrfProtectionMiddleware(
            ctx => { ctx.Response.StatusCode = StatusCodes.Status200OK; return Task.CompletedTask; },
            NullLogger<CsrfProtectionMiddleware>.Instance,
            Options.Create(new CorsSettings { AllowedOrigins = ["http://localhost:5173"] }),
            rotatedKeyService);

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Put;
        context.Request.Path = "/api/v1/auth/profile";
        context.Request.Headers.Origin = "http://localhost:5173";
        context.Request.Headers.Cookie = $"hms_access_token=jwt; XSRF-TOKEN={tokenFromOldKey}";
        context.Request.Headers[AuthSecurityDefaults.XsrfHeader] = tokenFromOldKey;
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sid, sessionId)], "TestAuth"));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_RejectsMissingCsrfCookie()
    {
        var middleware = CreateMiddleware(["http://localhost:5173"]);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Headers.Origin = "http://localhost:5173";
        context.Request.Headers[AuthSecurityDefaults.AuthModeHeader] = "cookie";
        context.Request.Headers[AuthSecurityDefaults.XsrfHeader] = CsrfService.GenerateAnonymousToken();

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }
}
