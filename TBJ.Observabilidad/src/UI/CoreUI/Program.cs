using CoreUI.Components;
using CoreUI;

var builder = WebApplication.CreateBuilder(args);
if (OperatingSystem.IsWindows() && builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue("Lab:AutoStart", true))
{
    builder.Services.AddHostedService<LabStartup>();
}

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddScoped<SessionState>();
builder.Services.AddScoped<CoreUiLogBuffer>();
foreach (var api in new[] { "Auth", "Generador", "Gateway", "Monitoreo", "Graficador" })
{
    builder.Services.AddHttpClient(api, client => client.BaseAddress = new Uri(builder.Configuration[$"ApiUrls:{api}"]!));
}

builder.Services.AddHttpClient("Laboratorio", c => c.BaseAddress = new Uri(builder.Configuration["Lab:Url"] ?? "http://127.0.0.1:7110"));
var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
