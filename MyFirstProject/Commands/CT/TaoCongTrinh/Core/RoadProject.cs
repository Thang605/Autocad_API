using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal static partial class RoadProject
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public static ProjectPlan Preview(RoadProjectRequest options, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var request = options.Snapshot();
        OutputPaths.CheckName(request.Name);
        string root = OutputPaths.Child(request.Parent, request.Name);
        if (!Directory.Exists(request.Parent)) throw new DirectoryNotFoundException($"Không thấy thư mục cha: {request.Parent}");
        if (File.Exists(root)) throw new IOException($"Tên công trình trùng với tệp: {root}");
        if (request.Groups.Count == 0) throw new ArgumentException("Cần ít nhất một nhóm hồ sơ.");

        var folders = new Dictionary<string, string>(Names);
        var items = new List<ProjectItem>();
        foreach (string name in request.Groups)
        {
            token.ThrowIfCancellationRequested();
            OutputPaths.CheckName(name);
            string path = OutputPaths.Child(root, name);
            if (!folders.TryAdd(name.Normalize(), path)) throw new ArgumentException($"Nhóm lặp: {name}");
            if (File.Exists(path)) items.Add(new(ProjectAction.Conflict, path, "Tên nhóm trùng với tệp"));
            else if (Directory.Exists(path)) items.Add(new(ProjectAction.Keep, path, "Đã có thư mục"));
            else items.Add(new(ProjectAction.Create, path, "Tạo thư mục"));
        }
        if (request.Files.Count > 0) AddFiles(request.Files, folders, items, token);
        return new ProjectPlan(request, root, items.AsReadOnly());
    }

    private static void AddFiles(IReadOnlyList<ProjectInput> files, Dictionary<string, string> folders,
        List<ProjectItem> items, CancellationToken token)
    {
        var index = new ContentIndex();
        var sizes = new HashSet<long>();
        var candidates = new List<ProjectItem>();
        for (int row = 1; row <= files.Count; row++)
        {
            token.ThrowIfCancellationRequested();
            var input = files[row - 1];
            string target = input.Group;
            try
            {
                if (!folders.TryGetValue(input.Group.Normalize(), out string? folder))
                    throw new ArgumentException($"Không có nhóm «{input.Group}». Chọn lại nhóm đích.");
                string source = OutputPaths.CheckedPath(input.Source);
                target = OutputPaths.Child(folder, Path.GetFileName(source));
                OutputPaths.RequireUnlocked(source);
                OutputPaths.RequireUnlocked(target);
                if (Directory.Exists(target)) throw new IOException($"Đích là thư mục: {target}");
                using var stream = OpenSource(source);
                sizes.Add(stream.Length);
                string hash = Fingerprint(stream, token);
                candidates.Add(new(ProjectAction.Copy, target, "Sao chép", source, hash, Row: row));
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                candidates.Add(new(ProjectAction.Conflict, target, ex.Message, input.Source, Row: row));
            }
        }
        // Không quét đệ quy hay băm các tệp chắc chắn khác kích thước.
        if (sizes.Count > 0)
            foreach (string folder in folders.Values.Where(Directory.Exists))
                index.ReadExisting(folder, sizes, items, token);
        foreach (var item in candidates)
        {
            token.ThrowIfCancellationRequested();
            items.Add(item.Kind == ProjectAction.Conflict ? item : index.Classify(item));
        }
    }

    private sealed class ContentIndex
    {
        private readonly Dictionary<string, string> _targets = new(Names);
        private readonly Dictionary<string, Dictionary<string, string>> _groupsByHash = new();

        public void ReadExisting(string folder, HashSet<long> sizes, List<ProjectItem> items, CancellationToken token)
        {
            string current = folder;
            try
            {
                OutputPaths.CheckedPath(folder, directory: true);
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles().OrderBy(f => f.Name, Names))
                {
                    token.ThrowIfCancellationRequested();
                    current = file.FullName;
                    if (OutputPaths.IsLockFile(current)) continue;
                    // Phải lập chỉ mục tên kể cả khi không cần băm (kích thước khác).
                    string key = current.Normalize();
                    if (!_targets.TryAdd(key, string.Empty))
                        throw new IOException($"Nhiều tệp đích có cùng tên sau chuẩn hóa: {current}");
                    if (!sizes.Contains(file.Length)) continue;
                    OutputPaths.CheckedPath(current);
                    OutputPaths.RequireUnlocked(current);
                    using var stream = OpenSource(current);
                    string hash = Fingerprint(stream, token);
                    _targets[key] = hash;
                    Groups(hash).TryAdd(folder, current);
                }
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                items.Add(new(ProjectAction.Conflict, current, $"Không đối chiếu được: {ex.Message}"));
            }
        }

        public ProjectItem Classify(ProjectItem item)
        {
            string folder = Path.GetDirectoryName(item.Target)!;
            string key = item.Target.Normalize();
            string hash = item.Hash!;
            if ((_targets.TryGetValue(key, out var other) && other != hash) ||
                (other == null && File.Exists(item.Target)))
                return item with { Kind = ProjectAction.Conflict, Description = "Cùng tên nhưng khác nội dung" };

            _targets[key] = hash;
            var groups = Groups(hash);
            string? match = groups.FirstOrDefault(pair => !Names.Equals(pair.Key, folder)).Value;
            if (match != null) item = item with { Warning = $"Trùng nội dung ở nhóm khác: {match}" };
            if (groups.TryGetValue(folder, out var duplicate))
                return item with { Kind = ProjectAction.Skip, Description = $"Bỏ qua, trùng với {duplicate}" };
            groups.Add(folder, item.Target);
            return item;
        }

        private Dictionary<string, string> Groups(string hash)
        {
            if (!_groupsByHash.TryGetValue(hash, out var groups)) _groupsByHash[hash] = groups = new(Names);
            return groups;
        }
    }

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or System.Security.SecurityException;
}
