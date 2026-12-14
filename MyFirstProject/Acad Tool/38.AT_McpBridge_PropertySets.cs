// (C) Copyright 2026 by T27
// MCP Bridge — Đọc, gắn, cập nhật giá trị và sao chép định nghĩa Property Set (Autodesk.Aec.PropertyData)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static void ValidatePropertySetRequestOrThrow(string action, JsonElement root)
        {
            List<string> handles = ReadStringList(root, "handles");
            string psName = GetStr(root, "property_set", "");
            string entityType = GetStr(root, "entity_type", "");
            string layer = GetStr(root, "layer", "");
            string filterPs = GetStr(root, "filter_property_set", "");
            bool allModelSpace = GetBool(root, "all_modelspace", false);
            bool hasPerHandleValues = root.TryGetProperty("per_handle_values", out JsonElement phEl)
                && phEl.ValueKind == JsonValueKind.Object && phEl.EnumerateObject().Any();
            bool hasImportSource = !string.IsNullOrWhiteSpace(GetStr(root, "source_document", ""))
                || !string.IsNullOrWhiteSpace(GetStr(root, "source_file", ""));
            bool hasImportNames = ReadStringList(root, "property_set_names").Count > 0
                || ReadStringList(root, "schedule_style_names").Count > 0;

            McpContractValidationResult chk = McpBridgeContractCore.ValidatePropertySetActionSpec(
                action, handles, psName, entityType, layer, filterPs, allModelSpace,
                hasPerHandleValues, hasImportSource, hasImportNames);
            if (!chk.Ok)
                throw new ArgumentException(chk.ErrorMessage ?? $"Tham số Property Set không hợp lệ cho action '{action}'.");
        }

        private static object PsListDefinitions(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            string nameFilter = GetStr(root, "name", GetStr(root, "property_set", ""));
            bool includeUsage = GetBool(root, "include_usage", true);
            var defs = new List<object>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var dict = new DictionaryPropertySetDefinitions(db);
                foreach (ObjectId id in dict.Records)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is not PropertySetDefinition def) continue;
                    if (!string.IsNullOrWhiteSpace(nameFilter) &&
                        def.Name.IndexOf(nameFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    defs.Add(BuildPropertySetDefinitionSummary(id, def, includeUsage));
                }
                tr.Commit();
            }

            return new { status = "success", action = "list_definitions", document = doc.Name, count = defs.Count, definitions = defs };
        }

        private static Dictionary<string, object?> BuildPropertySetDefinitionSummary(
            ObjectId defId, PropertySetDefinition def, bool includeUsage)
        {
            var props = new List<object>();
            var warnings = new List<string>();
            for (int i = 0; i < def.Definitions.Count; i++)
            {
                PropertyDefinition pd = def.Definitions[i];
                string kind = pd is PropertyDefinitionFormula ? "formula" : (SafeGet(() => pd.Automatic, false) ? "automatic" : "manual");
                var p = new Dictionary<string, object?>
                {
                    ["name"] = pd.Name,
                    ["id"] = SafeGet(() => pd.Id, -1),
                    ["kind"] = kind,
                    ["data_type"] = SafeGet(() => pd.DataType.ToString(), "?"),
                    ["read_only"] = SafeGet(() => pd.IsReadOnly, false),
                    ["visible"] = SafeGet(() => pd.IsVisible, true),
                    ["default"] = JsonSafe(SafeGet<object?>(() => pd.DefaultData, null)),
                };
                if (pd is PropertyDefinitionFormula pf)
                {
                    string formula = SafeGet(() => pf.GetFormulaString(), SafeGet(() => pf.FormulaString, ""));
                    p["formula"] = formula;
                    warnings.AddRange(AnalyzeFormula(pd.Name, formula));
                }
                else if (kind == "automatic")
                {
                    p["automatic_sources"] = SafeGet(() => pd.GetAutomaticData().Select(DescribeObject).ToList(), new List<Dictionary<string, string>>());
                }
                props.Add(p);
            }

            var d = new Dictionary<string, object?>
            {
                ["name"] = def.Name,
                ["handle"] = def.Handle.ToString(),
                ["description"] = SafeGet(() => def.Description, ""),
                ["applies_to_all"] = SafeGet(() => def.AppliesToAll, false),
                ["applies_to"] = SafeGet(() => def.AppliesToFilter.Cast<string>().ToList(), new List<string>()),
                ["is_style_based"] = SafeGet(() => def.IsStyleBased, false),
                ["property_count"] = def.Definitions.Count,
                ["properties"] = props,
                ["warnings"] = warnings,
            };
            if (includeUsage)
                d["attached_count"] = SafeGet(() => PropertyDataServices.GetAllPropertySetsUsingDefinition(defId, false).Count, -1);
            return d;
        }

        private static List<string> AnalyzeFormula(string propName, string formula)
        {
            var w = new List<string>();
            if (string.IsNullOrWhiteSpace(formula)) return w;
            if (formula.IndexOf("ActiveDocument", StringComparison.OrdinalIgnoreCase) >= 0 &&
                formula.IndexOf("HandleToObject", StringComparison.OrdinalIgnoreCase) >= 0)
                w.Add($"[{propName}] Dùng ActiveDocument.HandleToObject: khi mở nhiều bản vẽ, giá trị sẽ sai/'--' nếu bản vẽ khác đang active lúc cập nhật.");
            Match m = Regex.Match(formula, @"AeccApplication\.(\d+\.\d+)", RegexOptions.IgnoreCase);
            if (m.Success)
                w.Add($"[{propName}] Ghi cứng phiên bản COM 'AeccApplication.{m.Groups[1].Value}': sẽ trả '--' khi nâng cấp Civil 3D.");
            if (formula.IndexOf("On Error Resume Next", StringComparison.OrdinalIgnoreCase) >= 0)
                w.Add($"[{propName}] 'On Error Resume Next' che mọi lỗi: chỉ thấy giá trị mặc định, không biết nguyên nhân.");
            return w;
        }

        private static object PsGetValues(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            string psFilter = GetStr(root, "property_set", "");
            int page = Math.Max(1, GetInt(root, "page", 1));
            int pageSize = Math.Clamp(GetInt(root, "page_size", 50), 1, 500);
            bool onlyWith = GetBool(root, "only_with_property_sets", true);
            var items = new List<object>();
            int total = 0;
            List<string> notFound;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                List<ObjectId> ids = PsResolveTargets(tr, db, root, out notFound, defaultAll: true);
                var defCache = new Dictionary<ObjectId, PropertySetDefinition?>();
                int skip = (page - 1) * pageSize;

                foreach (ObjectId id in ids)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not DBObject obj) continue;
                    var sets = new List<object>();
                    foreach (ObjectId psId in SafeGet(() => PropertyDataServices.GetPropertySets(obj), new ObjectIdCollection()))
                    {
                        if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;
                        PropertySetDefinition? def = GetCachedDef(tr, defCache, ps.PropertySetDefinition);
                        if (def == null) continue;
                        if (!string.IsNullOrWhiteSpace(psFilter) && !def.Name.Equals(psFilter, StringComparison.OrdinalIgnoreCase)) continue;
                        sets.Add(new { name = def.Name, values = ReadPropertySetValues(def, ps, obj) });
                    }
                    if (onlyWith && sets.Count == 0) continue;

                    total++;
                    if (total <= skip || items.Count >= pageSize) continue;
                    items.Add(new
                    {
                        handle = obj.Handle.ToString(),
                        dxf_name = id.ObjectClass.DxfName,
                        layer = (obj as Entity)?.Layer ?? "",
                        name = SafeGet(() => (string?)obj.GetType().GetProperty("Name")?.GetValue(obj), null),
                        property_sets = sets,
                    });
                }
                tr.Commit();
            }

            return new
            {
                status = "success",
                action = "get_values",
                document = doc.Name,
                total_matched = total,
                page,
                page_size = pageSize,
                total_pages = (int)Math.Ceiling(total / (double)pageSize),
                not_found_handles = notFound,
                entities = items,
            };
        }

        private static Dictionary<string, object?> ReadPropertySetValues(PropertySetDefinition def, PropertySet ps, DBObject obj)
        {
            var values = new Dictionary<string, object?>();
            var emptyPath = new ObjectIdCollection();
            for (int i = 0; i < def.Definitions.Count; i++)
            {
                PropertyDefinition pd = def.Definitions[i];
                int pid = SafeGet(() => ps.PropertyNameToId(pd.Name), -1);
                object? v = null;
                if (pid >= 0)
                {
                    v = SafeGet<object?>(() => def.GetValue(pid, obj, emptyPath), null);
                    if (v == null) v = SafeGet<object?>(() => ps.GetAt(pid), null);
                }
                values[pd.Name] = JsonSafe(v);
            }
            return values;
        }

        private static object PsAttachAndSet(Document doc, JsonElement root)
        {
            ValidatePropertySetRequestOrThrow("attach", root);
            Database db = doc.Database;
            string psName = GetStr(root, "property_set", "");
            bool dryRun = GetBool(root, "dry_run", false);
            bool updateSchedules = GetBool(root, "update_schedules", true);

            Dictionary<string, JsonElement> common = ReadValueMap(root, "values");
            Dictionary<string, Dictionary<string, JsonElement>> perHandle = ReadPerHandleValueMap(root);

            int attached = 0, alreadyAttached = 0, valuesSet = 0, scheduleUpdated = 0;
            var errors = new List<string>();
            var touched = new List<string>();
            List<string> notFound;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var dict = new DictionaryPropertySetDefinitions(db);
                if (!dict.Has(psName, tr))
                    throw new ArgumentException($"Bản vẽ không có định nghĩa Property Set '{psName}'. Dùng action 'import' để chép từ bản vẽ mẫu trước.");
                ObjectId defId = dict.GetAt(psName);
                var def = (PropertySetDefinition)tr.GetObject(defId, OpenMode.ForRead);

                List<ObjectId> ids = PsResolveTargets(tr, db, root, out notFound);
                foreach (string h in perHandle.Keys)
                {
                    if (TryGetIdFromHandle(db, h, out ObjectId hid) && !ids.Contains(hid)) ids.Add(hid);
                    else if (!TryGetIdFromHandle(db, h, out _)) notFound.Add(h);
                }
                if (ids.Count == 0)
                    throw new ArgumentException("Không có đối tượng đích: cần 'handles', 'per_handle_values' hoặc bộ lọc 'entity_type'/'layer'.");

                foreach (ObjectId id in ids)
                {
                    ApplyPropertySetToEntity(tr, id, defId, def, psName, dryRun, common, perHandle,
                        ref attached, ref alreadyAttached, ref valuesSet, errors, touched);
                }

                if (!dryRun && updateSchedules)
                    scheduleUpdated = RegenerateAllScheduleTables(tr, db, null, errors);
                tr.Commit();
            }

            return new
            {
                status = errors.Count == 0 ? "success" : "partial",
                action = "attach",
                document = doc.Name,
                property_set = psName,
                dry_run = dryRun,
                targets = touched.Count,
                attached,
                already_attached = alreadyAttached,
                values_set = valuesSet,
                schedule_tables_updated = scheduleUpdated,
                not_found_handles = notFound,
                errors,
                handles = touched.Take(200).ToList(),
            };
        }

        private static Dictionary<string, Dictionary<string, JsonElement>> ReadPerHandleValueMap(JsonElement root)
        {
            var perHandle = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("per_handle_values", out JsonElement phEl) && phEl.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty hp in phEl.EnumerateObject())
                {
                    var m = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                    if (hp.Value.ValueKind == JsonValueKind.Object)
                        foreach (JsonProperty vp in hp.Value.EnumerateObject()) m[vp.Name] = vp.Value.Clone();
                    perHandle[hp.Name.Trim().ToUpperInvariant()] = m;
                }
            }
            return perHandle;
        }

        private static void ApplyPropertySetToEntity(
            Transaction tr, ObjectId id, ObjectId defId, PropertySetDefinition def, string psName, bool dryRun,
            Dictionary<string, JsonElement> common, Dictionary<string, Dictionary<string, JsonElement>> perHandle,
            ref int attached, ref int alreadyAttached, ref int valuesSet, List<string> errors, List<string> touched)
        {
            string hStr = SafeGet(() => id.Handle.ToString(), "?");
            try
            {
                var obj = (DBObject)tr.GetObject(id, OpenMode.ForRead);
                ObjectId psId = SafeGet(() => PropertyDataServices.GetPropertySet(obj, defId), ObjectId.Null);
                if (psId.IsNull)
                {
                    if (dryRun) { attached++; touched.Add(hStr); return; }
                    obj.UpgradeOpen();
                    PropertyDataServices.AddPropertySet(obj, defId);
                    psId = PropertyDataServices.GetPropertySet(obj, defId);
                    if (psId.IsNull) { errors.Add($"{hStr}: không gắn được Property Set (kiểm tra 'Applies To' của định nghĩa)."); return; }
                    attached++;
                }
                else alreadyAttached++;

                var vals = new Dictionary<string, JsonElement>(common, StringComparer.OrdinalIgnoreCase);
                if (perHandle.TryGetValue(hStr.ToUpperInvariant(), out var hv))
                    foreach (var kv in hv) vals[kv.Key] = kv.Value;
                if (vals.Count == 0 || dryRun) { touched.Add(hStr); return; }

                var ps = (PropertySet)tr.GetObject(psId, OpenMode.ForWrite);
                foreach (var kv in vals)
                {
                    int idx = def.Definitions.IndexOf(kv.Key);
                    if (idx < 0) { errors.Add($"{hStr}: Property Set '{psName}' không có thuộc tính '{kv.Key}'."); continue; }
                    PropertyDefinition pd = def.Definitions[idx];
                    if (pd is PropertyDefinitionFormula || SafeGet(() => pd.Automatic, false))
                    {
                        errors.Add($"{hStr}: '{kv.Key}' là thuộc tính tự động/công thức, không gán tay được.");
                        continue;
                    }
                    int pid = ps.PropertyNameToId(pd.Name);
                    ps.SetAt(pid, ConvertJsonToAec(kv.Value, pd.DataType));
                    valuesSet++;
                }
                touched.Add(hStr);
            }
            catch (System.Exception ex)
            {
                errors.Add($"{hStr}: {ex.Message}");
            }
        }

        private static object PsImport(Document doc, JsonElement root)
        {
            ValidatePropertySetRequestOrThrow("import", root);
            Database targetDb = doc.Database;
            string srcName = GetStr(root, "source_document", "");
            string srcFile = GetStr(root, "source_file", "");
            List<string> psNames = ReadStringList(root, "property_set_names");
            List<string> styleNames = ReadStringList(root, "schedule_style_names");
            bool overwrite = GetBool(root, "overwrite", false);

            var imported = new List<string>();
            var skipped = new List<string>();
            var missing = new List<string>();
            (Document? srcDoc, Database srcDb, bool ownsSrcDb, string resolvedSource) = OpenImportSourceDatabase(doc, srcName, srcFile);
            try
            {
                using DocumentLock? srcLock = srcDoc?.LockDocument();
                (ObjectIdCollection psIds, ObjectIdCollection styIds) = CollectSourceAecIds(srcDb, psNames, styleNames, missing);
                HashSet<string> existedBefore = ReadExistingTargetAecKeys(targetDb, psNames, styleNames);
                CloneAecCollectionsToTarget(srcDb, targetDb, psIds, styIds, overwrite);
                VerifyImportedAecResults(targetDb, psNames, styleNames, existedBefore, overwrite, imported, skipped, missing);
            }
            finally
            {
                if (ownsSrcDb) srcDb.Dispose();
            }

            return new
            {
                status = missing.Count == 0 ? "success" : "partial",
                action = "import",
                document = doc.Name,
                source = resolvedSource,
                overwrite,
                imported,
                skipped_existing = skipped,
                missing,
            };
        }

        private static (Document? SrcDoc, Database SrcDb, bool OwnsSrcDb, string ResolvedSource)
            OpenImportSourceDatabase(Document doc, string srcName, string srcFile)
        {
            if (!string.IsNullOrWhiteSpace(srcName))
            {
                Document srcDoc = ResolveTargetDocument(srcName);
                if (srcDoc == doc) throw new ArgumentException("Bản vẽ nguồn trùng với bản vẽ đích.");
                return (srcDoc, srcDoc.Database, false, srcDoc.Name);
            }
            if (!string.IsNullOrWhiteSpace(srcFile))
            {
                McpPathValidationResult pathCheck = McpFilePolicy.ValidateInputPath(srcFile, new[] { ".dwg" }, GetAllowedFileRoots());
                if (!pathCheck.Ok)
                    throw new ArgumentException(pathCheck.ErrorMessage ?? $"Đường dẫn file nguồn không hợp lệ: {srcFile}");
                string normSrcFile = pathCheck.NormalizedPath;
                if (!File.Exists(normSrcFile))
                    throw new FileNotFoundException($"Không tìm thấy file nguồn: {normSrcFile}");
                var srcDb = new Database(false, true);
                srcDb.ReadDwgFile(normSrcFile, FileOpenMode.OpenForReadAndAllShare, true, "");
                srcDb.CloseInput(true);
                return (null, srcDb, true, normSrcFile);
            }
            throw new ArgumentException("Cần 'source_document' (tên bản vẽ đang mở) hoặc 'source_file' (đường dẫn .dwg).");
        }

        private static (ObjectIdCollection PsIds, ObjectIdCollection StyIds) CollectSourceAecIds(
            Database srcDb, List<string> psNames, List<string> styleNames, List<string> missing)
        {
            var psIds = new ObjectIdCollection();
            var styIds = new ObjectIdCollection();
            using Transaction str = srcDb.TransactionManager.StartTransaction();
            var srcPs = new DictionaryPropertySetDefinitions(srcDb);
            foreach (string n in psNames)
                if (srcPs.Has(n, str)) psIds.Add(srcPs.GetAt(n)); else missing.Add($"PropertySet:{n}");
            var srcSty = new DictionaryScheduleTableStyle(srcDb);
            foreach (string n in styleNames)
                if (srcSty.Has(n, str)) styIds.Add(srcSty.GetAt(n)); else missing.Add($"ScheduleStyle:{n}");
            str.Commit();
            return (psIds, styIds);
        }

        private static HashSet<string> ReadExistingTargetAecKeys(
            Database targetDb, List<string> psNames, List<string> styleNames)
        {
            var existedBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using Transaction ttr = targetDb.TransactionManager.StartTransaction();
            var tgtPs = new DictionaryPropertySetDefinitions(targetDb);
            var tgtSty = new DictionaryScheduleTableStyle(targetDb);
            foreach (string n in psNames) if (tgtPs.Has(n, ttr)) existedBefore.Add($"PropertySet:{n}");
            foreach (string n in styleNames) if (tgtSty.Has(n, ttr)) existedBefore.Add($"ScheduleStyle:{n}");
            ttr.Commit();
            return existedBefore;
        }

        private static void CloneAecCollectionsToTarget(
            Database srcDb, Database targetDb, ObjectIdCollection psIds, ObjectIdCollection styIds, bool overwrite)
        {
            DuplicateRecordCloning drc = overwrite ? DuplicateRecordCloning.Replace : DuplicateRecordCloning.Ignore;
            if (psIds.Count > 0)
                srcDb.WblockCloneObjects(psIds, EnsureAecDictionaryId(targetDb, true), new IdMapping(), drc, false);
            if (styIds.Count > 0)
                srcDb.WblockCloneObjects(styIds, EnsureAecDictionaryId(targetDb, false), new IdMapping(), drc, false);
        }

        private static void VerifyImportedAecResults(
            Database targetDb, List<string> psNames, List<string> styleNames, HashSet<string> existedBefore,
            bool overwrite, List<string> imported, List<string> skipped, List<string> missing)
        {
            using Transaction ttr = targetDb.TransactionManager.StartTransaction();
            var tgtPs2 = new DictionaryPropertySetDefinitions(targetDb);
            var tgtSty2 = new DictionaryScheduleTableStyle(targetDb);
            foreach (string n in psNames)
            {
                string key = $"PropertySet:{n}";
                if (missing.Contains(key)) continue;
                if (!tgtPs2.Has(n, ttr)) { missing.Add(key + " (chép thất bại)"); continue; }
                if (existedBefore.Contains(key) && !overwrite) skipped.Add(key); else imported.Add(key);
            }
            foreach (string n in styleNames)
            {
                string key = $"ScheduleStyle:{n}";
                if (missing.Contains(key)) continue;
                if (!tgtSty2.Has(n, ttr)) { missing.Add(key + " (chép thất bại)"); continue; }
                if (existedBefore.Contains(key) && !overwrite) skipped.Add(key); else imported.Add(key);
            }
            ttr.Commit();
        }

        private static ObjectId EnsureAecDictionaryId(Database db, bool propertySetDefs)
        {
            ObjectId id = propertySetDefs
                ? new DictionaryPropertySetDefinitions(db).DictionaryId
                : new DictionaryScheduleTableStyle(db).DictionaryId;
            if (!id.IsNull) return id;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                const string tmpName = "__MCP_TMP_INIT__";
                if (propertySetDefs)
                {
                    var dict = new DictionaryPropertySetDefinitions(db);
                    var tmp = new PropertySetDefinition();
                    tmp.SubSetDatabaseDefaults(db);
                    dict.AddNewRecord(tmpName, tmp);
                    tr.AddNewlyCreatedDBObject(tmp, true);
                    tmp.Erase();
                }
                else
                {
                    var dict = new DictionaryScheduleTableStyle(db);
                    var tmp = new ScheduleTableStyle();
                    tmp.SubSetDatabaseDefaults(db);
                    dict.AddNewRecord(tmpName, tmp);
                    tr.AddNewlyCreatedDBObject(tmp, true);
                    tmp.Erase();
                }
                tr.Commit();
            }
            id = propertySetDefs
                ? new DictionaryPropertySetDefinitions(db).DictionaryId
                : new DictionaryScheduleTableStyle(db).DictionaryId;
            if (id.IsNull) throw new InvalidOperationException("Không tạo được từ điển AEC trong bản vẽ đích.");
            return id;
        }
    }
}
