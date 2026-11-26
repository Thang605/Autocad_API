using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Shared.Civil.Catalogs;

// Plain metadata only: no Civil database, DLL loading or XAML execution.
public sealed record CatalogParameter(string Name, string Label, string DataType,
    string DefaultValue, string Description, string Choices);
public sealed record CatalogCode(string Code, string Original, string Description, string Source);
public sealed record CatalogEntry(string Name, string Description, string Units, string Source,
    string Member, string ClassName, string AssemblyName, IReadOnlyList<CatalogParameter> Parameters)
{
    public Guid ToolId { get; init; }
    public string Key => Source + "|" + Member + "|" + Name;
    public string Family => Source.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
        .LastOrDefault(s => s.Equals("Metric", StringComparison.OrdinalIgnoreCase) || s.Equals("Imperial", StringComparison.OrdinalIgnoreCase)) ?? "Không rõ";
    public bool UnitMismatch => Family.Equals("Metric", StringComparison.OrdinalIgnoreCase)
        ? !Units.Equals("m", StringComparison.OrdinalIgnoreCase)
        : Family.Equals("Imperial", StringComparison.OrdinalIgnoreCase) &&
          !new[] { "foot", "feet", "ft" }.Contains(Units, StringComparer.OrdinalIgnoreCase);
    public string Kind => Source.EndsWith(".pkt", StringComparison.OrdinalIgnoreCase) ? "PKT" : "ATC";
    public bool Matches(string text) => string.IsNullOrWhiteSpace(text) ||
        new[] { Name, Description, ClassName, Source }.Concat(Parameters.SelectMany(p =>
            new[] { p.Name, p.Label, p.Description, p.DefaultValue })).Any(s =>
                s.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase));
}
public sealed class CatalogSnapshot
{
    public List<CatalogEntry> Entries { get; } = new();
    public List<CatalogCode> Codes { get; } = new();
    public List<string> Warnings { get; } = new();
}
