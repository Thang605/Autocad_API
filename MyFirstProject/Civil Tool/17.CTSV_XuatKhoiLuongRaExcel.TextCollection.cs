using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        #region ===== TEXT-BASED QUANTITY COLLECTION =====

        /// <summary>
        /// Thu thập khối lượng vật liệu từ Text (Dạng 1: QTO Table explode + Dạng 2: Text vàng)
        /// </summary>
        private static List<MaterialVolumeInfo> CollectMaterialVolumeFromText(SampleLineGroup sampleLineGroup, Transaction tr, double offsetXPercent = 5, double offsetYPercent = 15, bool drawRangePolyline = false)
        {
            List<MaterialVolumeInfo> materialInfoList = new();

            try
            {
                // Lấy thứ tự materials từ QTOMaterialList
                _currentQTOMaterialOrder = GetMaterialOrderFromQTO(sampleLineGroup);
                if (_currentQTOMaterialOrder.Count > 0)
                {
                    A.Ed.WriteMessage($"\n  📋 Thứ tự vật liệu từ Material List: {string.Join(", ", _currentQTOMaterialOrder)}");
                }

                // ===== Build SectionView map từ SectionViewGroup API (chính xác cho multi-group) =====
                var sectionViewMap = new Dictionary<ObjectId, SectionView>();

                SectionViewGroupCollection sectionViewGroupCollection = sampleLineGroup.SectionViewGroups;
                A.Ed.WriteMessage($"\n  📊 Tìm thấy {sectionViewGroupCollection.Count} SectionViewGroup(s)");

                // Duyệt tất cả SectionViewGroups để tìm SectionViews
                foreach (SectionViewGroup svGroup in sectionViewGroupCollection)
                {
                    ObjectIdCollection sectionViewIds = svGroup.GetSectionViewIds();
                    foreach (ObjectId svId in sectionViewIds)
                    {
                        try
                        {
                            SectionView? sv = tr.GetObject(svId, OpenMode.ForRead) as SectionView;
                            if (sv != null)
                            {
                                // Nếu đã có SectionView cho SampleLine này, giữ cái đầu tiên
                                if (!sectionViewMap.ContainsKey(sv.SampleLineId))
                                {
                                    sectionViewMap[sv.SampleLineId] = sv;
                                }
                            }
                        }
                        catch { }
                    }
                }

                A.Ed.WriteMessage($"\n  📊 Mapped {sectionViewMap.Count} SectionViews cho {sampleLineGroup.GetSampleLineIds().Count} sample lines");

                // ===== Thu thập AECC_TABLE entities và text vàng từ ModelSpace =====
                BlockTable? bt = tr.GetObject(A.Db.BlockTableId, OpenMode.ForRead) as BlockTable;
                if (bt == null) return materialInfoList;
                BlockTableRecord? btr = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                if (btr == null) return materialInfoList;

                var allAeccTables = new List<Autodesk.AutoCAD.DatabaseServices.Entity>();
                var allYellowTexts = new List<(string Text, double X, double Y)>();

                var dbTextClass = RXClass.GetClass(typeof(DBText));
                var mTextClass = RXClass.GetClass(typeof(MText));

                foreach (ObjectId entityId in btr)
                {
                    try
                    {
                        string dxfName = entityId.ObjectClass.DxfName;
                        bool isTable = dxfName.Contains("AECC") && dxfName.Contains("TABLE");
                        bool isText = entityId.ObjectClass.IsDerivedFrom(dbTextClass);
                        bool isMText = entityId.ObjectClass.IsDerivedFrom(mTextClass);

                        if (!isTable && !isText && !isMText) continue;

                        var dbObj = tr.GetObject(entityId, OpenMode.ForRead);
                        if (isTable && dbObj is Autodesk.AutoCAD.DatabaseServices.Entity ent)
                        {
                            allAeccTables.Add(ent);
                        }
                        // Thu thập text vàng (ColorIndex = 2)
                        else if (isText && dbObj is DBText dbText && dbText.ColorIndex == 2)
                        {
                            allYellowTexts.Add((dbText.TextString ?? "", dbText.Position.X, dbText.Position.Y));
                        }
                        else if (isMText && dbObj is MText mText && mText.ColorIndex == 2)
                        {
                            string cleanText = CleanMTextFormatting(mText.Contents ?? "");
                            allYellowTexts.Add((cleanText, mText.Location.X, mText.Location.Y));
                        }
                    }
                    catch { }
                }

                A.Ed.WriteMessage($"\n  📊 ModelSpace: {allAeccTables.Count} AECC Tables, {allYellowTexts.Count} text vàng");

                // ===== DẠNG 1: Flatten-explode tất cả QTO Tables → thu thập TẤT CẢ texts + tọa độ =====
                var allTextsFromTables = new List<(string Text, double X, double Y)>();

                foreach (var tableEntity in allAeccTables)
                {
                    try
                    {
                        FlattenExplodeToTexts(tableEntity, allTextsFromTables);
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n  ⚠️ Lỗi explode QTO Table: {ex.Message}");
                    }
                }

                A.Ed.WriteMessage($"\n  📦 Flatten explode: {allTextsFromTables.Count} texts từ {allAeccTables.Count} QTO Tables");

                // ===== Duyệt từng SampleLine =====
                ObjectIdCollection sampleLineIds = sampleLineGroup.GetSampleLineIds();
                A.Ed.WriteMessage($"\n  - Tìm thấy {sampleLineIds.Count} sample lines trong group.");

                foreach (ObjectId sampleLineId in sampleLineIds)
                {
                    try
                    {
                        SampleLine? sampleLine = tr.GetObject(sampleLineId, OpenMode.ForRead) as SampleLine;
                        if (sampleLine == null) continue;

                        double station = sampleLine.Station;
                        string stakeName = sampleLine.Name ?? FormatStation(station);

                        A.Ed.WriteMessage($"\n  📍 Xử lý cọc: {stakeName} (Station: {FormatStation(station)})");

                        // Tìm SectionView tương ứng từ map đã build từ SectionViewGroup
                        if (!sectionViewMap.TryGetValue(sampleLineId, out SectionView? sectionView) || sectionView == null)
                        {
                            A.Ed.WriteMessage($"\n     ⚠️  Không tìm thấy SectionView cho cọc này → bỏ qua");
                            continue;
                        }

                        // Lấy bounding box của SectionView (mở rộng theo tham số)
                        var svBounds = sectionView.GeometricExtents;
                        double svWidth = svBounds.MaxPoint.X - svBounds.MinPoint.X;
                        double svHeight = svBounds.MaxPoint.Y - svBounds.MinPoint.Y;
                        double marginX = svWidth * (offsetXPercent / 100.0);
                        double marginY = svHeight * (offsetYPercent / 100.0);
                        double svMinX = svBounds.MinPoint.X - marginX;
                        double svMinY = svBounds.MinPoint.Y - marginY;
                        double svMaxX = svBounds.MaxPoint.X + marginX;
                        double svMaxY = svBounds.MaxPoint.Y + marginY;

                        // Vẽ Polyline thể hiện phạm vi lọc text (nếu được bật)
                        if (drawRangePolyline)
                        {
                            try
                            {
                                BlockTable? btPoly = tr.GetObject(A.Db.BlockTableId, OpenMode.ForRead) as BlockTable;
                                if (btPoly != null)
                                {
                                    BlockTableRecord? btrPoly = tr.GetObject(btPoly[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;
                                    if (btrPoly != null)
                                    {
                                        Polyline rangePoly = new Polyline();
                                        rangePoly.AddVertexAt(0, new Point2d(svMinX, svMinY), 0, 0, 0);
                                        rangePoly.AddVertexAt(1, new Point2d(svMaxX, svMinY), 0, 0, 0);
                                        rangePoly.AddVertexAt(2, new Point2d(svMaxX, svMaxY), 0, 0, 0);
                                        rangePoly.AddVertexAt(3, new Point2d(svMinX, svMaxY), 0, 0, 0);
                                        rangePoly.Closed = true;
                                        rangePoly.ColorIndex = 4; // Cyan
                                        rangePoly.Layer = "0";
                                        btrPoly.AppendEntity(rangePoly);
                                        tr.AddNewlyCreatedDBObject(rangePoly, true);
                                    }
                                }
                            }
                            catch (System.Exception ex)
                            {
                                A.Ed.WriteMessage($"\n     ⚠️  Lỗi vẽ polyline phạm vi: {ex.Message}");
                            }
                        }

                        // Ordered list để giữ thứ tự theo Y (trên → dưới)
                        var materialAreas = new Dictionary<string, double>();
                        var materialOrder = new List<string>(); // Thứ tự vật liệu theo Y (trên → dưới)
                        var materialSourceType = new Dictionary<string, int>(); // 1 = Dạng 1 (QTO Table), 2 = Dạng 2 (Text vàng)

                        // ===== DẠNG 1: Coordinate-based matching =====
                        // Lọc texts từ QTO Tables nằm trong SectionView
                        int qtoCount = 0;
                        var textsInSV = allTextsFromTables
                            .Where(t => t.X >= svMinX && t.X <= svMaxX && t.Y >= svMinY && t.Y <= svMaxY)
                            .ToList();

                        if (textsInSV.Count > 0)
                        {
                            A.Ed.WriteMessage($"\n     🔍 Tìm thấy {textsInSV.Count} texts từ QTO Table trong SectionView");

                            // === BƯỚC 0: Loại bỏ text trùng lặp ===
                            // FlattenExplodeToTexts explode 2 cấp có thể tạo ra text trùng (cùng nội dung, cùng vị trí)
                            int beforeDedup = textsInSV.Count;
                            textsInSV = textsInSV
                                .GroupBy(t => (t.Text, XRound: Math.Round(t.X, 0), YRound: Math.Round(t.Y, 0)))
                                .Select(g => g.First())
                                .ToList();
                            if (textsInSV.Count < beforeDedup)
                            {
                                A.Ed.WriteMessage($"\n     🔄 Loại bỏ {beforeDedup - textsInSV.Count} text trùng lặp → còn {textsInSV.Count}");
                            }

                            // === BƯỚC 1: Phân loại texts ===
                            var nameTexts = new List<(string Name, double X, double Y)>();
                            var valueTexts = new List<(double Value, string Unit, double X, double Y)>();

                            foreach (var (text, x, y) in textsInSV)
                            {
                                string trimmed = text.Trim();

                                // Kiểm tra nếu text kết thúc bằng ":" → name text
                                if (trimmed.EndsWith(":"))
                                {
                                    string cleanName = trimmed.TrimEnd(':', ' ');
                                    if (!string.IsNullOrWhiteSpace(cleanName))
                                    {
                                        nameTexts.Add((cleanName, x, y));
                                    }
                                    continue;
                                }

                                // Kiểm tra nếu text bắt đầu bằng số → value text (bao gồm cả giá trị 0.00)
                                if (Regex.IsMatch(trimmed, @"^\d"))
                                {
                                    var (numVal, unit) = ExtractNumberAndUnit(trimmed);
                                    valueTexts.Add((numVal, unit, x, y));
                                    continue;
                                }

                                // Text không phải name cũng không phải value → bỏ qua
                            }

                            A.Ed.WriteMessage($"\n     📊 Phân loại: {nameTexts.Count} tên, {valueTexts.Count} giá trị");

                            // === BƯỚC 2: Loại bỏ nameTexts trùng tên (giữ entry đầu tiên theo Y cao nhất) ===
                            var uniqueNameTexts = nameTexts
                                .OrderByDescending(n => n.Y)
                                .GroupBy(n => n.Name)
                                .Select(g => g.First())
                                .OrderByDescending(n => n.Y)
                                .ToList();
                            if (uniqueNameTexts.Count < nameTexts.Count)
                            {
                                A.Ed.WriteMessage($"\n     🔄 Loại bỏ {nameTexts.Count - uniqueNameTexts.Count} tên trùng lặp → còn {uniqueNameTexts.Count}");
                            }

                            // === BƯỚC 3: Ghép cặp name-value theo cùng Y (coordinate-based) ===
                            double yTolerance = 1.0;
                            var usedValueIndices = new HashSet<int>();

                            foreach (var (name, nameX, nameY) in uniqueNameTexts)
                            {
                                // Tìm value text có cùng Y (tolerance nhỏ), chưa được sử dụng
                                int bestIdx = -1;
                                double bestYDist = double.MaxValue;

                                for (int vi = 0; vi < valueTexts.Count; vi++)
                                {
                                    if (usedValueIndices.Contains(vi)) continue;
                                    double yDist = Math.Abs(valueTexts[vi].Y - nameY);
                                    if (yDist < yTolerance && yDist < bestYDist)
                                    {
                                        bestYDist = yDist;
                                        bestIdx = vi;
                                    }
                                }

                                if (bestIdx >= 0)
                                {
                                    usedValueIndices.Add(bestIdx);
                                    double numValue = valueTexts[bestIdx].Value;
                                    string unit = valueTexts[bestIdx].Unit;

                                    if (!materialAreas.ContainsKey(name))
                                    {
                                        materialOrder.Add(name);
                                        materialSourceType[name] = 1;
                                    }
                                    materialAreas[name] = numValue;
                                    qtoCount++;
                                    A.Ed.WriteMessage($"\n     📝 [{name}] = {numValue} {unit} (Y gap={bestYDist:F2})");
                                }
                                else
                                {
                                    A.Ed.WriteMessage($"\n     ⚠️  Không tìm thấy giá trị cho [{name}] (Y={nameY:F1})");
                                }
                            }
                        }

                        if (qtoCount > 0)
                        {
                            A.Ed.WriteMessage($"\n     ✓ Dạng 1 (QTO Table): {qtoCount} giá trị từ {materialAreas.Count} vật liệu");
                        }
                        else
                        {
                            A.Ed.WriteMessage($"\n     ℹ️  Không tìm thấy QTO Table block trong SectionView này");
                        }

                        // ===== DẠNG 2: Text vàng trong SectionView (bổ sung) =====
                        // Dùng coordinate-based matching tương tự Dạng 1:
                        // - Name texts: kết thúc bằng ":"
                        // - Value texts: bắt đầu bằng số
                        // - Single texts: chứa cả tên + giá trị (ví dụ "Rọ đá: 21.00 m2")
                        int yellowCount = 0;

                        // Thu thập yellow texts trong bounds (đã mở rộng 10%)
                        var yellowTextsInSV = new List<(string Text, double X, double Y)>();
                        foreach (var (text, x, y) in allYellowTexts)
                        {
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            if (x < svMinX || x > svMaxX) continue;
                            if (y < svMinY || y > svMaxY) continue;
                            yellowTextsInSV.Add((text, x, y));
                        }

                        if (yellowTextsInSV.Count > 0)
                        {
                            A.Ed.WriteMessage($"\n     🔍 Tìm thấy {yellowTextsInSV.Count} text vàng trong SectionView");

                            // Phân loại texts
                            var yellowNameTexts = new List<(string Name, double X, double Y, int Index)>();
                            var yellowValueTexts = new List<(double Value, string Unit, double X, double Y, int Index)>();
                            var yellowSingleResults = new List<(string Name, double Value, double Y)>();

                            for (int i = 0; i < yellowTextsInSV.Count; i++)
                            {
                                string trimmed = yellowTextsInSV[i].Text.Trim();

                                // Thử parse dạng "Tên: giá_trị đơn_vị" (single text)
                                var parsedSingle = TryParseYellowText(trimmed);
                                if (parsedSingle.HasValue && parsedSingle.Value.Name != "Text vàng")
                                {
                                    yellowSingleResults.Add((parsedSingle.Value.Name, parsedSingle.Value.Value, yellowTextsInSV[i].Y));
                                    A.Ed.WriteMessage($"\n     📗 [{parsedSingle.Value.Name}] = {parsedSingle.Value.Value} (single text vàng)");
                                    continue;
                                }

                                // Name text: kết thúc bằng ":"
                                if (trimmed.EndsWith(":"))
                                {
                                    string cleanName = trimmed.TrimEnd(':', ' ');
                                    if (!string.IsNullOrWhiteSpace(cleanName))
                                    {
                                        yellowNameTexts.Add((cleanName, yellowTextsInSV[i].X, yellowTextsInSV[i].Y, i));
                                    }
                                    continue;
                                }

                                // Value text: bắt đầu bằng số (bao gồm cả giá trị 0.00)
                                if (Regex.IsMatch(trimmed, @"^\d"))
                                {
                                    var (numVal, unit) = ExtractNumberAndUnit(trimmed);
                                    yellowValueTexts.Add((numVal, unit, yellowTextsInSV[i].X, yellowTextsInSV[i].Y, i));
                                    continue;
                                }

                                // Text không có ":" và không phải số → name text không có ":"
                                string fallbackName = trimmed.TrimEnd(':', '=', ' ');
                                if (!string.IsNullOrWhiteSpace(fallbackName))
                                {
                                    yellowNameTexts.Add((fallbackName, yellowTextsInSV[i].X, yellowTextsInSV[i].Y, i));
                                }
                            }

                            A.Ed.WriteMessage($"\n     📊 Phân loại text vàng: {yellowNameTexts.Count} tên, {yellowValueTexts.Count} giá trị, {yellowSingleResults.Count} text hỗn hợp");

                            // Ghép cặp name-value theo cùng Y (coordinate-based)
                            double yellowYTolerance = 1.0;
                            var usedYellowValueIndices = new HashSet<int>();
                            var yellowPairResults = new List<(string Name, double Value, double Y)>();

                            // Sắp xếp name texts theo Y giảm dần (trên → dưới)
                            var sortedYellowNames = yellowNameTexts.OrderByDescending(n => n.Y).ToList();

                            foreach (var (name, nameX, nameY, nameIdx) in sortedYellowNames)
                            {
                                int bestIdx = -1;
                                double bestYDist = double.MaxValue;

                                for (int vi = 0; vi < yellowValueTexts.Count; vi++)
                                {
                                    if (usedYellowValueIndices.Contains(vi)) continue;
                                    double yDist = Math.Abs(yellowValueTexts[vi].Y - nameY);
                                    if (yDist < yellowYTolerance && yDist < bestYDist)
                                    {
                                        bestYDist = yDist;
                                        bestIdx = vi;
                                    }
                                }

                                if (bestIdx >= 0)
                                {
                                    usedYellowValueIndices.Add(bestIdx);
                                    yellowPairResults.Add((name, yellowValueTexts[bestIdx].Value, nameY));
                                    A.Ed.WriteMessage($"\n     📘 [{name}] = {yellowValueTexts[bestIdx].Value} {yellowValueTexts[bestIdx].Unit} (ghép cặp, Y gap={bestYDist:F2})");
                                }
                            }

                            // Value texts chưa ghép được → dùng tên "Text vàng"
                            for (int vi = 0; vi < yellowValueTexts.Count; vi++)
                            {
                                if (usedYellowValueIndices.Contains(vi)) continue;
                                yellowPairResults.Add(("Text vàng", yellowValueTexts[vi].Value, yellowValueTexts[vi].Y));
                                A.Ed.WriteMessage($"\n     📙 [Text vàng] = {yellowValueTexts[vi].Value} (không tìm thấy tên)");
                            }

                            // Gộp tất cả kết quả (single + paired), sắp xếp theo Y giảm dần
                            var allYellowResults = yellowSingleResults.Concat(yellowPairResults)
                                .OrderByDescending(r => r.Y)
                                .ToList();

                            foreach (var (matName, matValue, _) in allYellowResults)
                            {
                                // Chỉ thêm nếu Dạng 1 chưa có vật liệu này
                                if (!materialAreas.ContainsKey(matName))
                                {
                                    materialAreas[matName] = matValue;
                                    materialOrder.Add(matName);
                                    materialSourceType[matName] = 2; // Dạng 2: Text vàng
                                    yellowCount++;
                                    A.Ed.WriteMessage($"\n     🟡 [{matName}] = {matValue} (text vàng)");
                                }
                                else
                                {
                                    A.Ed.WriteMessage($"\n     ℹ️  Bỏ qua [{matName}] = {matValue} (đã có từ Dạng 1)");
                                }
                            }
                        }

                        if (yellowCount > 0)
                        {
                            A.Ed.WriteMessage($"\n     ✓ Dạng 2 (Text vàng): {yellowCount} giá trị bổ sung");
                        }

                        // Chỉ thêm vào kết quả nếu có dữ liệu
                        if (materialAreas.Count > 0)
                        {
                            // Thêm theo thứ tự materialOrder (trên → dưới)
                            foreach (var matName in materialOrder)
                            {
                                if (materialAreas.TryGetValue(matName, out double area))
                                {
                                    // Xác định SourceType: 1 = QTO Table (Dạng 1), 2 = Text vàng (Dạng 2)
                                    int sourceType = materialSourceType.ContainsKey(matName) ? materialSourceType[matName] : 1;
                                    materialInfoList.Add(new MaterialVolumeInfo
                                    {
                                        StakeName = stakeName,
                                        Station = FormatStation(station),
                                        StationValue = station,
                                        MaterialName = matName,
                                        Area = area,
                                        SourceName = "Text",
                                        SourceType = sourceType
                                    });
                                }
                            }
                            A.Ed.WriteMessage($"\n     → Tổng: {materialAreas.Count} loại vật liệu");
                        }
                        else
                        {
                            A.Ed.WriteMessage($"\n     ⚠️  Không có dữ liệu khối lượng cho cọc này (không có QTO Table hoặc text vàng)");
                        }
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n  ❌ Lỗi xử lý sample line: {ex.Message}");
                        continue;
                    }
                }

                // Không cần cleanup vì texts là value types

                // Sắp xếp theo lý trình
                materialInfoList = materialInfoList.OrderBy(x => x.StationValue).ToList();

                A.Ed.WriteMessage($"\n\n  ✅ Tổng cộng: {materialInfoList.Count} mục khối lượng vật liệu đã được thu thập (phương pháp Text).");

                // Hiển thị thống kê
                var materialStats = materialInfoList
                    .GroupBy(x => x.MaterialName)
                    .Select(g => new { Material = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count);

                A.Ed.WriteMessage("\n  📊 Thống kê vật liệu:");
                foreach (var stat in materialStats)
                {
                    A.Ed.WriteMessage($"\n     - {stat.Material}: {stat.Count} cọc");
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi thu thập thông tin material từ text: {ex.Message}");
            }

            return materialInfoList;
        }

        #endregion
    }
}
