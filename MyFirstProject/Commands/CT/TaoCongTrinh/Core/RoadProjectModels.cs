using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal sealed record ProjectInput(string Source, string Group);

internal sealed record RoadProjectRequest(string Parent, string Name)
{
    public IReadOnlyList<string> Groups { get; init; } =
    [
        "01_Phap_ly", "02_Tai_lieu_dau_vao", "03_Khao_sat", "04_Mo_hinh_Civil3D", "05_Ban_ve_thiet_ke",
        "06_Thuyet_minh", "07_Khoi_luong", "08_Du_toan", "09_Ho_so_ban_giao", "10_Luu_tru"
    ];
    public IReadOnlyList<ProjectInput> Files { get; init; } = [];

    public RoadProjectRequest Snapshot() => this with
    {
        Groups = Array.AsReadOnly(Groups.ToArray()), Files = Array.AsReadOnly(Files.ToArray())
    };
}

internal enum ProjectAction { Create, Keep, Copy, Skip, Conflict }

internal sealed record ProjectItem(ProjectAction Kind, string Target, string Description,
    string? Source = null, string? Hash = null, string? Warning = null, int Row = 0)
{
    public string Location => Row == 0 ? Target : $"Tệp {Row}: {Source} → {Target}";
}

internal sealed class ProjectPlan(RoadProjectRequest request, string root, IReadOnlyList<ProjectItem> items)
{
    internal RoadProjectRequest Request { get; } = request;
    public string Root { get; } = root;
    public IReadOnlyList<ProjectItem> Items { get; } = items;
    public int CreateCount => Items.Count(i => i.Kind == ProjectAction.Create);
    public int CopyCount => Items.Count(i => i.Kind == ProjectAction.Copy);
    public bool HasConflicts => Items.Any(i => i.Kind == ProjectAction.Conflict);
}

internal sealed record ProjectResult(IReadOnlyList<ProjectItem> Completed, bool Cancelled, string? Error)
{
    public bool Success => !Cancelled && Error == null;
    public string Summary => $"{(Cancelled ? "Đã hủy" : Success ? "Hoàn thành" : "Đã dừng")}: " +
        $"tạo {Completed.Count(i => i.Kind == ProjectAction.Create)} nhóm, " +
        $"chép {Completed.Count(i => i.Kind == ProjectAction.Copy)} tệp, " +
        $"giữ/bỏ qua {Completed.Count(i => i.Kind is ProjectAction.Keep or ProjectAction.Skip)} mục.";
}
