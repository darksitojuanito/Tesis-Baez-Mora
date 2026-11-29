using CoreUI.Components;
using CoreUI;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddScoped<SessionState>();
builder.Services.AddScoped<CoreUiLogBuffer>();
foreach (var api in new[] { "Auth", "Generador", "Gateway", "Monitoreo", "Graficador" })
{
    builder.Services.AddHttpClient(api, client => client.BaseAddress = new Uri(builder.Configuration[$"ApiUrls:{api}"]!));
}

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
