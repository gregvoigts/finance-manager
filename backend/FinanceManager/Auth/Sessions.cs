using System.Security.Claims;
using FinanceManager.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Auth;

public static class Sessions
{
    private const string StampClaim = "stamp";

    /// <summary>Requires a session for every endpoint that does not call <c>AllowAnonymous</c>.</summary>
    public static void AddSessions(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName("FinanceManager").PersistKeysToDbContext<AppDbContext>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            // The frontend shows the login page itself, so the API answers with a status instead of a redirect.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnValidatePrincipal = RejectEndedSessionAsync;
        });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<LoginThrottle>();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    /// <summary>The id of the logged-in user. Endpoints get the principal as a <c>ClaimsPrincipal</c> parameter.</summary>
    public static int GetId(this ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static Task StartSessionAsync(this HttpContext context, User user)
    {
        var identity = new ClaimsIdentity(
            [
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.Name),
                new(StampClaim, user.SessionStamp.ToString()),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return context.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    }

    private static async Task RejectEndedSessionAsync(CookieValidatePrincipalContext context)
    {
        int userId = context.Principal!.GetId();
        var stamp = Guid.Parse(context.Principal!.FindFirstValue(StampClaim)!);
        AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await db.Users.AnyAsync(user => user.Id == userId && user.SessionStamp == stamp, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
        }
    }
}
