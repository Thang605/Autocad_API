using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

/// <summary>Existing command presets, with their exact field and destination semantics.</summary>
public sealed record TongDaiLuongPreset(string Command, string Label, string Property,
    bool CreateText = false, bool AddExisting = false, string Unit = "", bool CopyToClipboard = false)
{
    public string? SourceFilter => Property == "Measurement" ? "DIMENSION" : null;

    public static IReadOnlyList<TongDaiLuongPreset> All { get; } = Array.AsReadOnly(new[]
    {
        new TongDaiLuongPreset("AT_Tong_Do_Dai_Replace", "Dimension — ghi đè giá trị đo", "Measurement"),
        new TongDaiLuongPreset("AT_Tong_Do_Dai_Full", "Độ dài — tạo Text, phép tính và Clipboard", "Length", CreateText: true, Unit: "m", CopyToClipboard: true),
        new TongDaiLuongPreset("AT_Tong_Do_Dai_Replace_2", "Độ dài — ghi đè Text/MText", "Length"),
        new TongDaiLuongPreset("AT_Tong_Do_Dai_Replace_Cong_Them", "Độ dài — cộng nội dung hiện có", "Length", AddExisting: true),
        new TongDaiLuongPreset("AT_Tong_Dien_Tich_Full", "Diện tích — tạo Text và phép tính (m2)", "Area", CreateText: true, Unit: "m2"),
        new TongDaiLuongPreset("AT_Tong_Dien_Tich_Replace", "Diện tích — ghi đè kèm m2", "Area", Unit: "m2"),
        new TongDaiLuongPreset("AT_Tong_Dien_Tich_Replace_2", "Diện tích — ghi đè không hậu tố", "Area"),
        new TongDaiLuongPreset("AT_Tong_Dien_Tich_Replace_Cong_Them", "Diện tích — cộng nội dung hiện có", "Area", AddExisting: true)
    });

    /// <summary>Finds an existing command's immutable preset.</summary>
    public static TongDaiLuongPreset Find(string command) => All.Single(p => p.Command == command);
}

/// <summary>Composes legacy AutoCAD fields without depending on Autodesk or WinForms.</summary>
public static class TongDaiLuongCore
{
    /// <summary>Preserves field whitespace, old content, expansion and literal unit suffixes.</summary>
    public static string Build(TongDaiLuongPreset preset, IReadOnlyList<string> objectIds, string existingText = "")
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(objectIds);
        ArgumentNullException.ThrowIfNull(existingText);
        if (objectIds.Count == 0 || objectIds.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Cần ít nhất một mã đối tượng hợp lệ.", nameof(objectIds));
        string terms = string.Join("+", objectIds.Select(id =>
            "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%)." + preset.Property + " \\f \"%lu2\">%"));
        string expression = (preset.AddExisting ? existingText : "0") + "+" + terms;
        string total = "%<\\AcExpr (" + expression + ") \\f \" %lu2\">%" + preset.Unit;
        return preset.CreateText ? terms + "=" + total : total;
    }
}
