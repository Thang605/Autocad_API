using MyFirstProject.Shared.Geometry;
using System.Text.Json.Serialization;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

// Dữ liệu WCS thuần; không giữ DBObject/ObjectId sau khi đóng bản sao CAD.
internal sealed record NtdCadAxis(string Handle, string Layer, int Units, RoadVertex[] Vertices, string Zone = "")
{
    [JsonIgnore]
    public double Azimuth
    {
        get
        {
            if (Vertices.Length < 2) throw new InvalidDataException("Không đủ hai điểm chỉ hướng.");
            var d = Vertices[1].Point - Vertices[0].Point;
            double length = double.Hypot(d.X, d.Y);
            if (!double.IsFinite(length) || length < 1e-6) throw new InvalidDataException("Đoạn đầu không xác định phương ngang.");
            return (Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360;
        }
    }

    internal NtdModel Bind(string input, string route, bool split, bool full, bool verifyMetres, CancellationToken token)
    {
        double az = Azimuth;
        bool exception = Units != 6;
        if (exception && !(verifyMetres && full && Units is 0 or 1 && Vertices.Length >= 3 && Vertices.All(v => v.Radius == 0)))
            throw new InvalidDataException($"INSUNITS={Units}: cần mét. Không tự đổi tỷ lệ hoặc dùng riêng đoạn đầu.");
        var a = Vertices[0];
        var plan = full ? RoadCurves.Evaluate(Vertices, new()) : null;
        if (plan is { IsValid: false }) throw new InvalidDataException(string.Join("; ", plan.Errors));
        var data = NtdCore.Parse(input, route, a.X, a.Y, az, split, token, plan);
        var mode = full ? "Toàn tim CAD" : "Gốc và phương CAD, các góc sau theo NTD";
        var info = FormattableString.Invariant($"{mode} • {Layer} #{Handle} • E={a.X:F9}, N={a.Y:F9}, A={az:F10}° • INSUNITS={Units}");
        if (exception) info += " • Tọa độ thô theo mét sau đối chiếu tất cả đỉnh, không đổi tỷ lệ; cần kiểm tra mốc trước khi sử dụng.";
        return data with { CadVertices = full ? Vertices : null, CadInfo = info, CadZone = Zone,
            Warnings = [info, .. data.Warnings] };
    }
}

internal sealed class NtdCadProjection(CurvePlan plan)
{
    private const double StationTolerance = .001;
    private const double XyTolerance = .002;
    private readonly bool _curved = plan.Segments.Any(s => s.IsCurve);
    private int _index;

    // Tim gãy phải khớp từng đỉnh khi định vị NTD từ đúng phương đầu CAD.
    internal void Check(double end, List<(double Station, double Turn)> poles, List<string> warnings)
    {
        if (Math.Abs(plan.Length - end) >= StationTolerance)
            throw new InvalidDataException($"Chiều dài CAD {plan.Length:F6} m khác NTD {end:F6} m. Không co giãn lý trình.");
        if (_curved)
        {
            warnings.Add("Cong CAD: tính theo chiều dài cung và tiếp tuyến CAD, không dựng lại từ góc POLE. Cần kiểm tra mốc độc lập.");
            return;
        }
        var pivots = poles.Where(p => p.Station == 0 || p.Station == end || p.Turn != 0).ToArray();
        if (pivots.Length != plan.Vertices.Count)
            throw new InvalidDataException($"Không khớp số đỉnh CAD/NTD: {plan.Vertices.Count}/{pivots.Length}.");
        RoadPoint pt = plan.Vertices[0].Point;
        var d = plan.Segments[0].StartDirection;
        double heading = Math.Atan2(d.Y, d.X), maxDs = 0, maxXy = 0;
        for (int i = 1; i < pivots.Length; i++)
        {
            double cadStation = i == pivots.Length - 1 ? plan.Length : plan.Segments[i].StartDistance;
            double ds = Math.Abs(cadStation - pivots[i].Station);
            var (sin, cos) = Math.SinCos(heading);
            pt += new RoadPoint(cos, sin) * (pivots[i].Station - pivots[i - 1].Station);
            double delta = pt.DistanceTo(plan.Vertices[i].Point);
            if (!(ds <= StationTolerance && delta <= XyTolerance))
                throw new InvalidDataException($"Đỉnh {i + 1} tại {pivots[i].Station:F3} m: lệch lý trình {ds:F6} m, XY {delta:F6} m. Kiểm tra tim và chiều tuyến.");
            maxDs = Math.Max(maxDs, ds); maxXy = Math.Max(maxXy, delta);
            heading += pivots[i].Turn;
        }
        warnings.Add(FormattableString.Invariant($"Đã đối chiếu {pivots.Length} đỉnh • max |ΔL|={maxDs:F9} m • max ΔXY={maxXy:F9} m."));
    }

    internal (double X, double Y, double Heading, double Turn) Locate(double station, bool last, bool atPoleVertex)
    {
        if (!last && station >= plan.Length) throw new InvalidDataException("Cọc trung gian ngoài tim CAD.");
        double s = last ? plan.Length : station;
        var segments = plan.Segments;
        while (_index + 1 < segments.Count && s >= segments[_index + 1].StartDistance) _index++;
        int joint = _index;
        if (joint + 1 < segments.Count && Math.Abs(segments[joint + 1].StartDistance - s) <= StationTolerance) joint++;
        if (joint > 0 && Math.Abs(segments[joint].StartDistance - s) <= (atPoleVertex ? StationTolerance : 1e-8))
        {
            var u = segments[joint - 1].EndDirection;
            var v = segments[joint].StartDirection;
            var p = segments[joint].Start;
            return (p.X, p.Y, Math.Atan2(u.Y, u.X), Math.Atan2(u.Cross(v), u.Dot(v)));
        }
        var seg = segments[_index];
        double t = Math.Clamp(s - seg.StartDistance, 0, seg.Length);
        var xy = seg.PointAt(t);
        double heading = Math.Atan2(seg.StartDirection.Y, seg.StartDirection.X);
        if (seg.IsCurve)
        {
            // Tích phân độ cong tuyến tính của hai nhánh clothoid và phần cung tròn.
            double left = seg.Length - t;
            double angle = t < seg.Ls ? t * t / (2 * seg.Radius * seg.Ls) :
                left < seg.Ls ? Math.Abs(seg.Delta) - left * left / (2 * seg.Radius * seg.Ls) :
                (t - seg.Ls / 2) / seg.Radius;
            heading += Math.Sign(seg.Delta) * angle;
        }
        return (xy.X, xy.Y, heading, 0);
    }
}
