namespace Monitoreo.Application;

public static class SpeedAlertRules
{
    public static string? Classify(double speedKph, double warningThreshold, double criticalThreshold)
    {
        if (speedKph >= criticalThreshold) return "critical";
        if (speedKph >= warningThreshold) return "warning";
        return null;
    }
}
