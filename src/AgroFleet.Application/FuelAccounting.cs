using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class FuelAccounting
{
    public static long Amount(decimal liters, long kopecksPerLiter)
    {
        if (liters <= 0 || kopecksPerLiter <= 0)
            throw new RuleViolation("Количество топлива и цена за литр должны быть больше нуля.");
        return checked((long)Math.Round(liters * kopecksPerLiter, MidpointRounding.AwayFromZero));
    }

    public static decimal? ConsumptionPerHour(decimal consumedLiters, decimal recordedHours)
        => recordedHours > 0 ? consumedLiters / recordedHours : null;
}
