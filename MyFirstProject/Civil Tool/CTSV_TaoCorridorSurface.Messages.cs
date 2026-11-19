// (C) Copyright 2015 by
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

using Civil = Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Autodesk.Civil.Runtime;
using Autodesk.Civil.Settings;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using MyFirstProject.Extensions;
using MyFirstProject.Civil_Tool;

// This line is not mandatory, but improves loading performances
namespace Civil3DCsharp
{
    public partial class CTSV_TaoCorridorSurface_Commands
    {
        // Helper method to display configuration instructions (updated for multiple corridors)
        private static void DisplayConfigurationInstructions(int surfaceCount, int corridorCount)
        {
            A.Ed.WriteMessage("\n" + new string('=', 70));
            A.Ed.WriteMessage("\n📋 HƯỚNG DẪN CẤU HÌNH CORRIDOR SURFACE - ĐÃ CẤU HÌNH TỰ ĐỘNG");
            A.Ed.WriteMessage("\n" + new string('=', 70));

            if (surfaceCount > 0)
            {
                A.Ed.WriteMessage($"\n✅ Đã tự động cấu hình cho {corridorCount} corridor(s) - {surfaceCount} surface(s):");
                A.Ed.WriteMessage("\n   • Overhang Correction = TopLinks (cho L_Top), BottomLinks (cho L_Datum)");
                A.Ed.WriteMessage("\n   • Surface Style = BORDER ONLY (ưu tiên), All Codes 1-1000 (fallback)");
                A.Ed.WriteMessage("\n   • Corridor Extents Boundaries đã được thêm tự động");
                A.Ed.WriteMessage("\n   • Daylight Boundaries đã được thêm (nếu có thể)");

                A.Ed.WriteMessage("\n🔧 Bước tiếp theo - Kiểm tra và điều chỉnh:");
                A.Ed.WriteMessage("\n1. Mở Corridor Properties cho từng corridor:");
                A.Ed.WriteMessage("\n   • Toolspace > Prospector > Corridors > [Corridor Name] > Properties");
                A.Ed.WriteMessage("\n   • Hoặc click chuột phải vào corridor > Properties");

                A.Ed.WriteMessage("\n2. Tab 'Surfaces' - Kiểm tra cấu hình cho mỗi surface:");
                A.Ed.WriteMessage("\n   • Chọn surface vừa tạo (L_Top hoặc L_Datum)");
                A.Ed.WriteMessage("\n   • ✅ Overhang Correction: TopLinks (L_Top) / BottomLinks (L_Datum)");
                A.Ed.WriteMessage("\n   • ✅ Boundaries: Corridor Extents boundaries đã được thêm");
                A.Ed.WriteMessage("\n   • ✅ Style: BORDER ONLY (ưu tiên) hoặc All Codes 1-1000 (fallback)");

                A.Ed.WriteMessage("\n3. 🔧 Sửa Style nếu cần (nếu hiển thị No Style):");
                A.Ed.WriteMessage("\n   • Trong Corridor Properties > Tab Surfaces");
                A.Ed.WriteMessage("\n   • Chọn surface > Click vào Style dropdown");
                A.Ed.WriteMessage("\n   • Ưu tiên chọn: 'BORDER ONLY' (khuyến nghị cho corridor surfaces)");
                A.Ed.WriteMessage("\n   • Backup chọn: '1. All Codes 1-1000' hoặc style phù hợp khác");
                A.Ed.WriteMessage("\n   • Click Apply để áp dụng thay đổi");

                A.Ed.WriteMessage("\n4. Điều chỉnh nếu cần (áp dụng cho tất cả corridors):");
                A.Ed.WriteMessage("\n   • Boundary settings: Điều chỉnh extents boundaries");
                A.Ed.WriteMessage("\n   • Add thêm boundaries: Interactive, Hide, Show boundaries");
                A.Ed.WriteMessage("\n   • Link codes: Kiểm tra assembly link codes");
                A.Ed.WriteMessage("\n   • Overhang Correction: Thay đổi nếu cần thiết");

                A.Ed.WriteMessage("\n5. Cấu hình Link Codes (quan trọng cho tất cả surfaces):");
                A.Ed.WriteMessage("\n   • Top Surface (L_Top): Pave, Top, Crown, Shoulder, Curb_Top");
                A.Ed.WriteMessage("\n   • Datum Surface (L_Datum): Datum, Subgrade, Formation, Base");

                A.Ed.WriteMessage("\n6. Sử dụng trong Section Views:");
                A.Ed.WriteMessage("\n   • Chạy lệnh CTSV_VeTracNgangThietKe cho từng alignment");
                A.Ed.WriteMessage("\n   • Surfaces sẽ tự động xuất hiện trong danh sách");
                A.Ed.WriteMessage("\n   • Hoặc thêm thủ công: Right-click surface > 'Add as Section Source'");

                A.Ed.WriteMessage("\n💡 Mẹo cho nhiều corridors:");
                A.Ed.WriteMessage("\n   • Có thể copy settings từ corridor đầu tiên sang các corridor khác");
                A.Ed.WriteMessage("\n   • Sử dụng Corridor Properties > Copy/Paste để nhanh chóng áp dụng cùng cấu hình");
                A.Ed.WriteMessage($"\n   • Tất cả {surfaceCount} surfaces đã được tạo với cùng cấu hình style và boundaries");
            }

            A.Ed.WriteMessage("\n" + new string('=', 70));
            A.Ed.WriteMessage($"\n✅ Hoàn thành tạo corridor surface cho {corridorCount} corridor(s) với cấu hình hoàn toàn tự động!");
            A.Ed.WriteMessage("\n📝 Lưu ý: Style mặc định là BORDER ONLY (khuyến nghị cho corridor surfaces)");
            A.Ed.WriteMessage("\n🔧 Chỉ cần kiểm tra link codes và điều chỉnh nếu cần cho từng corridor");
            A.Ed.WriteMessage("\n" + new string('=', 70));
        }

        // Helper method for quick instructions (single corridor)
        private static void DisplayQuickInstructions(string corridorName, int surfaceCount)
        {
            A.Ed.WriteMessage("\n" + new string('=', 50));
            A.Ed.WriteMessage($"\n🚀 NHANH CHÓNG HOÀN THÀNH - {corridorName}");
            A.Ed.WriteMessage("\n" + new string('=', 50));

            if (surfaceCount > 0)
            {
                A.Ed.WriteMessage($"\n✅ Đã tạo {surfaceCount} surface(s) với cấu hình tự động:");
                A.Ed.WriteMessage("\n   • Overhang Correction đã được thiết lập phù hợp");
                A.Ed.WriteMessage("\n   • BORDER ONLY style (hoặc All Codes 1-1000 fallback)");
                A.Ed.WriteMessage("\n   • Corridor Extents Boundaries tự động");
                A.Ed.WriteMessage("\n   • Đã rebuild corridor và thêm vào section sources");

                A.Ed.WriteMessage("\n🔧 Nếu cần điều chỉnh:");
                A.Ed.WriteMessage($"\n   • Mở Corridor Properties > {corridorName}");
                A.Ed.WriteMessage("\n   • Tab 'Surfaces' > Kiểm tra cấu hình");
                A.Ed.WriteMessage("\n   • Điều chỉnh Link Codes nếu cần");

                A.Ed.WriteMessage("\n💡 Để tạo nhiều corridors cùng lúc, sử dụng:");
                A.Ed.WriteMessage("\n   • CTSV_TaoCorridorSurface (phiên bản form với nhiều tùy chọn)");
            }

            A.Ed.WriteMessage("\n" + new string('=', 50));
        }
    }
}
