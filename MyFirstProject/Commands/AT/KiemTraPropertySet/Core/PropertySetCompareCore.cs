using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet.Core
{
    /// <summary>
    /// Bộ xử lý so sánh và phân nhóm đối tượng theo Property Set (thuần C#, không phụ thuộc AutoCAD/WinForms).
    /// </summary>
    public static class PropertySetCompareCore
    {
        private sealed class NormalizedEntityView
        {
            public EntityPropertySnapshot Snapshot { get; init; } = null!;
            public List<string> PropertySetNames { get; init; } = new();
            public List<PropertyValueEntry> Values { get; init; } = new();
            public Dictionary<string, PropertyValueEntry> ValueMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);
            public bool HasNoPropertySet => PropertySetNames.Count == 0;
            public string CoarseKey { get; init; } = "";
        }

        private sealed class GroupAccumulator
        {
            public NormalizedEntityView Representative { get; init; } = null!;
            public List<EntityPropertySnapshot> Entities { get; } = new();
        }

        public static PropertyCompareResult Analyze(
            IReadOnlyList<EntityPropertySnapshot> snapshots,
            PropertyCompareSettings settings,
            EntityPropertySnapshot? sampleSnapshot = null)
        {
            if (snapshots == null) throw new ArgumentNullException(nameof(snapshots));
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            var result = new PropertyCompareResult
            {
                TotalScannedCount = snapshots.Count,
                IsCompareWithSample = settings.IsCompareWithSample,
                SampleEntity = sampleSnapshot
            };

            if (settings.IsCompareWithSample)
            {
                if (sampleSnapshot == null)
                    throw new ArgumentException("Chế độ so sánh mẫu yêu cầu phải có đối tượng mẫu.", nameof(sampleSnapshot));

                NormalizedEntityView sampleView = Normalize(sampleSnapshot, settings);
                return AnalyzeWithSample(snapshots, sampleView, settings, result);
            }

            var views = new List<NormalizedEntityView>(snapshots.Count);
            foreach (var snap in snapshots)
            {
                NormalizedEntityView view = Normalize(snap, settings);
                if (view.HasNoPropertySet && !settings.IncludeWithoutPropertySet)
                {
                    result.SkippedWithoutPropertySetCount++;
                    continue;
                }
                views.Add(view);
            }

            result.TotalEvaluatedCount = views.Count;
            if (views.Count == 0) return result;

            List<GroupAccumulator> rawGroups = GroupViews(views, settings);
            rawGroups.Sort(CompareAccumulators);

            BuildGroupSummaries(rawGroups, settings, result);
            return result;
        }

        private static PropertyCompareResult AnalyzeWithSample(
            IReadOnlyList<EntityPropertySnapshot> snapshots,
            NormalizedEntityView sampleView,
            PropertyCompareSettings settings,
            PropertyCompareResult result)
        {
            var matching = new List<EntityPropertySnapshot>();
            var differingViews = new List<NormalizedEntityView>();

            foreach (var snap in snapshots)
            {
                NormalizedEntityView view = Normalize(snap, settings);
                if (view.HasNoPropertySet && !settings.IncludeWithoutPropertySet && !sampleView.HasNoPropertySet)
                {
                    result.SkippedWithoutPropertySetCount++;
                    continue;
                }

                result.TotalEvaluatedCount++;
                if (AreEntitiesEqual(view, sampleView, settings))
                {
                    matching.Add(snap);
                }
                else
                {
                    differingViews.Add(view);
                }
            }

            int groupIdx = 1;
            if (matching.Count > 0)
            {
                var sampleDiffs = BuildDetailsAgainstSample(sampleView, sampleView, settings, result.VaryingPropertyKeys);
                result.Groups.Add(new PropertyGroupSummary
                {
                    GroupIndex = groupIdx++,
                    GroupLabel = "✓ Giống đối tượng mẫu",
                    HasNoPropertySet = sampleView.HasNoPropertySet,
                    MatchesSample = true,
                    Entities = matching,
                    PropertySetNames = new List<string>(sampleView.PropertySetNames),
                    PropertyDetails = sampleDiffs,
                    SummaryText = BuildGroupSummaryText(sampleView.PropertySetNames, sampleDiffs, isSampleDiffMode: false),
                    LayersSummary = BuildLayersSummary(matching)
                });
            }

            if (differingViews.Count > 0)
            {
                List<GroupAccumulator> diffGroups = GroupViews(differingViews, settings);
                diffGroups.Sort(CompareAccumulators);

                int diffIndex = 1;
                foreach (var acc in diffGroups)
                {
                    var rep = acc.Representative;
                    var details = BuildDetailsAgainstSample(rep, sampleView, settings, result.VaryingPropertyKeys);
                    string label = rep.HasNoPropertySet
                        ? $"✗ Khác mẫu #{diffIndex++} (Chưa gắn PS)"
                        : $"✗ Khác mẫu #{diffIndex++}";

                    result.Groups.Add(new PropertyGroupSummary
                    {
                        GroupIndex = groupIdx++,
                        GroupLabel = label,
                        HasNoPropertySet = rep.HasNoPropertySet,
                        MatchesSample = false,
                        Entities = acc.Entities,
                        PropertySetNames = new List<string>(rep.PropertySetNames),
                        PropertyDetails = details,
                        SummaryText = BuildGroupSummaryText(rep.PropertySetNames, details, isSampleDiffMode: true),
                        LayersSummary = BuildLayersSummary(acc.Entities)
                    });
                }
            }

            return result;
        }

        private static List<GroupAccumulator> GroupViews(List<NormalizedEntityView> views, PropertyCompareSettings settings)
        {
            var buckets = new Dictionary<string, List<GroupAccumulator>>(StringComparer.Ordinal);
            var allGroups = new List<GroupAccumulator>();

            foreach (var view in views)
            {
                if (!buckets.TryGetValue(view.CoarseKey, out var candidates))
                {
                    candidates = new List<GroupAccumulator>();
                    buckets[view.CoarseKey] = candidates;
                }

                GroupAccumulator? matched = null;
                foreach (var group in candidates)
                {
                    if (AreEntitiesEqual(view, group.Representative, settings))
                    {
                        matched = group;
                        break;
                    }
                }

                if (matched == null)
                {
                    matched = new GroupAccumulator { Representative = view };
                    matched.Entities.Add(view.Snapshot);
                    candidates.Add(matched);
                    allGroups.Add(matched);
                }
                else
                {
                    matched.Entities.Add(view.Snapshot);
                }
            }

            return allGroups;
        }

        private static void BuildGroupSummaries(
            List<GroupAccumulator> rawGroups,
            PropertyCompareSettings settings,
            PropertyCompareResult result)
        {
            var psGroups = rawGroups.Where(g => !g.Representative.HasNoPropertySet).ToList();
            if (psGroups.Count > 1)
            {
                var allKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in psGroups)
                {
                    foreach (var v in g.Representative.Values)
                    {
                        allKeys.Add(PropertyKey.Format(v.PropertySetName, v.PropertyName));
                    }
                }

                foreach (string key in allKeys)
                {
                    PropertyValueEntry? baseline = null;
                    bool hasBaseline = false;
                    foreach (var g in psGroups)
                    {
                        bool found = g.Representative.ValueMap.TryGetValue(key, out PropertyValueEntry? entry);
                        if (!hasBaseline)
                        {
                            baseline = found ? entry : null;
                            hasBaseline = true;
                            continue;
                        }

                        if ((baseline == null) != (!found))
                        {
                            result.VaryingPropertyKeys.Add(key);
                            break;
                        }

                        if (baseline != null && entry != null && !ValuesEqual(baseline, entry, settings))
                        {
                            result.VaryingPropertyKeys.Add(key);
                            break;
                        }
                    }
                }
            }

            int psGroupNumber = 1;
            for (int i = 0; i < rawGroups.Count; i++)
            {
                var acc = rawGroups[i];
                var rep = acc.Representative;
                var details = new List<PropertyDiffEntry>();

                if (settings.CompareNamesOnly)
                {
                    foreach (string psName in rep.PropertySetNames)
                    {
                        details.Add(new PropertyDiffEntry
                        {
                            PropertySetName = psName,
                            PropertyName = "(Chỉ kiểm tra tên Property Set)",
                            DataTypeName = "-",
                            GroupValue = "Đã gắn",
                            Status = PropertyDiffStatus.Same,
                            IsVaryingAcrossGroups = psGroups.Count > 1
                        });
                    }
                }
                else
                {
                    foreach (var val in rep.Values)
                    {
                        string key = PropertyKey.Format(val.PropertySetName, val.PropertyName);
                        bool varying = result.VaryingPropertyKeys.Contains(key);
                        details.Add(new PropertyDiffEntry
                        {
                            PropertySetName = val.PropertySetName,
                            PropertyName = val.PropertyName,
                            DataTypeName = val.DataTypeName,
                            GroupValue = FormatDisplayValue(val, settings),
                            Status = PropertyDiffStatus.Same,
                            IsVaryingAcrossGroups = varying
                        });
                    }
                }

                string label = rep.HasNoPropertySet
                    ? "(Chưa gắn Property Set)"
                    : $"Nhóm {psGroupNumber++}";

                result.Groups.Add(new PropertyGroupSummary
                {
                    GroupIndex = i + 1,
                    GroupLabel = label,
                    HasNoPropertySet = rep.HasNoPropertySet,
                    MatchesSample = false,
                    Entities = acc.Entities,
                    PropertySetNames = new List<string>(rep.PropertySetNames),
                    PropertyDetails = details,
                    SummaryText = BuildGroupSummaryText(rep.PropertySetNames, details, isSampleDiffMode: false),
                    LayersSummary = BuildLayersSummary(acc.Entities)
                });
            }
        }

        private static List<PropertyDiffEntry> BuildDetailsAgainstSample(
            NormalizedEntityView groupView,
            NormalizedEntityView sampleView,
            PropertyCompareSettings settings,
            HashSet<string> varyingKeys)
        {
            var details = new List<PropertyDiffEntry>();
            if (settings.CompareNamesOnly)
            {
                var allPs = groupView.PropertySetNames
                    .Concat(sampleView.PropertySetNames)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase);

                var groupSet = new HashSet<string>(groupView.PropertySetNames, StringComparer.OrdinalIgnoreCase);
                var sampleSet = new HashSet<string>(sampleView.PropertySetNames, StringComparer.OrdinalIgnoreCase);

                foreach (string ps in allPs)
                {
                    bool inGroup = groupSet.Contains(ps);
                    bool inSample = sampleSet.Contains(ps);
                    PropertyDiffStatus st = inGroup && inSample
                        ? PropertyDiffStatus.Same
                        : (inSample ? PropertyDiffStatus.MissingPropertySet : PropertyDiffStatus.ExtraPropertySet);
                    if (st != PropertyDiffStatus.Same) varyingKeys.Add(ps);

                    details.Add(new PropertyDiffEntry
                    {
                        PropertySetName = ps,
                        PropertyName = "(Tên Property Set)",
                        DataTypeName = "-",
                        GroupValue = inGroup ? "Có" : "Không có",
                        SampleValue = inSample ? "Có" : "Không có",
                        Status = st,
                        IsVaryingAcrossGroups = st != PropertyDiffStatus.Same
                    });
                }
                return details;
            }

            var groupPsSet = new HashSet<string>(groupView.PropertySetNames, StringComparer.OrdinalIgnoreCase);
            var samplePsSet = new HashSet<string>(sampleView.PropertySetNames, StringComparer.OrdinalIgnoreCase);

            var allKeys = new List<string>();
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in sampleView.Values.Concat(groupView.Values))
            {
                string key = PropertyKey.Format(v.PropertySetName, v.PropertyName);
                if (seenKeys.Add(key)) allKeys.Add(key);
            }
            allKeys.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string key in allKeys)
            {
                bool hasG = groupView.ValueMap.TryGetValue(key, out PropertyValueEntry? gVal);
                bool hasS = sampleView.ValueMap.TryGetValue(key, out PropertyValueEntry? sVal);

                string psName = (gVal ?? sVal)!.PropertySetName;
                string propName = (gVal ?? sVal)!.PropertyName;
                string dataType = (gVal ?? sVal)!.DataTypeName;

                PropertyDiffStatus status;
                if (hasG && hasS)
                {
                    status = ValuesEqual(gVal!, sVal!, settings) ? PropertyDiffStatus.Same : PropertyDiffStatus.ValueDifferent;
                }
                else if (hasS)
                {
                    status = groupPsSet.Contains(psName) ? PropertyDiffStatus.MissingProperty : PropertyDiffStatus.MissingPropertySet;
                }
                else
                {
                    status = samplePsSet.Contains(psName) ? PropertyDiffStatus.ExtraProperty : PropertyDiffStatus.ExtraPropertySet;
                }

                if (status != PropertyDiffStatus.Same) varyingKeys.Add(key);

                details.Add(new PropertyDiffEntry
                {
                    PropertySetName = psName,
                    PropertyName = propName,
                    DataTypeName = dataType,
                    GroupValue = hasG ? FormatDisplayValue(gVal!, settings) : "<thiếu>",
                    SampleValue = hasS ? FormatDisplayValue(sVal!, settings) : "<thiếu>",
                    Status = status,
                    IsVaryingAcrossGroups = status != PropertyDiffStatus.Same
                });
            }

            // Trường hợp đặc biệt: có PS rỗng không có PropertyDefinition nào
            if (details.Count == 0 && (groupView.PropertySetNames.Count > 0 || sampleView.PropertySetNames.Count > 0))
            {
                var allPs = groupView.PropertySetNames.Concat(sampleView.PropertySetNames)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
                foreach (string ps in allPs)
                {
                    bool inG = groupPsSet.Contains(ps);
                    bool inS = samplePsSet.Contains(ps);
                    PropertyDiffStatus st = inG && inS ? PropertyDiffStatus.Same
                        : (inS ? PropertyDiffStatus.MissingPropertySet : PropertyDiffStatus.ExtraPropertySet);
                    details.Add(new PropertyDiffEntry
                    {
                        PropertySetName = ps,
                        PropertyName = "(Không có thuộc tính)",
                        DataTypeName = "-",
                        GroupValue = inG ? "Đã gắn" : "<thiếu>",
                        SampleValue = inS ? "Đã gắn" : "<thiếu>",
                        Status = st,
                        IsVaryingAcrossGroups = st != PropertyDiffStatus.Same
                    });
                }
            }

            return details;
        }

        private static NormalizedEntityView Normalize(EntityPropertySnapshot snap, PropertyCompareSettings settings)
        {
            var psNames = snap.AttachedPropertySetNames
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Where(n => settings.SelectedPropertySetNames == null || settings.SelectedPropertySetNames.Contains(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var psLookup = new HashSet<string>(psNames, StringComparer.OrdinalIgnoreCase);
            var filteredValues = new List<PropertyValueEntry>();
            var valueMap = new Dictionary<string, PropertyValueEntry>(StringComparer.OrdinalIgnoreCase);

            if (!settings.CompareNamesOnly && psNames.Count > 0)
            {
                foreach (var entry in snap.Values)
                {
                    if (!psLookup.Contains(entry.PropertySetName)) continue;
                    if (settings.IgnoreAutomaticProperties && (entry.IsAutomatic || entry.IsFormula)) continue;

                    string key = PropertyKey.Format(entry.PropertySetName, entry.PropertyName);
                    if (settings.SelectedPropertyKeys != null && !settings.SelectedPropertyKeys.Contains(key)) continue;

                    if (!valueMap.ContainsKey(key))
                    {
                        valueMap[key] = entry;
                        filteredValues.Add(entry);
                    }
                }

                filteredValues.Sort((a, b) =>
                {
                    int c = StringComparer.OrdinalIgnoreCase.Compare(a.PropertySetName, b.PropertySetName);
                    return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a.PropertyName, b.PropertyName);
                });
            }

            return new NormalizedEntityView
            {
                Snapshot = snap,
                PropertySetNames = psNames,
                Values = filteredValues,
                ValueMap = valueMap,
                CoarseKey = BuildCoarseKey(psNames, filteredValues, settings)
            };
        }

        private static string BuildCoarseKey(
            List<string> psNames,
            List<PropertyValueEntry> values,
            PropertyCompareSettings settings)
        {
            var sb = new StringBuilder();
            sb.Append("PS:");
            foreach (string ps in psNames)
            {
                sb.Append(ps.ToLowerInvariant()).Append('|');
            }
            if (settings.CompareNamesOnly) return sb.ToString();

            sb.Append("VAL:");
            foreach (var v in values)
            {
                sb.Append(v.PropertySetName.ToLowerInvariant())
                  .Append("::")
                  .Append(v.PropertyName.ToLowerInvariant())
                  .Append('=');

                // Giá trị số thực/số nguyên có thể lệch trong khoảng NumericTolerance nên chỉ đưa cấu trúc vào coarse key,
                // phần kiểm tra giá trị số chính xác thực hiện trong ValuesEqual.
                if (v.Kind != PropertyValueKind.Real && !v.NumericValue.HasValue)
                {
                    if (v.Kind == PropertyValueKind.Boolean && v.BoolValue.HasValue)
                    {
                        sb.Append(v.BoolValue.Value ? "B:1" : "B:0");
                    }
                    else
                    {
                        string norm = NormalizeText(v.DisplayValue, settings);
                        sb.Append("T:").Append(norm);
                    }
                }
                else
                {
                    sb.Append("NUM");
                }
                sb.Append(';');
            }
            return sb.ToString();
        }

        private static bool AreEntitiesEqual(NormalizedEntityView a, NormalizedEntityView b, PropertyCompareSettings settings)
        {
            if (a.PropertySetNames.Count != b.PropertySetNames.Count) return false;
            for (int i = 0; i < a.PropertySetNames.Count; i++)
            {
                if (!string.Equals(a.PropertySetNames[i], b.PropertySetNames[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            if (settings.CompareNamesOnly) return true;
            if (a.Values.Count != b.Values.Count) return false;

            for (int i = 0; i < a.Values.Count; i++)
            {
                var va = a.Values[i];
                var vb = b.Values[i];
                if (!string.Equals(va.PropertySetName, vb.PropertySetName, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(va.PropertyName, vb.PropertyName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if (!ValuesEqual(va, vb, settings)) return false;
            }
            return true;
        }

        public static bool ValuesEqual(PropertyValueEntry a, PropertyValueEntry b, PropertyCompareSettings settings)
        {
            bool aEmpty = IsEmptyValue(a, settings);
            bool bEmpty = IsEmptyValue(b, settings);
            if (aEmpty && bEmpty) return true;
            if (aEmpty || bEmpty) return false;

            if (a.NumericValue.HasValue && b.NumericValue.HasValue)
            {
                double tol = Math.Max(0.0, settings.NumericTolerance);
                return Math.Abs(a.NumericValue.Value - b.NumericValue.Value) <= tol;
            }

            if (a.Kind == PropertyValueKind.Boolean && b.Kind == PropertyValueKind.Boolean &&
                a.BoolValue.HasValue && b.BoolValue.HasValue)
            {
                return a.BoolValue.Value == b.BoolValue.Value;
            }

            string sa = NormalizeText(a.DisplayValue, settings);
            string sb = NormalizeText(b.DisplayValue, settings);
            return string.Equals(sa, sb, StringComparison.Ordinal);
        }

        private static bool IsEmptyValue(PropertyValueEntry v, PropertyCompareSettings settings)
        {
            if (v.Kind == PropertyValueKind.Empty) return true;
            if (v.NumericValue.HasValue || v.BoolValue.HasValue) return false;
            string s = v.DisplayValue ?? "";
            if (settings.TrimWhitespace) s = s.Trim();
            return s.Length == 0;
        }

        private static string NormalizeText(string? s, PropertyCompareSettings settings)
        {
            string val = s ?? "";
            if (settings.TrimWhitespace) val = val.Trim();
            if (settings.IgnoreCase) val = val.ToUpperInvariant();
            return val;
        }

        private static string FormatDisplayValue(PropertyValueEntry v, PropertyCompareSettings settings)
        {
            if (IsEmptyValue(v, settings)) return "<trống>";
            return settings.TrimWhitespace ? (v.DisplayValue ?? "").Trim() : (v.DisplayValue ?? "");
        }

        private static int CompareAccumulators(GroupAccumulator a, GroupAccumulator b)
        {
            if (a.Representative.HasNoPropertySet != b.Representative.HasNoPropertySet)
                return a.Representative.HasNoPropertySet ? 1 : -1;

            int countCmp = b.Entities.Count.CompareTo(a.Entities.Count);
            if (countCmp != 0) return countCmp;

            return a.Representative.Snapshot.SourceIndex.CompareTo(b.Representative.Snapshot.SourceIndex);
        }

        private static string BuildGroupSummaryText(
            List<string> psNames,
            List<PropertyDiffEntry> details,
            bool isSampleDiffMode)
        {
            if (psNames.Count == 0) return "Chưa gắn Property Set phù hợp bộ lọc";

            if (isSampleDiffMode)
            {
                var diffs = details.Where(d => d.Status != PropertyDiffStatus.Same).Take(4)
                    .Select(d => d.Status switch
                    {
                        PropertyDiffStatus.MissingPropertySet => $"Thiếu PS [{d.PropertySetName}]",
                        PropertyDiffStatus.ExtraPropertySet => $"Thừa PS [{d.PropertySetName}]",
                        PropertyDiffStatus.MissingProperty => $"Thiếu {d.PropertyName}",
                        PropertyDiffStatus.ExtraProperty => $"Thừa {d.PropertyName}",
                        _ => $"{d.PropertyName}: {d.GroupValue} (mẫu: {d.SampleValue})"
                    }).ToList();
                int totalDiffs = details.Count(d => d.Status != PropertyDiffStatus.Same);
                string text = string.Join("; ", diffs);
                if (totalDiffs > 4) text += $" (+{totalDiffs - 4} mục)";
                return text;
            }

            var priority = details.Where(d => d.IsVaryingAcrossGroups).ToList();
            if (priority.Count == 0) priority = details;

            if (priority.Count == 0)
            {
                return $"Property Set: {string.Join(", ", psNames)}";
            }

            var parts = priority.Take(4).Select(d => $"{d.PropertyName}={d.GroupValue}").ToList();
            string joined = string.Join(" | ", parts);
            if (priority.Count > 4) joined += $" (+{priority.Count - 4} thuộc tính)";
            return $"[{string.Join(", ", psNames)}] {joined}";
        }

        private static string BuildLayersSummary(List<EntityPropertySnapshot> entities)
        {
            var layers = entities
                .Select(e => string.IsNullOrWhiteSpace(e.Layer) ? "0" : e.Layer)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (layers.Count == 0) return "-";
            if (layers.Count == 1) return layers[0];
            return $"{layers[0]} (+{layers.Count - 1} layer)";
        }
    }
}
