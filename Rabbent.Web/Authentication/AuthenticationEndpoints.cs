using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.RateLimiting;
using Rabbent.UI.Authentication;
using Rabbent.UI.Models;
using Rabbent.UI.Services;

namespace Rabbent.Web.Authentication;

public static class AuthenticationEndpoints
{
    private const string AdminRole = "Admin";

    public static IEndpointRouteBuilder MapAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth");

        group.MapPost("/login", LoginAsync).RequireRateLimiting("WebAuthentication");
        group.MapPost("/register", RegisterAsync).RequireRateLimiting("WebAuthentication");
        group.MapPost("/logout", LogoutAsync);

        return endpoints;
    }

    private static async Task<IResult> LoginAsync(
        HttpContext context,
        IAuthenticationService authentication,
        IAntiforgery antiforgery,
        ILoggerFactory loggerFactory)
    {
        var form = await ReadFormAsync(context, antiforgery, loggerFactory);
        if (form is null)
        {
            return Results.Redirect(BuildLoginUrl("Your sign-in form expired. Please try again."));
        }

        var email = form["email"].ToString().Trim();
        var password = form["password"].ToString();
        var returnUrl = NormalizeReturnUrl(form["returnUrl"].ToString());

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return Results.Redirect(BuildLoginUrl("Enter your email address and password.", email, returnUrl));
        }

        try
        {
            var session = await authentication.LoginAsync(
                new LoginRequest { Email = email, Password = password },
                context.RequestAborted);

            var destination = returnUrl
                ?? (string.Equals(session.User.Role, AdminRole, StringComparison.OrdinalIgnoreCase)
                    ? "/admin"
                    : "/account");

            return Results.Redirect(destination);
        }
        catch (ApiException exception)
        {
            return Results.Redirect(BuildLoginUrl(exception.Message, email, returnUrl));
        }
        catch (Exception exception)
        {
            loggerFactory
                .CreateLogger("Rabbent.Web.Authentication")
                .LogError(exception, "Unhandled error during Web sign-in.");

            return Results.Redirect(BuildLoginUrl(
                "We could not sign you in right now. Please try again.",
                email,
                returnUrl));
        }
    }

    private static async Task<IResult> RegisterAsync(
        HttpContext context,
        IAuthenticationService authentication,
        IAntiforgery antiforgery,
        ILoggerFactory loggerFactory)
    {
        var form = await ReadFormAsync(context, antiforgery, loggerFactory);
        if (form is null)
        {
            return Results.Redirect(BuildRegisterUrl("Your registration form expired. Please try again."));
        }

        var fullName = form["fullName"].ToString().Trim();
        var email = form["email"].ToString().Trim();
        var phone = form["phone"].ToString().Trim();
        var password = form["password"].ToString();
        var returnUrl = NormalizeReturnUrl(form["returnUrl"].ToString());

        var validationError = ValidateRegistration(fullName, email, password, phone);
        if (validationError is not null)
        {
            return Results.Redirect(BuildRegisterUrl(
                validationError,
                fullName,
                email,
                phone,
                returnUrl));
        }

        try
        {
            await authentication.RegisterAsync(
                new RegisterRequest
                {
                    FullName = fullName,
                    Email = email,
                    Phone = string.IsNullOrWhiteSpace(phone) ? null : phone,
                    Password = password
                },
                context.RequestAborted);

            return Results.Redirect(returnUrl ?? "/account");
        }
        catch (ApiException exception)
        {
            return Results.Redirect(BuildRegisterUrl(
                exception.Message,
                fullName,
                email,
                phone,
                returnUrl));
        }
        catch (Exception exception)
        {
            loggerFactory
                .CreateLogger("Rabbent.Web.Authentication")
                .LogError(exception, "Unhandled error during Web registration.");

            return Results.Redirect(BuildRegisterUrl(
                "We could not create your account right now. Please try again.",
                fullName,
                email,
                phone,
                returnUrl));
        }
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        IAuthenticationService authentication,
        IAntiforgery antiforgery,
        ILoggerFactory loggerFactory)
    {
        if (!await ValidateAntiforgeryAsync(context, antiforgery))
        {
            return Results.Redirect("/login?error=Your%20sign-out%20form%20expired.%20Please%20try%20again.");
        }

        try
        {
            await authentication.LogoutAsync(context.RequestAborted);
        }
        catch (Exception exception)
        {
            loggerFactory
                .CreateLogger("Rabbent.Web.Authentication")
                .LogError(exception, "Failed to sign out the current Web session.");
        }

        return Results.Redirect("/login?signedOut=true");
    }

    private static async Task<IFormCollection?> ReadFormAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        ILoggerFactory loggerFactory)
    {
        if (!context.Request.HasFormContentType || !await ValidateAntiforgeryAsync(context, antiforgery))
        {
            return null;
        }

        try
        {
            return await context.Request.ReadFormAsync(context.RequestAborted);
        }
        catch (Exception exception)
        {
            loggerFactory
                .CreateLogger("Rabbent.Web.Authentication")
                .LogWarning(exception, "Could not read an authentication form submission.");
            return null;
        }
    }

    private static async Task<bool> ValidateAntiforgeryAsync(HttpContext context, IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }

    private static string? ValidateRegistration(string fullName, string email, string password, string phone)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "Enter your full name.";
        }

        if (fullName.Length > 120)
        {
            return "Full name must be 120 characters or fewer.";
        }

        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email))
        {
            return "Enter a valid email address.";
        }

        if (email.Length > 160)
        {
            return "Email must be 160 characters or fewer.";
        }

        if (password.Length is < 6 or > 100)
        {
            return "Password must be between 6 and 100 characters.";
        }

        if (phone.Length > 30)
        {
            return "Phone number must be 30 characters or fewer.";
        }

        return null;
    }

    private static string? NormalizeReturnUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var returnUrl = value.Trim();
        if (!returnUrl.StartsWith('/') || returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.Contains('\\') || returnUrl.Any(char.IsControl))
        {
            return null;
        }

        return returnUrl;
    }

    private static string BuildLoginUrl(string? error = null, string? email = null, string? returnUrl = null)
    {
        var query = new List<string>();

        if (!string.IsNullOrWhiteSpace(error))
        {
            query.Add($"error={Uri.EscapeDataString(error)}");
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            query.Add($"email={Uri.EscapeDataString(email)}");
        }

        if (!string.IsNullOrWhiteSpace(returnUrl))
        {
            query.Add($"returnUrl={Uri.EscapeDataString(returnUrl)}");
        }

        return query.Count == 0 ? "/login" : $"/login?{string.Join('&', query)}";
    }

    private static string BuildRegisterUrl(
        string? error = null,
        string? fullName = null,
        string? email = null,
        string? phone = null,
        string? returnUrl = null)
    {
        var query = new List<string>();

        if (!string.IsNullOrWhiteSpace(error))
        {
            query.Add($"error={Uri.EscapeDataString(error)}");
        }

        if (!string.IsNullOrWhiteSpace(fullName))
        {
            query.Add($"fullName={Uri.EscapeDataString(fullName)}");
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            query.Add($"email={Uri.EscapeDataString(email)}");
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            query.Add($"phone={Uri.EscapeDataString(phone)}");
        }

        if (!string.IsNullOrWhiteSpace(returnUrl))
        {
            query.Add($"returnUrl={Uri.EscapeDataString(returnUrl)}");
        }

        return query.Count == 0 ? "/register" : $"/register?{string.Join('&', query)}";
    }
}
