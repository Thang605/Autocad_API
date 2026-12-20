using System.Text.Json.Serialization;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal sealed record TongHopDataShortcutsOptions(string Working, string Project, bool Create,
    string[] Sources, string Template, string Output, ShortcutKey[] Selection);

internal sealed record ShortcutInput(string Path, string Stamp);
internal sealed record ShortcutCatalog(ShortcutInput[] Inputs, ShortcutItem[] Items, string Zone);
internal sealed record ShortcutJob(TongHopDataShortcutsOptions Options, ShortcutCatalog Catalog)
{
    [JsonIgnore] internal string ProjectPath => Path.Combine(Options.Working, Options.Project);
}

internal sealed record ShortcutStep(ShortcutItem Item, ShortcutAction Action);
internal sealed record ShortcutPlan(ShortcutJob Job, string ProjectId, ShortcutInput[] Inputs,
    ShortcutItem[] Background, ShortcutStep[] Steps, string ProjectStamp)
{
    [JsonIgnore] internal ShortcutItem[] Expected => Background.Concat(Steps
        .Where(x => x.Action != ShortcutAction.Keep).Select(x => x.Item)).ToArray();
}

internal enum ShortcutPhase { Scan, Inspect, Create, Validate, Publish, Compose, Verify }
internal sealed record ShortcutRequest(ShortcutPhase Phase, string Drawing, ShortcutInput Input,
    ShortcutPlan? Plan = null, ShortcutItem[]? Selected = null);

internal sealed class ShortcutResponse
{
    public string? Error { get; set; }
    public string? RestoreError { get; set; }
    public string ProjectId { get; set; } = "";
    public string Zone { get; set; } = "";
    public ShortcutItem[] Items { get; set; } = [];
    public ShortcutKey[] Published { get; set; } = [];
}
