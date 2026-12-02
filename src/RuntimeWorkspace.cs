using System;
using System.IO;
using System.Text;

// Resolved at runtime. Never embeds the machine that built this distribution.
internal static partial class BuildInfo
{
    private static string workspaceRoot;
    internal static string WorkspaceRoot { get { return workspaceRoot ?? (workspaceRoot = ResolveWorkspace()); } }
    private static string ResolveWorkspace()
    {
        string start = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        EnsureNoLinks(start);
        for (string current = start; current != null; current = Path.GetDirectoryName(current))
        {
            if (File.Exists(Path.Combine(current, ".qing-install"))) return ReadInstallationRoot(current);
            string anchor = Path.Combine(current, ".todolist-workspace");
            if (File.Exists(anchor))
            {
                EnsureNoLinks(anchor);
                if (new FileInfo(anchor).Length > 128 || File.ReadAllText(anchor).Trim() != "ToDoList workspace v1")
                    throw new InvalidDataException("工作目录标记无效。");
                return CheckedRoot(current);
            }
        }
        // A standalone download owns only its containing folder's descendants.
        return CheckedRoot(start);
    }
    internal static string ReadInstallationRoot(string directory)
    {
        directory = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
        string marker = Path.Combine(directory, ".qing-install");
        EnsureNoLinks(marker);
        if (!File.Exists(marker) || new FileInfo(marker).Length > 8192) throw new InvalidDataException("安装归属标记缺失或无效。");
        string[] lines = File.ReadAllLines(marker, Encoding.UTF8);
        if (lines.Length < 3 || lines[0] != "Qing installation v1") throw new InvalidDataException("安装归属标记无效。");
        string root = null, installation = null;
        foreach (string line in lines)
        {
            if (line.StartsWith("workspace=", StringComparison.Ordinal)) { if (root != null) throw new InvalidDataException("安装工作目录标记重复。"); root = line.Substring(10); }
            if (line.StartsWith("installation=", StringComparison.Ordinal)) { if (installation != null) throw new InvalidDataException("安装位置标记重复。"); installation = line.Substring(13); }
        }
        root = CheckedRoot(root);
        if (!String.Equals(installation, directory, StringComparison.OrdinalIgnoreCase) || !directory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装位置与归属标记不一致；请在原位置运行安装器。");
        EnsureNoLinks(directory);
        return root;
    }
    internal static string InstallationMarker(string target, string state)
    {
        return "Qing installation v1\nworkspace=" + WorkspaceRoot + "\ninstallation=" + Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar) + "\n" + state + "\n";
    }
    private static string CheckedRoot(string root)
    {
        if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root) || root.IndexOf('\r') >= 0 || root.IndexOf('\n') >= 0)
            throw new InvalidDataException("工作目录必须是有效绝对路径。");
        string full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        if (!String.Equals(root.TrimEnd(Path.DirectorySeparatorChar), full, StringComparison.OrdinalIgnoreCase) || String.Equals(full, Path.GetPathRoot(full).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("工作目录不能是磁盘根目录或包含路径跳转。");
        if (!Directory.Exists(full)) throw new InvalidDataException("记录的工作目录不存在。");
        EnsureNoLinks(full);
        return full;
    }
    internal static void EnsureNoLinks(string path)
    {
        for (string current = path; current != null; current = Path.GetDirectoryName(current))
        {
            // Exists() is false for dangling links, but the link itself must still be rejected.
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("工作目录或安装标记不能包含链接或目录联接。");
        }
    }
}
