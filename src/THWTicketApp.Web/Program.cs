using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor.Services;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web;
using THWTicketApp.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// App settings (URL loaded from localStorage on first render via AppSettingsInitializer)
var settings = new AppSettings();
builder.Services.AddSingleton(settings);
builder.Services.AddScoped<AppSettingsInitializer>();

// HTTP client
builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
});

// Services
builder.Services.AddScoped<LocalStorageService>();
builder.Services.AddScoped<ITrueDeskApiService, TrueDeskApiService>();
builder.Services.AddScoped<LookupService>();
builder.Services.AddScoped<ILookupService>(sp => sp.GetRequiredService<LookupService>());
builder.Services.AddScoped<AppStateService>();
builder.Services.AddScoped<RealtimeService>();
builder.Services.AddScoped<IndexedDbService>();
builder.Services.AddScoped<IIndexedDbService>(sp => sp.GetRequiredService<IndexedDbService>());
builder.Services.AddScoped<SyncService>();
builder.Services.AddScoped<ISyncService>(sp => sp.GetRequiredService<SyncService>());
builder.Services.AddScoped<LocalizationService>();
builder.Services.AddScoped<BrowserNotificationService>();
builder.Services.AddScoped<WebPushService>();
builder.Services.AddScoped<IdleLockService>();
builder.Services.AddScoped<RecentTicketsService>();
builder.Services.AddScoped<FavoritesService>();
builder.Services.AddScoped<NavigationHistoryService>();
builder.Services.AddScoped<CommandPaletteService>();
builder.Services.AddScoped<OnboardingService>();
builder.Services.AddScoped<WhatsNewService>();
builder.Services.AddScoped<GroupTransferService>();

// Auth
builder.Services.AddScoped<AuthStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AuthStateProvider>());
builder.Services.AddAuthorizationCore();

// MudBlazor
builder.Services.AddMudServices();

await builder.Build().RunAsync();
