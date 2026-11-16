using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using OSGeo.MapGuide;

using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Document = Autodesk.AutoCAD.ApplicationServices.Document;
using DrawColor = System.Drawing.Color;

namespace Civil3DCsharp
{
    public partial class AT_ExportKmlCustom_Commands
    {
        internal sealed class BlockExportContext
        {
            public Matrix3d Transform { get; set; } = Matrix3d.Identity;
            public AcadColor? EffectiveBlockColor { get; set; }
            public ObjectId EffectiveLayerId { get; set; } = ObjectId.Null;
            public byte? EffectiveCadAlpha { get; set; }
            public string NamePrefix { get; set; } = string.Empty;
        }

        internal sealed class BlockTextExportItem
        {
            public string Text { get; set; } = string.Empty;
            public string ColorHex { get; set; } = "ffffffff";
            public Point3d FallbackPosition { get; set; }
            public List<List<Point3d>> Outlines { get; set; } = new List<List<Point3d>>();
        }

        private sealed class PendingBlockText
        {
            public ObjectId TopBlockId { get; set; }
            public ObjectId SourceEntityId { get; set; }
            public string Text { get; set; } = string.Empty;
            public string ColorHex { get; set; } = "ffffffff";
            public Matrix3d Transform { get; set; } = Matrix3d.Identity;
            public Point3d FallbackPosition { get; set; }
        }

        private static string StripMTextFormatting(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            string s = input;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\\[Pp]", " ");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\\[A-Za-z0-9]+[^;]*;?", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\\[LlOoKk~]", "");
            s = s.Replace("{", "").Replace("}", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
            return s.Trim();
        }

        private static void ExtractPrimitivesFromCollection(
            DBObjectCollection collection, Transaction tr,
            System.Text.StringBuilder textAccumulator, List<List<Point3d>> geometryList)
        {
            if (collection == null) return;
            foreach (DBObject obj in collection)
            {
                if (obj == null) continue;
                try
                {
                    if (obj is DBText dbT && !string.IsNullOrWhiteSpace(dbT.TextString))
                        textAccumulator.Append(dbT.TextString.Trim() + " ");
                    else if (obj is MText mT)
                    {
                        string clean = StripMTextFormatting(string.IsNullOrEmpty(mT.Text) ? mT.Contents : mT.Text);
                        if (!string.IsNullOrWhiteSpace(clean)) textAccumulator.Append(clean + " ");
                    }
                    else if (obj is BlockReference blk)
                    {
                        try
                        {
                            DBObjectCollection subCol = new DBObjectCollection();
                            blk.Explode(subCol);
                            ExtractPrimitivesFromCollection(subCol, tr, textAccumulator, geometryList);
                        }
                        catch { }
                    }
                    else if (obj is Leader leader)
                    {
                        var pts = new List<Point3d>();
                        for (int i = 0; i < leader.NumVertices; i++) pts.Add(leader.VertexAt(i));
                        if (pts.Count > 0) geometryList.Add(pts);
                    }
                    else if (obj is MLeader mLeader)
                    {
                        foreach (int ldrIdx in mLeader.GetLeaderIndexes())
                            foreach (int lineIdx in mLeader.GetLeaderLineIndexes(ldrIdx))
                            {
                                List<Point3d> pts = GetMLeaderVertices(mLeader, lineIdx);
                                if (pts.Count > 0) geometryList.Add(pts);
                            }
                    }
                    else if (obj is Curve curve)
                    {
                        List<Point3d> pts = GetPointsFromCurve(curve, tr);
                        if (pts.Count > 0) geometryList.Add(pts);
                    }
                    else if (obj is Hatch h)
                    {
                        List<List<Point3d>> hLoops = GetPointsFromHatch(h, null, tr);
                        if (hLoops.Count > 0) geometryList.AddRange(hLoops);
                    }
                }
                finally
                {
                    try { obj.Dispose(); } catch { }
                }
            }
        }

        public static void ProcessCivilLabel(
            Autodesk.Civil.DatabaseServices.Label civLabel, Transaction tr,
            out string labelText, out Point3d labelLocation, out Point3d anchorLocation, out List<List<Point3d>> leaderGeometry)
        {
            leaderGeometry = new List<List<Point3d>>();
            Point3d lblLoc = Point3d.Origin;
            try { lblLoc = civLabel.LabelLocation; }
            catch { try { lblLoc = civLabel.GeometricExtents.MinPoint; } catch { } }
            labelLocation = lblLoc;

            Point3d ancLoc = lblLoc;
            try { ancLoc = civLabel.AnchorInfo.Location; } catch { }
            anchorLocation = ancLoc;

            var sbText = new System.Text.StringBuilder();
            try
            {
                foreach (ObjectId compId in civLabel.GetTextComponentIds())
                {
                    string overrideStr = civLabel.GetTextComponentOverride(compId);
                    if (!string.IsNullOrWhiteSpace(overrideStr)) sbText.Append(overrideStr.Trim() + " ");
                }
            }
            catch { }

            try
            {
                DBObjectCollection exploded = new DBObjectCollection();
                civLabel.Explode(exploded);
                ExtractPrimitivesFromCollection(exploded, tr, sbText, leaderGeometry);
            }
            catch { }

            if (sbText.Length == 0)
            {
                try
                {
                    foreach (ObjectId compId in civLabel.GetTextComponentIds())
                    {
                        var comp = tr.GetObject(compId, OpenMode.ForRead) as Autodesk.Civil.DatabaseServices.Styles.LabelStyleTextComponent;
                        if (comp == null) continue;
                        string val = comp.Text.Contents.Value;
                        if (string.IsNullOrWhiteSpace(val)) continue;
                        string cleanVal = StripMTextFormatting(val);
                        cleanVal = System.Text.RegularExpressions.Regex.Replace(cleanVal, @"<\[[^\]]*\]>", "").Trim();
                        if (!string.IsNullOrWhiteSpace(cleanVal)) sbText.Append(cleanVal + " ");
                    }
                }
                catch { }
            }

            string finalTxt = sbText.ToString().Trim();
            labelText = string.IsNullOrEmpty(finalTxt) ? $"Label_{civLabel.Handle}" : finalTxt;
            if (leaderGeometry.Count == 0 && ancLoc.DistanceTo(lblLoc) > 0.01)
                leaderGeometry.Add(new List<Point3d> { ancLoc, lblLoc });
        }

        public static void ExportCivilLabel(
            Autodesk.Civil.DatabaseServices.Label civLabel, string labelText, Point3d labelLocation,
            List<List<Point3d>> leaderGeometry, List<List<Point3d>> textOutlines, string colorHex,
            XNamespace ns, XElement documentNode, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successLines, ref int successPoints, ref int failed, double lineWidth)
        {
            Point3d? wgsLabelPt = TransformPoint(labelLocation, transform, geoFactory);
            if (!wgsLabelPt.HasValue) { failed++; return; }

            XElement placemark = new XElement(ns + "Placemark",
                new XElement(ns + "name", labelText),
                new XElement(ns + "description", $"Civil 3D Label: {civLabel.GetType().Name}\nNội dung: {labelText}"),
                new XElement(ns + "Style",
                    new XElement(ns + "LineStyle", new XElement(ns + "color", colorHex), new XElement(ns + "width", lineWidth.ToString("F1"))),
                    new XElement(ns + "LabelStyle", new XElement(ns + "color", colorHex), new XElement(ns + "scale", "1.0")),
                    new XElement(ns + "IconStyle", new XElement(ns + "color", colorHex), new XElement(ns + "scale", "0.5"))));

            var geomElements = new List<XElement>
            {
                new XElement(ns + "Point", new XElement(ns + "coordinates", $"{wgsLabelPt.Value.X:F8},{wgsLabelPt.Value.Y:F8},{wgsLabelPt.Value.Z:F3}"))
            };

            if (leaderGeometry != null)
            {
                foreach (List<Point3d> pts in leaderGeometry)
                {
                    XElement? ls = BuildKmlLineString(pts, ns, transform, geoFactory);
                    if (ls != null) geomElements.Add(ls);
                }
            }
            if (textOutlines != null)
            {
                foreach (List<Point3d> pts in textOutlines)
                {
                    XElement? ls = BuildKmlLineString(pts, ns, transform, geoFactory);
                    if (ls != null) geomElements.Add(ls);
                }
            }

            placemark.Add(geomElements.Count == 1 ? geomElements[0] : new XElement(ns + "MultiGeometry", geomElements));
            documentNode.Add(placemark);
            successPoints++;
            if (leaderGeometry != null && leaderGeometry.Count > 0) successLines += leaderGeometry.Count;
        }

        private static void CollectTextIds(Transaction tr, IEnumerable<ObjectId> selectedIds, HashSet<ObjectId> textIds)
        {
            foreach (ObjectId id in selectedIds)
            {
                if (id.IsNull || !id.IsValid || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is AcadEntity ent &&
                    (ent is DBText || ent is MText || ent is Autodesk.Civil.DatabaseServices.Label))
                {
                    textIds.Add(id);
                }
            }
        }

        private static void ExportTextAsVector(
            List<List<Point3d>>? cachedPoints, string textString, string colorHex,
            XNamespace ns, XElement documentNode, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successLines, ref int failed, double width, Matrix3d? combinedTransform = null, Point3d? fallbackPoint = null)
        {
            if ((cachedPoints == null || cachedPoints.Count == 0) && !fallbackPoint.HasValue) { failed++; return; }

            var lineStrings = new List<XElement>();
            if (cachedPoints != null)
            {
                foreach (List<Point3d> points in cachedPoints)
                {
                    IEnumerable<Point3d> pts = combinedTransform.HasValue
                        ? TransformPointList(points, combinedTransform.Value)
                        : points;
                    XElement? ls = BuildKmlLineString(pts, ns, transform, geoFactory, minPoints: 1);
                    if (ls != null) lineStrings.Add(ls);
                }
            }

            if (lineStrings.Count > 0)
            {
                documentNode.Add(new XElement(ns + "Placemark",
                    new XElement(ns + "name", textString),
                    new XElement(ns + "Style",
                        new XElement(ns + "LineStyle", new XElement(ns + "color", colorHex), new XElement(ns + "width", width.ToString("F1"))),
                        new XElement(ns + "LabelStyle", new XElement(ns + "scale", "0"))),
                    new XElement(ns + "MultiGeometry", lineStrings)));
                successLines++;
                return;
            }

            if (fallbackPoint.HasValue)
            {
                Point3d transformedPt = combinedTransform.HasValue ? fallbackPoint.Value.TransformBy(combinedTransform.Value) : fallbackPoint.Value;
                Point3d? wgsPt = TransformPoint(transformedPt, transform, geoFactory);
                if (wgsPt.HasValue)
                {
                    documentNode.Add(new XElement(ns + "Placemark",
                        new XElement(ns + "name", textString),
                        new XElement(ns + "Style",
                            new XElement(ns + "LabelStyle", new XElement(ns + "color", colorHex), new XElement(ns + "scale", "1.0")),
                            new XElement(ns + "IconStyle", new XElement(ns + "scale", "0"))),
                        new XElement(ns + "Point", new XElement(ns + "coordinates", $"{wgsPt.Value.X:F8},{wgsPt.Value.Y:F8},{wgsPt.Value.Z:F3}"))));
                    successLines++;
                    return;
                }
            }
            failed++;
        }

        private static List<Point3d> TransformPointList(List<Point3d> points, Matrix3d mat)
        {
            var result = new List<Point3d>(points.Count);
            foreach (Point3d p in points) result.Add(p.TransformBy(mat));
            return result;
        }

        internal static BlockExportContext CreateChildBlockContext(
            BlockReference blockRef, Transaction tr, BlockExportContext? parentCtx)
        {
            ObjectId effectiveLayerId = blockRef.LayerId;
            if (parentCtx != null && !parentCtx.EffectiveLayerId.IsNull)
            {
                string layerName = GetLayerName(tr, blockRef.LayerId);
                if (string.Equals(layerName, "0", StringComparison.OrdinalIgnoreCase))
                    effectiveLayerId = parentCtx.EffectiveLayerId;
            }

            AcadColor effectiveColor = blockRef.Color;
            if (effectiveColor.IsByBlock)
                effectiveColor = parentCtx?.EffectiveBlockColor ?? AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
            else if (effectiveColor.IsByLayer)
                effectiveColor = GetLayerColor(tr, effectiveLayerId);

            byte? effectiveAlpha = ResolveTransparencyByte(blockRef.Transparency, tr, effectiveLayerId, parentCtx);
            Matrix3d combinedTransform = (parentCtx?.Transform ?? Matrix3d.Identity) * blockRef.BlockTransform;
            string prefix = string.IsNullOrEmpty(parentCtx?.NamePrefix) ? blockRef.Name : $"{parentCtx.NamePrefix}/{blockRef.Name}";

            return new BlockExportContext
            {
                Transform = combinedTransform,
                EffectiveBlockColor = effectiveColor,
                EffectiveLayerId = effectiveLayerId,
                EffectiveCadAlpha = effectiveAlpha,
                NamePrefix = prefix
            };
        }

        internal static ObjectId ResolveEffectiveLayerId(AcadEntity ent, Transaction tr, BlockExportContext? blockCtx)
        {
            if (blockCtx != null && !blockCtx.EffectiveLayerId.IsNull)
            {
                string layerName = GetLayerName(tr, ent.LayerId);
                if (string.Equals(layerName, "0", StringComparison.OrdinalIgnoreCase))
                    return blockCtx.EffectiveLayerId;
            }
            return ent.LayerId;
        }

        internal static bool IsEntityVisibleForExport(AcadEntity ent, Transaction tr, BlockExportContext? blockCtx)
        {
            try
            {
                if (!ent.Visible) return false;
                if (ent.LayerId.IsNull || !ent.LayerId.IsValid) return true;

                // Không dùng using với đối tượng lấy từ Transaction!
                if (tr.GetObject(ent.LayerId, OpenMode.ForRead) is LayerTableRecord entLayer)
                {
                    if (string.Equals(entLayer.Name, "0", StringComparison.OrdinalIgnoreCase))
                    {
                        if (blockCtx != null && !blockCtx.EffectiveLayerId.IsNull)
                            return !IsLayerHidden(tr, blockCtx.EffectiveLayerId);
                        return !entLayer.IsOff && !entLayer.IsFrozen;
                    }
                    return !entLayer.IsOff && !entLayer.IsFrozen;
                }
            }
            catch { }
            return true;
        }

        internal static bool IsBlockReferenceVisibleAndResolved(
            BlockReference blockRef, Transaction tr, BlockExportContext? parentCtx,
            out BlockTableRecord? btr, out string? skipReason)
        {
            btr = null;
            skipReason = null;
            try
            {
                if (!blockRef.Visible) return false;

                if (!blockRef.LayerId.IsNull && blockRef.LayerId.IsValid &&
                    tr.GetObject(blockRef.LayerId, OpenMode.ForRead) is LayerTableRecord refLayer)
                {
                    if (refLayer.IsFrozen) return false;
                    if (string.Equals(refLayer.Name, "0", StringComparison.OrdinalIgnoreCase) &&
                        parentCtx != null && !parentCtx.EffectiveLayerId.IsNull &&
                        tr.GetObject(parentCtx.EffectiveLayerId, OpenMode.ForRead) is LayerTableRecord effLayer &&
                        effLayer.IsFrozen)
                    {
                        return false;
                    }
                }

                if (blockRef.BlockTableRecord.IsNull || !blockRef.BlockTableRecord.IsValid) return false;
                btr = tr.GetObject(blockRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null) return false;

                if (btr.IsFromExternalReference && (btr.IsUnloaded || btr.XrefStatus != XrefStatus.Resolved))
                {
                    skipReason = $"XRef '{blockRef.Name}' chưa nạp hoặc bị Unload ({btr.XrefStatus}).";
                    return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsLayerHidden(Transaction tr, ObjectId layerId)
        {
            if (layerId.IsNull || !layerId.IsValid) return false;
            try
            {
                if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr)
                    return ltr.IsOff || ltr.IsFrozen;
            }
            catch { }
            return false;
        }

        private static string GetLayerName(Transaction tr, ObjectId layerId)
        {
            if (layerId.IsNull || !layerId.IsValid) return string.Empty;
            try
            {
                if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr) return ltr.Name ?? string.Empty;
            }
            catch { }
            return string.Empty;
        }

        private static AcadColor GetLayerColor(Transaction tr, ObjectId layerId)
        {
            if (!layerId.IsNull && layerId.IsValid)
            {
                try
                {
                    if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr) return ltr.Color;
                }
                catch { }
            }
            return AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
        }

        private static byte? GetLayerAlpha(Transaction tr, ObjectId layerId)
        {
            if (!layerId.IsNull && layerId.IsValid)
            {
                try
                {
                    if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr)
                    {
                        Transparency lt = ltr.Transparency;
                        if (lt.IsByAlpha) return lt.Alpha;
                        if (lt.IsClear) return 0;
                    }
                }
                catch { }
            }
            return null;
        }

        private static byte? ResolveTransparencyByte(
            Transparency trans, Transaction tr, ObjectId effectiveLayerId, BlockExportContext? blockCtx)
        {
            if (trans.IsByAlpha) return trans.Alpha;
            if (trans.IsClear) return 0;
            if (trans.IsByBlock) return blockCtx?.EffectiveCadAlpha;
            if (trans.IsByLayer) return GetLayerAlpha(tr, effectiveLayerId);
            return null;
        }

        internal static byte? ResolveEntityAlpha(AcadEntity ent, Transaction tr, BlockExportContext? blockCtx)
        {
            try
            {
                ObjectId effectiveLayerId = ResolveEffectiveLayerId(ent, tr, blockCtx);
                return ResolveTransparencyByte(ent.Transparency, tr, effectiveLayerId, blockCtx);
            }
            catch { return null; }
        }

        internal static byte ResolveFillAlpha(
            AcadEntity ent, Transaction tr, BlockExportContext? blockCtx, int defaultOpacityPercent, bool respectCadTransparency)
        {
            byte alpha = (byte)Math.Clamp((int)Math.Round(defaultOpacityPercent * 255.0 / 100.0), 25, 255);
            if (respectCadTransparency)
            {
                byte? cadAlpha = ResolveEntityAlpha(ent, tr, blockCtx);
                if (cadAlpha.HasValue && cadAlpha.Value < 255)
                    alpha = (byte)Math.Clamp((int)cadAlpha.Value, 25, 255);
            }
            return alpha;
        }

        internal static DrawColor ResolveEntityRgb(AcadEntity ent, Transaction tr, BlockExportContext? blockCtx = null)
        {
            ObjectId effectiveLayerId = ResolveEffectiveLayerId(ent, tr, blockCtx);
            return AcadColorToRgb(ent.Color, tr, effectiveLayerId, blockCtx);
        }

        internal static DrawColor AcadColorToRgb(
            AcadColor? color, Transaction tr, ObjectId effectiveLayerId, BlockExportContext? blockCtx = null)
        {
            if (color == null || color.IsNone || color.ColorMethod == ColorMethod.None) return DrawColor.White;

            AcadColor c = color;
            if (c.IsByBlock) c = blockCtx?.EffectiveBlockColor ?? AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
            if (c.IsByLayer) c = GetLayerColor(tr, effectiveLayerId);

            if (c.IsByBlock || c.IsByLayer || c.IsNone || c.ColorMethod == ColorMethod.None || c.IsForeground)
                return DrawColor.White;

            if (c.IsByColor) return DrawColor.FromArgb(c.Red, c.Green, c.Blue);

            if (c.IsByAci || c.ColorMethod == ColorMethod.LayerOff || c.ColorMethod == ColorMethod.LayerFrozen)
            {
                short aci = Math.Abs(c.ColorIndex);
                if (aci == 0 || aci == 7 || aci >= 256) return DrawColor.White;
                try { return AcadColor.FromColorIndex(ColorMethod.ByAci, aci).ColorValue; }
                catch { return DrawColor.White; }
            }

            try { return c.ColorValue; }
            catch { return DrawColor.White; }
        }

        internal static string FormatKmlColor(DrawColor rgb, byte alpha = 255) =>
            $"{alpha:x2}{rgb.B:x2}{rgb.G:x2}{rgb.R:x2}";

        internal static string GetKmlColorString(AcadEntity ent, Transaction tr, BlockExportContext? blockCtx = null) =>
            FormatKmlColor(ResolveEntityRgb(ent, tr, blockCtx), 255);

        internal static Dictionary<ObjectId, List<BlockTextExportItem>> PreprocessBlockTexts(
            Document doc,
            IEnumerable<ObjectId> selectedIds,
            bool overrideTextColor,
            string customTextColorHex,
            HashSet<string> warnedXrefs)
        {
            var result = new Dictionary<ObjectId, List<BlockTextExportItem>>();
            var pendingList = new List<PendingBlockText>();
            Database db = doc.Database;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId selId in selectedIds)
                {
                    if (selId.IsNull || !selId.IsValid || selId.IsErased) continue;
                    if (tr.GetObject(selId, OpenMode.ForRead) is BlockReference blockRef)
                    {
                        var ancestors = new HashSet<ObjectId>();
                        CollectBlockTextsRecursive(selId, blockRef, tr, null, ancestors,
                            overrideTextColor, customTextColorHex, pendingList, warnedXrefs);
                    }
                }
                tr.Commit();
            }

            if (pendingList.Count == 0) return result;

            var tempIdToPending = new List<(ObjectId TempId, PendingBlockText Pending)>();
            var allTempIds = new List<ObjectId>();
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var currentSpace = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (PendingBlockText item in pendingList)
                    {
                        AcadEntity? clone = null;
                        try
                        {
                            if (!item.SourceEntityId.IsNull && item.SourceEntityId.IsValid && !item.SourceEntityId.IsErased &&
                                tr.GetObject(item.SourceEntityId, OpenMode.ForRead) is AcadEntity srcEnt)
                            {
                                clone = CreateTempWcsTextClone(db, srcEnt, item.Transform);
                            }
                            if (clone != null)
                            {
                                currentSpace.AppendEntity(clone);
                                tr.AddNewlyCreatedDBObject(clone, true);
                                allTempIds.Add(clone.ObjectId);
                                tempIdToPending.Add((clone.ObjectId, item));
                                clone = null;
                            }
                            else
                            {
                                AddToBlockTextResult(result, item, new List<List<Point3d>>());
                            }
                        }
                        catch
                        {
                            try { clone?.Dispose(); } catch { }
                            AddToBlockTextResult(result, item, new List<List<Point3d>>());
                        }
                    }
                    tr.Commit();
                }

                foreach (var pair in tempIdToPending)
                {
                    List<Curve> outlines = GetTextOutlines(doc, pair.TempId);
                    var cachedPts = new List<List<Point3d>>();
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        foreach (Curve c in outlines)
                        {
                            List<Point3d> pts = GetPointsFromCurve(c, tr);
                            if (pts.Count > 0) cachedPts.Add(pts);
                            c.Dispose();
                        }
                        tr.Commit();
                    }
                    AddToBlockTextResult(result, pair.Pending, cachedPts);
                }
            }
            finally
            {
                if (allTempIds.Count > 0)
                {
                    using Transaction cleanupTr = db.TransactionManager.StartTransaction();
                    foreach (ObjectId tid in allTempIds)
                    {
                        try
                        {
                            if (cleanupTr.GetObject(tid, OpenMode.ForWrite) is AcadEntity ent && !ent.IsErased) ent.Erase();
                        }
                        catch { }
                    }
                    cleanupTr.Commit();
                }
            }
            return result;
        }

        private static void AddToBlockTextResult(
            Dictionary<ObjectId, List<BlockTextExportItem>> result, PendingBlockText item, List<List<Point3d>> outlines)
        {
            if (!result.TryGetValue(item.TopBlockId, out List<BlockTextExportItem>? list))
            {
                list = new List<BlockTextExportItem>();
                result[item.TopBlockId] = list;
            }
            list.Add(new BlockTextExportItem
            {
                Text = item.Text,
                ColorHex = item.ColorHex,
                FallbackPosition = item.FallbackPosition,
                Outlines = outlines
            });
        }

        private static void CollectBlockTextsRecursive(
            ObjectId topBlockId, BlockReference blockRef, Transaction tr, BlockExportContext? parentCtx,
            HashSet<ObjectId> ancestors, bool overrideTextColor, string customTextColorHex,
            List<PendingBlockText> pendingList, HashSet<string> warnedXrefs)
        {
            if (!IsBlockReferenceVisibleAndResolved(blockRef, tr, parentCtx, out BlockTableRecord? btr, out string? skipReason))
            {
                if (skipReason != null) warnedXrefs.Add(skipReason);
                return;
            }
            if (btr == null || !ancestors.Add(btr.ObjectId)) return;

            try
            {
                BlockExportContext childCtx = CreateChildBlockContext(blockRef, tr, parentCtx);
                foreach (ObjectId attId in blockRef.AttributeCollection)
                {
                    try
                    {
                        if (attId.IsNull || !attId.IsValid || attId.IsErased) continue;
                        if (tr.GetObject(attId, OpenMode.ForRead) is AttributeReference attRef &&
                            !attRef.Invisible && IsEntityVisibleForExport(attRef, tr, childCtx) &&
                            !string.IsNullOrWhiteSpace(attRef.TextString))
                        {
                            pendingList.Add(new PendingBlockText
                            {
                                TopBlockId = topBlockId,
                                SourceEntityId = attRef.ObjectId,
                                Text = attRef.TextString.Trim(),
                                ColorHex = overrideTextColor ? customTextColorHex : GetKmlColorString(attRef, tr, childCtx),
                                Transform = Matrix3d.Identity,
                                FallbackPosition = attRef.Position
                            });
                        }
                    }
                    catch { }
                }

                foreach (ObjectId id in btr)
                {
                    try
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is AcadEntity childEnt)) continue;
                        if (!IsEntityVisibleForExport(childEnt, tr, childCtx)) continue;

                        if (childEnt is BlockReference nestedBlock)
                        {
                            CollectBlockTextsRecursive(topBlockId, nestedBlock, tr, childCtx, ancestors,
                                overrideTextColor, customTextColorHex, pendingList, warnedXrefs);
                        }
                        else if (childEnt is DBText dbTxt && !string.IsNullOrWhiteSpace(dbTxt.TextString))
                        {
                            pendingList.Add(new PendingBlockText
                            {
                                TopBlockId = topBlockId,
                                SourceEntityId = dbTxt.ObjectId,
                                Text = dbTxt.TextString.Trim(),
                                ColorHex = overrideTextColor ? customTextColorHex : GetKmlColorString(dbTxt, tr, childCtx),
                                Transform = childCtx.Transform,
                                FallbackPosition = dbTxt.Position.TransformBy(childCtx.Transform)
                            });
                        }
                        else if (childEnt is MText mTxt)
                        {
                            string clean = StripMTextFormatting(string.IsNullOrEmpty(mTxt.Text) ? mTxt.Contents : mTxt.Text);
                            if (!string.IsNullOrWhiteSpace(clean))
                            {
                                pendingList.Add(new PendingBlockText
                                {
                                    TopBlockId = topBlockId,
                                    SourceEntityId = mTxt.ObjectId,
                                    Text = clean,
                                    ColorHex = overrideTextColor ? customTextColorHex : GetKmlColorString(mTxt, tr, childCtx),
                                    Transform = childCtx.Transform,
                                    FallbackPosition = mTxt.Location.TransformBy(childCtx.Transform)
                                });
                            }
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                ancestors.Remove(btr.ObjectId);
            }
        }

        internal static AcadEntity? CreateTempWcsTextClone(Database db, AcadEntity source, Matrix3d transform)
        {
            if (source is DBText srcTxt)
            {
                var txt = new DBText();
                txt.SetDatabaseDefaults(db);
                txt.TextString = srcTxt.TextString;
                txt.Height = Math.Max(0.01, srcTxt.Height);
                txt.Rotation = srcTxt.Rotation;
                txt.WidthFactor = srcTxt.WidthFactor > 0 ? srcTxt.WidthFactor : 1.0;
                txt.Oblique = srcTxt.Oblique;
                txt.Normal = srcTxt.Normal;
                txt.HorizontalMode = srcTxt.HorizontalMode;
                txt.VerticalMode = srcTxt.VerticalMode;
                txt.Position = srcTxt.Position;
                if (srcTxt.HorizontalMode != TextHorizontalMode.TextLeft || srcTxt.VerticalMode != TextVerticalMode.TextBase)
                    txt.AlignmentPoint = srcTxt.AlignmentPoint;
                if (!srcTxt.TextStyleId.IsNull && srcTxt.TextStyleId.IsValid && !srcTxt.TextStyleId.IsErased && srcTxt.TextStyleId.Database == db)
                    txt.TextStyleId = srcTxt.TextStyleId;

                if (!transform.Equals(Matrix3d.Identity))
                {
                    try { txt.TransformBy(transform); }
                    catch
                    {
                        txt.Position = srcTxt.Position.TransformBy(transform);
                        txt.Height = Math.Max(0.01, srcTxt.Height * GetAverageScale2d(transform));
                        txt.Rotation = GetTransformedRotation(srcTxt.Rotation, transform);
                        if (srcTxt.HorizontalMode != TextHorizontalMode.TextLeft || srcTxt.VerticalMode != TextVerticalMode.TextBase)
                            txt.AlignmentPoint = srcTxt.AlignmentPoint.TransformBy(transform);
                    }
                }
                return txt;
            }

            if (source is MText srcMtxt)
            {
                var mtxt = new MText();
                mtxt.SetDatabaseDefaults(db);
                mtxt.Contents = srcMtxt.Contents;
                mtxt.TextHeight = Math.Max(0.01, srcMtxt.TextHeight);
                mtxt.Rotation = srcMtxt.Rotation;
                mtxt.Normal = srcMtxt.Normal;
                mtxt.Attachment = srcMtxt.Attachment;
                if (srcMtxt.Width > 0) mtxt.Width = srcMtxt.Width;
                mtxt.Location = srcMtxt.Location;
                mtxt.BackgroundFill = false;
                if (!srcMtxt.TextStyleId.IsNull && srcMtxt.TextStyleId.IsValid && !srcMtxt.TextStyleId.IsErased && srcMtxt.TextStyleId.Database == db)
                    mtxt.TextStyleId = srcMtxt.TextStyleId;

                if (!transform.Equals(Matrix3d.Identity))
                {
                    try { mtxt.TransformBy(transform); }
                    catch
                    {
                        mtxt.Location = srcMtxt.Location.TransformBy(transform);
                        mtxt.TextHeight = Math.Max(0.01, srcMtxt.TextHeight * GetAverageScale2d(transform));
                        mtxt.Rotation = GetTransformedRotation(srcMtxt.Rotation, transform);
                    }
                }
                return mtxt;
            }
            return null;
        }

        private static double GetAverageScale2d(Matrix3d mat)
        {
            Vector3d vx = Vector3d.XAxis.TransformBy(mat);
            Vector3d vy = Vector3d.YAxis.TransformBy(mat);
            double s = Math.Sqrt(Math.Max(1e-6, vx.Length * vy.Length));
            return s;
        }

        private static double GetTransformedRotation(double localRot, Matrix3d mat)
        {
            Vector3d dir = new Vector3d(Math.Cos(localRot), Math.Sin(localRot), 0).TransformBy(mat);
            return Math.Atan2(dir.Y, dir.X);
        }

        internal static void ProcessBlockReference(
            BlockReference blockRef, Transaction tr, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            XNamespace ns, XElement documentNode, BlockExportContext? parentCtx, HashSet<ObjectId> ancestorBtrIds,
            KmlHatchExportMode hatchMode, int hatchOpacityPercent, bool respectCadTransparency,
            double blockWidth, double hatchLineWidth, HashSet<string> warnedXrefs,
            ref int successHatches, ref int successLines, ref int successPoints, ref int failed)
        {
            if (!IsBlockReferenceVisibleAndResolved(blockRef, tr, parentCtx, out BlockTableRecord? btr, out string? skipReason))
            {
                if (skipReason != null) warnedXrefs.Add(skipReason);
                return;
            }
            if (btr == null || !ancestorBtrIds.Add(btr.ObjectId)) return;

            try
            {
                BlockExportContext childCtx = CreateChildBlockContext(blockRef, tr, parentCtx);
                foreach (ObjectId id in btr)
                {
                    try
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is AcadEntity childEnt)) continue;
                        if (!IsEntityVisibleForExport(childEnt, tr, childCtx)) continue;

                        if (childEnt is BlockReference nestedBlock)
                        {
                            ProcessBlockReference(nestedBlock, tr, transform, geoFactory, ns, documentNode, childCtx, ancestorBtrIds,
                                hatchMode, hatchOpacityPercent, respectCadTransparency, blockWidth, hatchLineWidth, warnedXrefs,
                                ref successHatches, ref successLines, ref successPoints, ref failed);
                        }
                        else if (childEnt is Hatch hatchEnt)
                        {
                            ExportHatchEnhanced(hatchEnt, $"{childCtx.NamePrefix}_Hatch_{hatchEnt.Handle}", tr, childCtx,
                                hatchMode, hatchOpacityPercent, respectCadTransparency, hatchLineWidth, ns, documentNode,
                                transform, geoFactory, ref successHatches, ref successLines, ref failed);
                        }
                        else if (childEnt is Solid || childEnt is Face)
                        {
                            ExportSolidOrFacePolygon(childEnt, $"{childCtx.NamePrefix}_{childEnt.GetType().Name}_{childEnt.Handle}",
                                tr, childCtx, hatchOpacityPercent, respectCadTransparency, blockWidth, ns, documentNode,
                                transform, geoFactory, ref successHatches, ref failed);
                        }
                        else if (childEnt is AcadRegion childRegion)
                        {
                            ExportRegionEntity(childRegion, $"{childCtx.NamePrefix}_Region_{childRegion.Handle}", tr, childCtx,
                                blockWidth, ns, documentNode, transform, geoFactory, ref successLines, ref failed);
                        }
                        else if (childEnt is CogoPoint cogoPt)
                        {
                            Point3d? wgsPt = TransformPoint(cogoPt.Location.TransformBy(childCtx.Transform), transform, geoFactory);
                            if (wgsPt.HasValue)
                            {
                                string ptName = string.IsNullOrEmpty(cogoPt.PointName) ? $"Point_{cogoPt.PointNumber}" : cogoPt.PointName;
                                documentNode.Add(new XElement(ns + "Placemark",
                                    new XElement(ns + "name", $"{childCtx.NamePrefix}_{ptName}"),
                                    new XElement(ns + "description", $"CogoPoint #{cogoPt.PointNumber}\nMô tả: {cogoPt.RawDescription ?? ""}"),
                                    new XElement(ns + "Style", new XElement(ns + "IconStyle",
                                        new XElement(ns + "color", GetKmlColorString(cogoPt, tr, childCtx)),
                                        new XElement(ns + "scale", "1.2"))),
                                    new XElement(ns + "Point", new XElement(ns + "coordinates", $"{wgsPt.Value.X:F8},{wgsPt.Value.Y:F8},{wgsPt.Value.Z:F3}"))));
                                successPoints++;
                            }
                            else failed++;
                        }
                        else if (childEnt is Alignment childAlign)
                        {
                            List<Point3d> pts = TransformPointList(GetPointsFromAlignment(childAlign, tr), childCtx.Transform);
                            string colorHex = GetKmlColorString(childAlign, tr, childCtx);
                            if (colorHex == "ffffffff" || colorHex == "ff000000") colorHex = "ff0000ff";
                            ExportGeometryList(pts, $"{childCtx.NamePrefix}_{childAlign.Name}", colorHex, ns, documentNode, transform, geoFactory, ref successLines, ref failed, blockWidth);
                        }
                        else if (childEnt is Curve childCurve)
                        {
                            List<Point3d> pts = TransformPointList(GetPointsFromCurve(childCurve, tr), childCtx.Transform);
                            ExportGeometryList(pts, $"{childCtx.NamePrefix}_{childEnt.GetType().Name}_{childEnt.Handle}",
                                GetKmlColorString(childEnt, tr, childCtx), ns, documentNode, transform, geoFactory, ref successLines, ref failed, blockWidth);
                        }
                        else if (childEnt is Leader childLeader)
                        {
                            var pts = new List<Point3d>();
                            for (int i = 0; i < childLeader.NumVertices; i++) pts.Add(childLeader.VertexAt(i).TransformBy(childCtx.Transform));
                            ExportGeometryList(pts, $"{childCtx.NamePrefix}_Leader_{childEnt.Handle}",
                                GetKmlColorString(childEnt, tr, childCtx), ns, documentNode, transform, geoFactory, ref successLines, ref failed, blockWidth);
                        }
                        else if (childEnt is MLeader childMLeader)
                        {
                            string colorHex = GetKmlColorString(childMLeader, tr, childCtx);
                            foreach (int ldrIdx in childMLeader.GetLeaderIndexes())
                                foreach (int lineIdx in childMLeader.GetLeaderLineIndexes(ldrIdx))
                                {
                                    List<Point3d> pts = TransformPointList(GetMLeaderVertices(childMLeader, lineIdx), childCtx.Transform);
                                    ExportGeometryList(pts, $"{childCtx.NamePrefix}_MLeader_{childEnt.Handle}_{ldrIdx}_{lineIdx}",
                                        colorHex, ns, documentNode, transform, geoFactory, ref successLines, ref failed, blockWidth);
                                }
                        }
                    }
                    catch { failed++; }
                }
            }
            finally
            {
                ancestorBtrIds.Remove(btr.ObjectId);
            }
        }

        internal static bool ExportSolidOrFacePolygon(
            AcadEntity ent, string name, Transaction tr, BlockExportContext? blockCtx,
            int defaultOpacityPercent, bool respectCadTransparency, double lineWidth,
            XNamespace ns, XElement documentNode, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successHatches, ref int failed)
        {
            var rawPts = new List<Point3d>();
            try
            {
                if (ent is Solid s) { rawPts.Add(s.GetPointAt(0)); rawPts.Add(s.GetPointAt(1)); rawPts.Add(s.GetPointAt(3)); rawPts.Add(s.GetPointAt(2)); }
                else if (ent is Face f) { rawPts.Add(f.GetVertexAt(0)); rawPts.Add(f.GetVertexAt(1)); rawPts.Add(f.GetVertexAt(2)); rawPts.Add(f.GetVertexAt(3)); }
            }
            catch { }

            var uniquePts = new List<Point3d>();
            foreach (Point3d p in rawPts)
            {
                Point3d wp = blockCtx != null ? p.TransformBy(blockCtx.Transform) : p;
                if (uniquePts.Count == 0 || uniquePts[^1].DistanceTo(wp) > 1e-5) uniquePts.Add(wp);
            }
            if (uniquePts.Count >= 2 && uniquePts[0].DistanceTo(uniquePts[^1]) <= 1e-5) uniquePts.RemoveAt(uniquePts.Count - 1);
            if (uniquePts.Count < 3) { failed++; return false; }
            uniquePts.Add(uniquePts[0]);

            string? coords = BuildWgsCoordString(uniquePts, transform, geoFactory, minPoints: 3);
            if (coords == null) { failed++; return false; }

            DrawColor rgb = ResolveEntityRgb(ent, tr, blockCtx);
            byte alpha = ResolveFillAlpha(ent, tr, blockCtx, defaultOpacityPercent, respectCadTransparency);
            documentNode.Add(new XElement(ns + "Placemark",
                new XElement(ns + "name", name),
                BuildPolygonStyle(ns, rgb, rgb, alpha, lineWidth),
                new XElement(ns + "Polygon",
                    new XElement(ns + "tessellate", "1"),
                    new XElement(ns + "outerBoundaryIs", new XElement(ns + "LinearRing", new XElement(ns + "coordinates", coords))))));
            successHatches++;
            return true;
        }

        internal static void ExportRegionEntity(
            AcadRegion region, string name, Transaction tr, BlockExportContext? blockCtx,
            double lineWidth, XNamespace ns, XElement documentNode, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successLines, ref int failed)
        {
            var exploded = new DBObjectCollection();
            var lineElements = new List<XElement>();
            try
            {
                region.Explode(exploded);
                foreach (DBObject obj in exploded)
                {
                    if (obj is Curve c)
                    {
                        List<Point3d> pts = GetPointsFromCurve(c, tr);
                        if (blockCtx != null) pts = TransformPointList(pts, blockCtx.Transform);
                        XElement? ls = BuildKmlLineString(pts, ns, transform, geoFactory);
                        if (ls != null) lineElements.Add(ls);
                    }
                    else if (obj is AcadRegion subRegion)
                    {
                        ExportRegionEntity(subRegion, name, tr, blockCtx, lineWidth, ns, documentNode, transform, geoFactory, ref successLines, ref failed);
                    }
                }
            }
            catch { }
            finally { foreach (DBObject obj in exploded) { try { obj.Dispose(); } catch { } } }

            if (lineElements.Count == 0) { failed++; return; }
            documentNode.Add(new XElement(ns + "Placemark",
                new XElement(ns + "name", name),
                new XElement(ns + "Style", new XElement(ns + "LineStyle",
                    new XElement(ns + "color", GetKmlColorString(region, tr, blockCtx)),
                    new XElement(ns + "width", lineWidth.ToString("F1")))),
                lineElements.Count == 1 ? lineElements[0] : new XElement(ns + "MultiGeometry", lineElements)));
            successLines++;
        }

        private static void ExportGeometryList(
            List<Point3d> points, string placemarkName, string colorHex,
            XNamespace ns, XElement documentNode, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successLines, ref int failed, double width)
        {
            XElement? ls = BuildKmlLineString(points, ns, transform, geoFactory, minPoints: 1);
            if (ls == null) { failed++; return; }

            documentNode.Add(new XElement(ns + "Placemark",
                new XElement(ns + "name", placemarkName),
                new XElement(ns + "Style", new XElement(ns + "LineStyle",
                    new XElement(ns + "color", colorHex),
                    new XElement(ns + "width", width.ToString("F1")))),
                ls));
            successLines++;
        }

        internal static XElement? BuildKmlLineString(
            IEnumerable<Point3d> pts, XNamespace ns, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory, int minPoints = 2)
        {
            string? coords = BuildWgsCoordString(pts, transform, geoFactory, minPoints);
            return coords == null ? null : new XElement(ns + "LineString", new XElement(ns + "tessellate", "1"), new XElement(ns + "coordinates", coords));
        }

        internal static string? BuildWgsCoordString(
            IEnumerable<Point3d>? pts, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory, int minPoints = 2)
        {
            if (pts == null) return null;
            var sb = new System.Text.StringBuilder();
            int valid = 0;
            foreach (Point3d pt in pts)
            {
                Point3d? wgsPt = TransformPoint(pt, transform, geoFactory);
                if (wgsPt.HasValue)
                {
                    sb.Append($"{wgsPt.Value.X:F8},{wgsPt.Value.Y:F8},{wgsPt.Value.Z:F3} ");
                    valid++;
                }
            }
            return valid >= minPoints ? sb.ToString().TrimEnd() : null;
        }

        private static List<Point3d> GetPointsFromCurve(Curve curve, Transaction? tr)
        {
            var points = new List<Point3d>();
            if (curve is Line line) { points.Add(line.StartPoint); points.Add(line.EndPoint); }
            else if (curve is Polyline polyline)
            {
                if (HasBulges(polyline))
                {
                    try
                    {
                        double length = polyline.Length;
                        int steps = Math.Clamp((int)Math.Ceiling(length / 0.5), 20, 300);
                        double delta = length / steps;
                        for (int i = 0; i <= steps; i++)
                        {
                            try { points.Add(polyline.GetPointAtDist(Math.Min(length, i * delta))); } catch { }
                        }
                        return points;
                    }
                    catch { points.Clear(); }
                }
                for (int i = 0; i < polyline.NumberOfVertices; i++) points.Add(polyline.GetPoint3dAt(i));
                if (polyline.Closed && polyline.NumberOfVertices > 0) points.Add(polyline.GetPoint3dAt(0));
            }
            else if (curve is Polyline3d polyline3d && tr != null)
            {
                foreach (object obj in polyline3d)
                {
                    if (obj is ObjectId vertId && tr.GetObject(vertId, OpenMode.ForRead) is PolylineVertex3d vert) points.Add(vert.Position);
                    else if (obj is PolylineVertex3d v) points.Add(v.Position);
                }
            }
            else
            {
                try
                {
                    double startDist = curve.GetDistanceAtParameter(curve.StartParam);
                    double endDist = curve.GetDistanceAtParameter(curve.EndParam);
                    double length = endDist - startDist;
                    if (length > 1e-9)
                    {
                        int steps = 100;
                        double delta = length / steps;
                        for (int i = 0; i <= steps; i++) points.Add(curve.GetPointAtDist(Math.Min(endDist, startDist + i * delta)));
                    }
                }
                catch
                {
                    try
                    {
                        double startParam = curve.StartParam, endParam = curve.EndParam;
                        int segments = 100;
                        double step = (endParam - startParam) / segments;
                        for (int i = 0; i <= segments; i++) points.Add(curve.GetPointAtParameter(startParam + i * step));
                    }
                    catch { }
                }
            }
            return points;
        }

        internal static List<Point3d> GetPointsFromAlignment(Alignment alignment, Transaction tr)
        {
            var points = new List<Point3d>();
            if (alignment == null) return points;

            try
            {
                DBObjectCollection subCol = new DBObjectCollection();
                alignment.Explode(subCol);
                foreach (DBObject dbObj in subCol)
                {
                    if (dbObj is Curve curve)
                    {
                        List<Point3d> curvePts = GetPointsFromCurve(curve, tr);
                        if (curvePts.Count > 0) points.AddRange(curvePts);
                    }
                    try { dbObj.Dispose(); } catch { }
                }
            }
            catch { }

            if (points.Count == 0)
            {
                try
                {
                    double startSt = alignment.StartingStation, endSt = alignment.EndingStation;
                    double len = Math.Abs(endSt - startSt);
                    if (len > 0.001)
                    {
                        int steps = Math.Clamp((int)Math.Ceiling(len), 50, 10000);
                        double delta = len / steps;
                        for (int i = 0; i <= steps; i++)
                        {
                            double st = Math.Min(endSt, startSt + i * delta);
                            try
                            {
                                double easting = 0, northing = 0;
                                alignment.PointLocation(st, 0, ref easting, ref northing);
                                if (Math.Abs(easting) > 0.001 || Math.Abs(northing) > 0.001) points.Add(new Point3d(easting, northing, 0));
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return points;
        }

        private static Point3d? TransformPoint(Point3d pt, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory)
        {
            MgCoordinate? sourceCoord = null, targetCoord = null;
            try
            {
                sourceCoord = geoFactory.CreateCoordinateXYZ(pt.X, pt.Y, pt.Z);
                targetCoord = transform.Transform(sourceCoord);
                return new Point3d(targetCoord.GetX(), targetCoord.GetY(), targetCoord.GetZ());
            }
            catch { return null; }
            finally
            {
                if (sourceCoord != null) try { sourceCoord.Dispose(); } catch { }
                if (targetCoord != null) try { targetCoord.Dispose(); } catch { }
            }
        }

        private static MgCoordinateSystem CreateCoordinateSystem(MgCoordinateSystemFactory factory, string srsString)
        {
            if (srsString.Contains("GEOGCS") || srsString.Contains("PROJCS"))
            {
                try { return factory.Create(srsString); } catch { }
            }
            try { return factory.CreateFromCode(srsString); } catch { }
            try { return factory.Create(srsString); } catch { }
            throw new ArgumentException($"Không thể tạo hệ tọa độ từ chuỗi: '{srsString}'");
        }

        private static bool HasBulges(Polyline polyline)
        {
            for (int i = 0; i < polyline.NumberOfVertices; i++)
                if (polyline.GetBulgeAt(i) != 0.0) return true;
            return false;
        }

        private static List<Point3d> GetMLeaderVertices(MLeader mLeader, int leaderLineIndex)
        {
            var points = new List<Point3d>();
            int idx = 0;
            while (true)
            {
                try { points.Add(mLeader.GetVertex(leaderLineIndex, idx)); idx++; }
                catch { break; }
            }
            return points;
        }
    }
}
