using System.Diagnostics;

namespace CoreUI;

internal sealed class LabStartup(IHostEnvironment environment, ILogger<LabStartup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var script = Path.GetFullPath("../../../scripts/laboratorio.ps1", environment.ContentRootPath);
        if (!File.Exists(script))
        {
            logger.LogWarning("No se encontró el script de laboratorio en {Script}", script);
            return;
        }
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
