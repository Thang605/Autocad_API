using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet.Core
{
    /// <summary>Helper tạo khóa chuẩn cho cặp (PropertySetName, PropertyName).</summary>
    public static class PropertyKey
    {
        public static string Format(string propertySetName, string propertyName) =>
            $"{propertySetName ?? ""}::{propertyName ?? ""}";

        public static string FormatDisplay(string propertySetName, string propertyName) =>
            $"[{propertySetName}] {propertyName}";
    }

    public enum PropertyValueKind
    {
        Empty = 0,
        Text = 1,
        Real = 2,
        Integer = 3,
        Boolean = 4
    }

    public sealed class PropertyFieldMeta
    {
        public string PropertySetName { get; set; } = "";
        public string PropertyName { get; set; } = "";
        public string DataTypeName { get; set; } = "Text";
        public bool IsAutomatic { get; set; }
        public bool IsFormula { get; set; }
        public string Key => PropertyKey.Format(PropertySetName, PropertyName);
        public string DisplayName => PropertyKey.FormatDisplay(PropertySetName, PropertyName);
    }

    public sealed class PropertySetDefinitionMeta
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public int AttachedCount { get; set; }
        public List<PropertyFieldMeta> Fields { get; set; } = new();
    }

    public sealed class PropertyValueEntry
    {
        public string PropertySetName { get; set; } = "";
        public string PropertyName { get; set; } = "";
        public string DataTypeName { get; set; } = "Text";
        public PropertyValueKind Kind { get; set; } = PropertyValueKind.Empty;
        public string DisplayValue { get; set; } = "";
        public double? NumericValue { get; set; }
        public bool? BoolValue { get; set; }
        public bool IsAutomatic { get; set; }
        public bool IsFormula { get; set; }
    }

    public sealed class EntityPropertySnapshot
    {
        public int SourceIndex { get; set; }
        public string Handle { get; set; } = "";
        public string EntityType { get; set; } = "";
        public string Layer { get; set; } = "";
        public List<string> AttachedPropertySetNames { get; set; } = new();
        public List<PropertyValueEntry> Values { get; set; } = new();
        public int TotalAttachedPropertySetCount { get; set; }
    }

    public enum PropertyDiffStatus
    {
        Same = 0,
        ValueDifferent = 1,
        MissingPropertySet = 2,
        ExtraPropertySet = 3,
        MissingProperty = 4,
        ExtraProperty = 5
    }

    public sealed class PropertyDiffEntry
    {
        public string PropertySetName { get; set; } = "";
        public string PropertyName { get; set; } = "";
        public string DataTypeName { get; set; } = "";
        public string GroupValue { get; set; } = "";
        public string SampleValue { get; set; } = "";
        public PropertyDiffStatus Status { get; set; } = PropertyDiffStatus.Same;
        public bool IsVaryingAcrossGroups { get; set; }
    }

    public sealed class PropertyGroupSummary
    {
        public int GroupIndex { get; set; }
        public string GroupLabel { get; set; } = "";
        public bool HasNoPropertySet { get; set; }
        public bool MatchesSample { get; set; }
        public List<EntityPropertySnapshot> Entities { get; set; } = new();
        public List<string> PropertySetNames { get; set; } = new();
        public List<PropertyDiffEntry> PropertyDetails { get; set; } = new();
        public string SummaryText { get; set; } = "";
        public string LayersSummary { get; set; } = "";
    }

    public sealed class PropertyCompareSettings
    {
        public bool IsCompareWithSample { get; set; }
        public bool CompareNamesOnly { get; set; }
        public HashSet<string>? SelectedPropertySetNames { get; set; }
        public HashSet<string>? SelectedPropertyKeys { get; set; }
        public bool IgnoreCase { get; set; } = true;
        public bool TrimWhitespace { get; set; } = true;
        public bool IgnoreAutomaticProperties { get; set; }
        public bool IncludeWithoutPropertySet { get; set; }
        public double NumericTolerance { get; set; } = 0.001;
    }

    public sealed class PropertyCompareResult
    {
        public int TotalScannedCount { get; set; }
        public int TotalEvaluatedCount { get; set; }
        public int SkippedWithoutPropertySetCount { get; set; }
        public bool IsCompareWithSample { get; set; }
        public EntityPropertySnapshot? SampleEntity { get; set; }
        public List<PropertyGroupSummary> Groups { get; set; } = new();
        public HashSet<string> VaryingPropertyKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public bool AllIdentical
        {
            get
            {
                if (TotalEvaluatedCount < 2) return false;
                if (IsCompareWithSample)
                {
                    foreach (var g in Groups)
                    {
                        if (!g.MatchesSample && g.Entities.Count > 0) return false;
                    }
                    return Groups.Count > 0;
                }
                return Groups.Count == 1;
            }
        }

        public int DuplicateGroupCount
        {
            get
            {
                int count = 0;
                foreach (var g in Groups)
                {
                    if (!g.HasNoPropertySet && g.Entities.Count >= 2) count++;
                }
                return count;
            }
        }

        public int UniqueEntityCount
        {
            get
            {
                int count = 0;
                foreach (var g in Groups)
                {
                    if (g.Entities.Count == 1) count++;
                }
                return count;
            }
        }
    }
}
