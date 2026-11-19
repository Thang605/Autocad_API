// (C) Copyright 2024 by T27
// Lệnh đánh số thứ tự cho TEXT / MTEXT
// Bổ sung Form với tính năng: Tiền tố, Số bắt đầu, Hậu tố

using System;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(Civil3DCsharp.AT_DanhSoThuTu_Text_Class))]

namespace Civil3DCsharp
{
    public class DanhSoTextForm : Form
    {
        private readonly NumericUpDown numStart = new() { Minimum = int.MinValue, Maximum = int.MaxValue };
        private readonly TextBox txtPrefix = new();
        private readonly TextBox txtSuffix = new();
        public int StartNumber { get; set; } = 1;
        public string Prefix { get; set; } = "";
        public string Suffix { get; set; } = "";

        // Static fields để lưu lại cấu hình cũ
        public static int LastStartNumber = 1;
        public static string LastPrefix = "";
        public static string LastSuffix = "";
        private static Size _lastFormSize;

        /// <summary>Builds a resizable numbering dialog with remembered input values.</summary>
        public DanhSoTextForm()
        {
            FormBuilder.ApplyStandardStyle(this, "Đánh số Text/MText", new Size(440, 280));
            var ok = FormBuilder.ActionButton("Bắt đầu", ButtonKind.Primary);
            var cancel = FormBuilder.ActionButton("Hủy");
            cancel.DialogResult = DialogResult.Cancel;
            ok.Click += (_, _) => { SaveCurrentSettings(); DialogResult = DialogResult.OK; Close(); };
            AcceptButton = ok;
            CancelButton = cancel;
            var fields = new FieldGroup("Nội dung đánh số")
                .AddRow("Số bắt đầu:", numStart).AddRow("Tiền tố:", txtPrefix).AddRow("Hậu tố:", txtSuffix);
            FormBuilder.BuildBody(this, FormBuilder.ButtonBar(ok, cancel), fields.Box);
            RestoreLastSettings();
            FormClosing += (_, _) => SaveCurrentSettings();
        }

        /// <summary>Restores even a next number outside the previous narrow UI range.</summary>
        private void RestoreLastSettings()
        {
            PersistentState.SetValueSafe(numStart, LastStartNumber);
            txtPrefix.Text = LastPrefix;
            txtSuffix.Text = LastSuffix;
            PersistentState.RestoreFormSize(this, _lastFormSize);
        }

        /// <summary>Captures all options on confirmation or cancellation without executing CAD changes.</summary>
        private void SaveCurrentSettings()
        {
            LastStartNumber = StartNumber = (int)numStart.Value;
            LastPrefix = Prefix = txtPrefix.Text;
            LastSuffix = Suffix = txtSuffix.Text;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
    public class AT_DanhSoThuTu_Text_Class
    {
        [CommandMethod("AT_Danh_So_Thu_Tu_Text")]
        public static void ET_DanhSoThuTu() => CommandGuard.Run("AT_Danh_So_Thu_Tu_Text", (_, _, _) => ExecuteNumbering());

        /// <summary>Preserves sequential canvas picks and one transaction per successful assignment.</summary>
        private static void ExecuteNumbering()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            using (var form = new DanhSoTextForm())
            {
                var result = Application.ShowModalDialog(form);
                if (result != DialogResult.OK)
                {
                    ed.WriteMessage("\n❌ Đã hủy lệnh.");
                    return;
                }

                int soThuTu = form.StartNumber;
                string prefix = form.Prefix;
                string suffix = form.Suffix;

                ed.WriteMessage($"\n=== 🔢 BẮT ĐẦU ĐÁNH SỐ THỨ TỰ: Tiền tố='{prefix}', Bắt đầu='{soThuTu}', Hậu tố='{suffix}' ===");
                ed.WriteMessage("\n(Nhấn ESC để kết thúc lệnh)");

                PromptEntityOptions peo = new PromptEntityOptions("\n📍 Chọn đối tượng TEXT/MTEXT tiếp theo:");
                peo.SetRejectMessage("\n⚠️ Vui lòng chọn TEXT hoặc MTEXT!");
                peo.AddAllowedClass(typeof(DBText), true);
                peo.AddAllowedClass(typeof(MText), true);

                while (true)
                {
                    PromptEntityResult per = ed.GetEntity(peo);
                    if (per.Status == PromptStatus.Cancel || per.Status == PromptStatus.None)
                        break;
                    if (per.Status != PromptStatus.OK)
                        continue;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        try
                        {
                            var ent = tr.GetObject(per.ObjectId, OpenMode.ForWrite);
                            string newValue = TextNumberingCore.Format(soThuTu, prefix, suffix);
                            if (!TextNumbering.TryAssign(ent, soThuTu, prefix, suffix)) continue;

                            bool hasNext = TextNumberingCore.TryGetNext(soThuTu, out int next);
                            tr.Commit();
                            soThuTu = next;
                            // Tự động lưu lại số bắt đầu cho lần click kế tiếp nếu tắt lệnh và gọi lại
                            DanhSoTextForm.LastStartNumber = soThuTu;
                            ed.WriteMessage($"\n   ✅ Đã cập nhật thành: {newValue}");
                            if (!hasNext)
                            {
                                ed.WriteMessage("\nĐã đạt giới hạn số nguyên; kết thúc đánh số.");
                                break;
                            }
                        }
                        catch (System.Exception ex)
                        {
                            ed.WriteMessage($"\n❌ Lỗi: {ex.Message}");
                        }
                    }
                }
                
                ed.WriteMessage("\n🔄 Đã kết thúc lệnh đánh số.");
            }
        }
    }
}
