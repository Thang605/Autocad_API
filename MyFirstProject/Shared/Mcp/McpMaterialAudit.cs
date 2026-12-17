// (C) Copyright 2026 by T27
using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Shared.Mcp;

// Bản chụp thuần .NET: không giữ wrapper Civil sau transaction.
internal static class McpMaterialAudit
{
    internal const string Action = "audit_subassembly_materials";
    internal const string Assigned = "Đủ", Missing = "Thiếu", Unknown = "Chưa xác minh";

    internal sealed record MaterialItem(string ItemName, string Material);
    internal sealed record Source(string Group, string List, bool MultipleCorridors,
        IReadOnlyList<MaterialItem> Items, bool Complete = true, string[]? CorridorNames = null);
    internal sealed record Finding(string Status, string Reason, string? Material);
    internal sealed record Display(string? code_set_style, string? shape_style,
        string? render_material, string state);
    internal sealed record Row(string assembly, string assembly_handle, string subassembly,
        string subassembly_handle, string side, string? shape_code, string? material,
        string status, string reason, string? corridor, string? sample_line_group,
        string? material_list, string geometry_source, Display display);

    // QTOMaterialItem 2027 có Name và Type, không có CorridorId. Không dò chuỗi con,
    // không so theo tên vật liệu, layer hoặc style. Mỗi danh sách được xét độc lập.
    internal sealed class Mapping
    {
        internal Source Source { get; }
        private readonly Dictionary<string, HashSet<string>> _materials = new(StringComparer.OrdinalIgnoreCase);
        private readonly bool _unresolved;

        // Khi cùng nhóm lấy mẫu nhiều tuyến, chỉ bỏ qua mục xác định được của tuyến khác.
        // Không tách theo dấu đầu tiên vì dấu phân cách có thể nằm trong tên tuyến.
        private static (string? Name, string? Code) Qualified(string value, IEnumerable<string> names)
        {
            (string? Name, string? Code) match = (null, null);
            foreach (string name in names)
            // Tên nguồn do Civil 3D 2027 sinh: "<Corridor> <Shape Code>".
            // Thử dấu phân cách dài trước, mỗi tên Corridor chỉ ghép một lần.
            foreach (string separator in new[] { " - ", ":", "|", " " })
            {
                string prefix = name + separator;
                if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (match.Name != null) return (null, null);
                match = (name, value[prefix.Length..].Trim());
                break;
            }
            return match;
        }

        internal Mapping(Source source, string corridor, HashSet<string> codes)
        {
            Source = source;
            foreach (MaterialItem item in source.Items)
            {
                string code = item.ItemName.Trim();
                if (code.Length == 0) { _unresolved = true; continue; }
                if (codes.Contains(code))
                {
                    if (source.MultipleCorridors) { _unresolved = true; continue; }
                }
                else
                {
                    var (owner, qualified) = Qualified(code, source.CorridorNames ?? [corridor]);
                    if (owner == null || string.IsNullOrEmpty(qualified)) { _unresolved = true; continue; }
                    if (!string.Equals(owner, corridor, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!codes.Contains(qualified)) { _unresolved = true; continue; }
                    code = qualified;
                }
                if (string.IsNullOrWhiteSpace(item.Material)) { _unresolved = true; continue; }
                if (!_materials.TryGetValue(code, out var names))
                    _materials[code] = names = new(StringComparer.OrdinalIgnoreCase);
                names.Add(item.Material.Trim());
            }
        }

        internal Finding Resolve(string code)
        {
            if (!Source.Complete) return new(Unknown, "qto_read_error", null);
            if (_materials.TryGetValue(code.Trim(), out var names))
            {
                if (names.Count > 1) return new(Unknown, "multiple_materials", string.Join("; ", names.Order()));
                if (_unresolved) return new(Unknown, "ambiguous_source", null);
                return new(Assigned, "corridor_shape_match", names.Single());
            }
            if (_unresolved) return new(Unknown, "unresolved_item", null);
            return new(Missing, Source.List.Length == 0 ? "no_material_list" : "not_in_material_list", null);
        }
    }

    internal static Finding Evaluate(string? code, string? unavailable, Mapping? mapping)
    {
        if (unavailable != null) return new(Unknown, unavailable, null);
        if (string.IsNullOrWhiteSpace(code)) return new(Missing, "shape_without_code", null);
        return mapping?.Resolve(code) ?? new(Unknown, "no_sampled_corridor", null);
    }

    internal static object Report(string document, string target, IReadOnlyList<Row> rows,
        IReadOnlyCollection<string> warnings, bool summaryOnly, int page, int pageSize, int maxItems)
    {
        page = Math.Max(page, 1);
        int size = Math.Clamp(pageSize, 1, Math.Clamp(maxItems, 1, 200));
        long offset = (page - 1L) * size;
        var slice = summaryOnly || offset >= rows.Count ? Array.Empty<Row>()
            : rows.Skip((int)offset).Take(size).ToArray();
        int assigned = rows.Count(r => r.status == Assigned);
        int missing = rows.Count(r => r.status == Missing);
        int unknown = rows.Count - assigned - missing;
        return new
        {
            status = warnings.Count > 0 ? "partial" : "success", action = Action,
            document_name = document, target_name = target, read_only = true,
            scope = "QTO: CorridorShape theo từng nhóm cọc và Material List; display chỉ tham khảo",
            summary = new
            {
                assembly_count = rows.Select(r => r.assembly_handle).Distinct().Count(),
                subassembly_count = rows.Select(r => r.subassembly_handle).Where(s => s.Length > 0).Distinct().Count(),
                row_count = rows.Count, assigned, missing, unverified = unknown,
                all_assigned = rows.Count > 0 && assigned == rows.Count && warnings.Count == 0
            },
            summary_only = summaryOnly, page, page_size = size, returned = slice.Length,
            has_more = !summaryOnly && offset + slice.Length < rows.Count,
            warning_count = warnings.Count, warnings = warnings.Take(50).ToArray(),
            columns = new[] { "Assembly", "Subassembly", "Shape Code", "Vật liệu", "Trạng thái" },
            rows = slice
        };
    }
}
