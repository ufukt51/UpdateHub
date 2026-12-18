using System.Text.Json;
using UpdateHub.Services;

namespace UpdateHub.Sources.Parsers;

/// <summary>Node.js için yalnızca LTS sürümlerini seçmeye yarar.</summary>
public static class NodeLtsParser
{
    public const string PackageId = "OpenJS.NodeJS";

    public const string IndexUrl = "https://nodejs.org/dist/index.json";

    public static bool IsNodeJs(string id) => string.Equals(id, PackageId, StringComparison.OrdinalIgnoreCase);

    /// <summary>nodejs.org/dist/index.json: "lts" alanı false değilse sürüm LTS'tir. Sürümler "v" öneksiz döner.</summary>
    public static HashSet<string> LtsVersions(string indexJson)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(indexJson))
            return set;

        using var doc = JsonDocument.Parse(indexJson);
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("version", out var v) || v.GetString() is not { } version)
                continue;
            if (item.TryGetProperty("lts", out var lts) && lts.ValueKind == JsonValueKind.String)
                set.Add(version.TrimStart('v'));
        }
        return set;
    }

    /// <summary><c>winget show --versions</c> çıktısındaki sürümler (başlık ve --- satırından sonrası).</summary>
    public static List<string> WingetVersions(string output)
    {
        var lines = TextUtil.Lines(output).ToList();
        var dash = lines.FindIndex(l => l.Trim().Length >= 3 && l.Trim().All(c => c == '-'));
        if (dash < 0)
            return [];
        return [.. lines.Skip(dash + 1).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Contains(' '))];
    }

    /// <summary>winget'te bulunan ve LTS olan en yüksek sürüm; yoksa null.</summary>
    public static string? LatestLts(IEnumerable<string> wingetVersions, HashSet<string> lts) =>
        wingetVersions
            .Where(lts.Contains)
            .Select(v => (Text: v, Parsed: VersionInfo.TryParse(v)))
            .Where(x => x.Parsed is not null)
            .OrderByDescending(x => x.Parsed)
            .Select(x => x.Text)
            .FirstOrDefault();
}
