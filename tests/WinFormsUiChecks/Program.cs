// (C) Copyright 2026 by T27
// Kiểm thử hộp đen WinForms (STA thread) cho Shared/UI và kiểm toán tĩnh các Form chuẩn hóa (Milestone M6)
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> _failures = new();

    [STAThread]
    private static int Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();

        RunRuntimeControlChecks();
        RunStaticFormAuditChecks();

        Console.WriteLine($"\n=========================================");
        Console.WriteLine($"TỔNG KẾT WinFormsUiChecks: {_passed} PASS, {_failures.Count} FAIL");
        Console.WriteLine($"=========================================");
        if (_failures.Count > 0)
        {
            foreach (string f in _failures) Console.Error.WriteLine(" - " + f);
            return 1;
        }
        return 0;
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
        {
            Console.Error.WriteLine("FAIL: " + name);
            _failures.Add(name);
            return;
        }
        Console.WriteLine("PASS: " + name);
        _passed++;
    }

    private static void Throws<TException>(Action action, string name) where TException : Exception
    {
        try
        {
            action();
            Console.Error.WriteLine($"FAIL (không ném {typeof(TException).Name}): {name}");
            _failures.Add(name);
        }
        catch (TException)
        {
            Console.WriteLine("PASS: " + name);
            _passed++;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL (ném {ex.GetType().Name} != {typeof(TException).Name}): {name}");
            _failures.Add(name);
        }
    }

    private static void RunRuntimeControlChecks()
    {
        Console.WriteLine("--- [1] WinForms STA Runtime Control Checks ---");

        Throws<ArgumentNullException>(() => FormBuilder.ApplyStandardStyle(null!, "Title", new Size(400, 300)),
            "ApplyStandardStyle chặn form null");
        Throws<ArgumentNullException>(() => FormBuilder.BuildBody(null!, new Panel()),
            "BuildBody chặn form null");
        Throws<ArgumentNullException>(() => FormBuilder.BuildBody(new Form(), null!),
            "BuildBody chặn buttonBar null");
        Throws<ArgumentNullException>(() => FormBuilder.CreateToolTip(null!),
            "CreateToolTip chặn form null");
        Throws<ArgumentNullException>(() => FormBuilder.WaitCursor(null!),
            "WaitCursor chặn control null");

        using (var disposedForm = new Form())
        {
            disposedForm.Dispose();
            Throws<ObjectDisposedException>(() => FormBuilder.CreateToolTip(disposedForm),
                "CreateToolTip chặn form đã Dispose");
        }

        // ActionButton & ButtonKind & mnemonic
        foreach (ButtonKind kind in Enum.GetValues<ButtonKind>())
        {
            using var btn = FormBuilder.ActionButton("Lưu & Đóng", kind, minWidth: 130);
            Check(btn.Height >= 40 && btn.MinimumSize.Height >= 40 && btn.MinimumSize.Width >= 130 &&
                  !btn.UseMnemonic && btn.Text == "Lưu & Đóng",
                $"ActionButton({kind}) giữ Height>=40, UseMnemonic=false và không nuốt '&'");
        }

        using var lbl = FormBuilder.Label("Layer & Style:", bold: true);
        using var chk = FormBuilder.CheckBox("Bật & Lưu");
        using var rad = FormBuilder.Radio("Chế độ A & B");
        Check(!lbl.UseMnemonic && !chk.UseMnemonic && !rad.UseMnemonic && ReferenceEquals(lbl.Font, StandardFonts.Bold),
            "Label/CheckBox/Radio giữ UseMnemonic=false và Label bold dùng StandardFonts.Bold");

        using var nudLow = FormBuilder.Number(1m, 10m, -5m);
        using var nudHigh = FormBuilder.Number(1m, 10m, 99m);
        Check(nudLow.Value == 1m && nudHigh.Value == 10m,
            "FormBuilder.Number clamp giá trị khởi tạo vào [min, max]");

        // FieldGroup ampersand escaping, null guards, AccessibleName
        var grpAmp = new FieldGroup("1. Thông số & Layer");
        Check(grpAmp.Box.Text == "1. Thông số && Layer", "FieldGroup escape '&' đơn thành '&&'");

        var grpAlreadyEscaped = new FieldGroup("2. Nâng cao && Layer");
        Check(grpAlreadyEscaped.Box.Text == "2. Nâng cao && Layer", "FieldGroup không nhân đôi '&&' sẵn có");

        var grpNullTitle = new FieldGroup(null!);
        Check(grpNullTitle.Box.Text == "", "FieldGroup xử lý title null an toàn");

        Throws<ArgumentNullException>(() => grpAmp.AddRow("Nhãn:", null!), "FieldGroup.AddRow chặn field null");
        Throws<ArgumentNullException>(() => grpAmp.AddFullRow(null!), "FieldGroup.AddFullRow chặn control null");
        Throws<ArgumentNullException>(() => grpAmp.AddFullRow(null!, 100), "FieldGroup.AddFullRow(height) chặn control null");

        using var txtAutoA11y = new WinFormsTextBox();
        using var txtPresetA11y = new WinFormsTextBox { AccessibleName = "Tên tùy chỉnh" };
        using var lstFull = new ListView();
        grpAmp.AddRow("Layer đích: ", txtAutoA11y)
              .AddRow("Tên:", txtPresetA11y)
              .AddFullRow(lstFull, 120);
        Check(txtAutoA11y.AccessibleName == "Layer đích", "FieldGroup.AddRow tự gán AccessibleName cắt ':' và khoảng trắng");
        Check(txtPresetA11y.AccessibleName == "Tên tùy chỉnh", "FieldGroup.AddRow không ghi đè AccessibleName có sẵn");
        Check(lstFull.Height == 120, "FieldGroup.AddFullRow(control, height) áp đặt chiều cao cố định");

        // FormBuilder.ApplyStandardStyle + BuildBody + ButtonBar + CreateToolTip disposal
        bool toolTipDisposed = false;
        using (var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) })
        {
            FormBuilder.ApplyStandardStyle(form, "Form Kiểm Thử M6", new Size(560, 420));
            Check(form.Font.Name == "Segoe UI" && Math.Abs(form.Font.Size - 9F) < 0.01f,
                $"ApplyStandardStyle thiết lập Font Segoe UI 9pt (actual={form.Font.Name} {form.Font.Size})");
            Check(form.FormBorderStyle == FormBorderStyle.Sizable,
                $"ApplyStandardStyle thiết lập FormBorderStyle.Sizable (actual={form.FormBorderStyle})");
            Check(form.MinimumSize == new Size(560, 420),
                $"ApplyStandardStyle thiết lập MinimumSize(560,420) (actual={form.MinimumSize})");
            Check(form.Padding == new Padding(8),
                $"ApplyStandardStyle thiết lập Padding(8) (actual={form.Padding})");

            ToolTip tip = FormBuilder.CreateToolTip(form);
            tip.Disposed += (_, _) => toolTipDisposed = true;

            using var txt = new WinFormsTextBox();
            var grp1 = new FieldGroup("1. Nhóm trên", tip).AddRow("Tham số & 1:", txt, tooltip: "Gợi ý tham số");
            var grp2 = new FieldGroup("2. Nhóm dưới", tip).AddFullRow(FormBuilder.CheckBox("Tùy chọn & 2"));
            var btnOk = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary, 130);
            var btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            var bar = FormBuilder.ButtonBar(btnOk, btnCancel);
            FormBuilder.BuildBody(form, bar, grp1.Box, grp2.Box);

            Check(form.AutoScaleMode == AutoScaleMode.Dpi,
                $"BuildBody thiết lập AutoScaleMode.Dpi (actual={form.AutoScaleMode})");
            Check(form.MinimumSize.Width >= 560 && form.MinimumSize.Height >= 420 && form.Padding.Left >= 8,
                "BuildBody giữ/tăng theo DPI MinimumSize và Padding không thu nhỏ dưới chuẩn");

            form.Show();
            Application.DoEvents();
            form.PerformLayout();

            Panel? body = form.Controls.OfType<Panel>().FirstOrDefault(p => p.AutoScroll);
            Check(form.MinimumSize.Width >= 560 && form.MinimumSize.Height >= 420 &&
                  body != null && body.Dock == DockStyle.Fill && body.AutoScroll &&
                  bar.Dock == DockStyle.Bottom && bar.Top >= body.Top &&
                  grp1.Box.Top < grp2.Box.Top &&
                  btnOk.Left < btnCancel.Left &&
                  btnOk.Height >= 40 && btnCancel.Height >= 40 &&
                  tip.GetToolTip(txt) == "Gợi ý tham số",
                "BuildBody + ButtonBar sắp đúng thứ tự trên-dưới, trái-phải và gắn ToolTip sau Show/DoEvents");

            // WaitCursor: normal, nested, exception, disposed
            Check(!form.UseWaitCursor, "UseWaitCursor mặc định false");
            using (FormBuilder.WaitCursor(form))
            {
                Check(form.UseWaitCursor, "WaitCursor bật UseWaitCursor=true");
                using (FormBuilder.WaitCursor(form))
                {
                    Check(form.UseWaitCursor, "WaitCursor lồng nhau giữ true");
                }
                Check(form.UseWaitCursor, "WaitCursor lồng nhau khôi phục đúng trạng thái true trước đó");
            }
            Check(!form.UseWaitCursor, "WaitCursor khôi phục UseWaitCursor=false khi thoát bình thường");

            try
            {
                using (FormBuilder.WaitCursor(form))
                {
                    throw new InvalidOperationException("simulated");
                }
            }
            catch (InvalidOperationException) { }
            Check(!form.UseWaitCursor, "WaitCursor khôi phục UseWaitCursor=false ngay cả khi ném ngoại lệ");
        }
        Check(toolTipDisposed, "CreateToolTip tự Dispose ToolTip khi Form bị Dispose");

        using (var disposedCtrl = new WinFormsButton())
        {
            disposedCtrl.Dispose();
            using var scope = FormBuilder.WaitCursor(disposedCtrl);
            Check(true, "WaitCursor an toàn trên control đã Dispose");
        }
    }

    private static void RunStaticFormAuditChecks()
    {
        Console.WriteLine("\n--- [2] Static UI / Persistence / Accessibility Audit ---");
        string? root = FindRepoRoot();
        Check(root != null, "Tìm thấy thư mục gốc repository cho kiểm toán M6");
        if (root == null) return;

        string[] sharedUiFiles =
        {
            Path.Combine(root, "MyFirstProject", "Shared", "UI", "FormBuilder.cs"),
            Path.Combine(root, "MyFirstProject", "Shared", "UI", "FieldGroup.cs"),
            Path.Combine(root, "MyFirstProject", "Shared", "UI", "DrawingComboBoxes.cs"),
            Path.Combine(root, "MyFirstProject", "Shared", "UI", "PersistentState.cs"),
            Path.Combine(root, "MyFirstProject", "Shared", "UI", "CadSelectionForm.cs")
        };
        foreach (string path in sharedUiFiles)
        {
            Check(File.Exists(path) && File.ReadLines(path).Count() <= 800,
                $"Shared/UI/{Path.GetFileName(path)} tồn tại và <= 800 dòng");
        }

        var formTargets = new (string Label, string[] RelPaths, bool RequiresUserInteraction, bool RequiresZeroArgCtor, string[] ExpectedProps)[]
        {
            (
                "SampleLineOffsetPolylineForm",
                new[] { Path.Combine("MyFirstProject", "Civil Tool", "SampleLineOffsetPolylineForm.cs") },
                RequiresUserInteraction: true,
                RequiresZeroArgCtor: true,
                ExpectedProps: new[] { "public ObjectId LeftPolylineId", "public ObjectId RightPolylineId", "public double LeftExcess", "public double RightExcess" }
            ),
            (
                "TextToSolidForm",
                new[] { Path.Combine("MyFirstProject", "Acad Tool", "TextToSolidForm.cs") },
                RequiresUserInteraction: false,
                RequiresZeroArgCtor: true,
                ExpectedProps: new[] { "public int SelectedTextCount", "public bool DeleteOriginalText", "public bool UseCustomColor", "public AcadColor? SolidColor", "public bool Create3DSolid", "public double ExtrusionHeight" }
            ),
            (
                "CorridorRePhai_InputForm",
                new[]
                {
                    Path.Combine("MyFirstProject", "Civil Tool", "CorridorRePhai_InputForm.cs"),
                    Path.Combine("MyFirstProject", "Civil Tool", "CorridorRePhai_InputForm.Layout.cs"),
                    Path.Combine("MyFirstProject", "Civil Tool", "CorridorRePhai_InputForm.Settings.cs")
                },
                RequiresUserInteraction: true,
                RequiresZeroArgCtor: true,
                ExpectedProps: new[] { "public ObjectId SelectedCorridorId", "public ObjectId TargetAlignment1Id", "public ObjectId TargetAlignment2Id", "public ObjectId SelectedAssemblyId", "public string SelectedAssemblyName", "public int NumberOfTurnAlignments", "public bool FormAccepted" }
            ),
            (
                "Clip3dSolidForm",
                new[] { Path.Combine("MyFirstProject", "Acad Tool", "Clip3dSolidForm.cs") },
                RequiresUserInteraction: true,
                RequiresZeroArgCtor: true,
                ExpectedProps: Array.Empty<string>()
            ),
            (
                "CadSelectionForm",
                new[] { Path.Combine("MyFirstProject", "Shared", "UI", "CadSelectionForm.cs") },
                RequiresUserInteraction: true,
                RequiresZeroArgCtor: false,
                ExpectedProps: new[] { "public ObjectId[] SelectedIds", "public ObjectId TargetId", "public Point3d SelectedPoint" }
            )
        };

        foreach (var target in formTargets)
        {
            var contents = new List<string>();
            foreach (string rel in target.RelPaths)
            {
                string full = Path.Combine(root, rel);
                Check(File.Exists(full), $"{target.Label}: tồn tại {rel}");
                if (File.Exists(full))
                {
                    int lines = File.ReadLines(full).Count();
                    Check(lines <= 800, $"{target.Label}: {Path.GetFileName(full)} có {lines} dòng (<= 800)");
                    contents.Add(File.ReadAllText(full));
                }
            }

            string combined = string.Join("\n", contents);
            Check(combined.Contains("FormBuilder.ApplyStandardStyle(", StringComparison.Ordinal),
                $"{target.Label} dùng FormBuilder.ApplyStandardStyle");
            Check(combined.Contains("FormBuilder.ActionButton(", StringComparison.Ordinal),
                $"{target.Label} dùng FormBuilder.ActionButton (Height>=40, UseMnemonic=false)");
            Check(combined.Contains("FormBuilder.BuildBody(", StringComparison.Ordinal),
                $"{target.Label} dùng FormBuilder.BuildBody");
            Check(combined.Contains("FormBuilder.CreateToolTip(", StringComparison.Ordinal),
                $"{target.Label} dùng FormBuilder.CreateToolTip");
            Check(combined.Contains("AcceptButton =", StringComparison.Ordinal) &&
                  combined.Contains("CancelButton =", StringComparison.Ordinal),
                $"{target.Label} thiết lập AcceptButton & CancelButton");
            Check(combined.Contains("SaveCurrentSettings(", StringComparison.Ordinal) &&
                  combined.Contains("RestoreLastSettings(", StringComparison.Ordinal),
                $"{target.Label} có SaveCurrentSettings & RestoreLastSettings");
            Check(combined.Contains("FormBuilder.SetAccessible(", StringComparison.Ordinal) ||
                  combined.Contains("AccessibleName", StringComparison.Ordinal),
                $"{target.Label} có thiết lập AccessibleName");
            Check(combined.Contains("FormBuilder.WaitCursor(", StringComparison.Ordinal),
                $"{target.Label} dùng FormBuilder.WaitCursor");

            if (target.RequiresUserInteraction)
            {
                Check(combined.Contains("StartUserInteraction(", StringComparison.Ordinal),
                    $"{target.Label} dùng ed.StartUserInteraction");
            }
            if (target.RequiresZeroArgCtor)
            {
                Check(combined.Contains($"public {target.Label}()", StringComparison.Ordinal),
                    $"{target.Label} giữ nguyên constructor 0 tham số");
            }
            foreach (string prop in target.ExpectedProps)
            {
                Check(combined.Contains(prop, StringComparison.Ordinal),
                    $"{target.Label} giữ nguyên public property '{prop}'");
            }

            Check(!Regex.IsMatch(combined, @"\bnew\s+(?:System\.Drawing\.)?Font\s*\("),
                $"{target.Label} không khởi tạo raw 'new Font(...)' gây rò rỉ GDI+");
            Check(!Regex.IsMatch(combined, @"StandardFonts\.\w+\s*\.\s*Dispose\s*\("),
                $"{target.Label} không gọi Dispose() trên StandardFonts dùng chung");
        }
    }

    private static string? FindRepoRoot()
    {
        foreach (string seed in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            DirectoryInfo? dir = new(seed);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyFirstProject", "Shared", "UI", "FormBuilder.cs")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
