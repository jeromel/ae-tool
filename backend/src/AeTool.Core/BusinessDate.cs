namespace AeTool.Core;

/// <summary>Jour civil partagé par le registre et les constats de réalisation.</summary>
public static class BusinessDate
{
    private static readonly TimeZoneInfo Paris = FindParis();

    private static TimeZoneInfo FindParis()
    {
        foreach (var id in new[] { "Europe/Paris", "Romance Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.Utc;
    }

    public static DateOnly At(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Paris).DateTime);
}
