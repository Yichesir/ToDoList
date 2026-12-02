using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Qing;

// Exercises real application forms in a separate STA process and isolated data directory.
// Reflection invokes application handlers; it never automates another process or desktop.
internal static class UiSmoke
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int assertions;

    private static T Field<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        if (field == null) throw new Exception("Missing field: " + name);
        return (T)field.GetValue(target);
    }

    private static void Set(object target, string name, object value)
    { target.GetType().GetField(name, PrivateInstance).SetValue(target, value); }

    private static void Invoke(object target, string name, params object[] values)
    {
        try { target.GetType().GetMethod(name, PrivateInstance).Invoke(target, values); }
        catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        assertions++;
        Console.WriteLine("PASS " + name);
    }

    private static bool Until(Func<bool> condition, int milliseconds)
    {
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (condition()) return true;
            Thread.Sleep(10);
        } while (watch.ElapsedMilliseconds < milliseconds);
        return condition();
    }

    private static Button Button(Control parent, string text)
    {
        foreach (Control child in parent.Controls)
        {
            Button candidate = child as Button;
            if (candidate != null && candidate.Text == text) return candidate;
            Button nested = Button(child, text);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void AddQuick(MainForm form, string title)
    {
        Field<TextBox>(form, "quick").Text = title;
        Button button = Button(form, "＋ 添加");
        if (button == null) throw new Exception("Add button missing.");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void Screenshot(MainForm form, string filename)
    {
        form.Activate();
        form.Refresh();
        Application.DoEvents();
        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(filename, ImageFormat.Png);
        }
        Assert(new FileInfo(filename).Length > 5000, "rendered " + Path.GetFileName(filename));
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string projectRoot = Path.GetFullPath(args[0]);
            string dataDirectory = Path.Combine(projectRoot, ".build", "ui-smoke", "runs", Guid.NewGuid().ToString("N"));
            Store store = new Store(dataDirectory);
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (MainForm form = new MainForm(store, dataDirectory, false, show))
            {
                try
                {
                    Set(form, "balloonShown", true); // Suppress the one-time explanatory balloon during tests.
                    form.Show();
                    Application.DoEvents();
                    Assert(Directory.Exists(dataDirectory), "first startup creates isolated data directory");
                    Assert(Field<ListBox>(form, "rows").Items.Count == 0, "fresh task list is empty");
                    Assert(Field<NotifyIcon>(form, "tray").Visible, "tray icon exists");
                    Assert(!Field<System.Windows.Forms.Timer>(form, "displayTimer").Enabled, "idle display timer is stopped");

                    AddQuick(form, "  中文待办：阅读二十页  ");
                    TaskItem task = store.Read().Tasks.Single();
                    Assert(task.Title == "中文待办：阅读二十页", "quick add preserves Chinese and trims whitespace");
                    Assert(task.Date == DateTime.Today.ToString("yyyy-MM-dd"), "quick add uses selected date");
                    Assert(Field<TextBox>(form, "quick").Text == "", "successful add clears input");

                    ListBox rows = Field<ListBox>(form, "rows");
                    rows.SelectedIndex = 0;
                    Button(form, "完成 / 撤销").PerformClick();
                    Assert(store.Read().Tasks.Single().Completed, "complete task through real button");
                    Field<List<Button>>(form, "filters")[1].PerformClick();
                    Assert(rows.Items.Count == 0, "incomplete filter excludes completed task");
                    Field<List<Button>>(form, "filters")[2].PerformClick();
                    Assert(rows.Items.Count == 1, "completed filter includes completed task");
                    rows.SelectedIndex = 0;
                    Button(form, "完成 / 撤销").PerformClick();
                    Assert(!store.Read().Tasks.Single().Completed, "undo task completion");
                    Field<List<Button>>(form, "filters")[0].PerformClick();

                    TextBox search = Field<TextBox>(form, "search");
                    search.Text = "阅读";
                    Field<System.Windows.Forms.Timer>(form, "searchTimer").Stop();
                    Invoke(form, "RefreshRows");
                    Assert(rows.Items.Count == 1, "Chinese keyword search matches title");
                    search.Text = "没有这个关键词";
                    Field<System.Windows.Forms.Timer>(form, "searchTimer").Stop();
                    Invoke(form, "RefreshRows");
                    Assert(rows.Items.Count == 0 && Field<Label>(form, "empty").Visible, "no-match search displays empty state");
                    search.Text = "";
                    Field<System.Windows.Forms.Timer>(form, "searchTimer").Stop();

                    Field<List<Button>>(form, "navigation")[1].PerformClick();
                    DateTime past = DateTime.Today.AddDays(-7);
                    Field<ModernDatePicker>(form, "datePicker").Value = past;
                    Assert(Field<ListBox>(form, "rows").Items.Count == 0, "history filters to chosen day");
                    AddQuick(form, "回顾：记录一件值得记住的事");
                    Assert(store.Read().Tasks.Any(t => t.Date == past.ToString("yyyy-MM-dd") && t.Title.StartsWith("回顾")), "history quick add retains historical date");
                    Field<List<Button>>(form, "navigation")[0].PerformClick();
                    Assert(Field<ListBox>(form, "rows").Items.Count == 1, "today navigation excludes historical tasks");

                    Store external = new Store(dataDirectory);
                    external.Mutate(a => a.Tasks.Add(new TaskItem { Title = "外部连接添加的待办" }));
                    Assert(Until(() => Field<ListBox>(form, "rows").Items.Count == 2, 3000), "file watcher refreshes external task changes");

                    TestDialogs(store);
                    Invoke(form, "Reload");
                    Field<List<Button>>(form, "navigation")[2].PerformClick();
                    Assert(Field<ListBox>(form, "rows").Items.Count == 1, "saved goal appears in goal view");
                    Field<List<Button>>(form, "filters")[2].PerformClick();
                    Assert(Field<ListBox>(form, "rows").Items.Count == 1, "long-term goal filter");
                    Field<List<Button>>(form, "filters")[1].PerformClick();
                    Assert(Field<ListBox>(form, "rows").Items.Count == 0, "short-term goal filter");
                    Field<List<Button>>(form, "navigation")[0].PerformClick();

                    FocusClock clock = Field<FocusClock>(form, "clock");
                    Field<Button>(form, "timerButton").PerformClick();
                    Assert(clock.Running && Field<System.Windows.Forms.Timer>(form, "displayTimer").Enabled, "foreground focus starts with display refresh");
                    Field<Button>(form, "timerButton").PerformClick();
                    TimeSpan paused = clock.Remaining;
                    Assert(!clock.Running && !Field<System.Windows.Forms.Timer>(form, "displayTimer").Enabled, "pause stops timer refresh");
                    Thread.Sleep(25);
                    Assert(clock.Remaining == paused, "paused countdown does not advance");
                    Field<Button>(form, "timerButton").PerformClick();
                    Assert(clock.Running, "paused focus resumes");
                    form.Close(); // Real close handler must hide, not dispose.
                    Application.DoEvents();
                    Assert(!form.Visible && !form.IsDisposed, "window close hides to tray");
                    Assert(clock.Running && !Field<System.Windows.Forms.Timer>(form, "displayTimer").Enabled, "hidden focus continues without UI polling");
                    Assert(Field<NotifyIcon>(form, "tray").Visible, "hidden app retains tray icon");
                    show.Set();
                    Assert(Until(() => form.Visible, 3000), "single-instance event restores window");
                    Assert(Field<System.Windows.Forms.Timer>(form, "displayTimer").Enabled, "restore resumes display refresh");
                    Field<Button>(form, "timerButton").PerformClick();
                    Button(form, "重置计时").PerformClick();
                    Assert(!clock.Running && clock.Remaining == TimeSpan.FromMinutes(25), "reset returns paused focus to 25 minutes");

                    ComboBox mode = Field<ComboBox>(form, "mode");
                    mode.SelectedIndex = 2;
                    Field<NumericUpDown>(form, "minutes").Value = 3;
                    Assert(clock.Mode == "countdown" && clock.DurationMinutes == 3, "custom countdown selects duration");
                    mode.SelectedIndex = 1;
                    Assert(clock.Mode == "break" && clock.DurationMinutes == 5, "short break selects five minutes");
                    mode.SelectedIndex = 0;
                    TestClockDeadline();

                    SeedScreenshots(store);
                    Invoke(form, "Reload");
                    Field<List<Button>>(form, "navigation")[0].PerformClick();
                    string assets = Path.Combine(projectRoot, "assets");
                    Screenshot(form, Path.Combine(assets, "screenshot.png"));
                    Size regularSize=form.Size;
                    form.Size=form.MinimumSize;form.PerformLayout();Application.DoEvents();
                    Control searchFrame=Field<TextBox>(form,"search").Parent;
                    Assert(searchFrame.Right<=searchFrame.Parent.ClientSize.Width,"search fits minimum window width");
                    Button focusAction=Field<Button>(form,"timerButton");
                    Label stats=Field<Label>(form,"focusStats");
                    Assert(focusAction.Bottom<=focusAction.Parent.Height&&stats.Bottom<=stats.Parent.Height,"focus controls fit minimum window height");
                    Assert(Field<ModernDatePicker>(form,"datePicker").Width>=200,"full date has sufficient display width");
                    mode.SelectedIndex=2;Field<NumericUpDown>(form,"minutes").Value=1440;Application.DoEvents();
                    Control countdownRing=Field<Control>(form,"ring");
                    using(var bitmap=new Bitmap(countdownRing.Width,countdownRing.Height)){
                        countdownRing.DrawToBitmap(bitmap,new Rectangle(Point.Empty,countdownRing.Size));
                        using(var graphics=Graphics.FromImage(bitmap))Assert(TextRenderer.MeasureText(graphics,"1440:00",Field<Font>(countdownRing,"timerFont"),Size.Empty,TextFormatFlags.NoPadding).Width<=countdownRing.Width-42,"maximum countdown text fits minimum-size ring interior");
                    }
                    mode.SelectedIndex=0;
                    Invoke(form,"Navigate",4);Application.DoEvents();
                    var settingsLayout=(TableLayoutPanel)Field<Panel>(form,"main").Controls[0];
                    var configFrame=settingsLayout.GetControlFromPosition(0,4);
                    Assert(configFrame.Right<=settingsLayout.ClientSize.Width,"MCP configuration frame fits minimum settings width");
                    form.Size=regularSize;Application.DoEvents();
                    Field<List<Button>>(form, "navigation")[2].PerformClick();
                    Screenshot(form, Path.Combine(assets, "goals.png"));
                    Field<List<Button>>(form, "navigation")[3].PerformClick();
                    Screenshot(form, Path.Combine(assets, "focus.png"));
                    Console.WriteLine("UI_SMOKE_PASS assertions=" + assertions);
                    Console.WriteLine("Test data: " + dataDirectory);
                }
                finally
                {
                    Set(form, "exiting", true);
                    form.Close();
                    Application.DoEvents();
                }
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void TestDialogs(Store store)
    {
        using (TaskDialog blank = new TaskDialog(null, new List<GoalItem>(), DateTime.Today))
        {
            Invoke(blank, "Save", null, EventArgs.Empty);
            Assert(blank.Result == null && Field<Label>(blank, "error").Text.Length > 0, "blank task title shows validation feedback");
        }
        TaskItem original = store.Read().Tasks.First();
        using (TaskDialog edit = new TaskDialog(original, new List<GoalItem>(), DateTime.Today))
        {
            Field<TextBox>(edit, "titleBox").Text = "修改后的待办";
            Invoke(edit, "Save", null, EventArgs.Empty);
            Assert(edit.Result.Id == original.Id && edit.Result.CreatedAt == original.CreatedAt, "task editing preserves identity and creation timestamp");
            Assert(edit.Result.Title != original.Title && edit.Result.Date == original.Date, "task edit keeps original immutable and preserves planned date");
        }
        using (GoalDialog blank = new GoalDialog(null))
        {
            Invoke(blank, "Save", null, EventArgs.Empty);
            Assert(blank.Result == null && Field<Label>(blank, "error").Text.Length > 0, "blank goal title shows validation feedback");
        }
        using (GoalDialog goal = new GoalDialog(null, "养成稳定的阅读习惯"))
        {
            Field<ComboBox>(goal, "kindBox").SelectedIndex = 1;
            Invoke(goal, "Save", null, EventArgs.Empty);
            Assert(goal.Result.Title == "养成稳定的阅读习惯" && goal.Result.Kind == "long", "goal dialog creates prefilled long-term goal");
            Assert(goal.Result.DueDate == "", "goal due date is optional");
            store.Mutate(a => a.Goals.Add(goal.Result));
        }
    }

    private static void TestClockDeadline()
    {
        using (FocusClock clock = new FocusClock(new WindowsFormsSynchronizationContext()))
        {
            int completions = 0;
            clock.Finished += delegate { completions++; };
            clock.Reset("focus", 25);
            clock.Start();
            Set(clock, "deadline", DateTime.UtcNow.AddSeconds(-1));
            clock.Check();
            clock.Check();
            Assert(!clock.Running && clock.Remaining == TimeSpan.Zero, "elapsed absolute deadline completes after late wake");
            Assert(completions == 1, "deadline completion fires exactly once");
            clock.Start();
            Assert(clock.Running && clock.Remaining > TimeSpan.FromMinutes(24), "completed timer can start a fresh round");
            Set(clock, "deadline", DateTime.UtcNow.AddMilliseconds(-1));
            clock.Pause();
            clock.Check();
            Assert(!clock.Running && completions == 2, "pause at elapsed deadline completes exactly once");
        }
    }

    private static void SeedScreenshots(Store store)
    {
        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        GoalItem reading = new GoalItem { Title = "养成稳定的阅读习惯", Kind = "long", DueDate = DateTime.Today.AddDays(90).ToString("yyyy-MM-dd") };
        GoalItem project = new GoalItem { Title = "完成本周的项目提案", Kind = "short", DueDate = DateTime.Today.AddDays(5).ToString("yyyy-MM-dd") };
        store.Mutate(a =>
        {
            a.Tasks.Clear(); a.Goals.Clear();
            a.Goals.Add(project); a.Goals.Add(reading);
            a.Tasks.Add(new TaskItem { Title = "阅读二十页", Notes = "《思考，快与慢》第 3 章", Date = today, Priority = 2, GoalId = reading.Id });
            a.Tasks.Add(new TaskItem { Title = "完成项目提案", Notes = "整理提纲，补充预算和参考资料", Date = today, Priority = 1, GoalId = project.Id });
            a.Tasks.Add(new TaskItem { Title = "散步与放空", Notes = "晚饭后步行 30 分钟", Date = today, Priority = 3 });
            a.Tasks.Add(new TaskItem { Title = "整理灵感", Notes = "归档本周的项目笔记", Date = today, Priority = 2, GoalId = project.Id, Completed = true });
            a.FocusSessions = 3; a.FocusMinutes = 75;
        });
    }
}
