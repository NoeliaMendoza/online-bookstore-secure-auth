using System.Globalization;
using System.Resources;

namespace OnlineBookstore.Infraestructura;

public static class UiText
{
    private static readonly ResourceManager Resources = new("OnlineBookstore.Resources.UiValidation", typeof(UiText).Assembly);
    public static string Translate(string english) => IsSpanish ? Resources.GetString(english, CultureInfo.CurrentUICulture) ?? english : english;
    public static bool IsSpanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
    public static string T(string english, string spanish) => IsSpanish ? spanish : english;
}
