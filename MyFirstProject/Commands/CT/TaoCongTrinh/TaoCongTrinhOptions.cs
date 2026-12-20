namespace MyFirstProject.Commands.CT.TaoCongTrinh;

/// <summary>Tham số phiên; không lưu kế hoạch hay sự đồng ý ghi tệp.</summary>
internal sealed record TaoCongTrinhOptions(RoadProjectRequest Project, string SelectedGroup);
