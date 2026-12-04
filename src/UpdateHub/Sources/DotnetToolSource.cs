using System.Net.Http;
using UpdateHub.Models;
using UpdateHub.Services;
using UpdateHub.Sources.Parsers;

namespace UpdateHub.Sources;

public sealed class DotnetToolSource(ProcessRunner runner, HttpClient http) : PackageSourceBase(runner)
{
    private const string FlatContainer = "https://api.nuget.org/v3-flatcontainer/";

    public override SourceKind Kind => SourceKind.DotnetTool;
    public override string DisplayName => "dotnet tools";
    protected override string ExecutableName => "dotnet";

    // `dotnet tool` yalnız SDK ile çalışır; yalnız runtime kuruluysa kaynak yok sayılır.
    public override async Task<bool> IsAvailableAsync(CancellationToken ct) =>
        await base.IsAvailableAsync(ct)
        && (await RunAsync(ct, "--list-sdks")) is { ExitCode: 0 } r
        && !string.IsNullOrWhiteSpace(r.StdOut);

    public override async Task<ScanResult> GetOutdatedAsync(CancellationToken ct)
    {
        var r = Ensure(await RunAsync(ct, "tool", "list", "-g"));
        var installed = DotnetToolListParser.Parse(r.StdOut);

        var withLatest = await Task.WhenAll(installed.Select(async tool =>
        {
            var json = await http.GetStringAsync($"{FlatContainer}{tool.Id.ToLowerInvariant()}/index.json", ct);
            var latest = NuGetIndexParser.GetLatest(json, tool.Current);
            return VersionInfo.Compare(latest, tool.Current) > 0 ? tool with { Available = latest } : tool;
        }));

        return FromParsed(withLatest);
    }

    protected override string[] UpdateArguments(PackageUpdate p) => ["tool", "update", "-g", p.Id];

    public override async Task<PackageSize?> GetSizeAsync(PackageUpdate p, CancellationToken ct)
    {
        var id = p.Id.ToLowerInvariant();
        var version = p.Available.ToLowerInvariant();
        var length = await Web.GetLengthAsync($"{FlatContainer}{id}/{version}/{id}.{version}.nupkg", ct);
        return length is null ? null : new(length, "NuGet paketi.");
    }
}
