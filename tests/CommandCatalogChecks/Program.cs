using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyFirstProject;

internal static class Program
{
    private static int _checks;

    private sealed record CommandDeclaration(string Name, string Project, string RelativePath, int LineNumber);

    private static readonly (string GroupCode, string CategoryName)[] CanonicalGroups =
    {
        ("C1", "Civil \u2014 1. Tuyến (Alignment)"),
        ("C2", "Civil \u2014 2. Trắc dọc (Profile)"),
        ("C3", "Civil \u2014 3. Hành lang (Corridor)"),
        ("C4", "Civil \u2014 4. Cọc & Lý trình (Sample Line)"),
        ("C5", "Civil \u2014 5. Trắc ngang (Section View)"),
        ("C6", "Civil \u2014 6. Bề mặt & Feature Line (Surface)"),
        ("C7", "Civil \u2014 7. Điểm (CogoPoint)"),
        ("C8", "Civil \u2014 8. Thoát nước (Pipe Network)"),
        ("C9", "Civil \u2014 9. Thửa đất (Parcel)"),
        ("C10", "Civil \u2014 10. BIM Property Sets & Thông tin"),
        ("A1", "AutoCAD \u2014 1. Layer, Tỷ lệ & Chuẩn hóa"),
        ("A2", "AutoCAD \u2014 2. Đo Độ dài, Diện tích & Độ dốc"),
        ("A3", "AutoCAD \u2014 3. Biên tập Text & Đánh số"),
        ("A4", "AutoCAD \u2014 4. 3D Solid & Hình học"),
        ("A5", "AutoCAD \u2014 5. Block & Thư viện mẫu"),
        ("A6", "AutoCAD \u2014 6. Viewport, Layout & Xoay"),
        ("A7", "AutoCAD \u2014 7. Quản lý Xref"),
        ("A8", "AutoCAD \u2014 8. Bảng biểu, Xuất dữ liệu & In ấn"),
        ("A9", "AutoCAD \u2014 9. Hệ thống, Palette & Nạp lại Code"),
        ("A10", "AutoCAD \u2014 10. Vẽ nhanh 2D")
    };

    private static readonly HashSet<string> MyFirstProjectAllowlist = new(StringComparer.Ordinal)
    {
        "SHOW_PALETTE",
        "HIDE_PALETTE",
        "RELOAD_PALETTE",
        "PALETTE_CONFIG",
        "AT_Text_To_Solid_Step2"
    };

    private static readonly HashSet<string> ExpectedReloaderCommandsInCatalog = new(StringComparer.Ordinal)
    {
        "RELOAD",
        "RELOADUI"
    };

    private static readonly Dictionary<string, string[]> LegacyGroupExceptions = new(StringComparer.Ordinal)
    {
        ["C6"] = new[]
        {
            "CT_Tao_3d_Solid_Tu_Feature_Line"
        },
        ["C10"] = new[]
        {
            "AT_Cap_Nhat_Mau_Va_Property_Set",
            "AT_Solid_Update_Property_Set",
            "AT_Solid_Set_Property_Set",
            "AT_Solid_Show_Info",
            "AT_Kiem_Tra_Property_Set_Giong_Nhau"
        },
        ["A9"] = new[]
        {
            "RELOAD",
            "RELOADUI"
        }
    };

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            string root = ResolveRepoRoot(args);
            RunAll(root);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string ResolveRepoRoot(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--root" && Directory.Exists(args[i + 1]))
                return Path.GetFullPath(args[i + 1]);
        }

        string?[] seeds = { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (string? seed in seeds)
        {
            if (string.IsNullOrEmpty(seed)) continue;
            var dir = new DirectoryInfo(seed);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyFirstProject.sln")) &&
                    File.Exists(Path.Combine(dir.FullName, "MyFirstProject", "Menu form", "ToolPalette.json")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing MyFirstProject.sln.");
    }

    private static void RunAll(string root)
    {
        string jsonPath = Path.Combine(root, "MyFirstProject", "Menu form", "ToolPalette.json");
        string newCommandPath = Path.Combine(root, "NewCommand.ps1");

        // 1. Parse [CommandMethod] across all 3 projects
        var projects = new[] { "MyFirstProject", "CAD_Reloader", "NetReload" };
        var allDeclarations = new List<CommandDeclaration>();
        foreach (string project in projects)
        {
            allDeclarations.AddRange(ScanProjectCommandMethods(root, project));
        }

        Check(allDeclarations.Count > 0, "scanned non-empty [CommandMethod] declarations across 3 projects");

        var globalDuplicates = allDeclarations
            .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} ({string.Join(", ", g.Select(x => $"{x.Project}/{x.RelativePath}:{x.LineNumber}"))})")
            .ToList();
        Check(globalDuplicates.Count == 0,
            "0 duplicate [CommandMethod] names across MyFirstProject, CAD_Reloader, NetReload" +
            (globalDuplicates.Count > 0 ? $" -> {string.Join("; ", globalDuplicates)}" : ""));

        var myProjectDecls = allDeclarations.Where(d => d.Project == "MyFirstProject").ToList();
        var reloaderDecls = allDeclarations.Where(d => d.Project == "CAD_Reloader").ToList();
        var netReloadDecls = allDeclarations.Where(d => d.Project == "NetReload").ToList();

        Check(reloaderDecls.Count == 9, $"CAD_Reloader command count == 9 (actual {reloaderDecls.Count})");
        Check(netReloadDecls.Count == 1 && netReloadDecls[0].Name == "NRL", "NetReload defines exactly NRL");

        // 2. Verify ToolPalette.json UTF-8 without BOM & structural validity
        byte[] jsonBytes = File.ReadAllBytes(jsonPath);
        bool hasBom = jsonBytes.Length >= 3 && jsonBytes[0] == 0xEF && jsonBytes[1] == 0xBB && jsonBytes[2] == 0xBF;
        Check(!hasBom, "ToolPalette.json has no UTF-8 BOM");

        string rawJson = new UTF8Encoding(false, true).GetString(jsonBytes);
        Check(!rawJson.Contains('\uFFFD'), "ToolPalette.json contains no U+FFFD replacement characters");

        var jsonRoot = JsonSerializer.Deserialize<JsonPaletteRoot>(rawJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        Check(jsonRoot?.Categories != null && jsonRoot.Categories.Count == CanonicalGroups.Length,
            $"ToolPalette.json has {CanonicalGroups.Length} categories (actual {jsonRoot?.Categories?.Count ?? 0})");

        // 3. Load both catalogs & verify 0 duplicates
        List<PaletteCommandInfo> defaultCommands = ToolPaletteDataReader.GetDefaultCommands();
        List<PaletteCommandInfo> jsonCommands = ToolPaletteDataReader.ReadFromJson(jsonPath);

        Check(defaultCommands.Count > 0, "ToolPaletteDataReader.GetDefaultCommands() is non-empty");
        Check(jsonCommands.Count > 0, "ToolPaletteDataReader.ReadFromJson() is non-empty");

        var defaultDups = defaultCommands
            .GroupBy(c => c.Command, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Check(defaultDups.Count == 0, "0 duplicate commands in ToolPaletteDataReader.GetDefaultCommands()");

        var jsonDups = jsonCommands
            .GroupBy(c => c.Command, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Check(jsonDups.Count == 0, "0 duplicate commands in ToolPalette.json");

        // 4. Bidirectional parity between ToolPaletteDataReader.GetDefaultCommands() and ToolPalette.json
        Check(defaultCommands.Count == jsonCommands.Count,
            $"ToolPaletteDataReader ({defaultCommands.Count}) and ToolPalette.json ({jsonCommands.Count}) have identical command count");

        var defaultCatOrder = defaultCommands.Select(c => c.Category).Distinct(StringComparer.Ordinal).ToList();
        var jsonCatOrder = jsonCommands.Select(c => c.Category).Distinct(StringComparer.Ordinal).ToList();
        Check(defaultCatOrder.SequenceEqual(jsonCatOrder, StringComparer.Ordinal),
            "ToolPaletteDataReader and ToolPalette.json share identical category order");

        var defaultByCmd = defaultCommands.ToDictionary(c => c.Command, StringComparer.Ordinal);
        var jsonByCmd = jsonCommands.ToDictionary(c => c.Command, StringComparer.Ordinal);

        var missingInJson = defaultByCmd.Keys.Where(k => !jsonByCmd.ContainsKey(k)).ToList();
        var extraInJson = jsonByCmd.Keys.Where(k => !defaultByCmd.ContainsKey(k)).ToList();
        Check(missingInJson.Count == 0,
            "0 commands missing from ToolPalette.json" + (missingInJson.Count > 0 ? $" -> {string.Join(", ", missingInJson)}" : ""));
        Check(extraInJson.Count == 0,
            "0 extra commands in ToolPalette.json" + (extraInJson.Count > 0 ? $" -> {string.Join(", ", extraInJson)}" : ""));

        var fieldMismatches = new List<string>();
        foreach (var def in defaultCommands)
        {
            if (!jsonByCmd.TryGetValue(def.Command, out var j)) continue;
            string? defVid = string.IsNullOrWhiteSpace(def.VideoUrl) ? null : def.VideoUrl.Trim();
            string? jVid = string.IsNullOrWhiteSpace(j.VideoUrl) ? null : j.VideoUrl.Trim();
            if (!string.Equals(def.Category, j.Category, StringComparison.Ordinal) ||
                !string.Equals(def.Label, j.Label, StringComparison.Ordinal) ||
                !string.Equals(def.Description, j.Description, StringComparison.Ordinal) ||
                !string.Equals(defVid, jVid, StringComparison.Ordinal))
            {
                fieldMismatches.Add(def.Command);
            }
        }
        Check(fieldMismatches.Count == 0,
            "100% metadata parity (Category, Label, Description, VideoUrl) between ToolPaletteDataReader and ToolPalette.json" +
            (fieldMismatches.Count > 0 ? $" -> {string.Join(", ", fieldMismatches)}" : ""));

        Check(defaultByCmd.TryGetValue("CTS_Hieu_Chinh_Text_Chong", out var videoCmdDef) && !string.IsNullOrWhiteSpace(videoCmdDef.VideoUrl),
            "CTS_Hieu_Chinh_Text_Chong retains videoUrl in ToolPaletteDataReader");
        Check(jsonByCmd.TryGetValue("CTS_Hieu_Chinh_Text_Chong", out var videoCmdJson) &&
              string.Equals(videoCmdDef?.VideoUrl, videoCmdJson.VideoUrl, StringComparison.Ordinal),
            "CTS_Hieu_Chinh_Text_Chong retains exact videoUrl in ToolPalette.json");

        // 5. Parity between C# [CommandMethod] and ToolPaletteDataReader
        var myProjectSet = myProjectDecls.Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var allDeclSet = allDeclarations.Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var readerSet = defaultByCmd.Keys.ToHashSet(StringComparer.Ordinal);

        var undocumentedMyCommands = myProjectSet
            .Where(c => !readerSet.Contains(c) && !MyFirstProjectAllowlist.Contains(c))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();
        Check(undocumentedMyCommands.Count == 0,
            "every [CommandMethod] in MyFirstProject is in ToolPaletteDataReader or explicit allowlist" +
            (undocumentedMyCommands.Count > 0 ? $" -> {string.Join(", ", undocumentedMyCommands)}" : ""));

        var staleAllowlist = MyFirstProjectAllowlist
            .Where(c => !myProjectSet.Contains(c) || readerSet.Contains(c))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();
        Check(staleAllowlist.Count == 0,
            "allowlist contains only real MyFirstProject commands absent from ToolPaletteDataReader" +
            (staleAllowlist.Count > 0 ? $" -> {string.Join(", ", staleAllowlist)}" : ""));

        var phantomCatalogCommands = readerSet
            .Where(c => !allDeclSet.Contains(c))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();
        Check(phantomCatalogCommands.Count == 0,
            "every entry in ToolPaletteDataReader exists as real [CommandMethod] across the 3 projects" +
            (phantomCatalogCommands.Count > 0 ? $" -> {string.Join(", ", phantomCatalogCommands)}" : ""));

        var catalogNonMyProject = readerSet
            .Where(c => !myProjectSet.Contains(c))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        Check(catalogNonMyProject.SetEquals(ExpectedReloaderCommandsInCatalog),
            "non-MyFirstProject entries in ToolPaletteDataReader are exactly { RELOAD, RELOADUI }");

        // 6. Prefix-to-group consistency with explicit documented legacy exceptions
        var categoryToGroup = CanonicalGroups.ToDictionary(g => g.CategoryName, g => g.GroupCode, StringComparer.Ordinal);
        Check(defaultCatOrder.SequenceEqual(CanonicalGroups.Select(g => g.CategoryName), StringComparer.Ordinal),
            "all 20 canonical categories (C1..C10, A1..A10) present in canonical order");

        var groupViolations = new List<string>();
        var seenLegacyExceptions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var kv in LegacyGroupExceptions)
            seenLegacyExceptions[kv.Key] = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in defaultCommands)
        {
            if (!categoryToGroup.TryGetValue(item.Category, out string? group))
            {
                groupViolations.Add($"Unknown category '{item.Category}' for {item.Command}");
                continue;
            }

            if (LegacyGroupExceptions.TryGetValue(group, out var allowedExceptions) &&
                allowedExceptions.Contains(item.Command, StringComparer.Ordinal))
            {
                seenLegacyExceptions[group].Add(item.Command);
                continue;
            }

            bool valid = group switch
            {
                "C1" => item.Command.StartsWith("CTA_", StringComparison.Ordinal),
                "C2" => item.Command.StartsWith("CTP_", StringComparison.Ordinal),
                "C3" => item.Command.StartsWith("CTC_", StringComparison.Ordinal),
                "C4" or "C5" => item.Command.StartsWith("CTS_", StringComparison.Ordinal),
                "C6" => item.Command.StartsWith("CTT_", StringComparison.Ordinal),
                "C7" or "C8" or "C9" or "C10" => item.Command.StartsWith("CT_", StringComparison.Ordinal),
                "A1" or "A2" or "A3" or "A4" or "A5" or "A6" or "A7" or "A8" or "A9" or "A10"
                    => item.Command.StartsWith("AT_", StringComparison.Ordinal),
                _ => false
            };

            if (!valid)
            {
                groupViolations.Add($"{group} ({item.Category}): {item.Command}");
            }
        }
        Check(groupViolations.Count == 0,
            "prefix-to-group consistency across C1..C10 and A1..A10" +
            (groupViolations.Count > 0 ? $" -> {string.Join("; ", groupViolations)}" : ""));

        var staleExceptions = new List<string>();
        foreach (var kv in LegacyGroupExceptions)
        {
            foreach (string expected in kv.Value)
            {
                if (!seenLegacyExceptions[kv.Key].Contains(expected))
                    staleExceptions.Add($"{kv.Key}:{expected}");
            }
        }
        Check(staleExceptions.Count == 0,
            "all documented legacy group exceptions are present" +
            (staleExceptions.Count > 0 ? $" -> {string.Join(", ", staleExceptions)}" : ""));

        // 7. WriteToJson UTF-8 no-BOM round-trip self-test
        string tempJson = Path.Combine(Path.GetTempPath(), $"CommandCatalogChecks_{Guid.NewGuid():N}.json");
        try
        {
            ToolPaletteDataReader.WriteToJson(tempJson, defaultCommands);
            byte[] writtenBytes = File.ReadAllBytes(tempJson);
            bool writtenHasBom = writtenBytes.Length >= 3 && writtenBytes[0] == 0xEF && writtenBytes[1] == 0xBB && writtenBytes[2] == 0xBF;
            Check(!writtenHasBom, "ToolPaletteDataReader.WriteToJson writes UTF-8 without BOM");

            string writtenText = new UTF8Encoding(false, true).GetString(writtenBytes);
            Check(!writtenText.Contains("\"category\""), "ToolPaletteDataReader.WriteToJson omits redundant command-level category property");

            var roundTrip = ToolPaletteDataReader.ReadFromJson(tempJson);
            Check(roundTrip.Count == defaultCommands.Count, "ToolPaletteDataReader.WriteToJson -> ReadFromJson round-trip count matches");
            bool roundTripEqual = true;
            for (int i = 0; i < defaultCommands.Count; i++)
            {
                if (defaultCommands[i].Category != roundTrip[i].Category ||
                    defaultCommands[i].Label != roundTrip[i].Label ||
                    defaultCommands[i].Command != roundTrip[i].Command ||
                    defaultCommands[i].Description != roundTrip[i].Description ||
                    defaultCommands[i].VideoUrl != roundTrip[i].VideoUrl)
                {
                    roundTripEqual = false;
                    break;
                }
            }
            Check(roundTripEqual, "ToolPaletteDataReader.WriteToJson -> ReadFromJson round-trip preserves all fields including videoUrl");
        }
        finally
        {
            if (File.Exists(tempJson)) File.Delete(tempJson);
        }

        // 8. NewCommand.ps1 hardening contract checks
        string newCommandText = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(newCommandPath)).TrimStart('\uFEFF');
        Check(newCommandText.Contains("ConvertFrom-Json") && newCommandText.Contains("ConvertTo-Json -Depth 10"),
            "NewCommand.ps1 updates ToolPalette.json with ConvertFrom-Json / ConvertTo-Json -Depth 10");
        Check(newCommandText.Contains("UTF8Encoding]::new($false)"),
            "NewCommand.ps1 writes ToolPalette.json as UTF-8 without BOM");
        Check(newCommandText.Contains("ToolPaletteDataReader.cs") && newCommandText.Contains("từ chối đăng ký trùng"),
            "NewCommand.ps1 rejects duplicate command registration");
        foreach (var (_, catName) in CanonicalGroups)
        {
            string normalizedInScript = newCommandText.Replace("$emDash", "\u2014");
            Check(normalizedInScript.Contains(catName), $"NewCommand.ps1 maps category '{catName}'");
        }

        // 9. Deterministic count report
        PrintDeterministicReport(allDeclarations, defaultCommands, jsonCommands, categoryToGroup);
        Console.WriteLine($"PASS: {_checks} command catalog & menu sync checks.");
    }

    private static void PrintDeterministicReport(
        List<CommandDeclaration> allDeclarations,
        List<PaletteCommandInfo> defaultCommands,
        List<PaletteCommandInfo> jsonCommands,
        Dictionary<string, string> categoryToGroup)
    {
        Console.WriteLine("=== Command Catalog Summary ===");
        Console.WriteLine($"Total [CommandMethod] (MyFirstProject): {allDeclarations.Count(d => d.Project == "MyFirstProject")}");
        Console.WriteLine($"Total [CommandMethod] (CAD_Reloader)  : {allDeclarations.Count(d => d.Project == "CAD_Reloader")}");
        Console.WriteLine($"Total [CommandMethod] (NetReload)     : {allDeclarations.Count(d => d.Project == "NetReload")}");
        Console.WriteLine($"Total [CommandMethod] (All 3 projects): {allDeclarations.Count}");
        Console.WriteLine($"ToolPaletteDataReader.GetDefaultCommands(): {defaultCommands.Count}");
        Console.WriteLine($"ToolPalette.json commands                 : {jsonCommands.Count}");
        Console.WriteLine($"MyFirstProject allowlist (not in palette) : {MyFirstProjectAllowlist.Count}");

        Console.WriteLine("--- By Prefix ---");
        var prefixCounts = allDeclarations
            .GroupBy(d => ClassifyPrefix(d))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        foreach (var g in prefixCounts)
        {
            Console.WriteLine($"  {g.Key,-14}: {g.Count(),3}");
        }

        Console.WriteLine("--- By UI Group ---");
        var byGroup = defaultCommands.GroupBy(c => categoryToGroup[c.Category]).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        foreach (var (code, name) in CanonicalGroups)
        {
            int count = byGroup.TryGetValue(code, out int c) ? c : 0;
            Console.WriteLine($"  {code,-3} ({count,2}): {name}");
        }
    }

    private static string ClassifyPrefix(CommandDeclaration decl)
    {
        if (decl.Project == "CAD_Reloader") return "CAD_Reloader";
        if (decl.Project == "NetReload") return "NetReload";
        int idx = decl.Name.IndexOf('_');
        string p = idx > 0 ? decl.Name[..idx] : decl.Name;
        return p is "AT" or "CT" or "CTA" or "CTC" or "CTP" or "CTS" or "CTT" ? p : "Alias/Other";
    }

    private static List<CommandDeclaration> ScanProjectCommandMethods(string root, string project)
    {
        string projectDir = Path.Combine(root, project);
        var result = new List<CommandDeclaration>();
        if (!Directory.Exists(projectDir))
            throw new DirectoryNotFoundException($"Missing project directory: {projectDir}");

        foreach (string file in Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string rel = file.Substring(projectDir.Length + 1);
            if (Regex.IsMatch(rel, @"(^|[\\/])(bin|obj|CadBuild|worktrees|packages|\.git)([\\/]|$)", RegexOptions.IgnoreCase))
                continue;

            string code = StripCommentsAndExtractCode(File.ReadAllText(file));
            var matches = Regex.Matches(code, @"\[\s*CommandMethod(?:Attribute)?\s*\(\s*""([^""]+)""");
            foreach (Match m in matches)
            {
                int line = 1 + code.Take(m.Index).Count(ch => ch == '\n');
                result.Add(new CommandDeclaration(m.Groups[1].Value, project, rel.Replace('\\', '/'), line));
            }
        }

        return result;
    }

    /// <summary>
    /// Strips //, ///, and /* */ comments while preserving line breaks (for accurate line numbers)
    /// and leaving string literals outside comments intact.
    /// </summary>
    private static string StripCommentsAndExtractCode(string src)
    {
        var sb = new StringBuilder(src.Length);
        int i = 0;
        int n = src.Length;

        while (i < n)
        {
            char c = src[i];

            // Single-line comment
            if (c == '/' && i + 1 < n && src[i + 1] == '/')
            {
                i += 2;
                while (i < n && src[i] != '\n') i++;
                continue;
            }

            // Multi-line comment
            if (c == '/' && i + 1 < n && src[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < n && !(src[i] == '*' && src[i + 1] == '/'))
                {
                    if (src[i] == '\n') sb.Append('\n');
                    i++;
                }
                i = Math.Min(n, i + 2);
                continue;
            }

            // Verbatim string @"..." or $@"..."
            if ((c == '@' && i + 1 < n && src[i + 1] == '"') ||
                (c == '$' && i + 2 < n && src[i + 1] == '@' && src[i + 2] == '"'))
            {
                if (c == '$') { sb.Append(c); i++; }
                sb.Append("@\"");
                i += 2;
                while (i < n)
                {
                    char sc = src[i];
                    sb.Append(sc);
                    if (sc == '"')
                    {
                        if (i + 1 < n && src[i + 1] == '"')
                        {
                            sb.Append('"');
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            // Normal / interpolated string "..."
            if (c == '"')
            {
                sb.Append(c);
                i++;
                while (i < n)
                {
                    char sc = src[i];
                    sb.Append(sc);
                    if (sc == '\\' && i + 1 < n)
                    {
                        sb.Append(src[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (sc == '"')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            // Char literal '.'
            if (c == '\'')
            {
                sb.Append(c);
                i++;
                while (i < n)
                {
                    char cc = src[i];
                    sb.Append(cc);
                    if (cc == '\\' && i + 1 < n)
                    {
                        sb.Append(src[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (cc == '\'')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("FAIL: " + message);
        _checks++;
    }
}
