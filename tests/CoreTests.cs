using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Qing;

internal static class CoreTests
{
    private static int checks;
    private static void Check(bool value, string description)
    { if (!value) throw new Exception(description); checks++; Console.WriteLine("PASS " + description); }
    private static void Reject(Action action, string description)
    { bool rejected = false; try { action(); } catch (ArgumentException) { rejected = true; } Check(rejected, description); }

    public static int Main(string[] args)
    {
        try
        {
            string directory = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(directory);
            Store store = new Store(directory);
            Check(store.Read().Tasks.Count == 0, "new database is empty");
            string taskId = null, goalId = null;
            store.Mutate(delegate(AppData data) {
                GoalItem goal = new GoalItem { Title = "长期目标", Kind = "long", DueDate = "2027-01-01" };
                data.Goals.Add(goal); goalId = goal.Id;
                TaskItem task = new TaskItem { Title = "Unicode 青序 🌱", Date = "2024-02-29", Notes = "line one\nline two", GoalId = goalId };
                data.Tasks.Add(task); taskId = task.Id;
            });
            Check(store.Read().Tasks[0].Title == "Unicode 青序 🌱", "Unicode round-trip");
            byte[] first = File.ReadAllBytes(store.DataPath);
            store.Mutate(data => data.Tasks[0].Completed = true);
            Check(File.ReadAllBytes(store.BackupPath).SequenceEqual(first), "atomic replacement preserves previous backup");
            byte[] second = File.ReadAllBytes(store.DataPath);
            Reject(() => store.Mutate(data => data.Tasks[0].Date = "2025-02-29"), "invalid calendar date rejected");
            Reject(() => store.Mutate(data => data.Tasks[0].Title = "  "), "blank title rejected");
            Reject(() => store.Mutate(data => data.Tasks[0].Priority = 4), "invalid priority rejected");
            Reject(() => store.Mutate(data => data.Tasks[0].Notes = new string('x', 4001)), "oversized notes rejected");
            Reject(() => store.Mutate(data => data.Tasks[0].GoalId = "missing"), "missing goal rejected");
            Reject(() => store.Mutate(data => data.Tasks.Add(data.Tasks[0])), "duplicate task ID rejected");
            Reject(() => store.Mutate(data => data.FocusMinutes = -1), "negative focus minutes rejected");
            Check(File.ReadAllBytes(store.DataPath).SequenceEqual(second), "failed mutations never modify database");
            Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "no temporary files left after transactions");
            Store another = new Store(directory);
            another.Mutate(data => data.Tasks[0].Notes = "new notes");
            store.Mutate(data => data.Tasks[0].Title = "updated title");
            Check(store.Read().Tasks[0].Notes == "new notes", "mutation reloads latest snapshot");
            Check(store.Read().Tasks[0].Id == taskId && store.Read().Goals[0].Id == goalId, "identity preserved across changes");

            string original = File.ReadAllText(store.DataPath);
            File.WriteAllText(store.DataPath, "{}");
            bool invalid = false;
            try { store.Mutate(data => data.Tasks.Clear()); } catch (InvalidDataException) { invalid = true; }
            Check(invalid && File.ReadAllText(store.DataPath) == "{}", "corrupt data is not overwritten");
            File.WriteAllText(store.DataPath, original.Replace("\"Id\":\"" + taskId + "\",", ""));
            invalid = false;
            try { store.Read(); } catch (InvalidDataException) { invalid = true; }
            Check(invalid, "missing stored task ID cannot be silently regenerated");
            File.WriteAllText(store.DataPath, original);
            File.Move(store.DataPath, store.DataPath + ".saved");
            invalid = false;
            try { store.Read(); } catch (InvalidDataException) { invalid = true; }
            Check(invalid, "missing main file with surviving backup requires explicit recovery");
            File.Move(store.DataPath + ".saved", store.DataPath);

            Store scale = new Store(Path.Combine(directory, "scale"));
            Stopwatch watch = Stopwatch.StartNew();
            scale.Mutate(delegate(AppData data) {
                for (int i = 0; i < Store.MaximumTasks; i++) data.Tasks.Add(new TaskItem { Title = "Task " + i, Date = "2026-12-02", Notes = "A representative short task note." });
            });
            long writeMs = watch.ElapsedMilliseconds;
            watch.Restart();
            AppData loaded = scale.Read();
            long readMs = watch.ElapsedMilliseconds;
            Check(loaded.Tasks.Count == 10000, "10,000 tasks persist and load");
            Reject(() => scale.Mutate(data => data.Tasks.Add(new TaskItem { Title = "overflow" })), "10,001st task rejected without data loss");
            Check(scale.Read().Tasks.Count == 10000, "capacity rejection preserves all records");
            Console.WriteLine("METRICS 10000 tasks: initial write=" + writeMs + "ms, read=" + readMs + "ms, file=" + new FileInfo(scale.DataPath).Length + " bytes");
            Console.WriteLine("PASS " + checks + " storage checks");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
