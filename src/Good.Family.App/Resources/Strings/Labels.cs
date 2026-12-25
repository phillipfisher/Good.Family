using System.Globalization;

namespace Good.Family.App.Resources.Strings;

internal static class Labels
{
    public static string Format(string format, params object[] values) => string.Format(CultureInfo.CurrentCulture, format, values);
}
