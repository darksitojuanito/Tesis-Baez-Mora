using System.Diagnostics;

namespace CoreUI;

internal sealed class LabStartup(IHostEnvironment environment, ILogger<LabStartup> logger, IHttpClientFactory clients) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var script = Path.GetFullPath("../../../scripts/laboratorio.ps1", environment.ContentRootPath);
        if (!File.Exists(script))
        {
            logger.LogWarning("No se encontró el script de laboratorio en {Script}", script);
            return;
        }
        using var client = clients.CreateClient("Laboratorio");
        if (client.BaseAddress?.Host != "127.0.0.1" || client.BaseAddress.Port != 7110) return;
        client.Timeout=TimeSpan.FromSeconds(4);
        var failures=0;
        await Prepare(script,stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var health = await client.GetFromJsonAsync<Health>("health",stoppingToken);
                if (health is not { Service:"tbj-lab", Mode:"visual" })
                {
                    logger.LogWarning("El puerto 7110 está reservado por otro servicio o entorno");
                    return;
                }
                if (failures>0) logger.LogInformation("Conexión con el laboratorio recuperada");
                failures=0;
            }
            catch (HttpRequestException e) when (e.StatusCode is null)
            {
                failures++;
                if (failures<=3 || failures%5==0) await Prepare(script,stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Respuesta no válida en 7110. Se conserva el proceso existente. {Reason}",e.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(failures==0 ? 15 : Math.Min(60, 3*Math.Pow(2, Math.Min(5,failures-1)))),stoppingToken);
        }
    }

    private sealed record Health(string Service,string Mode);

    private async Task Prepare(string script,CancellationToken stoppingToken)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("powershell.exe")
                {
                    ArgumentList = { "-NoProfile", "-NonInteractive", "-File", script, "-Auto" },
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                }
            };
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync(stoppingToken);
            if (process.ExitCode == 0)
                logger.LogInformation("Laboratorio listo en 127.0.0.1:7110");
            else
                logger.LogError("Error al preparar el laboratorio. {Output} {Errors}", await output, await errors);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo iniciar el laboratorio. Comprueba Docker Desktop y Python.");
        }
    }
}
