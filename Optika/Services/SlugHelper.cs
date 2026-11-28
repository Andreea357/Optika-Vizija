using System.Text;
using System.Text.RegularExpressions;

namespace Optika.Services;

public static class SlugHelper
{
    public static string Create(string value)
    {
        var text = value.Trim().ToLowerInvariant();
        var replacements = new Dictionary<string, string>
        {
            ["š"] = "s", ["đ"] = "d", ["č"] = "c", ["ć"] = "c", ["ž"] = "z"
        };

        foreach (var pair in replacements)
        {
            text = text.Replace(pair.Key, pair.Value);
        }

        text = Regex.Replace(text, @"[^a-z0-9\s-]", string.Empty);
        text = Regex.Replace(text, @"\s+", "-");
        text = Regex.Replace(text, "-+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(text) ? "artikal-" + Guid.NewGuid().ToString("N")[..8] : text;
    }
}
