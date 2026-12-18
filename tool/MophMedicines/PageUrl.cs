namespace MophMedicines;

internal static class PageUrl
{
    public static string Sanitize(string? input)
    {
        var text = (input ?? "").Trim().Trim('"', '\'', '«', '»');
        text = text.Replace("\u200e", "").Replace("\u200f", "").Replace("\u202a", "").Replace("\u202c", "");
        if (text.Length == 0)
        {
            throw new InvalidOperationException("اكتب رابط الصفحة أولاً.");
        }

        if (text.StartsWith("//", StringComparison.Ordinal))
        {
            text = "https:" + text;
        }
        else if (HasNonWebScheme(text))
        {
            throw new InvalidOperationException("يُقبل رابط يبدأ بـ http أو https فقط.");
        }
        else if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("الرابط غير صالح.");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("يُقبل رابط يبدأ بـ http أو https فقط.");
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException("الرابط غير صالح.");
        }

        var builder = new UriBuilder(uri) { Fragment = "" };
        return builder.Uri.AbsoluteUri;
    }

    private static bool HasNonWebScheme(string text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0 || text.Contains("://", StringComparison.Ordinal))
        {
            return false;
        }

        var scheme = text[..colon];
        if (!scheme.All(ch => char.IsLetterOrDigit(ch) || ch is '+' or '.' or '-'))
        {
            return false;
        }

        // host:port is a page address missing its scheme, not a different link type.
        var rest = text[(colon + 1)..];
        var digits = rest.TakeWhile(char.IsDigit).Count();
        var portOnly = digits > 0 && (digits == rest.Length || rest[digits] is '/' or '?' or '#');
        return !portOnly;
    }
}
