namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal enum ShortcutKind { Alignment, Surface, Profile, SampleLineGroup }
internal enum ShortcutAction { Keep, Reference, Publish }

internal sealed record ShortcutKey(string Source, ShortcutKind Kind, string Name, ulong Handle)
{
    public override string ToString() => $"{Kind} · {Name} [#{Handle:X}] — {Source}";
}

internal sealed record ShortcutItem(ShortcutKey Key, ShortcutKey? Parent, double[] Geometry);
internal sealed record ShortcutResult(string? Output, string? Error, bool Cancelled, ShortcutKey[] Published,
    string? RestoreError, string? CreatedProject, ShortcutKey[] Unconfirmed);

internal sealed class ShortcutJournal
{
    internal List<ShortcutKey> Published { get; } = [];
    internal ShortcutKey[] Unconfirmed { get; set; } = [];
    internal string? RestoreError { get; set; }
    internal string? CreatedProject { get; set; }

    internal void Checkpoint(CancellationToken token)
    {
        if (RestoreError != null) throw new InvalidDataException("Lỗi phục hồi: " + RestoreError);
        token.ThrowIfCancellationRequested();
    }

    internal ShortcutResult Finish(string? output, Exception? error) => new(output, error?.Message,
        error is OperationCanceledException, Published.ToArray(), RestoreError, CreatedProject, Unconfirmed);
}

internal static class ShortcutRules
{
    internal static bool SamePath(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    internal static bool Same(ShortcutKey? a, ShortcutKey? b) => a == null || b == null ? a == b :
        a.Handle == b.Handle && a.Kind == b.Kind && a.Name == b.Name && SamePath(a.Source, b.Source);

    internal static ShortcutAction Decide(ShortcutKey key, ShortcutKey[] published, ShortcutKey[] background)
    {
        bool exists = Find(key, published);
        if (!Find(key, background)) return exists ? ShortcutAction.Reference : ShortcutAction.Publish;
        if (!exists) throw new InvalidDataException("Thiếu shortcut của nền: " + key);
        return ShortcutAction.Keep;
    }

    private static bool Find(ShortcutKey key, IEnumerable<ShortcutKey> keys)
    {
        if (key.Handle == 0 || string.IsNullOrWhiteSpace(key.Name) || !Path.IsPathFullyQualified(key.Source))
            throw new InvalidDataException("Khóa không hợp lệ: " + key);
        bool found = false;
        foreach (var candidate in keys)
        {
            if (!(key.Kind == candidate.Kind && key.Name.Equals(candidate.Name, StringComparison.OrdinalIgnoreCase)) &&
                !(key.Handle == candidate.Handle && SamePath(key.Source, candidate.Source))) continue;
            if (found || !Same(key, candidate))
                throw new InvalidDataException($"Xung đột: {key} / {candidate}");
            found = true;
        }
        return found;
    }

    internal static ShortcutItem[] Order(ShortcutItem[] selected, ShortcutItem[] background)
    {
        var seen = new List<ShortcutKey>();
        var available = background.Select(x => x.Key).ToList();
        var ordered = selected.OrderBy(x => x.Key.Kind).ToArray();
        foreach (var item in ordered)
        {
            if (Find(item.Key, seen)) throw new InvalidDataException("Trùng lựa chọn: " + item.Key);
            if (item.Key.Kind is ShortcutKind.Profile or ShortcutKind.SampleLineGroup &&
                (item.Parent?.Kind != ShortcutKind.Alignment || !available.Any(k => Same(k, item.Parent))))
                throw new InvalidDataException($"Thiếu tim mẹ cho {item.Key}: {item.Parent}");
            seen.Add(item.Key);
            available.Add(item.Key);
        }
        return ordered;
    }

    internal static void Compare(ShortcutItem[] expected, ShortcutItem[] actual)
    {
        if (expected.Length != actual.Length) throw new InvalidDataException("Sai số lượng đối tượng tham chiếu.");
        foreach (var item in expected)
        {
            var matches = actual.Where(a => Same(item.Key, a.Key)).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("Sai khóa: " + item.Key);
            var found = matches[0];
            if (!Same(item.Parent, found.Parent)) throw new InvalidDataException("Sai tim mẹ: " + item.Key);
            if (item.Geometry.Length == 0 || item.Geometry.Length != found.Geometry.Length ||
                !item.Geometry.Zip(found.Geometry).All(p => Math.Abs(p.First - p.Second) <= 1e-5))
                throw new InvalidDataException("Sai hình học: " + item.Key);
        }
    }

    internal static void CheckInput(string path, string expected, string actual, bool locked, bool outputExists)
    {
        if (outputExists) throw new InvalidDataException("Đích đã tồn tại. Chọn DWG mới.");
        if (locked) throw new InvalidDataException("Tệp bị khóa, hãy lưu và đóng: " + path);
        if (actual.Length == 0 || expected != actual) throw new InvalidDataException("Tệp đã thay đổi: " + path);
    }
}
