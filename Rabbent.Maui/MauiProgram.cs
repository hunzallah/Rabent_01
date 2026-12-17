using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Rabbent.Maui.Authentication;
using Rabbent.UI.Authentication;
using Rabbent.UI.Services;

namespace Rabbent.Maui;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();

		var apiBaseUrl = Environment.GetEnvironmentVariable("RABBENT_API_URL");
		if (string.IsNullOrWhiteSpace(apiBaseUrl))
		{
			apiBaseUrl = "http://localhost:5151";
		}

		builder.Services.AddSingleton(new ApiOptions { BaseUrl = apiBaseUrl.TrimEnd('/') });
		builder.Services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
		builder.Services.AddSingleton<ITokenStore, SecureStorageTokenStore>();
		builder.Services.AddSingleton<IAuthenticationTicketStore, NoopAuthenticationTicketStore>();
		builder.Services.AddSingleton<IAuthState, AuthSessionState>();
		builder.Services.AddAuthorizationCore();
		builder.Services.AddSingleton<RabbentMauiAuthenticationStateProvider>();
		builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<RabbentMauiAuthenticationStateProvider>());
		builder.Services.AddSingleton<IApiClient, ApiClient>();
		builder.Services.AddSingleton<StoreSettingsProvider>();
		builder.Services.AddSingleton<IAuthenticationService, AuthenticationService>();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}

