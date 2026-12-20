namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// WCS, mét. Ls cho MỖI nhánh; nhập cả đầu và cuối (R = Ls = 0).
internal sealed record AxisPI(double X, double Y, double Radius, double Ls, bool PassThrough);
// Điểm giữ trên tim mới tại lý trình thực; Z là cao độ TIN kiểm chứng, không phải đường đỏ.
internal sealed record AxisMark(double Station, double X, double Y, double? Z);
internal sealed record AxisLimits(double MinRadius, double MinArc, double MinTransition, double MaxStraight);

internal sealed record AxisSpec
{
    public string Alignment { get; init; } = "";
    public string Surface { get; init; } = "";
    public string Standard { get; init; } = ""; // Tên đầy đủ trong StandardFactory, không tự chọn bộ gần nhất.
    public int Speed { get; init; } // km/h
    public string Zone { get; init; } = ""; // CoordinateSystemCode của Civil
    public string VerticalDatum { get; init; } = ""; // Hệ cao độ kỹ sư xác nhận bằng Marks có Z.
    public string Layer { get; init; } = "";
    public string AlignmentStyle { get; init; } = "";
    public string SurfaceStyle { get; init; } = "";
    public double? StartStation { get; init; }
    public double Step { get; init; }
    public double XYTolerance { get; init; }
    public double ZTolerance { get; init; }
    public AxisMark[] Marks { get; init; } = [];
    public double[] Stations { get; init; } = []; // Bổ sung giao cắt, khống chế cần lấy mẫu đúng lý trình.

    // Để trống VertexHandle, Vertices và LabelSet khi đọc tim có sẵn. Khi dựng mới:
    // handle hex của đường đỉnh mở trong DWG nguồn, đối chiếu XY từng PI theo thứ tự.
    public string VertexHandle { get; init; } = "";
    public AxisPI[] Vertices { get; init; } = [];
    public string LabelSet { get; init; } = "";

    public static AxisSpec Example() => new()
    {
        Alignment = "TIM-THỬ", Surface = "EG-THỬ", Standard = "THỬ", Speed = 50,
        Layer = "TIM-MẪU", AlignmentStyle = "Tim mẫu", SurfaceStyle = "Địa hình mẫu", LabelSet = "Nhãn mẫu",
        Zone = "<mã vùng tọa độ>", VerticalDatum = "<hệ cao độ khảo sát>", Step = 5, StartStation = 0,
        XYTolerance = .01, ZTolerance = .01, Marks = [new(0, 100, 200, 5.2)], Stations = [25],
        VertexHandle = "A1B", Vertices = [new(100, 200, 0, 0, true), new(500, 200, 200, 50, false),
            new(500, 650, 0, 0, true)]
    };
}
