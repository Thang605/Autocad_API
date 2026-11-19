using System;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Commands.AT.TongDaiLuong;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

// This line is not mandatory, but improves loading performances
[assembly: CommandClass(typeof(Civil3DCsharp.AT_TongKichThuoc))]

namespace Civil3DCsharp
{
    /// <summary>Compatibility entrypoints retain their names, input forms and session settings.</summary>
    public class AT_TongKichThuoc
    {
        /// <summary>Runs the preserved AT_Tong_Do_Dai_Replace preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Do_Dai_Replace")]
        public static void AT_TongDoDai_Replace() =>
            Run("AT_Tong_Do_Dai_Replace", doc => new AT_Tong_Do_Dai_ReplaceForm(doc));

        /// <summary>Runs the preserved AT_Tong_Do_Dai_Full preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Do_Dai_Full")]
        public static void AT_TongDoDai_Full() =>
            Run("AT_Tong_Do_Dai_Full", doc => new AT_Tong_Do_Dai_FullForm(doc));

        /// <summary>Runs the preserved AT_Tong_Do_Dai_Replace_2 preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Do_Dai_Replace_2")]
        public static void AT_TongDoDai_Replace2() =>
            Run("AT_Tong_Do_Dai_Replace_2", doc => new AT_Tong_Do_Dai_Replace_2Form(doc));

        /// <summary>Runs the preserved AT_Tong_Do_Dai_Replace_Cong_Them preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Do_Dai_Replace_Cong_Them")]
        public static void AT_TongDoDai_Replace_CongThem() =>
            Run("AT_Tong_Do_Dai_Replace_Cong_Them", doc => new AT_Tong_Do_Dai_Replace_Cong_ThemForm(doc));

        /// <summary>Runs the preserved AT_Tong_Dien_Tich_Full preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Dien_Tich_Full")]
        public static void ET_TongDienTich_Full() =>
            Run("AT_Tong_Dien_Tich_Full", doc => new AT_Tong_Dien_Tich_FullForm(doc));

        /// <summary>Runs the preserved AT_Tong_Dien_Tich_Replace preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Dien_Tich_Replace")]
        public static void AT_TongDienTich_Replace() =>
            Run("AT_Tong_Dien_Tich_Replace", doc => new AT_Tong_Dien_Tich_ReplaceForm(doc));

        /// <summary>Runs the preserved AT_Tong_Dien_Tich_Replace_2 preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Dien_Tich_Replace_2")]
        public static void AT_TongDienTich_Replace2() =>
            Run("AT_Tong_Dien_Tich_Replace_2", doc => new AT_Tong_Dien_Tich_Replace_2Form(doc));

        /// <summary>Runs the preserved AT_Tong_Dien_Tich_Replace_Cong_Them preset and its independent input form.</summary>
        [CommandMethod("AT_Tong_Dien_Tich_Replace_Cong_Them")]
        public static void AT_TongDienTich_Replace_CongThem() =>
            Run("AT_Tong_Dien_Tich_Replace_Cong_Them", doc => new AT_Tong_Dien_Tich_Replace_Cong_ThemForm(doc));
        /// <summary>Collects validated modal inputs before invoking the shared totals service.</summary>
        private static void Run(string command, Func<Document, CadSelectionForm> createForm)
        {
            CommandGuard.Run(command, (document, _, _) =>
            {
                using var form = createForm(document);
                if (Application.ShowModalDialog(form) != DialogResult.OK || !form.ValidateInputs()) return;
                TongDaiLuongService.Execute(document, new TongDaiLuongOptions
                {
                    Preset = TongDaiLuongPreset.Find(command),
                    SourceIds = form.SelectedIds,
                    TargetId = form.TargetId,
                    Point = form.SelectedPoint
                });
            });
        }
    }
}