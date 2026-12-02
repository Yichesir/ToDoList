using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Qing
{
    public sealed class TaskItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Notes { get; set; }
        public string Date { get; set; }
        public int Priority { get; set; }
        public string GoalId { get; set; }
        public bool Completed { get; set; }
        public string CreatedAt { get; set; }
        public TaskItem()
        {
            Id = Guid.NewGuid().ToString("N"); Title = ""; Notes = "";
            Date = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Priority = 2; GoalId = ""; CreatedAt = DateTime.UtcNow.ToString("o");
        }
        public override string ToString() { return Title ?? ""; }
    }

    public sealed class GoalItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string DueDate { get; set; }
        public bool Completed { get; set; }
        public GoalItem() { Id = Guid.NewGuid().ToString("N"); Title = ""; Kind = "short"; DueDate = ""; }
        public override string ToString() { return Title ?? ""; }
    }

    public sealed class AppData
    {
        public int Version { get; set; }
        public List<TaskItem> Tasks { get; set; }
        public List<GoalItem> Goals { get; set; }
        public int FocusSessions { get; set; }
        public int FocusMinutes { get; set; }
        public string LastFocusSessionId { get; set; }
        public AppData() { Version = 1; Tasks = new List<TaskItem>(); Goals = new List<GoalItem>(); }
    }

    // Each transaction reloads under the same cross-process mutex. Never persist a UI snapshot.
    public sealed class Store
    {
        public const int MaximumTasks = 10000;
        public const int MaximumGoals = 1000;
        public const int MaximumFileBytes = 64 * 1024 * 1024;
        public string DataPath { get; private set; }
        public string BackupPath { get { return DataPath + ".bak"; } }
        private readonly string mutexName;

        public Store(string dataDirectory)
        {
            if (String.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("数据目录不能为空。");
            string full = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar);
            DataPath = Path.Combine(full, "qing.json");
            using (SHA256 hash = SHA256.Create())
                mutexName = "Local\\QingStore-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(full.ToUpperInvariant()))).Replace("-", "");
        }

        private T Locked<T>(Func<T> action)
        {
            using (Mutex mutex = new Mutex(false, mutexName))
            {
                bool acquired = false;
                try
                {
                    try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) throw new IOException("数据正在被其他程序使用，请稍后重试。");
                    return action();
                }
                finally { if (acquired) mutex.ReleaseMutex(); }
            }
        }

        public AppData Read() { return Locked(ReadUnlocked); }

        public void Mutate(Action<AppData> change)
        {
            if (change == null) throw new ArgumentNullException("change");
            Locked(delegate
            {
                AppData current = ReadUnlocked();
                change(current);
                Validate(current);
                string json = Serializer().Serialize(current);
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                if (bytes.Length > MaximumFileBytes) throw new ArgumentException("数据文件已达到 64 MB 容量限制。");
                Directory.CreateDirectory(Path.GetDirectoryName(DataPath));
                string temp = DataPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                    if (File.Exists(DataPath)) File.Replace(temp, DataPath, BackupPath, true);
                    else File.Move(temp, DataPath);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                return true;
            });
        }

        private static JavaScriptSerializer Serializer()
        { return new JavaScriptSerializer { MaxJsonLength = MaximumFileBytes, RecursionLimit = 32 }; }

        private AppData ReadUnlocked()
        {
            if (!File.Exists(DataPath))
            {
                if (File.Exists(BackupPath)) throw new InvalidDataException("主数据文件缺失，备份仍存在。请先按 README 恢复备份，避免覆盖历史数据。");
                return new AppData();
            }
            try
            {
                if (new FileInfo(DataPath).Length > MaximumFileBytes) throw new InvalidDataException("数据文件超过 64 MB 限制。");
                string raw = File.ReadAllText(DataPath, new UTF8Encoding(false, true));
                // Require the identifying fields; constructor defaults must not mask truncated objects.
                JavaScriptSerializer serializer = Serializer();
                var shape = serializer.DeserializeObject(raw) as Dictionary<string, object>;
                CheckShape(shape);
                // Reuse the parsed graph instead of parsing the same file a second time.
                AppData data = serializer.ConvertToType<AppData>(shape);
                Validate(data);
                return data;
            }
            catch (Exception ex)
            {
                if (ex is OutOfMemoryException || ex is StackOverflowException) throw;
                throw new InvalidDataException("无法读取 ToDoList 数据；原文件未修改。请检查 qing.json 或按 README 恢复 qing.json.bak。原因：" + ex.Message, ex);
            }
        }

        private static void Require(Dictionary<string, object> record, string key, Type type)
        {
            object value;
            if (record == null || !record.TryGetValue(key, out value) || value == null || !type.IsInstanceOfType(value))
                throw new InvalidDataException("数据字段缺失或类型错误：" + key);
        }

        private static void CheckShape(Dictionary<string, object> shape)
        {
            Require(shape, "Version", typeof(int));
            Require(shape, "Tasks", typeof(object[]));
            Require(shape, "Goals", typeof(object[]));
            Require(shape, "FocusSessions", typeof(int));
            Require(shape, "FocusMinutes", typeof(int));
            foreach (object value in (object[])shape["Tasks"])
            {
                var task = value as Dictionary<string, object>;
                foreach (string field in new [] { "Id", "Title", "Date", "CreatedAt" }) Require(task, field, typeof(string));
                Require(task, "Priority", typeof(int));
                Require(task, "Completed", typeof(bool));
            }
            foreach (object value in (object[])shape["Goals"])
            {
                var goal = value as Dictionary<string, object>;
                foreach (string field in new [] { "Id", "Title", "Kind" }) Require(goal, field, typeof(string));
                Require(goal, "Completed", typeof(bool));
            }
        }

        public static void ValidateDate(string value, string name, bool optional)
        {
            if (optional && String.IsNullOrEmpty(value)) return;
            DateTime parsed;
            if (value == null || !DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                throw new ArgumentException(name + "必须是有效的 yyyy-MM-dd 日期。");
        }

        private static void Title(string value)
        { if (String.IsNullOrWhiteSpace(value) || value.Length > 200) throw new ArgumentException("标题不能为空且不能超过 200 字。"); }
        private static void Id(string value)
        { Guid parsed; if (value == null || !Guid.TryParse(value, out parsed)) throw new ArgumentException("记录 ID 无效。"); }

        public static void Validate(AppData data)
        {
            if (data == null || data.Version != 1) throw new ArgumentException("不支持的数据版本。");
            if (data.Tasks == null || data.Goals == null) throw new ArgumentException("任务和目标集合不能为空。");
            if (data.Tasks.Count > MaximumTasks) throw new ArgumentException("最多支持 10,000 条任务，请先清理历史任务。");
            if (data.Goals.Count > MaximumGoals) throw new ArgumentException("最多支持 1,000 个目标。");
            if (data.FocusMinutes < 0 || data.FocusSessions < 0) throw new ArgumentException("专注统计不能为负数。");
            var goals = new HashSet<string>(StringComparer.Ordinal);
            foreach (GoalItem goal in data.Goals)
            {
                if (goal == null) throw new ArgumentException("目标记录不能为空。");
                Id(goal.Id); Title(goal.Title);
                if (!goals.Add(goal.Id)) throw new ArgumentException("目标 ID 重复。");
                if (goal.Kind != "short" && goal.Kind != "long") throw new ArgumentException("目标类型必须是 short 或 long。");
                ValidateDate(goal.DueDate, "目标截止日期", true);
            }
            var tasks = new HashSet<string>(StringComparer.Ordinal);
            foreach (TaskItem task in data.Tasks)
            {
                if (task == null) throw new ArgumentException("任务记录不能为空。");
                Id(task.Id); Title(task.Title);
                if (!tasks.Add(task.Id)) throw new ArgumentException("任务 ID 重复。");
                if (task.Notes != null && task.Notes.Length > 4000) throw new ArgumentException("备注不能超过 4,000 字。");
                ValidateDate(task.Date, "任务日期", false);
                if (task.Priority < 1 || task.Priority > 3) throw new ArgumentException("优先级必须为 1、2 或 3。");
                if (!String.IsNullOrEmpty(task.GoalId) && !goals.Contains(task.GoalId)) throw new ArgumentException("关联目标不存在。");
                DateTimeOffset created;
                if (String.IsNullOrEmpty(task.CreatedAt) || !DateTimeOffset.TryParse(task.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out created))
                    throw new ArgumentException("创建时间无效。");
            }
        }
    }
}
