using MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal static class ShortcutChecks
{
    public static void Run()
    {
        var axis = new ShortcutKey(@"C:\Hồ sơ\A.dwg", ShortcutKind.Alignment, "Tim", 0x100000023);
        var same = axis with { Source = @"c:\hồ sơ\khác\..\A.dwg" };
        var other = axis with { Source = @"D:\Hồ sơ\A.dwg" };
        var wrongHandle = axis with { Handle = 0x23 };
        var profile = new ShortcutKey(axis.Source, ShortcutKind.Profile, "TN", 31);
        var group = profile with { Kind = ShortcutKind.SampleLineGroup, Handle = 64 };
        var surface = profile with { Kind = ShortcutKind.Surface, Handle = 66 };
        ShortcutItem Item(ShortcutKey key, ShortcutKey? parent = null) => new(key, parent, [125.0, 2.0]);

        Check(ShortcutRules.Decide(axis, [same], [same]) == ShortcutAction.Keep, "Giữ DREF cùng khóa");
        Check(ShortcutRules.Decide(axis, [same], []) == ShortcutAction.Reference, "Tham chiếu shortcut đã có");
        Check(ShortcutRules.Decide(axis, [], []) == ShortcutAction.Publish, "Cần phát hành trước");
        foreach (var conflict in new[] { other, wrongHandle, axis with { Name = "Đổi tên" } })
        {
            Reject(() => ShortcutRules.Decide(axis, [conflict], []), "xung đột");
            Reject(() => ShortcutRules.Decide(axis, [axis], [conflict]), "xung đột");
        }
        Reject(() => ShortcutRules.Decide(axis, [], [axis]), "thiếu");
        Reject(() => ShortcutRules.Decide(axis, [axis, same], []), "xung đột");
        Reject(() => ShortcutRules.Decide(axis with { Handle = 0 }, [], []), "khóa");
        Reject(() => ShortcutRules.Order([Item(profile, axis)], []), "tim mẹ");
        Reject(() => ShortcutRules.Order([Item(group, axis)], [Item(wrongHandle)]), "tim mẹ");
        Reject(() => ShortcutRules.Order([Item(profile), Item(axis)], []), "tim mẹ");
        Reject(() => ShortcutRules.Order([Item(axis), Item(other)], []), "xung đột");
        Check(ShortcutRules.Order([Item(group, axis), Item(profile, axis), Item(surface), Item(axis)], [])
            .Select(x => x.Key).SequenceEqual([axis, surface, profile, group]), "Thứ tự phụ thuộc");
        Check(ShortcutRules.Order([Item(profile, axis)], [Item(same)]).Single().Key == profile, "Tim có sẵn trong nền");
        ShortcutRules.Compare([Item(axis)], [Item(same)]);
        Reject(() => ShortcutRules.Compare([Item(axis)], [Item(wrongHandle)]), "khóa");
        Reject(() => ShortcutRules.Compare([Item(axis)], [Item(axis), Item(surface)]), "số lượng");
        Reject(() => ShortcutRules.Compare([Item(axis)], [new(axis, null, [125, double.NaN])]), "hình học");
        Reject(() => ShortcutRules.Compare([Item(axis)], [new(axis, null, [125, 2.1])]), "hình học");
        Reject(() => ShortcutRules.Compare([Item(profile, axis)], [Item(profile, other)]), "tim mẹ");

        CheckSampleLines(axis, group);
        CheckTin(surface);

        ShortcutRules.CheckInput(axis.Source, "A", "A", false, false);
        Reject(() => ShortcutRules.CheckInput(axis.Source, "A", "A", true, false), "khóa");
        Reject(() => ShortcutRules.CheckInput(axis.Source, "A", "B", false, false), "thay đổi");
        Reject(() => ShortcutRules.CheckInput(axis.Source, "A", "A", false, true), "đích");
        var report = new ShortcutJournal();
        report.Published.Add(axis);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { report.Checkpoint(cancel.Token); throw new Exception("Bỏ qua hủy"); }
        catch (OperationCanceledException) { }
        report.RestoreError = "Thư mục cũ mất kết nối";
        var stop = report.Finish(null, new OperationCanceledException());
        Check(stop.Cancelled && stop.Output == null && stop.Published.SequenceEqual([axis]), "Mất thông tin khi hủy");
        Check(stop.RestoreError == report.RestoreError, "Mất cảnh báo phục hồi");
        Reject(() => report.Checkpoint(default), "phục hồi");
    }

    private static void CheckSampleLines(ShortcutKey axis, ShortcutKey group)
    {
        ShortcutItem Lines(params (double Station, ShortcutVertex[] Points)[] lines)
        {
            var geometry = new ShortcutGeometry();
            foreach (var line in lines) geometry.AddSampleLine(line.Station, line.Points);
            return new(group, axis, geometry.Signature());
        }

        ShortcutVertex left = new(-12, 100, 0), center = new(0, 100, 0), right = new(8, 100, 0);
        ShortcutVertex[] next = [new(-12, 120, 0), new(8, 120, 0)];
        var source = Lines((100, [left, center, right]), (120, next));
        ShortcutRules.Compare([source], [Lines((120, next), (100, [right, center, left]))]);
        Reject(() => ShortcutRules.Compare([source], [Lines((100, [left, center, right with { X = 9 }]), (120, next))]), "hình học");
        Reject(() => ShortcutRules.Compare([source], [Lines((100, [left, center with { Y = 101 }, right]), (120, next))]), "hình học");
        Reject(() => ShortcutRules.Compare([source], [Lines((120, [left, center, right]), (100, next))]), "hình học");
        Reject(() => Lines((100, [left])), "đỉnh");
        Reject(() => Lines((double.NaN, next)), "hình học");
    }

    private static void CheckTin(ShortcutKey surface)
    {
        ShortcutItem Tin(params (ShortcutVertex A, ShortcutVertex B, ShortcutVertex C)[] faces)
        {
            var geometry = new ShortcutGeometry();
            foreach (var face in faces) geometry.AddTriangle(face.A, face.B, face.C);
            return new(surface, null, geometry.Signature());
        }

        ShortcutVertex a = new(0, 0, 5), b = new(1, 0, 5), c = new(1, 1, 5), d = new(0, 1, 5);
        var ac = Tin((a, b, c), (a, c, d));
        ShortcutRules.Compare([ac], [Tin((d, c, a), (b, c, a))]);
        ShortcutRules.Compare([ac], [Tin((a, b with { Z = 5 + 1e-7 }, c), (a, c, d))]);
        // Cùng bốn đỉnh, diện tích, thống kê và số tam giác nhưng đổi đường chéo AC thành BD.
        Reject(() => ShortcutRules.Compare([ac], [Tin((a, b, d), (b, c, d))]), "hình học");
        Reject(() => ShortcutRules.Compare([ac], [Tin((a, b with { Z = 5 + 2e-5 }, c), (a, c, d))]), "hình học");
        Reject(() => ShortcutRules.Compare([Tin((a, b, c), (a, b, c))], [Tin((a, c, d), (a, c, d))]), "hình học");
        Reject(() => Tin((a, b, c with { X = double.PositiveInfinity })), "hình học");
        Reject(() => Tin(), "hình học");
        var many = Tin(Enumerable.Repeat((a, b, c), 1024).ToArray());
        Check(many.Geometry.Length == ac.Geometry.Length && many.Geometry.Length <= 10, "Không truyền lưới TIN qua JSON");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception("Không chặn: " + reason);
    }
}
