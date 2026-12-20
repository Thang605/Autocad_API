namespace MyFirstProject.Commands.CT.ThongKeStyle;

internal sealed record ThongKeStyleOptions(string Group = "", string Search = "", bool OnlySelectable = false)
{
    internal bool Matches(StyleRow row) => (Group.Length == 0 || row.Group == Group)
        && (!OnlySelectable || row.Selectable)
        && (row.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
            || row.Group.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
}

// UI chỉ giữ dữ liệu thuần, không giữ DBObject hoặc collection qua ranh giới transaction.
internal sealed record StyleRow(long Handle, string Group, string Name, long Parent, bool? Used,
    bool HasChildren, string Problem = "")
{
    private static readonly HashSet<string> Keep = new(StringComparer.OrdinalIgnoreCase)
    {
        "Standard", "_No Labels", "TRẮC DỌC DO THI KHAO SAT", "TRAC NGANG KHAO SAT 1-1000"
    };

    internal static bool IsTemplate(string path) => string.IsNullOrWhiteSpace(path) ||
        string.Equals(Path.GetFileName(path.Replace('\\', '/')), "C3D-GT-2024 - Toi uu.dwg", StringComparison.OrdinalIgnoreCase);

    internal string Reason => Problem.Length > 0 ? Problem :
        Handle <= 0 || string.IsNullOrWhiteSpace(Name) ? "Thiếu thông tin style" :
        Keep.Contains(Name.Trim()) ? "Giữ lại theo mẫu / lệnh NTD" :
        HasChildren ? "Có nhãn con" : Used is null ? "Không đọc được trạng thái" : "";
    internal string State => Used switch { true => "Đang dùng", false => "Chưa dùng", _ => "Chưa rõ" };
    internal bool Selectable => Used == false && Reason.Length == 0;
    internal bool CanRemove(StyleRow? current) => Selectable && current == this;
}

internal sealed record StyleReport(StyleRow[] Rows, string[] Warnings)
{
    internal bool Complete => Warnings.Length == 0;

    internal bool MatchesRemaining(IReadOnlyDictionary<long, StyleRow> remaining) =>
        Complete && Rows.Length == remaining.Count && Rows.Select(x => x.Handle).Distinct().Count() == Rows.Length &&
        Rows.All(x => remaining.TryGetValue(x.Handle, out var old) && old.Group == x.Group &&
            old.Name == x.Name && old.Parent == x.Parent && old.Problem == x.Problem &&
            (old.Used is null || x.Used is not null));
}
