using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.Civil.DatabaseServices;

using AcadErrorStatus = Autodesk.AutoCAD.Runtime.ErrorStatus;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace Civil3DCsharp
{
    public partial class CTC_Xuat_Solid_Tu_Corridor_Commands
    {
        private static void ExportCorridorSolidsSafe(
            Corridor corridor, ExportCorridorSolidsParams solidsParams, Database targetDb)
        {
            try
            {
                corridor.ExportSolids(solidsParams, targetDb);
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex) when (ex.ErrorStatus == AcadErrorStatus.NotOpenForWrite)
            {
                if (!corridor.IsWriteEnabled)
                {
                    corridor.UpgradeOpen();
                }
                corridor.ExportSolids(solidsParams, targetDb);
            }
        }

        private static bool IsFileOpenInAutoCad(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            try
            {
                string fullTarget = Path.GetFullPath(filePath);
                foreach (Document openDoc in Application.DocumentManager)
                {
                    string openPath = openDoc?.Database?.Filename ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(openPath) &&
                        string.Equals(Path.GetFullPath(openPath), fullTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void SetDatabaseUnitsToMeters(Database targetDb)
        {
            if (targetDb == null) return;

            try
            {
                targetDb.Insunits = UnitsValue.Meters;
                targetDb.Measurement = MeasurementValue.Metric;
                targetDb.Lunits = 2;
            }
            catch { }

            try
            {
                using Transaction trUnit = targetDb.TransactionManager.StartTransaction();
                ObjectId setupId = Autodesk.Aec.ApplicationServices.DrawingSetupVariables.GetInstance(targetDb, true);
                if (!setupId.IsNull && setupId.IsValid &&
                    trUnit.GetObject(setupId, OpenMode.ForWrite) is Autodesk.Aec.ApplicationServices.DrawingSetupVariables setupVars)
                {
                    setupVars.LinearUnit = Autodesk.Aec.BuiltInUnit.Meter;
                    setupVars.AreaDisplayUnit = Autodesk.Aec.BuiltInUnit.SquareMeters;
                    setupVars.VolumeDisplayUnit = Autodesk.Aec.BuiltInUnit.CubicMeter;
                    setupVars.CurrentDimUnit = Autodesk.Aec.BuiltInUnit.Meter;
                }
                trUnit.Commit();
            }
            catch { }

            try
            {
                var civilDoc = Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(targetDb);
                if (civilDoc != null)
                {
                    civilDoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits = Autodesk.Civil.Settings.DrawingUnitType.Meters;
                }
            }
            catch { }
        }

        private static HashSet<ObjectId> CapturePropertySetDefinitionIds(Database db)
        {
            var result = new HashSet<ObjectId>();
            try
            {
                var propSetDefs = new DictionaryPropertySetDefinitions(db);
                ObjectIdCollection recs = propSetDefs.Records;
                if (recs != null)
                {
                    foreach (ObjectId id in recs)
                    {
                        if (id.IsValid && !id.IsErased) result.Add(id);
                    }
                }
            }
            catch { }
            return result;
        }

        private static void CleanAllPropertySetsInDatabase(Database db, bool purgeDefinitions)
        {
            try
            {
                using Transaction tr = db.TransactionManager.StartTransaction();
                if (tr.GetObject(db.BlockTableId, OpenMode.ForRead) is BlockTable bt &&
                    tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) is BlockTableRecord ms)
                {
                    foreach (ObjectId entId in ms)
                    {
                        if (!entId.IsValid || entId.IsErased) continue;
                        if (tr.GetObject(entId, OpenMode.ForWrite) is CadEntity ent)
                        {
                            RemoveAllPropertySetsFromEntity(ent, tr);
                        }
                    }
                }

                if (purgeDefinitions)
                {
                    PurgeCorridorPropertySetDefinitionsInNewDb(db, tr);
                }

                tr.Commit();
            }
            catch { }
        }

        private static void RemoveAllPropertySetsFromEntity(CadEntity ent, Transaction tr)
        {
            if (ent == null || ent.IsErased) return;

            try
            {
                ObjectIdCollection psetIds = PropertyDataServices.GetPropertySets(ent);
                if (psetIds != null && psetIds.Count > 0)
                {
                    foreach (ObjectId psId in psetIds)
                    {
                        if (!psId.IsValid || psId.IsErased) continue;
                        try
                        {
                            if (tr.GetObject(psId, OpenMode.ForWrite) is DBObject pset && !pset.IsErased)
                                pset.Erase(true);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            try
            {
                ObjectId extDictId = ent.ExtensionDictionary;
                if (extDictId.IsValid && !extDictId.IsErased &&
                    tr.GetObject(extDictId, OpenMode.ForWrite) is DBDictionary extDict && !extDict.IsErased)
                {
                    var keysToRemove = new List<string>();
                    foreach (DBDictionaryEntry entry in extDict)
                    {
                        string keyUpper = entry.Key.ToUpperInvariant();
                        if (keyUpper.Contains("PROPERTY") || keyUpper.Contains("AEC") || keyUpper.Contains("CORRIDOR"))
                        {
                            keysToRemove.Add(entry.Key);
                        }
                    }

                    foreach (string key in keysToRemove)
                    {
                        try
                        {
                            ObjectId entryId = extDict.GetAt(key);
                            if (entryId.IsValid && !entryId.IsErased &&
                                tr.GetObject(entryId, OpenMode.ForWrite) is DBObject entryObj && !entryObj.IsErased)
                            {
                                entryObj.Erase(true);
                            }
                            extDict.Remove(key);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            ClearRegAppXDataIfPresent(ent);
        }

        private static void ClearRegAppXDataIfPresent(CadEntity ent)
        {
            try
            {
                using ResultBuffer? existing = ent.XData;
                if (existing == null) return;

                bool hasTargetApp = false;
                foreach (TypedValue tv in existing)
                {
                    if (tv.TypeCode == (int)DxfCode.ExtendedDataRegAppName &&
                        tv.Value is string appName &&
                        string.Equals(appName, REG_APP_NAME, StringComparison.OrdinalIgnoreCase))
                    {
                        hasTargetApp = true;
                        break;
                    }
                }

                if (!hasTargetApp) return;

                using var clearRb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, REG_APP_NAME));
                ent.XData = clearRb;
            }
            catch { }
        }

        private static void PurgeCorridorPropertySetDefinitionsInNewDb(Database db, Transaction tr)
        {
            PurgeNewlyAddedPropertySetDefinitions(db, tr, new HashSet<ObjectId>());
        }

        private static void PurgeNewlyAddedPropertySetDefinitions(Database db, Transaction tr, HashSet<ObjectId> preExistingDefIds)
        {
            try
            {
                var propSetDefs = new DictionaryPropertySetDefinitions(db);
                ObjectIdCollection recs = propSetDefs.Records;
                if (recs == null || recs.Count == 0) return;

                var idsToErase = new List<ObjectId>();
                foreach (ObjectId id in recs)
                {
                    if (!id.IsValid || id.IsErased || preExistingDefIds.Contains(id)) continue;

                    try
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is PropertySetDefinition def && !def.IsErased)
                        {
                            string defName = def.Name ?? string.Empty;
                            if (defName.IndexOf("Corridor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                defName.IndexOf("Shape", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                defName.IndexOf("Model", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                defName.IndexOf("Civil", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                idsToErase.Add(id);
                            }
                        }
                    }
                    catch { }
                }

                foreach (ObjectId id in idsToErase)
                {
                    try
                    {
                        if (tr.GetObject(id, OpenMode.ForWrite) is DBObject def && !def.IsErased)
                            def.Erase(true);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static Dictionary<ObjectId, string> ReadComponentLayerInfo(Database db)
        {
            var result = new Dictionary<ObjectId, string>();
            var schemaCache = new Dictionary<ObjectId, (int SubPropId, int CodePropId)>();

            try
            {
                using var tr = db.TransactionManager.StartTransaction();
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId entId in ms)
                {
                    if (!entId.IsValid || entId.IsErased) continue;
                    if (tr.GetObject(entId, OpenMode.ForRead) is not CadEntity ent || (ent is not Solid3d && ent is not Body))
                        continue;

                    string componentName = string.Empty;
                    string codeName = string.Empty;

                    try
                    {
                        ObjectIdCollection psetIds = PropertyDataServices.GetPropertySets(ent);
                        if (psetIds != null)
                        {
                            foreach (ObjectId psId in psetIds)
                            {
                                if (!psId.IsValid || psId.IsErased) continue;
                                if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet pset) continue;

                                var propIds = GetCachedPropertyIds(tr, pset, schemaCache);
                                if (string.IsNullOrEmpty(componentName) && propIds.SubPropId >= 0)
                                {
                                    componentName = ReadPropertyString(pset, propIds.SubPropId);
                                }
                                if (string.IsNullOrEmpty(codeName) && propIds.CodePropId >= 0)
                                {
                                    codeName = ReadPropertyString(pset, propIds.CodePropId);
                                }
                            }
                        }
                    }
                    catch { }

                    if (string.IsNullOrEmpty(codeName)) codeName = ent.Layer;

                    string rawLayer = !string.IsNullOrEmpty(componentName)
                        ? $"{componentName}_{codeName}"
                        : codeName;
                    string layerName = SanitizeLayerName(rawLayer);
                    if (!string.IsNullOrEmpty(layerName)) result[entId] = layerName;
                }

                tr.Commit();
            }
            catch { }

            return result;
        }

        private static (int SubPropId, int CodePropId) GetCachedPropertyIds(
            Transaction tr,
            PropertySet pset,
            Dictionary<ObjectId, (int SubPropId, int CodePropId)> cache)
        {
            ObjectId defId = pset.PropertySetDefinition;
            if (cache.TryGetValue(defId, out var cached)) return cached;

            int subId = -1;
            int codeId = -1;

            try
            {
                if (tr.GetObject(defId, OpenMode.ForRead) is PropertySetDefinition psDef)
                {
                    for (int i = 0; i < psDef.Definitions.Count; i++)
                    {
                        string propName = psDef.Definitions[i].Name ?? string.Empty;
                        if (propName.Equals("SUBASSEMBLYNAME", StringComparison.OrdinalIgnoreCase) ||
                            propName.Equals("COMPONENTNAME", StringComparison.OrdinalIgnoreCase))
                        {
                            if (subId < 0) subId = pset.PropertyNameToId(propName);
                        }
                        else if (propName.Equals("CODENAME", StringComparison.OrdinalIgnoreCase) ||
                                 propName.Equals("SHAPECODE", StringComparison.OrdinalIgnoreCase) ||
                                 propName.Equals("LINKCODE", StringComparison.OrdinalIgnoreCase))
                        {
                            if (codeId < 0) codeId = pset.PropertyNameToId(propName);
                        }
                    }
                }
            }
            catch { }

            var resolved = (subId, codeId);
            cache[defId] = resolved;
            return resolved;
        }

        private static string ReadPropertyString(PropertySet pset, int propId)
        {
            try
            {
                object? val = pset.GetAt(propId);
                return val?.ToString()?.Trim() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string SanitizeLayerName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "0";

            var builder = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                builder.Append(char.IsControl(c) || InvalidLayerChars.Contains(c) ? '_' : c);
            }

            string sanitized = builder.ToString().Trim();
            if (string.IsNullOrWhiteSpace(sanitized)) return "0";

            return sanitized.Length > 255 ? sanitized.Substring(0, 255).TrimEnd() : sanitized;
        }

        private static HashSet<string> LoadExistingLayerNames(Database db, Transaction tr)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (tr.GetObject(db.LayerTableId, OpenMode.ForRead) is not LayerTable lt) return names;

            foreach (ObjectId ltrId in lt)
            {
                if (tr.GetObject(ltrId, OpenMode.ForRead) is LayerTableRecord ltr && !string.IsNullOrEmpty(ltr.Name))
                {
                    names.Add(ltr.Name);
                }
            }
            return names;
        }

        private static void EnsureLayerExists(Database db, Transaction tr, HashSet<string> existingLayers, string layerName)
        {
            if (existingLayers.Contains(layerName)) return;

            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(layerName))
            {
                if (!lt.IsWriteEnabled) lt.UpgradeOpen();
                var ltr = new LayerTableRecord { Name = layerName };
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            existingLayers.Add(layerName);
        }

        private static ObjectIdCollection CollectEntitiesInModelSpace(Database db)
        {
            var ids = new ObjectIdCollection();
            using var tr = db.TransactionManager.StartTransaction();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is CadEntity ent && (ent is Solid3d || ent is Body))
                {
                    ids.Add(id);
                }
            }
            tr.Commit();
            return ids;
        }

        private static void EnsureRegApp(Database db, Transaction tr)
        {
            var regTable = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (!regTable.Has(REG_APP_NAME))
            {
                regTable.UpgradeOpen();
                var regRecord = new RegAppTableRecord { Name = REG_APP_NAME };
                regTable.Add(regRecord);
                tr.AddNewlyCreatedDBObject(regRecord, true);
            }
        }

        private static void ApplyMetadata(CadEntity ent, string corridorName)
        {
            string currentLayer = string.IsNullOrEmpty(ent.Layer) ? "0" : ent.Layer;
            using var rb = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, REG_APP_NAME),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"Corridor: {corridorName}"),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"Code: {currentLayer}"),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"EntityType: {ent.GetType().Name}"),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"ExportTime: {DateTime.Now:yyyy-MM-dd HH:mm:ss}"));
            ent.XData = rb;
        }
    }
}
