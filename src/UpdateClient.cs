using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

namespace Qing
{
    // Local, user-selected installer only. No network check and no updater resident process.
    public static class UpdateClient
    {
        public static Version CheckPackage(string path)
        {
            path = ValidatePath(path);
            if (!File.Exists(path) || !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请选择 ToDoList 新版安装包（.exe）。");
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
            bool currentBrand = info.ProductName == "ToDoList" && info.FileDescription == "ToDoList Installer";
            bool legacyBrand = info.ProductName == "青序 Qing" && info.FileDescription == "Qing Installer";
            if (!currentBrand && !legacyBrand)
                throw new InvalidOperationException("此文件不是支持应用内更新的 ToDoList 安装包。");
            Version next;
            if (!Version.TryParse(info.FileVersion, out next)) throw new InvalidOperationException("安装包版本无效。");
            if (next <= Assembly.GetExecutingAssembly().GetName().Version)
                throw new InvalidOperationException("请选择版本高于当前版本的安装包。");
            return next;
        }

        public static void Launch(string path, string installDir, string dataDir, int pid)
        {
            path = ValidatePath(path);
            installDir = ValidatePath(installDir).TrimEnd(Path.DirectorySeparatorChar);
            dataDir = ValidatePath(dataDir);
            if (pid != Process.GetCurrentProcess().Id) throw new InvalidOperationException("更新只能由当前应用进程发起。");
            string marker = Path.Combine(installDir, ".qing-install");
            if (!File.Exists(marker) || !String.Equals(BuildInfo.ReadInstallationRoot(installDir), BuildInfo.WorkspaceRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("应用内更新仅适用于已安装版本，请先使用安装包安装。");
            using (Process source = Process.GetProcessById(pid))
                if (!String.Equals(Path.GetFullPath(source.MainModule.FileName), Path.Combine(installDir, "Qing.exe"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("更新进程不属于此安装目录。");
            CheckPackage(path);
            string cache = ValidatePath(Path.Combine(installDir, ".updates", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(cache);
            string copy = Path.Combine(cache, "Qing-Update-Setup.exe");
            // Snapshot the selected file before launching so later replacement of the source cannot change this update.
            using (var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = File.Create(copy)) input.CopyTo(output);
            CheckPackage(copy);
            string handshake = "Local\\Qing.Update.Ready." + Guid.NewGuid().ToString("N");
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, handshake))
            {
                var start = new ProcessStartInfo(copy) {
                    UseShellExecute = false,
                    WorkingDirectory = cache,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = "--install-dir " + Quote(installDir) + " --update-pid " + pid + " --restart --data-dir " + Quote(dataDir) + " --ready-event " + Quote(handshake)
                };
                start.EnvironmentVariables["TEMP"] = cache;
                start.EnvironmentVariables["TMP"] = cache;
                using (Process updater = Process.Start(start))
                {
                    if (updater == null) throw new InvalidOperationException("无法启动更新安装器。");
                    if (!ready.WaitOne(10000))
                    {
                        // The caller is still running here, so the updater cannot have started replacing its files.
                        // Cancel this exact child to prevent a late readiness signal from updating after a later exit.
                        if (!updater.HasExited) { updater.Kill(); updater.WaitForExit(5000); }
                        throw new IOException("更新安装器未就绪，更新已取消，当前应用未退出。请检查安装包后重试。");
                    }
                }
            }
        }

        private static string ValidatePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) throw new ArgumentException("需要项目内的绝对路径。");
            string root = Path.GetFullPath(BuildInfo.WorkspaceRoot).TrimEnd(Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("更新文件和数据必须位于当前项目目录内。");
            BuildInfo.EnsureNoLinks(full);
            return full;
        }
        internal static string Quote(string value)
        {
            if (value.IndexOf('"') >= 0 || value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0) throw new ArgumentException("路径含不支持的字符。");
            return "\"" + value.TrimEnd('\\') + "\"";
        }
    }
}
