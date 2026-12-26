using System;
using System.Collections.Generic;
using System.Globalization;
using MyFirstProject.Shared.Geometry;
using System.IO;
using System.Linq;
using System.Text;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed record NtdSection(string Name, double Station, double[][] Points);

internal sealed record NtdModel(string Name, double[][] Axis, double[][] Profile,
    NtdSection[] Sections, double[][] Points, double[][] Boundary, double[][] Centers, string[] Warnings)
{
    public RoadVertex[]? CadVertices { get; init; }
    public string? CadInfo { get; init; }
    public string? CadZone { get; init; }
}

internal static class NtdCore
{
    private const double Step = 0.002; // m
    private const double AngleTolerance = 1e-10; // rad; π trong NTD ghi tới 12 chữ số thập phân.

    private sealed record Pole(int Line, string Name, double Station, double Z, double Turn)
    {
        public SortedDictionary<double, double> Targets { get; } = new();
    }

    public static NtdModel Parse(string filePath, string routeName, double east, double north,
        double azimuth, bool splitSteps, CancellationToken token = default, CurvePlan? plan = null)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(routeName))
            throw new InvalidDataException("Thiếu tên tuyến.");
        if (!double.IsFinite(east) || !double.IsFinite(north) || !double.IsFinite(azimuth))
            throw new InvalidDataException("Tọa độ đầu và phương vị phải là số hữu hạn.");

        List<string> warnings = [];
        List<Pole> poles;
        try
        {
            poles = ReadPoles(filePath, warnings, token);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Tệp NTD không phải văn bản UTF-8 hợp lệ.", ex);
        }
        ResolveSteps(poles, splitSteps, warnings);
        return Build(routeName.Trim(), poles, east, north, azimuth, warnings, token, plan);
    }

    private static List<Pole> ReadPoles(string path, List<string> warnings, CancellationToken token)
    {
        using StreamReader reader = new(path, new UTF8Encoding(true, true), detectEncodingFromByteOrderMarks: false);
        List<Pole> rows = [];
        bool header = false, type = false;
        int line = 0;
        while (reader.ReadLine() is string text)
        {
            token.ThrowIfCancellationRequested();
            line++;
            if (string.IsNullOrWhiteSpace(text)) continue;
            string[] fields = text.TrimEnd().Split('\t', StringSplitOptions.TrimEntries);
            if (!header)
            {
                if (fields is not ["TDN", "Version 3.5"])
                    throw Error(line, "Chỉ hỗ trợ NTD với tiêu đề TDN Version 3.5, phân cột bằng tab.");
                header = true;
                continue;
            }
            switch (fields[0])
            {
                case "SYMBOLS" when !type:
                    break;
                case "TYPEINPUT" when !type:
                    if (fields.Length < 2 || fields.Skip(1).Any(f => f != "0"))
                        throw Error(line, "Chỉ hỗ trợ TYPEINPUT 0 (lý trình, độ lệch và cao độ tuyệt đối).");
                    type = true;
                    break;
                case "POLE" when type:
                    var pole = ReadPole(fields, line);
                    if (rows.Count > 0 && pole.Station < rows[^1].Station)
                        throw Error(line, $"Lý trình giảm tại {pole.Name}.");
                    rows.Add(pole);
                    break;
                case "TARGETL" or "TARGETR" when rows.Count > 0:
                    ReadTarget(rows[^1], fields, line);
                    break;
                default:
                    throw Error(line, $"Thiếu TYPEINPUT 0, sai thứ tự hoặc chưa hỗ trợ '{fields[0]}'.");
            }
        }
        if (rows.Count < 2 || rows[0].Station != 0 || rows[^1].Station <= 0)
            throw new InvalidDataException("Cần ít nhất hai lý trình POLE khác nhau, bắt đầu tại 0 m.");
        var merged = MergeDuplicates(rows, warnings, token);
        if (merged[0].Turn != 0 || merged[^1].Turn != 0)
            throw new InvalidDataException("Góc POLE đầu và cuối tuyến phải là π rad.");
        return merged;
    }

    private static Pole ReadPole(string[] fields, int line)
    {
        if (fields.Length != 7 || fields[1].Length == 0 || fields[1].Any(char.IsControl))
            throw Error(line, "POLE phải có tên cọc và đủ 5 trường số.");
        double station = Number(fields[2], line), z = Number(fields[3], line);
        if (Number(fields[4], line) != 0 || Number(fields[5], line) != 0)
            throw Error(line, "Chưa hỗ trợ hai trường sau cao độ POLE khác 0.");
        double angle = Number(fields[6], line);
        if (angle <= AngleTolerance || angle >= Math.Tau - AngleTolerance)
            throw Error(line, "Góc POLE phải nằm giữa 0 và 2π rad.");
        double turn = Math.PI - angle;
        return new(line, fields[1], station, z, Math.Abs(turn) < AngleTolerance ? 0 : turn);
    }

    private static void ReadTarget(Pole pole, string[] fields, int line)
    {
        if (fields.Length < 3) throw Error(line, "Thiếu độ lệch hoặc cao độ điểm ngang.");
        double offset = Number(fields[1], line), z = Number(fields[2], line);
        if (fields[0] == "TARGETL" ? offset >= 0 : offset <= 0)
            throw Error(line, "Độ lệch TARGETL phải âm, TARGETR phải dương.");
        if (!pole.Targets.TryAdd(offset, z))
            throw Error(line, $"Trùng độ lệch {offset} m tại cọc {pole.Name}.");
    }

    private static List<Pole> MergeDuplicates(List<Pole> rows, List<string> warnings, CancellationToken token)
    {
        List<Pole> result = [];
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (result.Count == 0 || result[^1].Station != row.Station || result[^1].Z != row.Z)
            {
                result.Add(row);
                continue;
            }
            var old = result[^1];
            if (old.Turn != 0 && row.Turn != 0 && Math.Abs(row.Turn - old.Turn) > AngleTolerance)
                throw Error(row.Line, $"Trùng lý trình nhưng góc quay mâu thuẫn với dòng {old.Line}.");
            foreach (var (offset, z) in row.Targets)
                if (!old.Targets.TryAdd(offset, z) && old.Targets[offset] != z)
                    throw Error(row.Line, $"Hai cao độ ở cùng độ lệch {offset} m, lý trình {row.Station} m.");

            // Dữ liệu LT có thể mang góc quay thay cho cọc đỉnh cùng lý trình.
            string name = old.Name.StartsWith("LT ", StringComparison.OrdinalIgnoreCase) ? row.Name : old.Name;
            result[^1] = old with { Name = name, Turn = old.Turn != 0 ? old.Turn : row.Turn };
            warnings.Add($"Gộp dòng {old.Line} và {row.Line} cùng lý trình {row.Station} m và cao độ; giữ cọc {name}.");
        }
        return result;
    }

    private static void ResolveSteps(List<Pole> poles, bool splitSteps, List<string> warnings)
    {
        // Hai vách đứng liên tiếp: giữ nguyên mép ngoài, dịch hai điểm trong vào 2 mm.
        for (int i = 1; i < poles.Count; i++)
        {
            Pole a = poles[i - 1], b = poles[i];
            if (a.Station != b.Station) continue;
            if (!splitSteps)
                throw Error(b.Line, $"Lý trình {b.Station} m có hai cao độ {a.Z} và {b.Z} m. " +
                    "Kiểm tra số liệu hoặc cho phép tách bậc 0.002 m.");
            if (i + 2 >= poles.Count || poles[i + 1].Station != poles[i + 2].Station ||
                poles[i + 1].Z != b.Z || poles[i + 2].Z != a.Z ||
                poles[i + 1].Station - b.Station <= 2 * Step ||
                poles.Skip(i - 1).Take(4).Any(p => p.Turn != 0 || p.Targets.Count != 0))
                throw Error(b.Line, "Không thể tách 0.002 m: cần hai cặp cao độ đối ứng, cách nhau trên 0.004 m, không có đỉnh hoặc mặt cắt.");
            Pole c = poles[i + 1];
            poles[i] = b with { Station = b.Station + Step };
            poles[i + 1] = c with { Station = c.Station - Step };
            warnings.Add($"Tách bậc 0.002 m: dòng {b.Line} từ {b.Station} sang {poles[i].Station:0.#####} m, " +
                $"dòng {c.Line} từ {c.Station} sang {poles[i + 1].Station:0.#####} m; giữ cao độ.");
            i += 2;
        }
    }

    private static NtdModel Build(string name, List<Pole> poles, double x, double y,
        double azimuth, List<string> warnings, CancellationToken token, CurvePlan? plan)
    {
        List<double[]> axis = [], profile = [], centers = [], points = [];
        List<NtdSection> sections = [];
        List<NtdBoundary.Knot> knots = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        HashSet<(double, double)> xy = [];
        double heading = (90 - azimuth % 360) * Math.PI / 180;
        var cad = plan == null ? null : new NtdCadProjection(plan);
        cad?.Check(poles[^1].Station, poles.Select(p => (p.Station, p.Turn)).ToList(), warnings);
        double previous = 0;
        foreach (var p in poles)
        {
            token.ThrowIfCancellationRequested();
            double distance = p.Station - previous;
            if (distance <= 0 && centers.Count > 0) throw Error(p.Line, "Lý trình không tăng sau khi tách bậc.");
            double turn = p.Turn;
            if (cad != null)
                (x, y, heading, turn) = cad.Locate(p.Station, p == poles[^1], p.Turn != 0);
            else
            {
                (double sin, double cos) = Math.SinCos(heading);
                x += distance * cos;
                y += distance * sin;
            }
            previous = p.Station;
            double[] xyCenter = [x, y];
            bool vertex = turn != 0 || cad != null || p == poles[0] || p == poles[^1];
            if (vertex) axis.Add(xyCenter);
            if (vertex || p.Targets.Count > 0)
                knots.Add(new(x, y, p.Station, heading, turn,
                    -p.Targets.FirstOrDefault().Key, p.Targets.LastOrDefault().Key));
            // POLE luôn có cao độ tim; chỉ các điểm ngang mới phụ thuộc TARGETL/TARGETR.
            centers.Add(xyCenter);
            profile.Add([p.Station, p.Z]);
            double[] center = [x, y, p.Z];
            AddPoint(center, p.Line);
            if (p.Targets.Count > 0)
            {
                if (!names.Add(p.Name)) throw Error(p.Line, $"Trùng tên mặt cắt {p.Name}.");
                if (p.Targets.First().Key >= 0 || p.Targets.Last().Key <= 0)
                    throw Error(p.Line, $"Mặt cắt {p.Name} thiếu điểm bên trái hoặc phải.");
                // Pháp tuyến phải; tại đỉnh dùng phân giác của hai hướng đi.
                (double nx, double ny) = Math.SinCos(heading + turn / 2);
                p.Targets.Add(0, p.Z);
                List<double[]> section = [];
                foreach (var (offset, z) in p.Targets)
                {
                    double[] point = offset == 0 ? center : [x + nx * offset, y - ny * offset, z];
                    if (offset != 0) AddPoint(point, p.Line);
                    section.Add(point);
                }
                sections.Add(new(p.Name, p.Station, section.ToArray()));
            }
            heading += turn;
        }
        if (sections.Count == 0) throw new InvalidDataException("Không có mặt cắt ngang để lập mặt TIN.");
        var boundary = NtdBoundary.Create(knots, points, token);
        return new(name, plan?.Vertices.Select(v => new[] { v.X, v.Y }).ToArray() ?? axis.ToArray(), profile.ToArray(), sections.ToArray(), points.ToArray(),
            boundary, centers.ToArray(), warnings.ToArray());

        void AddPoint(double[] point, int line)
        {
            if (!double.IsFinite(point[0]) || !double.IsFinite(point[1])) throw Error(line, "Tọa độ vượt phạm vi số.");
            if (!xy.Add((Math.Round(point[0], 7), Math.Round(point[1], 7))))
                throw Error(line, "Có hai điểm trùng XY trên mặt TIN.");
            points.Add(point);
        }
    }

    private static double Number(string text, int line) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)
            ? value : throw Error(line, $"'{text}' không phải số hữu hạn dùng dấu chấm thập phân.");

    private static InvalidDataException Error(int line, string message) => new($"Dòng {line}: {message}");
}
