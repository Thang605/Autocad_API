// (C) Copyright 2026 by T27
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Shared.Mcp;
using Audit = MyFirstProject.Shared.Mcp.McpMaterialAudit;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;
using CivilShape = Autodesk.Civil.DatabaseServices.Shape;
using CivilSubassembly = Autodesk.Civil.DatabaseServices.Subassembly;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object AuditMaterials(Database db, string target, bool summaryOnly, int page, int size, int maxItems)
    {
        if (CurrentAccessMode != McpAccessMode.ReadOnly)
            throw new McpHttpException(403, "readonly_required", "Kiểm tra vật liệu yêu cầu Bridge ReadOnly.");
        using var tr = db.TransactionManager.StartTransaction();
        var reader = new MaterialAuditReader(tr);
        var result = reader.Read(CivilDocument.GetCivilDocument(db), Path.GetFileName(db.Filename),
            target, summaryOnly, page, size, maxItems);
        tr.Commit();
        return result;
    }
}

// Mỗi yêu cầu đọc một DWG trong transaction đã khóa, không giữ lại tham chiếu CAD.
internal sealed class MaterialAuditReader(Transaction tr)
{
    private sealed class Usage(string name, ObjectId style, bool stale, HashSet<string> codes)
    {
        public string Name { get; } = name;
        public ObjectId Style { get; } = style;
        public bool Stale { get; } = stale;
        public HashSet<string> Codes { get; } = codes;
        public List<Audit.Mapping> Maps { get; } = [];
        public Dictionary<ObjectId, HashSet<string>> Applied { get; } = [];
        public HashSet<ObjectId> Incomplete { get; } = [];
    }

    private readonly Dictionary<ObjectId, List<Usage>> _uses = [];
    private readonly Dictionary<ObjectId, List<Audit.Source>> _sources = [];
    private readonly List<Audit.Row> _rows = [];
    private readonly HashSet<string> _warnings = [];
    private readonly Dictionary<(ObjectId, string), Audit.Display> _styles = [];
    private int _remaining = 5000;

    private T Open<T>(ObjectId id) where T : Autodesk.AutoCAD.DatabaseServices.DBObject
    {
        if (id.IsNull || !id.IsValid || id.IsErased) throw new InvalidOperationException("ObjectId không hợp lệ");
        return (T)tr.GetObject(id, OpenMode.ForRead);
    }

    private void Warn(string context, Exception error) => _warnings.Add($"{context}: {error.GetType().Name}");

    internal object Read(CivilDocument civil, string document, string target, bool summary, int page, int size, int limit)
    {
        var assemblies = new Dictionary<ObjectId, CivilAssembly>();
        foreach (ObjectId id in civil.AssemblyCollection)
        {
            try
            {
                var assembly = Open<CivilAssembly>(id);
                if (target.Length == 0 || string.Equals(assembly.Name, target, StringComparison.OrdinalIgnoreCase))
                    assemblies.Add(id, assembly);
            }
            catch (Exception ex) { Warn("assembly", ex); }
        }
        if (assemblies.Count == 0 && target.Length != 0) _warnings.Add("assembly_not_found");
        if (assemblies.Count != 0)
        {
            ReadSources(civil);
            foreach (ObjectId id in civil.CorridorCollection)
            {
                try { ReadCorridor(id, assemblies.Keys); }
                catch (Exception ex) { Warn("corridor", ex); }
            }
            foreach (var assembly in assemblies.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
            {
                try { ReadAssembly(assembly); }
                catch (Exception ex) { Warn("assembly_components", ex); }
            }
        }
        return Audit.Report(document, target, _rows, _warnings, summary, page, size, limit);
    }

    private void ReadSources(CivilDocument civil)
    {
        foreach (ObjectId alignmentId in civil.GetAlignmentIds())
        {
            try
            {
                var alignment = Open<Alignment>(alignmentId);
                foreach (ObjectId groupId in alignment.GetSampleLineGroupIds())
                {
                    try { ReadGroup(Open<SampleLineGroup>(groupId), alignment.Name); }
                    catch (Exception ex) { Warn("sample_line_group", ex); }
                }
            }
            catch (Exception ex) { Warn("alignment", ex); }
        }
    }

    private void ReadGroup(SampleLineGroup group, string alignment)
    {
        // Civil 3D 2027: liệt kê nguồn khả dụng có thể cập nhật nhóm và gây lỗi
        // native eNotOpenForWrite. Chỉ duyệt các Section đã có, không làm mới nguồn.
        var sampled = new HashSet<ObjectId>();
        foreach (ObjectId lineId in group.GetSampleLineIds())
        {
            var line = Open<SampleLine>(lineId);
            foreach (ObjectId sectionId in line.GetSectionIds())
            {
                var section = Open<Autodesk.Civil.DatabaseServices.Section>(sectionId);
                if (section.SourceType != SectionSourceType.Corridor) continue;
                ObjectId sourceId = section.SourceId;
                if (sourceId.IsNull || !sourceId.IsValid || sourceId.IsErased)
                    throw new InvalidOperationException("Không xác định được Corridor của mặt cắt");
                sampled.Add(sourceId);
            }
        }
        if (sampled.Count == 0) return;
        string name = $"{alignment} / {group.Name}";
        string[] names = sampled.Select(id => Open<Corridor>(id).Name).ToArray();
        var lists = new List<Audit.Source>();
        try
        {
            foreach (QTOMaterialList list in group.MaterialLists)
            using (list)
            {
                var items = new List<Audit.MaterialItem>();
                foreach (QTOMaterial material in list)
                using (material)
                {
                    if (material.QuantityType != MaterialQuantityType.Structure) continue;
                    foreach (QTOMaterialItem item in material)
                    using (item)
                        if (item.Type == MaterialItemType.CorridorShape)
                            items.Add(new(item.Name ?? "", material.Name));
                }
                lists.Add(new(name, list.Name, sampled.Count > 1, items, CorridorNames: names));
            }
            if (lists.Count == 0) lists.Add(new(name, "", sampled.Count > 1, []));
        }
        catch (Exception ex)
        {
            Warn("material_list", ex);
            lists.Add(new(name, "", sampled.Count > 1, [], false));
        }
        foreach (ObjectId corridor in sampled)
        {
            if (!_sources.TryGetValue(corridor, out var sources)) _sources[corridor] = sources = [];
            sources.AddRange(lists);
        }
    }

    private void ReadCorridor(ObjectId id, ICollection<ObjectId> selected)
    {
        var corridor = Open<Corridor>(id);
        var usage = new Usage(corridor.Name, corridor.CodeSetStyleId, corridor.IsOutOfDate,
            new HashSet<string>(corridor.GetShapeCodes(), StringComparer.OrdinalIgnoreCase));
        foreach (Baseline baseline in corridor.Baselines)
        foreach (BaselineRegion region in baseline.BaselineRegions)
        {
            ObjectId assembly = region.AssemblyId;
            if (!selected.Contains(assembly)) continue;
            if (!_uses.TryGetValue(assembly, out var list)) _uses[assembly] = list = [];
            if (!list.Contains(usage)) list.Add(usage);
            if (usage.Stale) continue;
            try { ReadApplied(usage, region, assembly); }
            catch (Exception ex)
            {
                usage.Incomplete.Add(assembly);
                Warn("applied_shapes", ex);
            }
        }
        foreach (var shapeCodes in usage.Applied.Values) usage.Codes.UnionWith(shapeCodes);
        if (_sources.TryGetValue(id, out var sources))
            foreach (var source in sources) usage.Maps.Add(new(source, usage.Name, usage.Codes));
    }

    private void ReadApplied(Usage usage, BaselineRegion region, ObjectId assembly)
    {
        // Giới hạn công việc trên UI thread; không lấy mẫu một cọc để kết luận cả vùng.
        var applied = region.AppliedAssemblies;
        if (applied.Count == 0 || applied.Count > _remaining)
        {
            usage.Incomplete.Add(assembly);
            _warnings.Add(applied.Count == 0 ? "no_applied_assembly" : "station_limit_5000");
            return;
        }
        _remaining -= applied.Count;
        foreach (AppliedAssembly station in applied)
        foreach (AppliedSubassembly sub in station.GetAppliedSubassemblies())
        {
            ObjectId id = sub.SubassemblyId;
            if (!usage.Applied.TryGetValue(id, out var set))
                usage.Applied[id] = set = new(StringComparer.OrdinalIgnoreCase);
            foreach (CalculatedShape shape in sub.Shapes)
                AddCodes(set, shape.CorridorCodes);
        }
    }

    private static void AddCodes(HashSet<string> set, IEnumerable<string> codes)
    {
        bool any = false;
        foreach (string code in codes)
        {
            if (string.IsNullOrWhiteSpace(code)) continue;
            set.Add(code.Trim());
            any = true;
        }
        if (!any) set.Add(""); // Shape không có mã, khác với Subassembly không tạo Shape.
    }

    private void ReadAssembly(CivilAssembly assembly)
    {
        var ids = new HashSet<ObjectId>();
        void Collect(AssemblyGroupCollection groups)
        {
            foreach (AssemblyGroup group in groups)
            foreach (ObjectId id in group.GetSubassemblyIds()) ids.Add(id);
        }
        Collect(assembly.Groups);
        foreach (OffsetAssembly offset in assembly.OffsetAssemblies)
            using (offset) Collect(offset.Groups);
        if (ids.Count == 0) Placeholder(assembly, "empty_assembly");
        foreach (ObjectId id in ids.OrderBy(i => i.IsValid && !i.IsErased ? i.Handle.Value : 0L))
        {
            try
            {
                var sub = Open<CivilSubassembly>(id);
                var layout = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (CivilShape shape in sub.Shapes) AddCodes(layout, shape.Codes); }
                catch (Exception ex) { Warn("layout_shapes", ex); }
                if (!_uses.TryGetValue(assembly.ObjectId, out var uses))
                    Append(assembly, sub, layout, null);
                else foreach (var use in uses) Append(assembly, sub, layout, use);
            }
            catch (Exception ex)
            {
                Warn("subassembly", ex);
                Placeholder(assembly, "subassembly_read_error", id.IsValid ? id.Handle.ToString() : "");
            }
        }
    }

    private void Placeholder(CivilAssembly assembly, string reason, string handle = "") =>
        _rows.Add(new(assembly.Name, assembly.Handle.ToString(), "", handle, "", null, null,
            Audit.Unknown, reason, null, null, null, "none", new(null, null, null, "unavailable")));

    private void Append(CivilAssembly assembly, CivilSubassembly sub, HashSet<string> layout, Usage? use)
    {
        HashSet<string>? applied = use?.Applied.GetValueOrDefault(sub.ObjectId);
        bool observed = applied is { Count: > 0 };
        var codes = observed ? applied! : layout;
        string? unavailable = use == null ? "unused_assembly" : use.Stale ? "corridor_out_of_date"
            : use.Incomplete.Contains(assembly.ObjectId) ? "incomplete_geometry"
            : codes.Count == 0 ? "no_shapes" : !observed ? "layout_only" : null;
        if (sub.IsFromSubassemblyComposer && sub.Status != SubassemblyStatus.UpToDate)
            unavailable = sub.Status == SubassemblyStatus.FileNotFound ? "pkt_missing" : "pkt_out_of_date";
        string side = sub.HasSide ? sub.Side.ToString() : "";
        foreach (string code in codes.Order(StringComparer.OrdinalIgnoreCase).DefaultIfEmpty(""))
        {
            var display = ReadDisplay(use?.Style ?? assembly.CodeSetStyleId, code);
            void Emit(Audit.Mapping? map)
            {
                var result = Audit.Evaluate(code, unavailable, map);
                _rows.Add(new(assembly.Name, assembly.Handle.ToString(), sub.Name, sub.Handle.ToString(),
                    side, code.Length == 0 ? null : code, result.Material, result.Status, result.Reason,
                    use?.Name, map?.Source.Group, map?.Source.List, observed ? "applied" : "layout", display));
            }
            if (use == null || use.Maps.Count == 0 || unavailable != null) Emit(null);
            else foreach (var map in use.Maps) Emit(map);
        }
    }

    private Audit.Display ReadDisplay(ObjectId id, string code)
    {
        if (_styles.TryGetValue((id, code), out var cached)) return cached;
        Audit.Display info = new(null, null, null, "unavailable");
        try
        {
            if (!id.IsNull && code.Length != 0)
            {
                var style = Open<CodeSetStyle>(id);
                info = new(style.Name, null, null, "unverified");
                // Không thay SubentityStyleType trên style của bản vẽ và không nhận nhầm Link/Default.
                foreach (CodeSetStyleItem item in style)
                {
                    if (item.ItemType != CodeSetStyleItemType.NormalItemType ||
                        item.StyleType != SubassemblySubentityStyleType.ShapeType ||
                        !string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase)) continue;
                    info = new(style.Name, item.CodeStyleName, null, "shape_style");
                    if (!item.RenderMaterialStyleId.IsNull)
                        info = info with { render_material = item.RenderMaterialStyleName };
                    break;
                }
            }
        }
        catch (Exception ex) { Warn("shape_display", ex); }
        return _styles[(id, code)] = info;
    }
}
