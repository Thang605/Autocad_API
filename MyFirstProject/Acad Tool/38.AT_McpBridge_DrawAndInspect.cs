// (C) Copyright 2026 by T27
// MCP Bridge — Vẽ đối tượng (/draw: Primitives & Annotations) và đọc kiểm tra ModelSpace (/inspect)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using CivilTinSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using CivilGridSurface = Autodesk.Civil.DatabaseServices.GridSurface;
using CivilParcel = Autodesk.Civil.DatabaseServices.Parcel;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object ExecuteDrawBatch(Document doc, string jsonBody, bool dryRun = false, string confirmToken = "")
        {
            Database db = doc.Database;
            int drawnCount = 0;
            bool clearBefore = false;
            bool zoomExtents = KhoiDongMcpBridgeForm.SavedAutoZoom;

            using JsonDocument jdoc = JsonDocument.Parse(jsonBody);
            JsonElement root = jdoc.RootElement;

            if (root.TryGetProperty("clear_before_draw", out JsonElement cbEl) && cbEl.ValueKind == JsonValueKind.True)
                clearBefore = true;
            if (root.TryGetProperty("zoom_extents", out JsonElement zeEl))
            {
                if (zeEl.ValueKind == JsonValueKind.True) zoomExtents = true;
                else if (zeEl.ValueKind == JsonValueKind.False) zoomExtents = false;
            }

            if (dryRun)
                return BuildDrawDryRunPayload(doc, root, jsonBody, clearBefore);

            if (clearBefore)
            {
                int currentCount = CountModelSpaceEntities(db);
                EnsureDestructiveConfirmationOrThrow(doc, "/draw", jsonBody, confirmToken, currentCount, "draw_clear");
            }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);

                if (clearBefore)
                {
                    foreach (ObjectId id in ms)
                        if (tr.GetObject(id, OpenMode.ForWrite, false, true) is Entity ent) ent.Erase();
                }

                if (root.TryGetProperty("layers", out JsonElement layersEl) && layersEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement lyEl in layersEl.EnumerateArray())
                        EnsureLayerInTr(tr, db, lt, GetStr(lyEl, "name", "0"), (short)GetInt(lyEl, "color", 7));
                }

                if (root.TryGetProperty("shapes", out JsonElement shapesEl) && shapesEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in shapesEl.EnumerateArray())
                        if (CreatePrimitiveEntity(tr, db, lt, ms, item)) drawnCount++;
                }

                if (root.TryGetProperty("annotations", out JsonElement annotsEl) && annotsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in annotsEl.EnumerateArray())
                        if (CreateAnnotationEntity(tr, db, lt, ms, item)) drawnCount++;
                }

                tr.Commit();
            }

            doc.Editor.Regen();
            if (zoomExtents)
            {
                try
                {
                    doc.SendStringToExecute("._ZOOM _Extents\n", true, false, false);
                    PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero);
                }
                catch { }
            }

            return new { status = "success", drawn_count = drawnCount, engine = $"C# .NET Transaction (PID {Environment.ProcessId})" };
        }

        private static object BuildDrawDryRunPayload(Document doc, JsonElement root, string jsonBody, bool clearBefore)
        {
            McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
            int entityCount = CountModelSpaceEntities(doc.Database);
            int plannedLayers = root.TryGetProperty("layers", out JsonElement lEl) && lEl.ValueKind == JsonValueKind.Array ? lEl.GetArrayLength() : 0;
            int plannedShapes = root.TryGetProperty("shapes", out JsonElement sEl) && sEl.ValueKind == JsonValueKind.Array ? sEl.GetArrayLength() : 0;
            int plannedAnnots = root.TryGetProperty("annotations", out JsonElement aEl) && aEl.ValueKind == JsonValueKind.Array ? aEl.GetArrayLength() : 0;
            string tag = clearBefore ? "draw_clear" : "draw";
            string reqHash = McpOperationJournal.ComputeCanonicalHash(jsonBody, McpConfirmationStore.NonPlanFields);
            string planFp = ComputePlanFingerprint(meta.DocumentId, meta.Revision, entityCount, tag);
            var (token, expiresUtc) = _confirmationStore.Issue("/draw", meta.DocumentId, reqHash, planFp);
            return new
            {
                status = "dry_run",
                dry_run = true,
                action = "draw",
                clear_before_draw = clearBefore,
                entity_count = entityCount,
                planned_layers_count = plannedLayers,
                planned_shapes_count = plannedShapes,
                planned_annotations_count = plannedAnnots,
                document = doc.Name,
                document_id = meta.DocumentId,
                revision = meta.Revision,
                plan_fingerprint = planFp,
                confirmation_token = token,
                confirmation_expires_utc = expiresUtc.ToString("O"),
                require_destructive_confirmation = RequireDestructiveConfirmation
            };
        }

        private static void EnsureLayerInTr(Transaction tr, Database db, LayerTable lt, string layerName, short colorIndex)
        {
            if (string.IsNullOrWhiteSpace(layerName) || layerName == "0") return;
            try
            {
                if (!lt.Has(layerName))
                {
                    var ltr = new LayerTableRecord
                    {
                        Name = layerName,
                        Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(ColorMethod.ByAci, Math.Max((short)1, Math.Min((short)255, colorIndex)))
                    };
                    lt.Add(ltr);
                    tr.AddNewlyCreatedDBObject(ltr, true);
                }
            }
            catch { }
        }

        private static void ApplyEntityProps(Transaction tr, Database db, LayerTable lt, Entity ent, JsonElement item)
        {
            string layer = GetStr(item, "layer", "0");
            int color = GetInt(item, "color", -1);
            EnsureLayerInTr(tr, db, lt, layer, color > 0 ? (short)color : (short)7);
            try { ent.Layer = layer; } catch { }
            if (color >= 1 && color <= 255) ent.ColorIndex = color;
        }

        private static bool CreatePrimitiveEntity(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item)
        {
            string type = GetStr(item, "type", "line").ToLowerInvariant();
            Entity? created = null;

            switch (type)
            {
                case "line":
                    created = new Line(GetPt3d(item, "start", Point3d.Origin), GetPt3d(item, "end", new Point3d(100, 100, 0)));
                    break;
                case "polyline":
                case "lwpolyline":
                    created = BuildPolylineEntity(item);
                    break;
                case "rectangle":
                case "rect":
                    created = BuildRectangleEntity(item);
                    break;
                case "polygon":
                    created = BuildPolygonEntity(item);
                    break;
                case "circle":
                    created = new Circle(GetPt3d(item, "center", Point3d.Origin), Vector3d.ZAxis, Math.Max(0.001, GetDbl(item, "radius", 10.0)));
                    break;
                case "arc":
                    created = new Arc(GetPt3d(item, "center", Point3d.Origin), Math.Max(0.001, GetDbl(item, "radius", 10.0)),
                        GetDbl(item, "start_angle", 0.0) * Math.PI / 180.0, GetDbl(item, "end_angle", 90.0) * Math.PI / 180.0);
                    break;
                case "ellipse":
                    created = BuildEllipseEntity(item);
                    break;
                case "point":
                    created = new DBPoint(GetPt3d(item, "position", GetPt3d(item, "center", Point3d.Origin)));
                    break;
            }

            if (created == null) return false;
            ApplyEntityProps(tr, db, lt, created, item);
            ms.AppendEntity(created);
            tr.AddNewlyCreatedDBObject(created, true);
            return true;
        }

        private static Entity? BuildPolylineEntity(JsonElement item)
        {
            var pts = GetPts2d(item, "points");
            if (pts.Count < 2) return null;
            double width = GetDbl(item, "width", 0.0);
            var pl = new Polyline(pts.Count);
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0.0, width, width);
            pl.Closed = GetBool(item, "closed", false);
            return pl;
        }

        private static Entity BuildRectangleEntity(JsonElement item)
        {
            Point3d c1 = GetPt3d(item, "corner1", GetPt3d(item, "start", Point3d.Origin));
            Point3d c2 = GetPt3d(item, "corner2", GetPt3d(item, "end", new Point3d(100, 50, 0)));
            double w = GetDbl(item, "width", 0.0);
            var pl = new Polyline(4);
            pl.AddVertexAt(0, new Point2d(c1.X, c1.Y), 0, w, w);
            pl.AddVertexAt(1, new Point2d(c2.X, c1.Y), 0, w, w);
            pl.AddVertexAt(2, new Point2d(c2.X, c2.Y), 0, w, w);
            pl.AddVertexAt(3, new Point2d(c1.X, c2.Y), 0, w, w);
            pl.Closed = true;
            return pl;
        }

        private static Entity? BuildPolygonEntity(JsonElement item)
        {
            var pts = GetPts2d(item, "points");
            if (pts.Count == 0)
            {
                Point3d center = GetPt3d(item, "center", Point3d.Origin);
                double r = GetDbl(item, "radius", 50.0);
                int sides = Math.Max(3, GetInt(item, "sides", 6));
                double rotDeg = GetDbl(item, "rotation", 0.0);
                for (int i = 0; i < sides; i++)
                {
                    double ang = (rotDeg + i * 360.0 / sides) * Math.PI / 180.0;
                    pts.Add(new Point2d(center.X + r * Math.Cos(ang), center.Y + r * Math.Sin(ang)));
                }
            }
            if (pts.Count < 3) return null;
            var pl = new Polyline(pts.Count);
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            pl.Closed = true;
            return pl;
        }

        private static Entity BuildEllipseEntity(JsonElement item)
        {
            Point3d c = GetPt3d(item, "center", Point3d.Origin);
            double maj = Math.Max(0.01, GetDbl(item, "major_radius", 20.0));
            double min = Math.Max(0.01, GetDbl(item, "minor_radius", 10.0));
            double rot = GetDbl(item, "rotation", 0.0) * Math.PI / 180.0;
            double ratio = Math.Max(0.01, Math.Min(1.0, min / maj));
            var majVec = new Vector3d(maj * Math.Cos(rot), maj * Math.Sin(rot), 0);
            return new Ellipse(c, Vector3d.ZAxis, majVec, ratio, 0.0, 2 * Math.PI);
        }

        private static ObjectId EnsureTahomaTextStyle(Transaction tr, Database db)
        {
            const string styleName = "TAHOMA_MCP";
            try
            {
                var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                if (tst.Has(styleName))
                {
                    ObjectId existingId = tst[styleName];
                    if (tr.GetObject(existingId, OpenMode.ForWrite) is TextStyleTableRecord existingRec)
                        existingRec.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Tahoma", false, false, 0, 0);
                    return existingId;
                }

                tst.UpgradeOpen();
                var tstr = new TextStyleTableRecord
                {
                    Name = styleName,
                    Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Tahoma", false, false, 0, 0)
                };
                ObjectId newId = tst.Add(tstr);
                tr.AddNewlyCreatedDBObject(tstr, true);
                return newId;
            }
            catch { return db.Textstyle; }
        }

        private static bool CreateAnnotationEntity(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item)
        {
            string type = GetStr(item, "type", "text").ToLowerInvariant();
            ObjectId tahomaStyleId = EnsureTahomaTextStyle(tr, db);

            return type switch
            {
                "text" => CreateTextAnnotation(tr, db, lt, ms, item, tahomaStyleId),
                "mtext" => CreateMTextAnnotation(tr, db, lt, ms, item, tahomaStyleId),
                "dim_aligned" or "dim_linear" or "dimension" => CreateDimensionAnnotation(tr, db, lt, ms, item, type, tahomaStyleId),
                "leader" => CreateLeaderAnnotation(tr, db, lt, ms, item, tahomaStyleId),
                "hatch" => CreateHatchAnnotation(tr, db, lt, ms, item),
                _ => false
            };
        }

        private static bool CreateTextAnnotation(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item, ObjectId tahomaStyleId)
        {
            Point3d pos = GetPt3d(item, "position", Point3d.Origin);
            string txtVal = GetStr(item, "text", "");
            if (string.IsNullOrWhiteSpace(txtVal)) return false;
            double height = Math.Max(0.05, GetDbl(item, "height", 2.5));
            double rot = GetDbl(item, "rotation", 0.0) * Math.PI / 180.0;
            string align = GetStr(item, "align", "left").ToLowerInvariant();

            var dbText = new DBText { Position = pos, Height = height, TextString = txtVal, Rotation = rot, TextStyleId = tahomaStyleId };
            if (align == "center") { dbText.HorizontalMode = TextHorizontalMode.TextCenter; dbText.VerticalMode = TextVerticalMode.TextVerticalMid; dbText.AlignmentPoint = pos; }
            else if (align == "right") { dbText.HorizontalMode = TextHorizontalMode.TextRight; dbText.VerticalMode = TextVerticalMode.TextVerticalMid; dbText.AlignmentPoint = pos; }

            ApplyEntityProps(tr, db, lt, dbText, item);
            ms.AppendEntity(dbText);
            tr.AddNewlyCreatedDBObject(dbText, true);
            try { dbText.AdjustAlignment(db); } catch { }
            return true;
        }

        private static bool CreateMTextAnnotation(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item, ObjectId tahomaStyleId)
        {
            Point3d pos = GetPt3d(item, "position", Point3d.Origin);
            string txtVal = GetStr(item, "text", "");
            if (string.IsNullOrWhiteSpace(txtVal)) return false;
            var mtext = new MText
            {
                Location = pos,
                TextHeight = Math.Max(0.05, GetDbl(item, "height", 2.5)),
                Width = GetDbl(item, "width", 50.0),
                Contents = txtVal,
                TextStyleId = tahomaStyleId
            };
            ApplyEntityProps(tr, db, lt, mtext, item);
            ms.AppendEntity(mtext);
            tr.AddNewlyCreatedDBObject(mtext, true);
            return true;
        }

        private static bool CreateDimensionAnnotation(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item, string type, ObjectId tahomaStyleId)
        {
            Point3d p1 = GetPt3d(item, "point1", GetPt3d(item, "start", Point3d.Origin));
            Point3d p2 = GetPt3d(item, "point2", GetPt3d(item, "end", new Point3d(10, 0, 0)));
            Point3d dimPt = GetPt3d(item, "dim_line_point", new Point3d((p1.X + p2.X) / 2.0, Math.Min(p1.Y, p2.Y) - 1.5, 0));
            string txtOverride = GetStr(item, "text", "");
            double h = Math.Max(0.1, GetDbl(item, "height", 0.35));
            double asz = Math.Max(0.08, GetDbl(item, "arrow_size", h * 0.75));
            double rotDeg = GetDbl(item, "rotation", 0.0);

            Dimension dim = type == "dim_aligned"
                ? new AlignedDimension(p1, p2, dimPt, txtOverride, db.Dimstyle)
                : new RotatedDimension(rotDeg * Math.PI / 180.0, p1, p2, dimPt, txtOverride, db.Dimstyle);

            dim.TextStyleId = tahomaStyleId;
            dim.Dimtxt = h; dim.Dimasz = asz; dim.Dimexe = h * 0.45; dim.Dimexo = h * 0.25; dim.Dimgap = h * 0.22;
            dim.Dimtad = 1; dim.Dimtih = false; dim.Dimtoh = false; dim.Dimtix = true; dim.Dimtofl = true;
            dim.Dimdec = 2; dim.Dimdsep = ',';
            dim.Dimclrd = Autodesk.AutoCAD.Colors.Color.FromColorIndex(ColorMethod.ByAci, 3);
            dim.Dimclre = Autodesk.AutoCAD.Colors.Color.FromColorIndex(ColorMethod.ByAci, 8);
            dim.Dimclrt = Autodesk.AutoCAD.Colors.Color.FromColorIndex(ColorMethod.ByAci, 2);

            ApplyEntityProps(tr, db, lt, dim, item);
            ms.AppendEntity(dim);
            tr.AddNewlyCreatedDBObject(dim, true);
            try { dim.RecomputeDimensionBlock(true); } catch { }
            return true;
        }

        private static bool CreateLeaderAnnotation(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item, ObjectId tahomaStyleId)
        {
            var pts = GetPts2d(item, "points");
            if (pts.Count < 2) return false;
            string txtVal = GetStr(item, "text", "");
            double h = Math.Max(0.1, GetDbl(item, "height", 0.35));

            var pl = new Polyline(pts.Count);
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            ApplyEntityProps(tr, db, lt, pl, item);
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);

            if (!string.IsNullOrEmpty(txtVal))
            {
                Point2d last = pts[pts.Count - 1];
                var lbl = new DBText { Position = new Point3d(last.X + h * 0.4, last.Y, 0), Height = h, TextString = txtVal, TextStyleId = tahomaStyleId };
                ApplyEntityProps(tr, db, lt, lbl, item);
                ms.AppendEntity(lbl);
                tr.AddNewlyCreatedDBObject(lbl, true);
            }
            return true;
        }

        private static bool CreateHatchAnnotation(Transaction tr, Database db, LayerTable lt, BlockTableRecord ms, JsonElement item)
        {
            var pts = GetPts2d(item, "points");
            if (pts.Count < 3) return false;
            var pl = new Polyline(pts.Count);
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            pl.Closed = true;
            ApplyEntityProps(tr, db, lt, pl, item);
            ObjectId polyId = ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);

            try
            {
                string pat = GetStr(item, "pattern", "ANSI31").ToUpperInvariant();
                double scale = Math.Max(0.01, GetDbl(item, "scale", 1.0));
                var hatch = new Hatch();
                ApplyEntityProps(tr, db, lt, hatch, item);
                ms.AppendEntity(hatch);
                tr.AddNewlyCreatedDBObject(hatch, true);
                hatch.SetHatchPattern(HatchPatternType.PreDefined, pat);
                hatch.PatternScale = scale;
                hatch.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection { polyId });
                hatch.EvaluateHatch(true);
            }
            catch { }
            return true;
        }

        private static object InspectModelSpace(Document doc)
        {
            Database db = doc.Database;
            var entities = new List<object>();
            var countsByType = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void AddCount(string t) => countsByType[t] = countsByType.TryGetValue(t, out int c) ? c + 1 : 1;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var layerColors = ReadLayerColorMap(tr, db);
                var parcelSiteMap = BuildParcelSiteMap(tr, db);
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId id in ms)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                    int col = ent.ColorIndex;
                    if (col == 256 || col <= 0)
                        col = layerColors.TryGetValue(ent.Layer, out int lc) ? lc : 7;

                    if (!InspectCadPrimitiveOrAnnotEntity(tr, ent, col, entities, AddCount) &&
                        !InspectCivilModelEntity(tr, ent, col, parcelSiteMap, entities, AddCount))
                    {
                        ClassifyOtherEntityInModelSpace(tr, ent, col, entities, AddCount);
                    }
                }
                tr.Commit();
            }

            return new { status = "success", count = entities.Count, counts_by_type = countsByType, entities = entities };
        }

        private static Dictionary<string, int> ReadLayerColorMap(Transaction tr, Database db)
        {
            var layerColors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId lid in lt)
                if (tr.GetObject(lid, OpenMode.ForRead) is LayerTableRecord ltr)
                    layerColors[ltr.Name] = Math.Abs(ltr.Color.ColorIndex);
            return layerColors;
        }

        private static Dictionary<ObjectId, (string Name, string Handle)> BuildParcelSiteMap(Transaction tr, Database db)
        {
            var parcelSiteMap = new Dictionary<ObjectId, (string Name, string Handle)>();
            try
            {
                CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
                foreach (ObjectId sId in cdoc.GetSiteIds())
                {
                    if (sId.IsNull || sId.IsErased || tr.GetObject(sId, OpenMode.ForRead) is not Site st) continue;
                    string sName = st.Name, sHandle = st.Handle.ToString();
                    foreach (ObjectId pid in st.GetParcelIds()) parcelSiteMap[pid] = (sName, sHandle);
                }
            }
            catch { }
            return parcelSiteMap;
        }

        private static bool InspectCadPrimitiveOrAnnotEntity(
            Transaction tr, Entity ent, int col, List<object> entities, Action<string> addCount)
        {
            if (ent is Line ln)
            {
                entities.Add(new { type = "LINE", layer = ln.Layer, color = col, p1 = new[] { Math.Round(ln.StartPoint.X, 4), Math.Round(ln.StartPoint.Y, 4) }, p2 = new[] { Math.Round(ln.EndPoint.X, 4), Math.Round(ln.EndPoint.Y, 4) } });
                addCount("LINE"); return true;
            }
            if (ent is Polyline pl)
            {
                var pts = new List<double[]>();
                for (int i = 0; i < pl.NumberOfVertices; i++) { Point2d pt = pl.GetPoint2dAt(i); pts.Add(new[] { Math.Round(pt.X, 4), Math.Round(pt.Y, 4) }); }
                entities.Add(new { type = "LWPOLYLINE", layer = pl.Layer, color = col, closed = pl.Closed ? 1 : 0, pts = pts });
                addCount("LWPOLYLINE"); return true;
            }
            if (ent is Circle cir)
            {
                entities.Add(new { type = "CIRCLE", layer = cir.Layer, color = col, c = new[] { Math.Round(cir.Center.X, 4), Math.Round(cir.Center.Y, 4) }, r = Math.Round(cir.Radius, 4) });
                addCount("CIRCLE"); return true;
            }
            if (ent is Arc arc)
            {
                entities.Add(new { type = "ARC", layer = arc.Layer, color = col, c = new[] { Math.Round(arc.Center.X, 4), Math.Round(arc.Center.Y, 4) }, r = Math.Round(arc.Radius, 4), sa = Math.Round(arc.StartAngle, 4), ea = Math.Round(arc.EndAngle, 4) });
                addCount("ARC"); return true;
            }
            if (ent is RotatedDimension or AlignedDimension)
            {
                InspectDimensionEntity(ent, col, entities);
                addCount("DIMENSION"); return true;
            }
            if (ent is DBText txt)
            {
                Point3d p = (txt.HorizontalMode != TextHorizontalMode.TextLeft && txt.AlignmentPoint != Point3d.Origin) ? txt.AlignmentPoint : txt.Position;
                int align = txt.HorizontalMode == TextHorizontalMode.TextCenter ? 1 : txt.HorizontalMode == TextHorizontalMode.TextRight ? 2 : 0;
                entities.Add(new { type = "TEXT", layer = txt.Layer, color = col, p = new[] { Math.Round(p.X, 4), Math.Round(p.Y, 4) }, h = Math.Round(txt.Height, 4), align, text = txt.TextString });
                addCount("TEXT"); return true;
            }
            if (ent is MText mtxt)
            {
                entities.Add(new { type = "TEXT", layer = mtxt.Layer, color = col, p = new[] { Math.Round(mtxt.Location.X, 4), Math.Round(mtxt.Location.Y, 4) }, h = Math.Round(mtxt.TextHeight, 4), align = 0, text = mtxt.Text });
                addCount("TEXT"); return true;
            }
            if (ent is ATable tbl)
            {
                InspectTableEntity(tbl, col, entities);
                addCount("TABLE"); return true;
            }
            if (ent is BlockReference blk)
            {
                InspectBlockRefEntity(tr, blk, col, entities);
                addCount("BLOCK_REFERENCE"); return true;
            }
            return false;
        }

        private static void InspectDimensionEntity(Entity ent, int col, List<object> entities)
        {
            if (ent is RotatedDimension rdim)
            {
                string dtxt = !string.IsNullOrWhiteSpace(rdim.DimensionText) && rdim.DimensionText != "<>" ? rdim.DimensionText : rdim.Measurement.ToString("0.##", new CultureInfo("vi-VN")) + "m";
                entities.Add(new { type = "DIMENSION", dim_type = "RotatedDimension", layer = rdim.Layer, color = col, p1 = new[] { Math.Round(rdim.XLine1Point.X, 4), Math.Round(rdim.XLine1Point.Y, 4) }, p2 = new[] { Math.Round(rdim.XLine2Point.X, 4), Math.Round(rdim.XLine2Point.Y, 4) }, dim_pt = new[] { Math.Round(rdim.DimLinePoint.X, 4), Math.Round(rdim.DimLinePoint.Y, 4) }, h = Math.Round(rdim.Dimtxt > 0 ? rdim.Dimtxt : 0.35, 4), asz = Math.Round(rdim.Dimasz > 0 ? rdim.Dimasz : 0.25, 4), text = dtxt });
            }
            else if (ent is AlignedDimension adim)
            {
                string dtxt = !string.IsNullOrWhiteSpace(adim.DimensionText) && adim.DimensionText != "<>" ? adim.DimensionText : adim.Measurement.ToString("0.##", new CultureInfo("vi-VN")) + "m";
                entities.Add(new { type = "DIMENSION", dim_type = "AlignedDimension", layer = adim.Layer, color = col, p1 = new[] { Math.Round(adim.XLine1Point.X, 4), Math.Round(adim.XLine1Point.Y, 4) }, p2 = new[] { Math.Round(adim.XLine2Point.X, 4), Math.Round(adim.XLine2Point.Y, 4) }, dim_pt = new[] { Math.Round(adim.DimLinePoint.X, 4), Math.Round(adim.DimLinePoint.Y, 4) }, h = Math.Round(adim.Dimtxt > 0 ? adim.Dimtxt : 0.35, 4), asz = Math.Round(adim.Dimasz > 0 ? adim.Dimasz : 0.25, 4), text = dtxt });
            }
        }

        private static void InspectTableEntity(ATable tbl, int col, List<object> entities)
        {
            double[] pos = new[] { Math.Round(tbl.Position.X, 4), Math.Round(tbl.Position.Y, 4), Math.Round(tbl.Position.Z, 4) };
            double w = Math.Round(tbl.Width, 4), h = Math.Round(tbl.Height, 4);
            double[] bbox = new double[] { pos[0], pos[1] - h, pos[0] + w, pos[1] };
            try { Extents3d ext = tbl.GeometricExtents; bbox = new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; } catch { }
            entities.Add(new { type = "TABLE", layer = tbl.Layer, color = col, handle = tbl.Handle.ToString(), position = pos, width = w, height = h, rows = tbl.Rows.Count, columns = tbl.Columns.Count, bounding_box = bbox });
        }

        private static void InspectBlockRefEntity(Transaction tr, BlockReference blk, int col, List<object> entities)
        {
            string bName = "";
            try
            {
                ObjectId btrId = blk.IsDynamicBlock ? blk.DynamicBlockTableRecord : blk.BlockTableRecord;
                if (tr.GetObject(btrId, OpenMode.ForRead) is BlockTableRecord btr) bName = btr.Name;
            }
            catch { bName = blk.Name; }

            double[] pos = new[] { Math.Round(blk.Position.X, 4), Math.Round(blk.Position.Y, 4), Math.Round(blk.Position.Z, 4) };
            double[] bbox = new double[] { pos[0] - 1.0, pos[1] - 1.0, pos[0] + 1.0, pos[1] + 1.0 };
            try { Extents3d ext = blk.GeometricExtents; bbox = new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; } catch { }
            entities.Add(new { type = "BLOCK_REFERENCE", layer = blk.Layer, color = col, handle = blk.Handle.ToString(), block_name = bName, position = pos, bounding_box = bbox });
        }

        private static bool InspectCivilModelEntity(
            Transaction tr, Entity ent, int col, Dictionary<ObjectId, (string Name, string Handle)> parcelSiteMap,
            List<object> entities, Action<string> addCount)
        {
            if (ent is CivilParcel parcel)
            {
                InspectModelParcel(tr, parcel, col, parcelSiteMap, entities);
                addCount("CIVIL_PARCEL"); return true;
            }
            if (ent is ParcelSegment ps)
            {
                double len = 0.0; try { len = Math.Round(ps.StartPoint.DistanceTo(ps.EndPoint), 4); } catch { }
                string segType = "Line"; try { segType = ps.BaseCurve is Arc ? "Curve" : ps.GetType().Name; } catch { }
                double[] p1 = new double[] { 0, 0 }, p2 = new double[] { 0, 0 }, bbox = new double[] { 0, 0, 0, 0 };
                try { p1 = new[] { Math.Round(ps.StartPoint.X, 4), Math.Round(ps.StartPoint.Y, 4) }; p2 = new[] { Math.Round(ps.EndPoint.X, 4), Math.Round(ps.EndPoint.Y, 4) }; Extents3d ext = ps.GeometricExtents; bbox = new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; } catch { }
                entities.Add(new { type = "CIVIL_PARCEL_SEGMENT", layer = ps.Layer, color = col, handle = ps.Handle.ToString(), length = len, segment_type = segType, p1, p2, bounding_box = bbox });
                addCount("CIVIL_PARCEL_SEGMENT"); return true;
            }
            if (ent is Alignment al)
            {
                double startX = 0, startY = 0, endX = 0, endY = 0;
                try { al.PointLocation(al.StartingStation, 0, ref startX, ref startY); } catch { }
                try { al.PointLocation(al.EndingStation, 0, ref endX, ref endY); } catch { }
                double[] bbox = SafeGet(() => { Extents3d ext = al.GeometricExtents; return new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; }, new double[] { 0, 0, 0, 0 });
                entities.Add(new { type = "CIVIL_ALIGNMENT", layer = al.Layer, color = col, handle = al.Handle.ToString(), name = SafeGet(() => al.Name, ""), length = SafeGet(() => Math.Round(al.Length, 4), 0.0), style = SafeGet(() => al.StyleName, ""), start_point = new[] { Math.Round(startX, 4), Math.Round(startY, 4) }, end_point = new[] { Math.Round(endX, 4), Math.Round(endY, 4) }, bounding_box = bbox });
                addCount("CIVIL_ALIGNMENT"); return true;
            }
            if (ent is CivSurface surf)
            {
                string stype = surf is CivilTinSurface ? "TIN" : (surf is CivilGridSurface ? "Grid" : "Volume");
                double[] bbox = SafeGet(() => { Extents3d ext = surf.GeometricExtents; return new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; }, new double[] { 0, 0, 0, 0 });
                entities.Add(new { type = "CIVIL_SURFACE", layer = surf.Layer, color = col, handle = surf.Handle.ToString(), name = SafeGet(() => surf.Name, ""), surface_type = stype, style = SafeGet(() => surf.StyleName, ""), bounding_box = bbox });
                addCount("CIVIL_SURFACE"); return true;
            }
            if (ent is Corridor corr)
            {
                double[] bbox = SafeGet(() => { Extents3d ext = corr.GeometricExtents; return new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4) }; }, new double[] { 0, 0, 0, 0 });
                entities.Add(new { type = "CIVIL_CORRIDOR", layer = corr.Layer, color = col, handle = corr.Handle.ToString(), name = SafeGet(() => corr.Name, ""), style = SafeGet(() => corr.StyleName, ""), bounding_box = bbox });
                addCount("CIVIL_CORRIDOR"); return true;
            }
            return false;
        }

        private static void InspectModelParcel(
            Transaction tr, CivilParcel parcel, int col, Dictionary<ObjectId, (string Name, string Handle)> parcelSiteMap, List<object> entities)
        {
            double areaVal = SafeGet(() => Math.Round(parcel.Area, 4), 0.0);
            double perimVal = GetParcelPerimeter(parcel);
            string siteName = "", siteIdStr = "";
            if (parcelSiteMap.TryGetValue(parcel.ObjectId, out var sInfo)) { siteName = sInfo.Name; siteIdStr = sInfo.Handle; }
            else
            {
                try { if (!parcel.OwnerId.IsNull && tr.GetObject(parcel.OwnerId, OpenMode.ForRead) is Site st) { siteName = st.Name; siteIdStr = st.Handle.ToString(); } } catch { }
            }

            double[] minPt = new double[] { 0, 0, 0 }, maxPt = new double[] { 0, 0, 0 }, centroid = new double[] { 0, 0 }, bbox = new double[] { 0, 0, 0, 0 };
            try
            {
                Extents3d ext = parcel.GeometricExtents;
                minPt = new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MinPoint.Z, 4) };
                maxPt = new[] { Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4), Math.Round(ext.MaxPoint.Z, 4) };
                centroid = new[] { Math.Round(parcel.Centroid.X, 4), Math.Round(parcel.Centroid.Y, 4) };
                bbox = new[] { minPt[0], minPt[1], maxPt[0], maxPt[1] };
            }
            catch
            {
                try
                {
                    Extents3d ext = parcel.GeometricExtents;
                    minPt = new[] { Math.Round(ext.MinPoint.X, 4), Math.Round(ext.MinPoint.Y, 4), Math.Round(ext.MinPoint.Z, 4) };
                    maxPt = new[] { Math.Round(ext.MaxPoint.X, 4), Math.Round(ext.MaxPoint.Y, 4), Math.Round(ext.MaxPoint.Z, 4) };
                    centroid = new[] { Math.Round((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, 4), Math.Round((ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, 4) };
                    bbox = new[] { minPt[0], minPt[1], maxPt[0], maxPt[1] };
                }
                catch { }
            }

            entities.Add(new
            {
                type = "CIVIL_PARCEL",
                layer = parcel.Layer,
                color = col,
                handle = parcel.Handle.ToString(),
                name = SafeGet(() => parcel.Name, ""),
                number = SafeGet(() => (int)parcel.Number, 0),
                area = areaVal,
                area_m2 = areaVal,
                perimeter_m = perimVal,
                site_name = siteName,
                site_id = siteIdStr,
                style = SafeGet(() => parcel.StyleName, ""),
                style_id = SafeGet(() => parcel.StyleId.Handle.ToString(), ""),
                tax_id = SafeGet(() => parcel.TaxId.ToString(), ""),
                min_point = minPt,
                max_point = maxPt,
                centroid = centroid,
                bounding_box = bbox
            });
        }
    }
}
