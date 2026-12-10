using System.Globalization;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// Dates are shown in local time with the conventions of the interface language.
public static class DisplayTime
{
    public static string Relative(DateTimeOffset value, DateTimeOffset now)
    {
        var elapsed = now - value;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return UiStrings.Get("TimeJustNow");
        }
        if (elapsed < TimeSpan.FromHours(1))
        {
            return Format("TimeMinutesAgo", (int)elapsed.TotalMinutes);
        }
        return elapsed < TimeSpan.FromDays(1)
            ? Format("TimeHoursAgo", (int)elapsed.TotalHours)
            : Short(value);
    }

    public static string Short(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    }

    public static string Long(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("f", CultureInfo.CurrentCulture);
    }

    public static string TimeOfDay(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
    }

    private static string Format(string key, int amount)
    {
        return string.Format(CultureInfo.CurrentCulture, UiStrings.Get(key), amount);
    }
}
