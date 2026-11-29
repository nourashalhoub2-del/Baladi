using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Baladi.SharedContracts;

/// <summary>
/// Renders a small Markdown subset for assistant replies. Links are limited to Baladi routes and the local site.
/// </summary>
public static class AssistantMarkdown
{
    private static readonly HashSet<string> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PublicInfo", "Reports", "Appointments", "Payments", "Applications", "Documents",
        "Assistant", "Locations", "Account", "Home", "Dashboard", "Cases", "MunicipalServices",
        "Offices", "Announcements", "Departments", "AdminUsers"
    };

    private static readonly HashSet<string> TrustedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost", "127.0.0.1"
    };

    public static string ToHtml(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return string.Empty;
        }

        var text = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        var html = new StringBuilder();
        foreach (var block in Regex.Split(text, @"\n{2,}"))
        {
            var lines = block.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
            if (lines.Length == 0)
            {
                continue;
            }

            if (lines.All(IsUnordered))
            {
                html.Append("<ul>");
                foreach (var line in lines)
                {
                    html.Append("<li>").Append(Inline(StripMarker(line, false))).Append("</li>");
                }

                html.Append("</ul>");
            }
            else if (lines.All(IsOrdered))
            {
                html.Append("<ol>");
                foreach (var line in lines)
                {
                    html.Append("<li>").Append(Inline(StripMarker(line, true))).Append("</li>");
                }

                html.Append("</ol>");
            }
            else
            {
                html.Append("<p>").Append(Inline(string.Join(' ', lines.Select(StripHeading)))).Append("</p>");
            }
        }

        return html.ToString();
    }

    public static bool IsSafeLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var value = url.Trim();
        if (value.Contains('\\') || value.Contains('\n') || value.Contains('\r') || value.Contains(' ') || value.Contains(':') && !value.Contains("://", StringComparison.Ordinal) && !value.StartsWith('/'))
        {
            return false;
        }

        if (value.StartsWith("//", StringComparison.Ordinal) || value.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        string path;
        if (value.StartsWith('/'))
        {
            path = value;
        }
        else if (Uri.TryCreate(value, UriKind.Absolute, out var absolute)
            && absolute.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
            && TrustedHosts.Contains(absolute.Host))
        {
            path = absolute.PathAndQuery;
        }
        else
        {
            return false;
        }

        var hash = path.IndexOf('#');
        if (hash >= 0)
        {
            path = path[..hash];
        }

        var queryIndex = path.IndexOf('?');
        var route = queryIndex >= 0 ? path[..queryIndex] : path;
        var query = queryIndex >= 0 ? path[(queryIndex + 1)..] : string.Empty;
        var segment = route.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (segment is null || !Routes.Contains(segment))
        {
            return false;
        }

        if (query.Length == 0)
        {
            return true;
        }

        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0]);
            var raw = parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
            if (!IsSafeQuery(key, raw))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSafeQuery(string key, string value) => key switch
    {
        "serviceId" or "officeId" or "id" => Guid.TryParse(value, out _),
        "date" => DateOnly.TryParseExact(value, "yyyy-MM-dd", out _),
        "view" => value is "day" or "week" or "month",
        _ => false
    };

    private static bool IsUnordered(string line) => line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);

    private static bool IsOrdered(string line) => Regex.IsMatch(line, @"^\d+\.\s+\S");

    private static string StripMarker(string line, bool ordered) =>
        ordered ? Regex.Replace(line, @"^\d+\.\s+", "") : line[2..];

    private static string StripHeading(string line) => Regex.Replace(line, @"^#{1,6}\s+", "");

    private static string Inline(string text)
    {
        var encoded = WebUtility.HtmlEncode(text);
        encoded = Regex.Replace(encoded, @"!\[([^\[\]]*)\]\([^)\s]+\)", "$1");
        encoded = Regex.Replace(encoded, @"\[([^\[\]]+)\]\(([^)\s]+)\)", match =>
        {
            var label = match.Groups[1].Value;
            var url = WebUtility.HtmlDecode(match.Groups[2].Value);
            return IsSafeLink(url)
                ? $"<a href=\"{WebUtility.HtmlEncode(url)}\">{label}</a>"
                : label;
        });
        encoded = Regex.Replace(encoded, @"\*\*([^*]+)\*\*", "<strong>$1</strong>");
        encoded = Regex.Replace(encoded, @"`([^`]+)`", "$1");
        return encoded;
    }
}
