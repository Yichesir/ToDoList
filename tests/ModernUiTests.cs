using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Qing;

internal static class ModernUiTests
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    private static int checks;
    private static void Assert(bool condition, string text) { if (!condition) throw new Exception(text); checks++; Console.WriteLine("PASS " + text); }
    private static T Field<T>(object o, string name) { return (T)o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(o); }
    private static void Save(object o) { o.GetType().GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, new object[] { null, EventArgs.Empty }); }
    private static void Key(CalendarPopup popup, Keys key)
    { popup.GetType().GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(popup, new object[] { new Message(), key }); }
    private static void Snapshot(Form form, string path)
    {
        form.Show(); form.Activate(); Application.DoEvents(); form.Refresh();
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size)); bitmap.Save(path, ImageFormat.Png);
            int oldGreen = Color.FromArgb(50, 118, 94).ToArgb(), oldMint = Color.FromArgb(241, 247, 243).ToArgb();
            bool oldPalette = false;
            for (int y = 0; y < bitmap.Height && !oldPalette; y++) for (int x = 0; x < bitmap.Width; x++)
            { int color = bitmap.GetPixel(x, y).ToArgb(); if (color == oldGreen || color == oldMint) { oldPalette = true; break; } }
            Assert(!oldPalette, "render contains no old green/mint palette: " + Path.GetFileName(path));
            if (form is ModernForm) Assert(bitmap.GetPixel(100, 15).ToArgb() == UiTheme.Mint.ToArgb(), "titlebar uses neutral reference gray");
        }
        Assert(new FileInfo(path).Length > 4000, "snapshot " + Path.GetFileName(path));
    }
    [STAThread] private static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            string assets = Path.Combine(args[0], "assets");
            Assert(UiTheme.Accent.ToArgb() == Color.FromArgb(98, 90, 232).ToArgb(), "primary accent matches reference violet");
            using (var host = new Form()) using (var button = new ModernButton { Primary = true, AccentColor = Color.FromArgb(235, 118, 94), Size = new Size(100, 44) })
            {
                host.Controls.Add(button); host.CreateControl(); button.CreateControl();
                using (var bitmap = new Bitmap(100, 44)) { button.DrawToBitmap(bitmap, new Rectangle(0, 0, 100, 44)); Assert(bitmap.GetPixel(15, 22).ToArgb() == Color.FromArgb(235, 118, 94).ToArgb(), "primary button supports independent coral timer accent"); }
            }
            var min = new DateTime(1753, 1, 1); var max = new DateTime(9998, 12, 31);
            using (var cal = new CalendarPopup(new DateTime(2026, 12, 2), min, max))
            {
                Assert(cal.FirstDayColumn == 1, "December 2026 begins on Tuesday in Monday-first grid");
                cal.MoveDay(-2); Assert(cal.SelectedDate == new DateTime(2026, 11, 30), "arrow move crosses month boundary");
                cal.MoveMonth(1); Assert(cal.SelectedDate == new DateTime(2026, 12, 30), "month navigation retains selected day");
                Key(cal, Keys.Left); Assert(cal.SelectedDate == new DateTime(2026, 12, 29), "calendar processes left-arrow keyboard command");
                Key(cal, Keys.Up); Assert(cal.SelectedDate == new DateTime(2026, 12, 22), "calendar processes week-up keyboard command");
                int entered = 0; cal.DateChosen += delegate { entered++; }; Key(cal, Keys.Enter); Assert(entered == 1, "Enter chooses keyboard-highlighted date");
            }
            using (var cal = new CalendarPopup(new DateTime(2024, 1, 31), min, max))
            {
                cal.MoveMonth(1); Assert(cal.SelectedDate == new DateTime(2024, 2, 29), "month navigation clamps to leap day");
                cal.MoveDay(1); Assert(cal.SelectedDate == new DateTime(2024, 3, 1), "leap day moves into March");
            }
            using (var cal = new CalendarPopup(min, min, max)) { cal.MoveDay(-1); cal.MoveMonth(-1); Assert(cal.SelectedDate == min, "lower date boundary protected"); }
            using (var cal = new CalendarPopup(max, min, max)) { cal.MoveDay(1); cal.MoveMonth(1); Assert(cal.SelectedDate == max, "upper date boundary protected"); }
            using (var picker = new ModernDatePicker())
            {
                int changes = 0; picker.ValueChanged += delegate { changes++; };
                picker.Value = new DateTime(2024, 2, 29); picker.Value = picker.Value; Assert(changes == 1, "date changes emit exactly one event");
                picker.ShowCheckBox = true; picker.Checked = false; Assert(!picker.Checked, "goal due date can be cleared");
                bool rejected = false; try { picker.Value = new DateTime(1000, 1, 1); } catch (ArgumentOutOfRangeException) { rejected = true; }
                Assert(rejected, "out-of-range dates rejected");
            }
            using (var dialog = new TaskDialog(null, new List<GoalItem>(), new DateTime(2026, 12, 2)))
            {
                Assert(dialog.FormBorderStyle == FormBorderStyle.None, "task uses custom modern window frame");
                Assert(Field<ModernDatePicker>(dialog, "datePicker").Value.Day == 2, "required task date preserved");
                Field<TextBox>(dialog, "titleBox").Text = "完成项目提案";
                Field<TextBox>(dialog, "notesBox").Text = "整理需求、补充时间安排。";
                Snapshot(dialog, Path.Combine(assets, "task-dialog-1.1.png"));
                dialog.Content.SelectNextControl(Field<TextBox>(dialog, "titleBox"), true, true, true, true);
                Assert(Field<TextBox>(dialog, "notesBox").Focused, "Tab order moves from title into notes");
                dialog.Content.SelectNextControl(Field<TextBox>(dialog, "notesBox"), true, true, true, true);
                Assert(Field<ModernDatePicker>(dialog, "datePicker").Focused, "Tab order moves from notes to date");
                Save(dialog); Assert(dialog.Result.Title == "完成项目提案" && dialog.Result.Priority == 2, "modern task form saves typed fields");
            }
            using (var dialog = new GoalDialog(null, "阅读计划"))
            {
                Snapshot(dialog, Path.Combine(assets, "goal-dialog-1.1.png"));
                Save(dialog); Assert(dialog.Result.DueDate == "", "goal saves optional empty due date");
            }
            using (var blank = new TaskDialog(null, new List<GoalItem>(), DateTime.Today)) { Save(blank); Assert(blank.Result == null && Field<Label>(blank, "error").Text.Length > 0, "empty title produces inline validation"); }
            using (var cal = new CalendarPopup(new DateTime(2026, 12, 2), min, max))
            {
                Snapshot(cal, Path.Combine(assets, "calendar-1.1.png"));
                int count = 0; cal.DateChosen += delegate { count++; };
                cal.ChooseDate(new DateTime(2026, 12, 15)); Assert(count == 1 && cal.SelectedDate.Day == 15, "calendar selection callback fires once");
            }
            Console.WriteLine("MODERN_UI_PASS assertions=" + checks); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
