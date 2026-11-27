// (C) Copyright 2026 by T27
// MCP Bridge — Gói 4: Thao tác Corridor an toàn (corridor_split_region, corridor_merge_regions) & danh mục Subassembly (list_subassembly_catalog)
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Civil.Catalogs;
using MyFirstProject.Shared.Mcp;
using Baseline = Autodesk.Civil.DatabaseServices.Baseline;
using BaselineRegion = Autodesk.Civil.DatabaseServices.BaselineRegion;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;
using CorridorAlongCurveOption = Autodesk.Civil.CorridorAlongCurveOption;
using CorridorAlongOffsetTargetCurveOption = Autodesk.Civil.CorridorAlongOffsetTargetCurveOption;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private sealed record CorridorFreqSnap(double Tangents, CorridorAlongCurveOption CurveOpt, double ModCurves, double Curves, double Spirals, double ProfCurves, bool AtHGeo, bool AtSuper, bool AtPGeo, bool AtPHighLow, bool AtOffGeo, bool AdjOffStartEnd, CorridorAlongOffsetTargetCurveOption TargetCurveOpt, double ModTargetCurves, double TargetCurves);
    private sealed record CorridorTargetEntrySnap(string Group, string Sub, string Logical, SubassemblyLogicalNameType Type, SubassemblyTargetToOption ToOption, bool UseSameSide, List<ObjectId> TargetIds);
    private sealed record CorridorRegionSnapshot(McpCorridorRegionInfo Info, ObjectId AssemblyId, CorridorFreqSnap? Freq, double[] AdditionalStations, List<CorridorTargetEntrySnap> Targets);

    private static object ExecuteCivilCorridorSplitRegion(Document doc, JsonElement root, string body, bool dryRun, string confirmToken)
    {
        string corrName = GetStr(root, "corridor_name", "").Trim(), blName = GetStr(root, "baseline_name", "").Trim();
        string reqRegName = GetStr(root, "region_name", "").Trim(), reqNewName = GetStr(root, "new_region_name", "").Trim();
        bool rebuild = GetBool(root, "rebuild", true);
        if (string.IsNullOrWhiteSpace(corrName)) throw new ArgumentException("Thiếu tham số bắt buộc 'corridor_name'.");
        double splitStation = ParseRequiredFiniteDouble(root, "split_station");

        Database db = doc.Database;
        McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
        ObjectId corrId; string resolvedCorr, resolvedBl, targetRegName, newRegName;
        CorridorRegionSnapshot snap;

        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (Corridor corr, Baseline bl) = ResolveCorridorAndBaseline(tr, CivilDocument.GetCivilDocument(db), corrName, blName, OpenMode.ForRead);
            corrId = corr.ObjectId; resolvedCorr = corr.Name; resolvedBl = bl.Name;
            BaselineRegion reg = ResolveRegionForSplit(bl, reqRegName, splitStation);
            snap = CaptureRegionSnapshot(tr, reg);
            targetRegName = reg.Name;
            var existingNames = new HashSet<string>(bl.BaselineRegions.Cast<BaselineRegion>().Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(reqNewName))
            {
                if (existingNames.Contains(reqNewName)) throw new McpHttpException(409, "region_already_exists", $"Region '{reqNewName}' đã tồn tại trong Baseline '{bl.Name}'.", new() { ["nothing_ran"] = true });
                newRegName = reqNewName;
            }
            else newRegName = MakeUniqueRegionName(existingNames, $"{targetRegName}_Part2");
            tr.Commit();
        }

        McpCorridorOpValidationResult val = McpCivilEngineeringCore.ValidateCorridorSplitStation(snap.Info, splitStation);
        if (!val.Ok) throw new McpHttpException(val.ErrorCode == "unsupported_region_override" ? 409 : 400, val.ErrorCode, val.ErrorMessage ?? "Không thể tách phân đoạn Corridor.", new() { ["region"] = snap.Info, ["nothing_ran"] = true });

        string planFp = ComputeBulkFingerprint("civil:corridor_split_region", meta.DocumentId, meta.Revision, new[] { resolvedCorr, resolvedBl, targetRegName, newRegName },
            FormattableString.Invariant($"{snap.Info.StartStation:R}|{splitStation:R}|{snap.Info.EndStation:R}|{snap.Info.TargetsFingerprint}"));

        if (dryRun)
        {
            var (token, expiresUtc) = _confirmationStore.Issue("civil:corridor_split_region", meta.DocumentId, McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), planFp);
            return new
            {
                status = "dry_run", dry_run = true, action = "corridor_split_region", corridor_name = resolvedCorr, baseline_name = resolvedBl, rebuild, original_region = snap.Info,
                planned_regions = new object[]
                {
                    new { name = targetRegName, start_station = Math.Round(snap.Info.StartStation, 4), end_station = Math.Round(splitStation, 4), assembly_name = snap.Info.AssemblyName },
                    new { name = newRegName, start_station = Math.Round(splitStation, 4), end_station = Math.Round(snap.Info.EndStation, 4), assembly_name = snap.Info.AssemblyName }
                },
                plan_fingerprint = planFp, confirmation_token = token, expires_utc = expiresUtc.ToString("O")
            };
        }

        ValidateBulkConfirmationOrThrow("civil:corridor_split_region", meta, body, confirmToken, planFp);
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (Corridor corr, Baseline bl) = ResolveCorridorAndBaseline(tr, CivilDocument.GetCivilDocument(db), resolvedCorr, resolvedBl, OpenMode.ForWrite);
            BaselineRegion reg1 = FindExactRegion(bl, targetRegName);
            double origStart = reg1.StartStation, origEnd = reg1.EndStation;
            CorridorRegionSnapshot liveSnap = CaptureRegionSnapshot(tr, reg1);
            reg1.EndStation = splitStation;
            BaselineRegion reg2 = bl.BaselineRegions.Add(newRegName, liveSnap.AssemblyId, splitStation, origEnd);
            ApplyRegionSettings(reg2, liveSnap.Freq, liveSnap.Targets, liveSnap.AdditionalStations, splitStation, origEnd, clearStations: false);
            ApplyRegionSettings(reg1, liveSnap.Freq, liveSnap.Targets, liveSnap.AdditionalStations, origStart, splitStation, clearStations: true);
            if (rebuild) corr.Rebuild();
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        var (regionsAfter, outOfDate) = ReadBackBaselineRegions(db, corrId, resolvedBl);
        return new
        {
            status = "success", action = "corridor_split_region", corridor_name = resolvedCorr, baseline_name = resolvedBl,
            split_station = Math.Round(splitStation, 4), first_region = targetRegName, second_region = newRegName,
            rebuilt = rebuild, is_out_of_date = outOfDate, region_count = regionsAfter.Count, regions = regionsAfter, undo_recorded = false
        };
    }

    private static object ExecuteCivilCorridorMergeRegions(Document doc, JsonElement root, string body, bool dryRun, string confirmToken)
    {
        string corrName = GetStr(root, "corridor_name", "").Trim(), blName = GetStr(root, "baseline_name", "").Trim(), reqMergedName = GetStr(root, "merged_name", "").Trim();
        bool rebuild = GetBool(root, "rebuild", true);
        if (string.IsNullOrWhiteSpace(corrName)) throw new ArgumentException("Thiếu tham số bắt buộc 'corridor_name'.");
        List<string> regionNames = ParseUniqueStringArray(root, "region_names");
        if (regionNames.Count != 2) throw new ArgumentException("Tham số 'region_names' phải chứa đúng 2 tên Region khác nhau để gộp.");

        Database db = doc.Database;
        McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
        ObjectId corrId; string resolvedCorr, resolvedBl;
        CorridorRegionSnapshot snapA, snapB; HashSet<string> existingNames;

        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (Corridor corr, Baseline bl) = ResolveCorridorAndBaseline(tr, CivilDocument.GetCivilDocument(db), corrName, blName, OpenMode.ForRead);
            corrId = corr.ObjectId; resolvedCorr = corr.Name; resolvedBl = bl.Name;
            existingNames = new HashSet<string>(bl.BaselineRegions.Cast<BaselineRegion>().Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            snapA = CaptureRegionSnapshot(tr, FindExactRegion(bl, regionNames[0]));
            snapB = CaptureRegionSnapshot(tr, FindExactRegion(bl, regionNames[1]));
            tr.Commit();
        }

        McpCorridorOpValidationResult val = McpCivilEngineeringCore.ValidateCorridorMergeRegions(snapA.Info, snapB.Info);
        if (!val.Ok || val.First == null || val.Second == null)
        {
            int status = val.ErrorCode is "regions_not_adjacent" or "assembly_mismatch" or "incompatible_targets" or "unsupported_region_override" ? 409 : 400;
            throw new McpHttpException(status, val.ErrorCode, val.ErrorMessage ?? "Không thể gộp hai phân đoạn Corridor.", new() { ["first"] = val.First, ["second"] = val.Second, ["nothing_ran"] = true });
        }

        CorridorRegionSnapshot firstSnap = string.Equals(snapA.Info.Name, val.First.Name, StringComparison.OrdinalIgnoreCase) ? snapA : snapB;
        CorridorRegionSnapshot secondSnap = ReferenceEquals(firstSnap, snapA) ? snapB : snapA;
        string finalName = string.IsNullOrWhiteSpace(reqMergedName) ? firstSnap.Info.Name : reqMergedName;
        if (!string.Equals(finalName, firstSnap.Info.Name, StringComparison.OrdinalIgnoreCase) && !string.Equals(finalName, secondSnap.Info.Name, StringComparison.OrdinalIgnoreCase) && existingNames.Contains(finalName))
            throw new McpHttpException(409, "region_already_exists", $"Tên Region sau khi gộp '{finalName}' đã tồn tại trong Baseline '{resolvedBl}'.", new() { ["nothing_ran"] = true });

        string planFp = ComputeBulkFingerprint("civil:corridor_merge_regions", meta.DocumentId, meta.Revision, new[] { resolvedCorr, resolvedBl, firstSnap.Info.Name, secondSnap.Info.Name, finalName },
            FormattableString.Invariant($"{firstSnap.Info.StartStation:R}|{secondSnap.Info.EndStation:R}|{firstSnap.Info.TargetsFingerprint}"));

        if (dryRun)
        {
            var (token, expiresUtc) = _confirmationStore.Issue("civil:corridor_merge_regions", meta.DocumentId, McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), planFp);
            return new
            {
                status = "dry_run", dry_run = true, action = "corridor_merge_regions", corridor_name = resolvedCorr, baseline_name = resolvedBl, rebuild,
                first_region = firstSnap.Info, second_region = secondSnap.Info,
                planned_merged_region = new { name = finalName, start_station = Math.Round(firstSnap.Info.StartStation, 4), end_station = Math.Round(secondSnap.Info.EndStation, 4), assembly_name = firstSnap.Info.AssemblyName },
                plan_fingerprint = planFp, confirmation_token = token, expires_utc = expiresUtc.ToString("O")
            };
        }

        ValidateBulkConfirmationOrThrow("civil:corridor_merge_regions", meta, body, confirmToken, planFp);
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (Corridor corr, Baseline bl) = ResolveCorridorAndBaseline(tr, CivilDocument.GetCivilDocument(db), resolvedCorr, resolvedBl, OpenMode.ForWrite);
            BaselineRegion firstReg = FindExactRegion(bl, firstSnap.Info.Name), secondReg = FindExactRegion(bl, secondSnap.Info.Name);
            CorridorRegionSnapshot liveFirst = CaptureRegionSnapshot(tr, firstReg), liveSecond = CaptureRegionSnapshot(tr, secondReg);
            double mergedStart = firstReg.StartStation, mergedEnd = secondReg.EndStation;
            double[] mergedStations = liveFirst.AdditionalStations.Concat(liveSecond.AdditionalStations).ToArray();
            bl.BaselineRegions.Remove(secondReg);
            firstReg.EndStation = mergedEnd;
            if (!string.Equals(firstReg.Name, finalName, StringComparison.Ordinal)) firstReg.Name = finalName;
            ApplyRegionSettings(firstReg, liveFirst.Freq, liveFirst.Targets, mergedStations, mergedStart, mergedEnd, clearStations: true);
            if (rebuild) corr.Rebuild();
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        var (regionsAfter, outOfDate) = ReadBackBaselineRegions(db, corrId, resolvedBl);
        return new
        {
            status = "success", action = "corridor_merge_regions", corridor_name = resolvedCorr, baseline_name = resolvedBl,
            merged_region = finalName, removed_region = secondSnap.Info.Name,
            start_station = Math.Round(firstSnap.Info.StartStation, 4), end_station = Math.Round(secondSnap.Info.EndStation, 4),
            rebuilt = rebuild, is_out_of_date = outOfDate, region_count = regionsAfter.Count, regions = regionsAfter, undo_recorded = false
        };
    }

    private static object ExecuteCivilListSubassemblyCatalog(JsonElement root)
    {
        string rawRoot = GetStr(root, "catalog_root", "").Trim(), query = GetStr(root, "query", "").Trim();
        string kind = GetStr(root, "kind", "").Trim().ToUpperInvariant(), family = GetStr(root, "family", "").Trim();
        bool includeParams = GetBool(root, "include_parameters", false);
        int offset = GetInt(root, "offset", 0), limit = GetInt(root, "limit", 50);

        if (!string.IsNullOrEmpty(kind) && kind is not ("PKT" or "ATC"))
            throw new McpHttpException(400, "invalid_kind", $"Giá trị kind '{kind}' không hợp lệ; chỉ hỗ trợ 'PKT', 'ATC' hoặc rỗng.", new() { ["nothing_ran"] = true });
        if (!string.IsNullOrEmpty(family) && !family.Equals("Metric", StringComparison.OrdinalIgnoreCase) && !family.Equals("Imperial", StringComparison.OrdinalIgnoreCase))
            throw new McpHttpException(400, "invalid_family", $"Giá trị family '{family}' không hợp lệ; chỉ hỗ trợ 'Metric', 'Imperial' hoặc rỗng.", new() { ["nothing_ran"] = true });

        string catalogRoot = ResolveCatalogRootOrThrow(rawRoot);
        CatalogSnapshot snap = CatalogReader.Load(catalogRoot);
        List<CatalogEntry> matched = snap.Entries
            .Where(e => (string.IsNullOrEmpty(kind) || string.Equals(e.Kind, kind, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrEmpty(family) || string.Equals(e.Family, family, StringComparison.OrdinalIgnoreCase)) && e.Matches(query))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();

        McpPageSlice<CatalogEntry> page = McpPagingHelper.Slice(matched, offset, limit, 200);
        var entries = new List<object>(page.Items.Count);
        foreach (CatalogEntry e in page.Items)
        {
            string toolId = e.ToolId == Guid.Empty ? "" : e.ToolId.ToString();
            entries.Add(includeParams
                ? (object)new { name = e.Name, kind = e.Kind, family = e.Family, units = e.Units, unit_mismatch = e.UnitMismatch, description = e.Description, class_name = e.ClassName, assembly_name = e.AssemblyName, source = e.Source, member = e.Member, tool_id = toolId, parameter_count = e.Parameters.Count, parameters = e.Parameters.Select(p => new { name = p.Name, label = p.Label, data_type = p.DataType, default_value = p.DefaultValue, description = p.Description, choices = p.Choices }).ToList() }
                : new { name = e.Name, kind = e.Kind, family = e.Family, units = e.Units, unit_mismatch = e.UnitMismatch, description = e.Description, class_name = e.ClassName, assembly_name = e.AssemblyName, source = e.Source, member = e.Member, tool_id = toolId, parameter_count = e.Parameters.Count });
        }

        return new
        {
            status = "success", action = "list_subassembly_catalog", catalog_root = catalogRoot,
            total_entries = snap.Entries.Count, matched_count = page.Total, returned_count = page.Items.Count,
            offset = page.Offset, limit = page.Limit, truncated = page.Truncated, next_offset = page.NextOffset,
            code_count = snap.Codes.Count, warnings = snap.Warnings, entries
        };
    }

    private static (Corridor Corr, Baseline Bl) ResolveCorridorAndBaseline(Transaction tr, CivilDocument cdoc, string corrName, string blName, OpenMode mode)
    {
        var corrs = new List<Corridor>();
        foreach (ObjectId id in cdoc.CorridorCollection) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Corridor c) corrs.Add(c);
        McpResolveResult<Corridor> cRes = McpNameResolver.Resolve(corrs, c => c.Name, null, corrName, true, false, "Corridor");
        if (!cRes.Ok || cRes.Value == null)
            throw new McpHttpException(cRes.Status == McpResolveStatus.Ambiguous ? 409 : 404, cRes.Status == McpResolveStatus.Ambiguous ? "ambiguous_corridor" : "corridor_not_found",
                cRes.ErrorMessage ?? $"Không tìm thấy Corridor '{corrName}'.", new() { ["candidates"] = cRes.Candidates, ["nothing_ran"] = true });

        if (mode == OpenMode.ForWrite) cRes.Value.UpgradeOpen();
        var bls = cRes.Value.Baselines.Cast<Baseline>().ToList();
        if (bls.Count == 0) throw new McpHttpException(404, "baseline_not_found", $"Corridor '{cRes.Value.Name}' không có Baseline nào.", new() { ["nothing_ran"] = true });
        if (string.IsNullOrWhiteSpace(blName))
        {
            if (bls.Count == 1) return (cRes.Value, bls[0]);
            throw new McpHttpException(409, "ambiguous_baseline", $"Corridor '{cRes.Value.Name}' có {bls.Count} Baseline; hãy chỉ định 'baseline_name'.", new() { ["candidates"] = bls.Select(b => b.Name).ToList(), ["nothing_ran"] = true });
        }
        McpResolveResult<Baseline> bRes = McpNameResolver.Resolve(bls, b => b.Name, null, blName, true, false, "Baseline");
        if (!bRes.Ok || bRes.Value == null)
            throw new McpHttpException(bRes.Status == McpResolveStatus.Ambiguous ? 409 : 404, bRes.Status == McpResolveStatus.Ambiguous ? "ambiguous_baseline" : "baseline_not_found",
                bRes.ErrorMessage ?? $"Không tìm thấy Baseline '{blName}'.", new() { ["candidates"] = bRes.Candidates, ["nothing_ran"] = true });
        return (cRes.Value, bRes.Value);
    }

    private static BaselineRegion ResolveRegionForSplit(Baseline bl, string reqRegName, double splitStation)
    {
        if (!string.IsNullOrWhiteSpace(reqRegName)) return FindExactRegion(bl, reqRegName);
        var hits = bl.BaselineRegions.Cast<BaselineRegion>().Where(r => r.StartStation < splitStation && splitStation < r.EndStation).ToList();
        if (hits.Count == 1) return hits[0];
        if (hits.Count > 1) throw new McpHttpException(409, "ambiguous_region", $"Có {hits.Count} Region chứa lý trình {splitStation:F3}; hãy chỉ định 'region_name'.", new() { ["candidates"] = hits.Select(r => r.Name).ToList(), ["nothing_ran"] = true });
        throw new McpHttpException(404, "region_not_found", $"Không tìm thấy Region nào trong Baseline '{bl.Name}' chứa lý trình {splitStation:F3}.", new() { ["candidates"] = bl.BaselineRegions.Cast<BaselineRegion>().Select(r => r.Name).ToList(), ["nothing_ran"] = true });
    }

    private static BaselineRegion FindExactRegion(Baseline bl, string name)
    {
        McpResolveResult<BaselineRegion> res = McpNameResolver.Resolve(bl.BaselineRegions.Cast<BaselineRegion>().ToList(), r => r.Name, null, name, true, false, "BaselineRegion");
        if (!res.Ok || res.Value == null) throw new McpHttpException(res.Status == McpResolveStatus.Ambiguous ? 409 : 404, res.Status == McpResolveStatus.Ambiguous ? "ambiguous_region" : "region_not_found",
            res.ErrorMessage ?? $"Không tìm thấy Region '{name}'.", new() { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
        return res.Value;
    }

    private static CorridorRegionSnapshot CaptureRegionSnapshot(Transaction tr, BaselineRegion reg)
    {
        string asmName = (!reg.AssemblyId.IsNull && !reg.AssemblyId.IsErased && tr.GetObject(reg.AssemblyId, OpenMode.ForRead) is CivilAssembly asm) ? asm.Name : "";
        bool hasOff = SafeGet(() => reg.OffsetBaselines.Count > 0, false);
        int overCnt = SafeGet(() => reg.GetOverriddenStations()?.Length ?? 0, 0);
        string? reason = hasOff ? "Vùng có OffsetBaseline phụ thuộc" : (overCnt > 0 ? $"Vùng có {overCnt} station override thủ công" : null);

        var targets = new List<CorridorTargetEntrySnap>(); var fpParts = new List<string>();
        try
        {
            if (reg.GetTargets() is SubassemblyTargetInfoCollection tCol)
                foreach (SubassemblyTargetInfo ti in tCol)
                {
                    var ids = new List<ObjectId>(); var handles = new List<string>();
                    if (ti.TargetIds != null) foreach (ObjectId tid in ti.TargetIds) if (!tid.IsNull && tid.IsValid && !tid.IsErased) { ids.Add(tid); handles.Add(tid.Handle.ToString()); }
                    handles.Sort(StringComparer.Ordinal);
                    string grp = ti.AssemblyGroupName ?? "", sub = ti.SubassemblyName ?? "", log = ti.LogicalName ?? "";
                    SubassemblyTargetToOption toOpt = SafeGet(() => ti.TargetToOption, SubassemblyTargetToOption.Nearest);
                    bool sameSide = SafeGet(() => ti.UseSameSideTarget, false);
                    targets.Add(new(grp, sub, log, ti.TargetType, toOpt, sameSide, ids));
                    fpParts.Add($"{grp}|{sub}|{log}|{(int)ti.TargetType}|{(int)toOpt}|{(sameSide ? 1 : 0)}|{string.Join(",", handles)}");
                }
        }
        catch { }
        fpParts.Sort(StringComparer.Ordinal);
        string fp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(";", fpParts)))).ToLowerInvariant();

        CorridorFreqSnap? freq = null;
        try
        {
            if (reg.AppliedAssemblySetting is AppliedAssemblySetting s)
                freq = new(s.FrequencyAlongTangents, s.CorridorAlongCurvesOption, s.MODAlongCurves, s.FrequencyAlongCurves, s.FrequencyAlongSpirals, s.FrequencyAlongProfileCurves,
                    s.AppliedAtHorizontalGeometryPoints, s.AppliedAtSuperelevationCriticalPoints, s.AppliedAtProfileGeometryPoints, s.AppliedAtProfileHighLowPoints,
                    s.AppliedAtOffsetTargetGeometryPoints, s.AppliedAdjacentToOffsetTargetStartEnd, s.TargetCurveOption, s.MODAlongTargetCurves, s.FrequencyAlongTargetCurves);
        }
        catch { }

        double[] addStas = SafeGet(() => reg.AdditionalStations(), Array.Empty<double>()) ?? Array.Empty<double>();
        return new(new McpCorridorRegionInfo(reg.Name, reg.StartStation, reg.EndStation, asmName, fp, hasOff || overCnt > 0, reason), reg.AssemblyId, freq, addStas, targets);
    }

    private static void ApplyRegionSettings(BaselineRegion reg, CorridorFreqSnap? freq, List<CorridorTargetEntrySnap> targets, double[] stations, double minSta, double maxSta, bool clearStations)
    {
        if (freq != null && reg.AppliedAssemblySetting is AppliedAssemblySetting s)
        {
            try
            {
                s.FrequencyAlongTangents = freq.Tangents; s.CorridorAlongCurvesOption = freq.CurveOpt; s.MODAlongCurves = freq.ModCurves; s.FrequencyAlongCurves = freq.Curves;
                s.FrequencyAlongSpirals = freq.Spirals; s.FrequencyAlongProfileCurves = freq.ProfCurves; s.AppliedAtHorizontalGeometryPoints = freq.AtHGeo;
                s.AppliedAtSuperelevationCriticalPoints = freq.AtSuper; s.AppliedAtProfileGeometryPoints = freq.AtPGeo; s.AppliedAtProfileHighLowPoints = freq.AtPHighLow;
                s.AppliedAtOffsetTargetGeometryPoints = freq.AtOffGeo; s.AppliedAdjacentToOffsetTargetStartEnd = freq.AdjOffStartEnd;
                s.TargetCurveOption = freq.TargetCurveOpt; s.MODAlongTargetCurves = freq.ModTargetCurves; s.FrequencyAlongTargetCurves = freq.TargetCurves;
            }
            catch { }
        }
        if (targets.Count > 0)
        {
            try
            {
                SubassemblyTargetInfoCollection dst = reg.GetTargets();
                var map = targets.GroupBy(t => $"{t.Group}|{t.Sub}|{t.Logical}", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < dst.Count; i++)
                {
                    SubassemblyTargetInfo ti = dst[i];
                    CorridorTargetEntrySnap? src = map.TryGetValue($"{ti.AssemblyGroupName ?? ""}|{ti.SubassemblyName ?? ""}|{ti.LogicalName ?? ""}", out CorridorTargetEntrySnap? byKey) ? byKey : (i < targets.Count ? targets[i] : null);
                    if (src == null) continue;
                    var col = new ObjectIdCollection();
                    foreach (ObjectId tid in src.TargetIds) if (!tid.IsNull && tid.IsValid && !tid.IsErased) col.Add(tid);
                    ti.TargetIds = col;
                    try { ti.TargetToOption = src.ToOption; } catch { }
                    try { ti.UseSameSideTarget = src.UseSameSide; } catch { }
                }
                reg.SetTargets(dst);
            }
            catch { }
        }
        if (clearStations) { try { reg.ClearAdditionalStations(); } catch { } }
        double? prev = null;
        foreach (double st in stations.Where(v => double.IsFinite(v) && v > minSta + 1e-6 && v < maxSta - 1e-6).OrderBy(v => v))
        {
            if (prev.HasValue && Math.Abs(st - prev.Value) <= 1e-6) continue;
            try { reg.AddStation(st, "MCP"); prev = st; } catch { }
        }
    }

    private static (List<object> Regions, bool IsOutOfDate) ReadBackBaselineRegions(Database db, ObjectId corrId, string blName)
    {
        var list = new List<object>(); bool outOfDate = false;
        using Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(corrId, OpenMode.ForRead) is Corridor corr)
        {
            outOfDate = SafeGet(() => corr.IsOutOfDate, false);
            if (corr.Baselines.Cast<Baseline>().FirstOrDefault(b => string.Equals(b.Name, blName, StringComparison.OrdinalIgnoreCase)) is Baseline bl)
                foreach (BaselineRegion r in bl.BaselineRegions)
                {
                    string asmName = (!r.AssemblyId.IsNull && !r.AssemblyId.IsErased && tr.GetObject(r.AssemblyId, OpenMode.ForRead) is CivilAssembly a) ? a.Name : "";
                    list.Add(new { name = r.Name, assembly_name = asmName, start_station = Math.Round(r.StartStation, 4), end_station = Math.Round(r.EndStation, 4), additional_station_count = SafeGet(() => r.AdditionalStations()?.Length ?? 0, 0) });
                }
        }
        tr.Commit();
        return (list, outOfDate);
    }

    private static string MakeUniqueRegionName(HashSet<string> existing, string baseName)
    {
        if (!existing.Contains(baseName)) return baseName;
        for (int i = 1; i < 10000; i++) { string cand = $"{baseName}_{i}"; if (!existing.Contains(cand)) return cand; }
        return $"{baseName}_{Guid.NewGuid():N}"[..32];
    }

    private static string ResolveCatalogRootOrThrow(string rawRoot, [CallerFilePath] string sourceFile = "")
    {
        if (!string.IsNullOrWhiteSpace(rawRoot))
        {
            foreach (char ch in rawRoot) if (ch < 0x20) throw new McpHttpException(400, "invalid_catalog_root", "Đường dẫn catalog_root chứa ký tự điều khiển.", new() { ["nothing_ran"] = true });
            int colon = rawRoot.IndexOf(':');
            if (colon >= 0 && (!(colon == 1 && char.IsLetter(rawRoot[0])) || rawRoot.IndexOf(':', 2) >= 0))
                throw new McpHttpException(400, "invalid_catalog_root", $"Đường dẫn catalog_root chứa dấu ':' (ADS) không hợp lệ: '{rawRoot}'.", new() { ["nothing_ran"] = true });
            string full;
            try { full = Path.GetFullPath(rawRoot); } catch (System.Exception ex) { throw new McpHttpException(400, "invalid_catalog_root", $"Đường dẫn catalog_root không hợp lệ: {ex.Message}", new() { ["nothing_ran"] = true }); }
            IReadOnlyList<string> allowed = GetAllowedFileRoots();
            string fullWithSep = full.EndsWith(Path.DirectorySeparatorChar) || full.EndsWith(Path.AltDirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
            if (allowed.Count > 0 && !allowed.Any(r => fullWithSep.StartsWith(r, StringComparison.OrdinalIgnoreCase))) throw new McpHttpException(400, "invalid_catalog_root", $"catalog_root '{full}' nằm ngoài AUTOCAD_MCP_ALLOWED_PATHS.", new() { ["nothing_ran"] = true });
            if (allowed.Count == 0 && full.StartsWith(@"\\", StringComparison.Ordinal)) throw new McpHttpException(400, "invalid_catalog_root", $"Từ chối đường dẫn mạng UNC '{full}' cho catalog_root.", new() { ["nothing_ran"] = true });
            if (!Directory.Exists(full)) throw new McpHttpException(404, "catalog_root_not_found", $"Không tìm thấy thư mục catalog_root: '{full}'.", new() { ["nothing_ran"] = true });
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new McpHttpException(400, "invalid_catalog_root", $"Từ chối catalog_root là liên kết (reparse point): '{full}'.", new() { ["nothing_ran"] = true });
            return full;
        }
        var probes = new List<string> { @"C:\ProgramData\Autodesk\C3D 2027\enu", @"C:\ProgramData\Autodesk\C3D 2026\enu", @"C:\ProgramData\Autodesk\C3D 2025\enu" };
        foreach (string start in new[] { Path.GetDirectoryName(sourceFile) ?? "", Environment.CurrentDirectory })
            for (string? dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                if (File.Exists(Path.Combine(dir, "MyFirstProject.sln"))) { probes.Add(Path.Combine(dir, "External", "Autodesk", "C3D2027", "enu")); break; }
        foreach (string cand in probes) if (Directory.Exists(cand)) return Path.GetFullPath(cand);
        throw new McpHttpException(404, "catalog_root_not_found", $"Không tìm thấy thư mục Subassembly catalog trong các vị trí chuẩn: [{string.Join(", ", probes)}].", new() { ["nothing_ran"] = true });
    }
}
