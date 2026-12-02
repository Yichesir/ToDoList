using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Qing.Setup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false, uninstall = false, restart = false, sourceExited = false;
            int updatePid = 0;
            string dataDir = null, readyEvent = null;
            string target = null;
            string ownDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--silent") silent = true;
                    else if (args[i] == "--uninstall") uninstall = true;
                    else if (args[i] == "--restart") restart = true;
                    else if (args[i] == "--install-dir" && i + 1 < args.Length) target = args[++i];
                    else if (args[i] == "--data-dir" && i + 1 < args.Length) dataDir = args[++i];
                    else if (args[i] == "--ready-event" && i + 1 < args.Length) readyEvent = args[++i];
                    else if (args[i] == "--update-pid" && i + 1 < args.Length && Int32.TryParse(args[++i], out updatePid) && updatePid > 0) { }
                    else throw new ArgumentException("未知参数或参数缺失：" + args[i]);
                }
                if (target == null) target = File.Exists(Path.Combine(ownDirectory, Installer.Marker)) ? ownDirectory : Path.Combine(BuildInfo.WorkspaceRoot, "installed", "Qing");
                if (updatePid > 0)
                {
                    if (uninstall) throw new ArgumentException("更新不能同时卸载。");
                    target = Installer.ValidateTarget(target);
                    Installer.AssertOwned(target);
                    dataDir = Installer.ValidateTarget(dataDir ?? Path.Combine(target, "data"));
                    using (Process source = Process.GetProcessById(updatePid))
                    {
                        if (!String.Equals(Path.GetFullPath(source.MainModule.FileName), Path.Combine(target, "Qing.exe"), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("更新来源不属于此安装目录。");
                        if (readyEvent != null)
                        {
                            if (!readyEvent.StartsWith("Local\\Qing.Update.Ready.", StringComparison.Ordinal)) throw new ArgumentException("更新握手无效。");
                            using (var ready = EventWaitHandle.OpenExisting(readyEvent)) ready.Set();
                        }
                        if (!source.WaitForExit(30000)) throw new IOException("ToDoList 未退出，更新已取消，程序文件未修改。");
                    }
                    sourceExited = true;
                    Installer.Update(target);
                    WriteUpdateLog(target, "success", "Updated to " + BuildInfo.Version);
                    if (restart) Restart(target, dataDir);
                    return 0;
                }
                if (restart || readyEvent != null || dataDir != null) throw new ArgumentException("更新参数需要 --update-pid。");
                if (silent)
                {
                    if (uninstall) Installer.Uninstall(target); else Installer.Install(target);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new SetupForm(target, uninstall));
                return 0;
            }
            catch (Exception ex)
            {
                if (sourceExited)
                {
                    try { WriteUpdateLog(target, "failed", ex.Message); } catch { }
                    if (restart) try { Restart(target, dataDir); } catch { }
                }
                if (!silent) ModernMessage.Show(null, "更新或安装未完成", ex.Message, false);
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
        private static void Restart(string target, string dataDir)
        {
            var start = new ProcessStartInfo(Path.Combine(target, "Qing.exe")) {
                UseShellExecute = false, WorkingDirectory = target,
                Arguments = "--data-dir \"" + dataDir.TrimEnd('\\') + "\""
            };
            Process.Start(start);
        }
        private static void WriteUpdateLog(string target, string state, string message)
        {
            string directory = Installer.ValidateTarget(Path.Combine(target, ".updates"));
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "update.log"), DateTime.UtcNow.ToString("o") + " " + state + " " + message.Replace('\r', ' ').Replace('\n', ' ') + Environment.NewLine, new UTF8Encoding(false));
        }
    }
    internal static class Installer
    {
        internal const string Marker = ".qing-install";
        private static readonly string[] PayloadFiles = {
            "Qing.exe", "Qing.Core.dll", "Qing.Mcp.exe", "Qing.exe.config", "Qing.Mcp.exe.config", "logo.ico", "USAGE.txt", "LICENSE"
        };
        private static readonly string[] RequiredFiles = { "Qing.exe", "Qing.Core.dll", "Qing.Mcp.exe", "logo.ico" };

        private static void Transaction(string requested, Action<string> operation)
        {
            string target = ValidateTarget(requested), name;
            using (var hash = SHA256.Create()) name = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(target.ToUpperInvariant()))).Replace("-", "");
            using (var mutex = new Mutex(false, "Local\\Qing.Install." + name))
            {
                bool acquired = false;
                try {
                    try { acquired = mutex.WaitOne(5000); } catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) throw new IOException("另一安装或更新正在进行，请稍后重试。");
                    operation(target);
                } finally { if (acquired) mutex.ReleaseMutex(); }
            }
        }
        internal static void Install(string requested) { Transaction(requested, InstallUnlocked); }
        internal static void Uninstall(string requested) { Transaction(requested, UninstallUnlocked); }
        internal static void Update(string requested) { Transaction(requested, delegate(string target) { BackupPrograms(target); InstallUnlocked(target); }); }

        internal static string ValidateTarget(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("请选择安装目录。");
            if (!Path.IsPathRooted(path)) throw new ArgumentException("请使用绝对路径。");
            string root = Path.GetFullPath(BuildInfo.WorkspaceRoot).TrimEnd(Path.DirectorySeparatorChar);
            string target = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("为遵守项目隔离要求，只允许使用以下工作目录的子目录：\n" + root);
            // Refuse links/junctions even when their text appears to remain inside the workspace.
            BuildInfo.EnsureNoLinks(target);
            if (File.Exists(target)) throw new IOException("目标路径是文件，请选择目录。");
            return target;
        }

        internal static void AssertOwned(string target)
        {
            string marker = Path.Combine(target, Marker);
            CheckFile(marker);
            if (!File.Exists(marker) || !String.Equals(BuildInfo.ReadInstallationRoot(target), BuildInfo.WorkspaceRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("此目录不是由 ToDoList 安装器管理的目录，未修改任何文件。");
        }

        private static void CheckFile(string path)
        {
            if (!File.Exists(path)) return;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("拒绝修改链接文件：" + path);
            using (FileStream probe = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }

        internal static void BackupPrograms(string requested)
        {
            string target = ValidateTarget(requested);
            AssertOwned(target);
            string backup = ValidateTarget(Path.Combine(target, ".updates", "backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(backup);
            foreach (string name in PayloadFiles.Concat(new[] { Marker, "Qing-Setup.exe" }))
            {
                string file = Path.Combine(target, name);
                CheckFile(file);
                if (File.Exists(file)) File.Copy(file, Path.Combine(backup, name));
            }
        }

        private static void InstallUnlocked(string requested)
        {
            string target = ValidateTarget(requested);
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) AssertOwned(target);
            Directory.CreateDirectory(target);
            string self = Assembly.GetExecutingAssembly().Location;
            string installedSetup = Path.Combine(target, "Qing-Setup.exe");
            bool copySetup = !String.Equals(Path.GetFullPath(self), installedSetup, StringComparison.OrdinalIgnoreCase);
            foreach (string name in PayloadFiles) CheckFile(Path.Combine(target, name));
            if (copySetup) CheckFile(installedSetup);
            string stage = Path.Combine(target, ".qing-stage-" + Guid.NewGuid().ToString("N"));
            ValidateTarget(stage);
            Directory.CreateDirectory(stage);
            var files = new List<string>();
            var replaced = new List<string>();
            bool retainRecovery = false;
            try
            {
                using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Qing.Payload"))
                {
                    if (payload == null) throw new InvalidDataException("安装包缺少应用负载。");
                    using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (!PayloadFiles.Contains(entry.FullName) || files.Contains(entry.FullName))
                                throw new InvalidDataException("安装包中存在非预期文件。");
                            if (entry.Length > 25 * 1024 * 1024) throw new InvalidDataException("安装包文件超出容量限制。");
                            using (Stream input = entry.Open())
                            using (Stream output = File.Create(Path.Combine(stage, entry.FullName))) input.CopyTo(output);
                            files.Add(entry.FullName);
                        }
                    }
                }
                if (RequiredFiles.Any(name => !files.Contains(name))) throw new InvalidDataException("安装包文件不完整。");
                Version expected = new Version(BuildInfo.Version + ".0");
                foreach (string assembly in new[] { "Qing.exe", "Qing.Core.dll", "Qing.Mcp.exe" })
                    if (AssemblyName.GetAssemblyName(Path.Combine(stage, assembly)).Version != expected)
                        throw new InvalidDataException("安装包版本与程序负载不一致。");
                if (copySetup) { File.Copy(self, Path.Combine(stage, "Qing-Setup.exe")); files.Add("Qing-Setup.exe"); }
                File.WriteAllText(Path.Combine(stage, Marker), BuildInfo.InstallationMarker(target, "version=" + BuildInfo.Version), new UTF8Encoding(false));
                files.Add(Marker);
                // Back up all managed files before replacing any file. data/ is never touched.
                foreach (string name in files)
                {
                    string destination = Path.Combine(target, name);
                    CheckFile(destination);
                    if (File.Exists(destination)) File.Copy(destination, Path.Combine(stage, name + ".old"));
                }
                try
                {
                    foreach (string name in files)
                    {
                        string destination = Path.Combine(target, name);
                        replaced.Add(name);
                        File.Copy(Path.Combine(stage, name), destination, true);
                    }
                }
                catch (Exception installError)
                {
                    foreach (string name in replaced)
                    {
                        string old = Path.Combine(stage, name + ".old");
                        string destination = Path.Combine(target, name);
                        try
                        {
                            if (File.Exists(old)) File.Copy(old, destination, true);
                            else if (File.Exists(destination)) File.Delete(destination);
                        }
                        catch { retainRecovery = true; }
                    }
                    if (retainRecovery) throw new IOException("安装被中断，部分文件无法还原。原文件备份保留于：" + stage, installError);
                    throw;
                }
            }
            finally
            {
                // Staging is flat and created by this invocation; never recursively delete a user path.
                if (!retainRecovery)
                {
                    ValidateTarget(stage);
                    foreach (string file in Directory.GetFiles(stage)) File.Delete(file);
                    Directory.Delete(stage, false);
                }
            }
        }

        private static void UninstallUnlocked(string requested)
        {
            string target = ValidateTarget(requested);
            AssertOwned(target);
            string self = Assembly.GetExecutingAssembly().Location;
            var files = new List<string>(PayloadFiles);
            string installedSetup = Path.Combine(target, "Qing-Setup.exe");
            if (!String.Equals(Path.GetFullPath(self), installedSetup, StringComparison.OrdinalIgnoreCase)) files.Add("Qing-Setup.exe");
            foreach (string name in files) CheckFile(Path.Combine(target, name));
            foreach (string name in files)
            {
                string file = Path.Combine(target, name);
                if (File.Exists(file)) File.Delete(file);
            }
            // Keep ownership metadata alongside data so a later reinstall can safely reuse this directory.
            File.WriteAllText(Path.Combine(target, Marker), BuildInfo.InstallationMarker(target, "state=uninstalled"), new UTF8Encoding(false));
        }
    }

    internal sealed class SetupForm : ModernForm
    {
        private readonly TextBox directory;
        private readonly CheckBox remove = new CheckBox();
        private readonly ModernButton action = new ModernButton();
        private readonly Label status = new Label();
        private readonly ModernButton launch = new ModernButton();
        internal SetupForm(string target, bool uninstall)
        {
            Text = "ToDoList 安装";
            ClientSize = new Size(620, 480);
            AllowMaximize = false;
            Resizable = false;
            ShowMinimize = true;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            var heading = new Label { Text = "ToDoList " + BuildInfo.Version, AutoSize = true, Location = new Point(32, 24), Font = new Font("Microsoft YaHei UI", 24, FontStyle.Bold), ForeColor = UiTheme.Ink };
            var intro = new Label { Text = "安装、修复或卸载此目录中的应用。", AutoSize = true, Location = new Point(34, 82), ForeColor = UiTheme.Muted };
            var label = new Label { Text = "安装位置", AutoSize = true, Location = new Point(34, 134), ForeColor = UiTheme.Ink };
            var input = new ModernInput();
            input.SetBounds(34, 166, 450, 44);
            directory = input.Editor;
            directory.Text = target;
            var browse = new ModernButton { Text = "浏览", Location = new Point(496, 166), Size = new Size(88, 44) };
            browse.Click += delegate {
                using (var picker = new FolderBrowserDialog { Description = "选择项目内的空目录或已有 ToDoList 安装目录。", SelectedPath = BuildInfo.WorkspaceRoot })
                    if (picker.ShowDialog(this) == DialogResult.OK) directory.Text = picker.SelectedPath;
            };
            remove.Text = "卸载应用，保留数据";
            remove.ForeColor = UiTheme.Ink;
            remove.SetBounds(34, 234, 500, 28);
            remove.Checked = uninstall;
            remove.CheckedChanged += delegate { action.Text = remove.Checked ? "卸载" : "安装 / 修复"; };
            action.SetBounds(450, 350, 134, 44);
            action.Text = uninstall ? "卸载" : "安装 / 修复";
            action.Primary = true;
            action.Click += Perform;
            launch.SetBounds(304, 350, 130, 44);
            launch.Text = "打开 ToDoList";
            launch.Visible = false;
            launch.Click += delegate { Process.Start(Path.Combine(Installer.ValidateTarget(directory.Text), "Qing.exe")); Close(); };
            status.SetBounds(34, 280, 550, 54);
            status.Text = "数据保存在安装目录中。";
            status.ForeColor = UiTheme.Muted;
            Content.Controls.AddRange(new Control[] { heading, intro, label, input, browse, remove, action, launch, status });
            AcceptButton = action;
        }
        private void Perform(object sender, EventArgs args)
        {
            try
            {
                if (remove.Checked && ModernMessage.Show(this, "卸载 ToDoList", "删除程序文件，保留 data 和其他个人文件？", true) != DialogResult.OK) return;
                action.Enabled = false;
                UseWaitCursor = true;
                if (remove.Checked) Installer.Uninstall(directory.Text); else Installer.Install(directory.Text);
                status.ForeColor = UiTheme.Accent;
                status.Text = remove.Checked ? "已卸载。数据保留在原目录。" : "安装完成。";
                launch.Visible = !remove.Checked;
            }
            catch (Exception ex)
            {
                status.ForeColor = Color.FromArgb(166, 71, 61);
                status.Text = "操作未完成。";
                ModernMessage.Show(this, "安装未完成", ex.Message, false);
            }
            finally { action.Enabled = true; UseWaitCursor = false; }
        }
    }
}
