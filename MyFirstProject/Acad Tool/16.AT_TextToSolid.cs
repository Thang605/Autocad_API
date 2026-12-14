// (C) Copyright 2015 by  
//
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
using System.IO;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using MyFirstProject.Extensions;
using WinFormsLabel = System.Windows.Forms.Label;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

// This line is not mandatory, but improves loading performances
[assembly: CommandClass(typeof(Civil3DCsharp.AT_TextToSolid_Commands))]

namespace Civil3DCsharp
{
    public partial class AT_TextToSolid_Commands
    {
        // Thông tin lưu trữ mỗi Text gốc được chọn trước khi TXTEXP
        public class TextSourceInfo
        {
            public ObjectId Id { get; set; }
            public Extents3d Extents { get; set; }
            public Point3d Center { get; set; }
            public string Layer { get; set; } = "0";
            public AcadColor Color { get; set; } = AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
            public double TextHeight { get; set; } = 1.0;
        }

        // Biến lưu trữ kết quả TXTEXP và cấu hình
        private static HashSet<long> _beforeHandles = new HashSet<long>();
        private static Database? _stepDatabase;
        private static readonly HashSet<ObjectId> _explodedCurveIds = new();
        private static List<TextSourceInfo> _textSourceInfos = new List<TextSourceInfo>();
        private static bool _useCustomColor = false;
        private static AcadColor? _solidColor = null;
        private static bool _create3DSolid = false;
        private static double _extrusionHeight = 1.0;

        /// <summary>
        /// Lệnh chính: Chuyển Text (DBText/MText) thành Solid Hatch hoặc 3D Solid
        /// Quy trình 2 bước: Step 1 chạy TXTEXP, Step 2 tạo hatch/solid cho từng Text
        /// </summary>
        [CommandMethod("AT_Text_To_Solid")]
        public static void AT_TextToSolid()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Database db = doc.Database;
            Editor ed = doc.Editor;

            ed.WriteMessage("\n═══════════════════════════════════════════════════════════════");
            ed.WriteMessage("\n  AT_TextToSolid - Chuyển Text thành Solid Hatch / 3D Solid");
            ed.WriteMessage("\n═══════════════════════════════════════════════════════════════");

            // Chọn các đối tượng Text
            List<ObjectId> textIds = SelectTexts(ed);
            if (textIds.Count == 0)
            {
                ed.WriteMessage("\nKhông có text nào được chọn. Hủy lệnh.");
                return;
            }

            // Hiển thị form để cấu hình
            using (var form = new TextToSolidForm())
            {
                form.SelectedTextCount = textIds.Count;

                if (form.ShowDialog() != DialogResult.OK)
                {
                    ed.WriteMessage("\nĐã hủy lệnh.");
                    return;
                }

                // Lưu cấu hình
                _useCustomColor = form.UseCustomColor;
                _solidColor = form.SolidColor;
                _create3DSolid = form.Create3DSolid;
                _extrusionHeight = form.ExtrusionHeight;
                _textSourceInfos.Clear();

                // Lấy thông tin TẤT CẢ text gốc TRƯỚC KHI chạy TXTEXP
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId textId in textIds)
                    {
                        try
                        {
                            Entity textEnt = (Entity)tr.GetObject(textId, OpenMode.ForRead);
                            var info = new TextSourceInfo
                            {
                                Id = textId,
                                Layer = textEnt.Layer,
                                Color = textEnt.Color,
                                Extents = textEnt.GeometricExtents
                            };

                            info.Center = new Point3d(
                                (info.Extents.MinPoint.X + info.Extents.MaxPoint.X) / 2.0,
                                (info.Extents.MinPoint.Y + info.Extents.MaxPoint.Y) / 2.0,
                                (info.Extents.MinPoint.Z + info.Extents.MaxPoint.Z) / 2.0
                            );

                            if (textEnt is DBText dbText)
                            {
                                info.TextHeight = dbText.Height;
                            }
                            else if (textEnt is MText mText)
                            {
                                info.TextHeight = mText.TextHeight;
                            }

                            _textSourceInfos.Add(info);
                        }
                        catch { }
                    }

                    tr.Commit();
                }

                if (_textSourceInfos.Count == 0)
                {
                    ed.WriteMessage("\nKhông lấy được thông tin text. Hủy lệnh.");
                    return;
                }

                // Lấy handles trước khi chạy TXTEXP
                _beforeHandles = GetAllHandles(db);

                ed.WriteMessage($"\n\n→ Đang chạy TXTEXP cho {_textSourceInfos.Count} đối tượng Text...");

                // Chọn tất cả text cần xử lý
                ed.SetImpliedSelection(textIds.ToArray());

                // Capture only objects appended by this synchronous TXTEXP invocation.
                _stepDatabase = db;
                _explodedCurveIds.Clear();
                void CaptureCurve(object sender, ObjectEventArgs args)
                {
                    if (args.DBObject is Curve curve && !curve.ObjectId.IsNull)
                        _explodedCurveIds.Add(curve.ObjectId);
                }
                db.ObjectAppended += CaptureCurve;
                try
                {
                    ed.Command("_.TXTEXP");
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage($"\nTXTEXP thất bại; giữ các nét đã tạo: {ex.Message}");
                    ResetState();
                    return;
                }
                finally { db.ObjectAppended -= CaptureCurve; }
                AT_TextToSolid_Step2();
            }
        }

        private static void ResetState()
        {
            _stepDatabase = null;
            _explodedCurveIds.Clear();
            _beforeHandles.Clear();
            _textSourceInfos.Clear();
            _useCustomColor = false;
            _solidColor = null;
            _create3DSolid = false;
            _extrusionHeight = 1.0;
        }

        /// <summary>
        /// Chọn các đối tượng Text (DBText hoặc MText)
        /// </summary>
        private static List<ObjectId> SelectTexts(Editor ed)
        {
            List<ObjectId> textIds = new List<ObjectId>();

            TypedValue[] filterList = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<OR"),
                new TypedValue((int)DxfCode.Start, "TEXT"),
                new TypedValue((int)DxfCode.Start, "MTEXT"),
                new TypedValue((int)DxfCode.Operator, "OR>")
            };
            SelectionFilter filter = new SelectionFilter(filterList);

            PromptSelectionOptions opts = new PromptSelectionOptions();
            opts.MessageForAdding = "\nChọn các Text hoặc MText để chuyển thành Solid: ";
            opts.AllowDuplicates = false;

            PromptSelectionResult result = ed.GetSelection(opts, filter);

            if (result.Status == PromptStatus.OK)
            {
                textIds.AddRange(result.Value.GetObjectIds());
                ed.WriteMessage($"\nĐã chọn {textIds.Count} text.");
            }

            return textIds;
        }

        /// <summary>
        /// Lấy tất cả handles trong ModelSpace
        /// </summary>
        private static HashSet<long> GetAllHandles(Database db)
        {
            HashSet<long> handles = new HashSet<long>();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                BlockTableRecord btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId objId in btr)
                {
                    handles.Add(objId.Handle.Value);
                }
                tr.Commit();
            }
            return handles;
        }
    }
}
