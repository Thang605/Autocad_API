// (C) Copyright 2026 by T27
// MCP Bridge — Gói 2: Endpoint POST /bulk (summary, select_where, modify_where, layer_rename, layer_merge, dimension_truth)
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Mcp;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;
using Layout = Autodesk.AutoCAD.DatabaseServices.Layout;
using CivilSite = Autodesk.Civil.DatabaseServices.Site;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private readonly record struct BulkLayerFlags(bool IsLocked, bool IsOff, bool IsFrozen, bool IsPlottable);

    private static object ExecuteBulkRequest(Document doc, string body, string queryAction, bool dryRun, string confirmToken)
    {
        using JsonDocument jdoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        JsonElement root = jdoc.RootElement;
        string action = GetStr(root, "action", queryAction).Trim().ToLowerInvariant();
        return action switch
        {
            "summary" => ExecuteBulkSummary(doc, root), "select_where" => ExecuteBulkSelectWhere(doc, root),
            "modify_where" => ExecuteBulkModifyWhere(doc, root, body, dryRun, confirmToken), "layer_rename" => ExecuteBulkLayerRename(doc, root, dryRun),
            "layer_merge" => ExecuteBulkLayerMerge(doc, root, body, dryRun, confirmToken), "dimension_truth" => ExecuteBulkDimensionTruth(doc, root),
            _ => throw new McpHttpException(400, "invalid_action", $"Action không hợp lệ trên POST /bulk: '{action}'.", new() { ["invalid_action"] = action, ["nothing_ran"] = true })
        };
    }

    private static object ExecuteBulkSummary(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        int gridRows = GetInt(root, "grid_rows", 4), gridCols = GetInt(root, "grid_cols", 4), topN = GetInt(root, "top_n", 20), xrefCount = 0;
        var items = new List<McpEntitySummaryItem>(); var layoutOrder = new List<(int TabOrder, string Name)>();
        object civilCounts;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            Dictionary<string, BulkLayerFlags> layers = ReadLayerFlagsMap(tr, db);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Entity ent) items.Add(BuildEntitySummary(tr, ent, "model", layers));
            foreach (ObjectId btrId in bt) if (tr.GetObject(btrId, OpenMode.ForRead) is BlockTableRecord btr && btr.IsFromExternalReference) xrefCount++;
            if (tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead) is DBDictionary layoutDict)
                foreach (DBDictionaryEntry entry in layoutDict) if (tr.GetObject(entry.Value, OpenMode.ForRead) is Layout lo) layoutOrder.Add((lo.TabOrder, lo.LayoutName));
            civilCounts = ReadBulkCivilCountsSafe(db, tr); tr.Commit();
        }
        McpSpatialSummary s = McpSpatialSummaryBuilder.Build(items, gridRows, gridCols, topN);
        return new { status = "success", action = "summary", document = doc.Name, total_entities = s.TotalEntities, entities_with_extents = s.EntitiesWithExtents, grid_rows = s.GridRows, grid_cols = s.GridCols, counts_by_type = s.CountsByType, counts_by_layer = s.CountsByLayer, other_layers_count = s.OtherLayersCount, other_layers_entity_count = s.OtherLayersEntityCount, extents = s.Extents, spatial_grid = s.SpatialGrid, layouts = layoutOrder.OrderBy(x => x.TabOrder).Select(x => x.Name).ToList(), xref_count = xrefCount, civil_counts = civilCounts };
    }

    private static object ExecuteBulkSelectWhere(Document doc, JsonElement root)
    {
        McpEntityFilterSpec filter = ParseBulkFilter(root, allowEmpty: true);
        int offset = GetInt(root, "offset", 0), limit = GetInt(root, "limit", 200), skippedLocked = 0;
        var matches = ScanFilteredEntities(doc.Database, filter);
        var bySpace = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var byType = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byLayer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var items = new List<McpEntitySummaryItem>(matches.Count);
        foreach (var (_, item) in matches) { items.Add(item); if (item.IsOnLockedLayer) skippedLocked++; IncrementCounter(bySpace, item.Space); IncrementCounter(byType, item.Type); IncrementCounter(byLayer, item.Layer); }
        McpPageSlice<McpEntitySummaryItem> page = McpPagingHelper.Slice(items, offset, limit, 500);
        return new { status = "success", action = "select_where", space = filter.Space, matched_count = page.Total, returned_count = page.Items.Count, offset = page.Offset, limit = page.Limit, truncated = page.Truncated, next_offset = page.NextOffset, skipped_locked_count = skippedLocked, by_space = bySpace, by_type = byType, by_layer = byLayer, entities = page.Items };
    }

    private static object ExecuteBulkModifyWhere(Document doc, JsonElement root, string body, bool dryRun, string confirmToken)
    {
        McpEntityFilterSpec filter = ParseBulkFilter(root, allowEmpty: false);
        if (!root.TryGetProperty("set", out JsonElement setEl)) throw new ArgumentException("Thiếu trường 'set' cho modify_where.");
        McpEntityPatchSpec patch = McpEntityPatchSpec.Parse(setEl);
        if (patch.Layer != null) ValidateLayerSymbolNameOrThrow(patch.Layer);

        McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
        var matched = ScanFilteredEntities(doc.Database, filter);
        int skippedLocked = 0, wouldChange = 0;
        foreach (var (_, item) in matched) { if (item.IsOnLockedLayer) skippedLocked++; else if (patch.WouldChange(item)) wouldChange++; }
        List<string> sortedHandles = matched.Select(x => x.Item.Handle).OrderBy(h => h, StringComparer.Ordinal).ToList();
        List<string> sampleHandles = sortedHandles.Take(50).ToList();
        string planFp = ComputeBulkFingerprint("bulk:modify_where", meta.DocumentId, meta.Revision, sortedHandles, patch.ToCanonicalString());
        if (dryRun)
        {
            var (token, expiresUtc) = _confirmationStore.Issue("bulk:modify_where", meta.DocumentId, McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), planFp);
            return new { status = "dry_run", dry_run = true, action = "modify_where", space = filter.Space, matched_count = matched.Count, would_change_count = wouldChange, skipped_locked_count = skippedLocked, sample_handles = sampleHandles, plan_fingerprint = planFp, confirmation_token = token, expires_utc = expiresUtc.ToString("O") };
        }
        ValidateBulkConfirmationOrThrow("bulk:modify_where", meta, body, confirmToken, planFp);
        int modified = 0, unchanged = 0; Database db = doc.Database;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            if (patch.Linetype != null) EnsureLinetypeAvailableInTr(tr, db, patch.Linetype);
            if (patch.Layer != null && wouldChange > 0) { var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead); if (!lt.Has(patch.Layer)) { lt.UpgradeOpen(); EnsureLayerInTr(tr, db, lt, patch.Layer, 7); } }
            LineWeight? targetLw = patch.Lineweight.HasValue && Enum.IsDefined(typeof(LineWeight), patch.Lineweight.Value) ? (LineWeight)patch.Lineweight.Value : (LineWeight?)null;
            if (patch.Lineweight.HasValue && !targetLw.HasValue) throw new ArgumentException($"Giá trị LineWeight không hợp lệ: {patch.Lineweight.Value}.");
            foreach (var (id, item) in matched)
            {
                if (item.IsOnLockedLayer) continue;
                if (!patch.WouldChange(item)) { unchanged++; continue; }
                if (tr.GetObject(id, OpenMode.ForWrite, false, false) is not Entity ent) continue;
                if (patch.Layer != null) ent.Layer = patch.Layer; if (patch.Color.HasValue) ent.ColorIndex = patch.Color.Value;
                if (patch.Linetype != null) ent.Linetype = patch.Linetype; if (targetLw.HasValue) ent.LineWeight = targetLw.Value;
                modified++;
            }
            tr.Commit();
        }
        if (modified > 0) doc.Editor.Regen();
        return new { status = "success", action = "modify_where", space = filter.Space, matched_count = matched.Count, modified_count = modified, unchanged_count = unchanged, skipped_locked_count = skippedLocked, sample_handles = sampleHandles, undo_recorded = false };
    }

    private static object ExecuteBulkLayerRename(Document doc, JsonElement root, bool dryRun)
    {
        string oldName = GetStr(root, "old_name", "").Trim(), newName = GetStr(root, "new_name", "").Trim();
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) throw new ArgumentException("Cần cung cấp cả 'old_name' và 'new_name' cho layer_rename.");
        if (IsProtectedLayer(oldName) || IsProtectedLayer(newName)) throw new ArgumentException("Không được phép đổi tên hoặc ghi đè layer hệ thống '0' / 'Defpoints'.");
        if (string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"Tên layer mới '{newName}' trùng với tên cũ '{oldName}' (không phân biệt hoa/thường).");
        ValidateLayerSymbolNameOrThrow(newName);

        string actualOldName;
        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(oldName)) throw new McpHttpException(404, "layer_not_found", $"Không tìm thấy layer '{oldName}'.", new() { ["nothing_ran"] = true });
            if (lt.Has(newName)) throw new McpHttpException(409, "layer_already_exists", $"Layer '{newName}' đã tồn tại.", new() { ["nothing_ran"] = true });
            var oldLtr = (LayerTableRecord)tr.GetObject(lt[oldName], OpenMode.ForRead);
            if (oldLtr.IsDependent) throw new ArgumentException($"Không thể đổi tên layer phụ thuộc Xref '{oldLtr.Name}'.");
            actualOldName = oldLtr.Name;
            if (!dryRun) { oldLtr.UpgradeOpen(); oldLtr.Name = newName; }
            tr.Commit();
        }
        if (dryRun) return new { status = "dry_run", dry_run = true, action = "layer_rename", old_name = actualOldName, new_name = newName, would_rename = true };
        doc.Editor.Regen();
        return new { status = "success", action = "layer_rename", old_name = actualOldName, new_name = newName, renamed = true, undo_recorded = false };
    }

    private static object ExecuteBulkLayerMerge(Document doc, JsonElement root, string body, bool dryRun, string confirmToken)
    {
        Database db = doc.Database;
        List<string> sourceLayers = ParseUniqueStringArray(root, "source_layers");
        string targetLayer = GetStr(root, "target_layer", "").Trim();
        if (sourceLayers.Count == 0) throw new ArgumentException("Trường 'source_layers' phải là mảng chuỗi khác rỗng.");
        if (string.IsNullOrWhiteSpace(targetLayer)) throw new ArgumentException("Thiếu trường 'target_layer'.");
        ValidateLayerSymbolNameOrThrow(targetLayer);
        foreach (string src in sourceLayers)
        {
            if (IsProtectedLayer(src)) throw new ArgumentException($"Không được phép gộp/xóa layer hệ thống '{src}'.");
            if (string.Equals(src, targetLayer, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"target_layer '{targetLayer}' không được nằm trong source_layers.");
        }

        var sourceSet = new HashSet<string>(sourceLayers, StringComparer.OrdinalIgnoreCase);
        McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
        (int modelCnt, int paperCnt, int blockCnt, int attrCnt) plan;
        using (Transaction tr = db.TransactionManager.StartTransaction()) { plan = TraverseMergeTargets(tr, db, sourceSet, null); tr.Commit(); }
        string planFp = ComputeBulkFingerprint("bulk:layer_merge", meta.DocumentId, meta.Revision,
            sourceLayers.OrderBy(s => s, StringComparer.OrdinalIgnoreCase), $"{targetLayer}|{plan.modelCnt}|{plan.paperCnt}|{plan.blockCnt}|{plan.attrCnt}");
        if (dryRun)
        {
            var (token, expiresUtc) = _confirmationStore.Issue("bulk:layer_merge", meta.DocumentId, McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), planFp);
            return new { status = "dry_run", dry_run = true, action = "layer_merge", source_layers = sourceLayers, target_layer = targetLayer, model_entities = plan.modelCnt, paper_entities = plan.paperCnt, block_definition_entities = plan.blockCnt, attributes = plan.attrCnt, total_reassigned = plan.modelCnt + plan.paperCnt + plan.blockCnt + plan.attrCnt, plan_fingerprint = planFp, confirmation_token = token, expires_utc = expiresUtc.ToString("O") };
        }
        ValidateBulkConfirmationOrThrow("bulk:layer_merge", meta, body, confirmToken, planFp);
        (int modelCnt, int paperCnt, int blockCnt, int attrCnt) applied;
        var deletedLayers = new List<string>(); var skippedLayers = new List<string>();
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            EnsureLayerInTr(tr, db, lt, targetLayer, 7);
            if (!lt.Has(targetLayer)) throw new InvalidOperationException($"Không thể đảm bảo layer đích '{targetLayer}'.");
            if (tr.GetObject(db.Clayer, OpenMode.ForRead) is LayerTableRecord curLtr && sourceSet.Contains(curLtr.Name)) db.Clayer = lt[targetLayer];
            applied = TraverseMergeTargets(tr, db, sourceSet, targetLayer);
            var idCol = new ObjectIdCollection(); var seenIds = new HashSet<ObjectId>();
            foreach (string src in sourceLayers)
                if (lt.Has(src) && lt[src] != db.Clayer && seenIds.Add(lt[src]) && tr.GetObject(lt[src], OpenMode.ForRead) is LayerTableRecord ltr && !ltr.IsDependent && !IsProtectedLayer(ltr.Name)) idCol.Add(lt[src]);
            if (idCol.Count > 0) { db.Purge(idCol); foreach (ObjectId pid in idCol) if (tr.GetObject(pid, OpenMode.ForWrite) is LayerTableRecord ltr && !ltr.IsErased) { deletedLayers.Add(ltr.Name); ltr.Erase(); } }
            var deletedSet = new HashSet<string>(deletedLayers, StringComparer.OrdinalIgnoreCase);
            foreach (string src in sourceLayers) if (!deletedSet.Contains(src)) skippedLayers.Add(src);
            tr.Commit();
        }
        doc.Editor.Regen();
        return new { status = "success", action = "layer_merge", target_layer = targetLayer, reassigned_entities = applied.modelCnt + applied.paperCnt, reassigned_block_entities = applied.blockCnt, reassigned_attributes = applied.attrCnt, deleted_layers = deletedLayers, skipped_layers = skippedLayers, undo_recorded = false };
    }

    private static object ExecuteBulkDimensionTruth(Document doc, JsonElement root)
    {
        string space = NormalizeBulkSpace(GetStr(root, "space", "model"));
        double tolerance = GetDbl(root, "tolerance", 0.01); int maxIssues = GetInt(root, "max_issues", 200);
        var snapshots = new List<McpDimensionSnapshot>();
        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            Dictionary<string, BulkLayerFlags> layers = ReadLayerFlagsMap(tr, doc.Database);
            foreach (var (btr, spaceName) in EnumerateSpaceRecords(tr, doc.Database, space))
                foreach (ObjectId id in btr) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Dimension dim) snapshots.Add(BuildDimensionSnapshot(tr, dim, spaceName, layers));
            tr.Commit();
        }
        McpDimensionTruthReport r = McpDimensionTruthCore.Evaluate(snapshots, tolerance, maxIssues);
        return new { status = "success", action = "dimension_truth", document = doc.Name, space, tolerance = (!double.IsFinite(tolerance) || tolerance < 0) ? 0.01 : tolerance, total_dimensions = r.TotalDimensions, checked_count = r.CheckedCount, skipped_count = r.SkippedCount, issue_count = r.IssueCount, truncated = r.Truncated, issues_by_code = r.IssuesByCode, issues = r.Issues };
    }

    private static McpDimensionSnapshot BuildDimensionSnapshot(Transaction tr, Dimension dim, string spaceName, Dictionary<string, BulkLayerFlags> layers)
    {
        string dimType = "Other"; bool isLinear = false; double? geoVal = null;
        try
        {
            switch (dim)
            {
                case AlignedDimension ad: dimType = "Aligned"; isLinear = true; geoVal = ad.XLine1Point.DistanceTo(ad.XLine2Point); break;
                case RotatedDimension rd: dimType = "Rotated"; isLinear = true; Vector3d d = rd.XLine2Point - rd.XLine1Point; geoVal = Math.Abs(d.X * Math.Cos(rd.Rotation) + d.Y * Math.Sin(rd.Rotation)); break;
                case RadialDimension rad: dimType = "Radial"; isLinear = true; geoVal = rad.Center.DistanceTo(rad.ChordPoint); break;
                case DiametricDimension dia: dimType = "Diametric"; isLinear = true; geoVal = dia.ChordPoint.DistanceTo(dia.FarChordPoint); break;
                case LineAngularDimension2: case Point3AngularDimension: dimType = "Angular"; break;
                case OrdinateDimension: dimType = "Ordinate"; isLinear = true; break;
            }
        }
        catch { geoVal = null; }
        bool hasLayer = layers.TryGetValue(dim.Layer ?? "0", out BulkLayerFlags lf);
        double meas = double.NaN; try { meas = dim.Measurement; } catch { }
        double dimlfac = 1.0; try { dimlfac = dim.Dimlfac; } catch { }
        string? rawText = null; try { rawText = dim.DimensionText; } catch { }
        string? effText = null;
        try { if (!dim.DimBlockId.IsNull && !dim.DimBlockId.IsErased && tr.GetObject(dim.DimBlockId, OpenMode.ForRead) is BlockTableRecord btr) foreach (ObjectId id in btr) if (tr.GetObject(id, OpenMode.ForRead) is MText mt) { effText = !string.IsNullOrEmpty(mt.Contents) ? mt.Contents : mt.Text; break; } } catch { }
        return new McpDimensionSnapshot
        {
            Handle = dim.Handle.ToString(), DimType = dimType, Space = spaceName, Layer = dim.Layer ?? "0", LayerOff = hasLayer && lf.IsOff, LayerFrozen = hasLayer && lf.IsFrozen,
            LayerNotPlottable = hasLayer && !lf.IsPlottable, Measurement = meas, GeometricValue = geoVal, Dimlfac = dimlfac, RawTextOverride = rawText, EffectiveText = effText, IsLinearKind = isLinear
        };
    }

    private static (int Model, int Paper, int BlockDef, int Attr) TraverseMergeTargets(Transaction tr, Database db, HashSet<string> sourceSet, string? applyTarget)
    {
        int modelCnt = 0, paperCnt = 0, blockCnt = 0, attrCnt = 0;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead); ObjectId msId = bt[BlockTableRecord.ModelSpace];
        foreach (ObjectId btrId in bt)
        {
            if (tr.GetObject(btrId, OpenMode.ForRead) is not BlockTableRecord btr || btr.IsFromExternalReference || btr.IsDependent) continue;
            foreach (ObjectId entId in btr)
            {
                if (entId.IsNull || entId.IsErased || tr.GetObject(entId, OpenMode.ForRead) is not Entity ent) continue;
                if (sourceSet.Contains(ent.Layer))
                {
                    bool ok = true;
                    if (applyTarget != null) { try { if (tr.GetObject(entId, OpenMode.ForWrite, false, true) is Entity wEnt) wEnt.Layer = applyTarget; else ok = false; } catch { ok = false; } }
                    if (ok) { if (btrId == msId) modelCnt++; else if (btr.IsLayout) paperCnt++; else blockCnt++; }
                }
                if (ent is BlockReference br)
                    foreach (ObjectId attId in br.AttributeCollection)
                    {
                        if (attId.IsNull || attId.IsErased || tr.GetObject(attId, OpenMode.ForRead) is not AttributeReference att || !sourceSet.Contains(att.Layer)) continue;
                        if (applyTarget == null) { attrCnt++; continue; }
                        try { if (tr.GetObject(attId, OpenMode.ForWrite, false, true) is AttributeReference wAtt) { wAtt.Layer = applyTarget; attrCnt++; } } catch { }
                    }
            }
        }
        return (modelCnt, paperCnt, blockCnt, attrCnt);
    }

    private static List<(ObjectId Id, McpEntitySummaryItem Item)> ScanFilteredEntities(Database db, McpEntityFilterSpec filter)
    {
        var matched = new List<(ObjectId Id, McpEntitySummaryItem Item)>();
        using Transaction tr = db.TransactionManager.StartTransaction();
        Dictionary<string, BulkLayerFlags> layers = ReadLayerFlagsMap(tr, db);
        foreach (var (btr, spaceName) in EnumerateSpaceRecords(tr, db, filter.Space))
            foreach (ObjectId id in btr)
                if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Entity ent)
                { McpEntitySummaryItem item = BuildEntitySummary(tr, ent, spaceName, layers); if (filter.Matches(item)) matched.Add((id, item)); }
        tr.Commit();
        return matched;
    }

    private static Dictionary<string, BulkLayerFlags> ReadLayerFlagsMap(Transaction tr, Database db)
    {
        var map = new Dictionary<string, BulkLayerFlags>(StringComparer.OrdinalIgnoreCase);
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId lid in lt) if (tr.GetObject(lid, OpenMode.ForRead) is LayerTableRecord ltr) map[ltr.Name] = new BulkLayerFlags(ltr.IsLocked, ltr.IsOff, ltr.IsFrozen, ltr.IsPlottable);
        return map;
    }

    private static IEnumerable<(BlockTableRecord Btr, string SpaceName)> EnumerateSpaceRecords(Transaction tr, Database db, string space)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (space is "model" or "all") yield return ((BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead), "model");
        if (space is "paper" or "all" && tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead) is DBDictionary layoutDict)
        {
            var seen = new HashSet<ObjectId>();
            foreach (DBDictionaryEntry entry in layoutDict)
                if (tr.GetObject(entry.Value, OpenMode.ForRead) is Layout lo && !lo.ModelType && !lo.BlockTableRecordId.IsNull &&
                    seen.Add(lo.BlockTableRecordId) && tr.GetObject(lo.BlockTableRecordId, OpenMode.ForRead) is BlockTableRecord pbtr) yield return (pbtr, "paper");
        }
    }

    private static McpEntitySummaryItem BuildEntitySummary(Transaction tr, Entity ent, string spaceName, Dictionary<string, BulkLayerFlags> layers)
    {
        string typeName = ent.GetRXClass()?.DxfName ?? ""; if (string.IsNullOrWhiteSpace(typeName)) typeName = ent.GetType().Name.ToUpperInvariant();
        string layerName = ent.Layer ?? "0"; layers.TryGetValue(layerName, out BulkLayerFlags lf);
        string? blkName = null;
        if (ent is BlockReference br)
            try { blkName = tr.GetObject(br.IsDynamicBlock && !br.DynamicBlockTableRecord.IsNull ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead) is BlockTableRecord btr ? btr.Name : br.Name; } catch { blkName = br.Name; }
        string? textContent = ent switch
        {
            DBText dt => dt.TextString, MText mt => !string.IsNullOrEmpty(mt.Text) ? mt.Text : mt.Contents,
            Dimension d => !string.IsNullOrEmpty(d.DimensionText) ? d.DimensionText : d.Measurement.ToString("0.####", CultureInfo.InvariantCulture),
            MLeader ml when ml.ContentType == Autodesk.AutoCAD.DatabaseServices.ContentType.MTextContent => ml.MText?.Text, _ => null
        };
        double minX = 0, minY = 0, maxX = 0, maxY = 0; bool hasExt = false;
        try { Extents3d ext = ent.GeometricExtents; if (double.IsFinite(ext.MinPoint.X) && double.IsFinite(ext.MinPoint.Y) && double.IsFinite(ext.MaxPoint.X) && double.IsFinite(ext.MaxPoint.Y)) { minX = Math.Round(ext.MinPoint.X, 4); minY = Math.Round(ext.MinPoint.Y, 4); maxX = Math.Round(ext.MaxPoint.X, 4); maxY = Math.Round(ext.MaxPoint.Y, 4); hasExt = true; } } catch { }
        return new McpEntitySummaryItem
        {
            Handle = ent.Handle.ToString(), Type = typeName, Layer = layerName, Color = ent.ColorIndex, Linetype = ent.Linetype ?? "ByLayer", Lineweight = (int)ent.LineWeight,
            Space = spaceName, BlockName = blkName, TextContent = textContent, MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY, HasExtents = hasExt, IsOnLockedLayer = lf.IsLocked
        };
    }

    private static object ReadBulkCivilCountsSafe(Database db, Transaction tr)
    {
        int alignment = 0, surface = 0, corridor = 0, pipeNetwork = 0, parcel = 0, cogo = 0;
        try
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            alignment = cdoc.GetAlignmentIds().Count; surface = cdoc.GetSurfaceIds().Count; corridor = cdoc.CorridorCollection.Count; pipeNetwork = cdoc.GetPipeNetworkIds().Count;
            foreach (ObjectId sId in cdoc.GetSiteIds()) if (!sId.IsNull && !sId.IsErased && tr.GetObject(sId, OpenMode.ForRead) is CivilSite st) parcel += st.GetParcelIds().Count;
            try { cogo = (int)cdoc.CogoPoints.Count; } catch { }
        }
        catch { }
        return new { alignment, surface, corridor, pipe_network = pipeNetwork, parcel, cogo };
    }

    private static void EnsureLinetypeAvailableInTr(Transaction tr, Database db, string linetype)
    {
        if (string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase) || string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase)) return;
        var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
        if (ltt.Has(linetype)) return;
        try { db.LoadLineTypeFile(linetype, "acadiso.lin"); } catch { }
        if (ltt.Has(linetype)) return;
        try { db.LoadLineTypeFile(linetype, "acad.lin"); } catch { }
        if (!ltt.Has(linetype)) throw new ArgumentException($"Không tìm thấy kiểu nét (Linetype) '{linetype}' trong bản vẽ hoặc acadiso.lin/acad.lin.");
    }

    private static void ValidateBulkConfirmationOrThrow(string op, McpDocumentMeta meta, string body, string confirmToken, string planFp)
    {
        if (!RequireDestructiveConfirmation && string.IsNullOrWhiteSpace(confirmToken)) return;
        McpConfirmationCheck chk = _confirmationStore.ValidateAndConsume(confirmToken, op, meta.DocumentId, McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), planFp);
        if (chk.Ok) return;
        throw new McpHttpException(chk.State == McpConfirmationState.Missing ? 400 : 409,
            chk.State == McpConfirmationState.Missing ? "confirmation_required" : $"confirmation_{chk.State.ToString().ToLowerInvariant()}",
            chk.Message ?? "Mã xác nhận thao tác bulk không hợp lệ.",
            new Dictionary<string, object?> { ["confirmation_state"] = chk.State.ToString(), ["document_id"] = meta.DocumentId, ["revision"] = meta.Revision, ["nothing_ran"] = true });
    }

    private static McpEntityFilterSpec ParseBulkFilter(JsonElement root, bool allowEmpty) => McpEntityFilterSpec.Parse(root.TryGetProperty("where", out JsonElement w) ? w : default, root.TryGetProperty("space", out JsonElement sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null, allowEmpty);
    private static string ComputeBulkFingerprint(string tag, string docId, long rev, IEnumerable<string> keys, string extra) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{tag}|{docId}|{rev}|{string.Join(",", keys)}|{extra}"))).ToLowerInvariant();
    private static bool IsProtectedLayer(string name) => string.Equals(name, "0", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Defpoints", StringComparison.OrdinalIgnoreCase);
    private static void ValidateLayerSymbolNameOrThrow(string name) { try { SymbolUtilityServices.ValidateSymbolName(name, false); } catch (System.Exception ex) { throw new ArgumentException($"Tên layer '{name}' không hợp lệ: {ex.Message}"); } }
    private static string NormalizeBulkSpace(string raw) => string.IsNullOrWhiteSpace(raw) ? "model" : raw.Trim().ToLowerInvariant() is var s && s is "model" or "paper" or "all" ? s : throw new ArgumentException($"Giá trị 'space' không hợp lệ: '{raw}'. Chỉ chấp nhận: model, paper, all.");
    private static void IncrementCounter(Dictionary<string, int> dict, string key) => dict[key] = dict.TryGetValue(key, out int c) ? c + 1 : 1;

    private static List<string> ParseUniqueStringArray(JsonElement root, string prop)
    {
        var list = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array) return list;
        foreach (JsonElement item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new ArgumentException($"Phần tử trong '{prop}' phải là chuỗi.");
            string s = (item.GetString() ?? "").Trim(); if (!string.IsNullOrWhiteSpace(s) && seen.Add(s)) list.Add(s);
        }
        return list;
    }
}
