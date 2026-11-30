using Microsoft.Extensions.Logging;
using TBJ.Mobile.Services;

namespace TBJ.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        builder.Services.AddSingleton<DeviceNetworkService>();
        builder.Services.AddSingleton<TbjApiClient>();
        builder.Services.AddTransient<MainPage>();

        return builder.Build();
    }
}
