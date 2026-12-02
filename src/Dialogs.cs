using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace Qing
{
    internal static class DialogStyle
    {
        internal static void Prepare(ModernForm form, string title, int height)
        {
            form.Text = "ToDoList"; form.ClientSize = new Size(560, height);
            form.StartPosition = FormStartPosition.CenterParent; form.ShowInTaskbar = false;
            Label heading = Label(form.Content, title, 28, 23, 500);
            heading.Font = new Font("Microsoft YaHei UI", 21F, FontStyle.Bold); heading.Height = 42;
        }
        internal static Label Label(Control parent, string text, int x, int y, int width)
        {
            Label label = new Label { Text = text, Location = new Point(x, y), Size = new Size(width, 26), ForeColor = UiTheme.Ink, Font = new Font("Microsoft YaHei UI", 10.5F), TextAlign = ContentAlignment.MiddleLeft };
            parent.Controls.Add(label); return label;
        }
        internal static TextBox Input(Control parent, int x, int y, int width, int height, bool multiline)
        {
            var field = new ModernInput(multiline) { Location = new Point(x, y), Size = new Size(width, height) };
            parent.Controls.Add(field); return field.Editor;
        }
        internal static DateTime ParseDate(string value, DateTime fallback)
        {
            DateTime date;
            if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) date = fallback;
            if (date < new DateTime(1753, 1, 1)) return new DateTime(1753, 1, 1);
            if (date > new DateTime(9998, 12, 31)) return new DateTime(9998, 12, 31);
            return date;
        }
        internal static Label ErrorLabel(Control parent, int y)
        {
            Label label = Label(parent, "", 28, y, 500); label.Height = 34;
            label.ForeColor = Color.FromArgb(166, 61, 54); label.Font = new Font("Microsoft YaHei UI", 9F); label.AccessibleName = "验证提示"; return label;
        }
        internal static ModernButton Button(Control parent, string text, int x, int y, int width, bool primary)
        {
            var button = new ModernButton { Text = text, Location = new Point(x, y), Size = new Size(width, 44), Primary = primary, Font = new Font("Microsoft YaHei UI", 10.5F) };
            parent.Controls.Add(button); return button;
        }
    }

    public sealed class TaskDialog : ModernForm
    {
        private readonly TaskItem original;
        private readonly TextBox titleBox, notesBox;
        private readonly ModernDatePicker datePicker;
        private readonly ComboBox priorityBox, goalBox;
        private readonly CheckBox completedBox;
        private readonly Label error;
        public TaskItem Result { get; private set; }
        private sealed class GoalChoice { internal string Id; internal string Title; public override string ToString() { return Title; } }
        public TaskDialog(TaskItem item, List<GoalItem> goals, DateTime date)
        {
            original = item; DialogStyle.Prepare(this, item == null ? "添加待办" : "编辑待办", 714);
            DialogStyle.Label(Content, "标题", 28, 85, 500);
            titleBox = DialogStyle.Input(Content, 28, 116, 502, 46, false);
            titleBox.MaxLength = 200; titleBox.Text = item == null ? "" : item.Title; titleBox.Parent.TabIndex = 0; titleBox.TabIndex = 0; titleBox.AccessibleName = "待办标题";
            DialogStyle.Label(Content, "备注", 28, 180, 500);
            notesBox = DialogStyle.Input(Content, 28, 211, 502, 96, true);
            notesBox.MaxLength = 4000; notesBox.Text = item == null ? "" : item.Notes; notesBox.AcceptsReturn = true; notesBox.Parent.TabIndex = 1; notesBox.TabIndex = 0; notesBox.AccessibleName = "备注";
            DialogStyle.Label(Content, "日期", 28, 325, 274);
            datePicker = new ModernDatePicker { Left = 28, Top = 356, Width = 274, Height = 44, Value = DialogStyle.ParseDate(item == null ? "" : item.Date, date), TabIndex = 2, AccessibleName = "计划日期" };
            Content.Controls.Add(datePicker);
            DialogStyle.Label(Content, "优先级", 322, 325, 208);
            priorityBox = new ModernComboBox { Left = 322, Top = 356, Width = 208, TabIndex = 3, AccessibleName = "优先级" };
            priorityBox.Items.AddRange(new object[] { "高", "中", "低" });
            priorityBox.SelectedIndex = item == null ? 1 : Math.Max(0, Math.Min(2, item.Priority - 1)); Content.Controls.Add(priorityBox);
            DialogStyle.Label(Content, "关联目标", 28, 419, 500);
            goalBox = new ModernComboBox { Left = 28, Top = 450, Width = 502, TabIndex = 4, AccessibleName = "关联目标", DropDownWidth = 502 };
            goalBox.Items.Add(new GoalChoice { Id = "", Title = "不关联目标" }); goalBox.SelectedIndex = 0;
            if (goals != null) foreach (GoalItem goal in goals)
            {
                int index = goalBox.Items.Add(new GoalChoice { Id = goal.Id, Title = (goal.Kind == "long" ? "长期 · " : "短期 · ") + goal.Title + (goal.Completed ? "（已完成）" : "") });
                if (item != null && item.GoalId == goal.Id) goalBox.SelectedIndex = index;
            }
            Content.Controls.Add(goalBox);
            completedBox = new CheckBox { Text = "已完成", Location = new Point(30, 515), Size = new Size(230, 28), Checked = item != null && item.Completed, TabIndex = 5, FlatStyle = FlatStyle.Flat };
            Content.Controls.Add(completedBox); error = DialogStyle.ErrorLabel(Content, 554);
            ModernButton save = DialogStyle.Button(Content, item == null ? "添加待办" : "保存修改", 28, 602, 312, true); save.TabIndex = 6; save.Click += Save;
            ModernButton cancel = DialogStyle.Button(Content, "取消", 354, 602, 176, false); cancel.TabIndex = 7; cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save; CancelButton = cancel;
            Shown += delegate { titleBox.Focus(); titleBox.SelectionStart = titleBox.TextLength; };
        }
        private void Save(object sender, EventArgs e)
        {
            string title = titleBox.Text.Trim();
            if (title.Length == 0 || title.Length > 200) { error.Text = "请填写 1–200 字的待办标题。"; titleBox.Focus(); return; }
            if (notesBox.Text.Length > 4000) { error.Text = "备注不能超过 4,000 字。"; notesBox.Focus(); return; }
            var result = new TaskItem(); if (original != null) { result.Id = original.Id; result.CreatedAt = original.CreatedAt; }
            result.Title = title; result.Notes = notesBox.Text.Trim(); result.Date = datePicker.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            result.Priority = priorityBox.SelectedIndex + 1; result.GoalId = ((GoalChoice)goalBox.SelectedItem).Id; result.Completed = completedBox.Checked;
            Result = result; DialogResult = DialogResult.OK; Close();
        }
    }

    public sealed class GoalDialog : ModernForm
    {
        private readonly GoalItem original;
        private readonly TextBox titleBox;
        private readonly ComboBox kindBox;
        private readonly ModernDatePicker duePicker;
        private readonly CheckBox completedBox;
        private readonly Label error;
        public GoalItem Result { get; private set; }
        public GoalDialog(GoalItem item) : this(item, null) { }
        public GoalDialog(GoalItem item, string initialTitle)
        {
            original = item; DialogStyle.Prepare(this, item == null ? "添加目标" : "编辑目标", 486);
            DialogStyle.Label(Content, "名称", 28, 85, 500);
            titleBox = DialogStyle.Input(Content, 28, 116, 502, 46, false);
            titleBox.MaxLength = 200; titleBox.Text = item == null ? (initialTitle ?? "") : item.Title; titleBox.Parent.TabIndex = 0; titleBox.TabIndex = 0; titleBox.AccessibleName = "目标名称";
            DialogStyle.Label(Content, "类型", 28, 184, 188);
            kindBox = new ModernComboBox { Left = 28, Top = 215, Width = 188, TabIndex = 1, AccessibleName = "目标类型" };
            kindBox.Items.AddRange(new object[] { "短期目标", "长期目标" }); kindBox.SelectedIndex = item != null && item.Kind == "long" ? 1 : 0; Content.Controls.Add(kindBox);
            DialogStyle.Label(Content, "截止日期", 234, 184, 296);
            duePicker = new ModernDatePicker { Left = 234, Top = 215, Width = 296, Height = 44, Value = DialogStyle.ParseDate(item == null ? "" : item.DueDate, DateTime.Today.AddDays(7)), ShowCheckBox = true, Checked = item != null && !String.IsNullOrEmpty(item.DueDate), TabIndex = 2, AccessibleName = "截止日期" };
            Content.Controls.Add(duePicker);
            completedBox = new CheckBox { Text = "已完成", Left = 30, Top = 285, Width = 230, Height = 28, Checked = item != null && item.Completed, TabIndex = 3, FlatStyle = FlatStyle.Flat }; Content.Controls.Add(completedBox);
            error = DialogStyle.ErrorLabel(Content, 329);
            ModernButton save = DialogStyle.Button(Content, item == null ? "设立目标" : "保存修改", 28, 374, 312, true); save.TabIndex = 4; save.Click += Save;
            ModernButton cancel = DialogStyle.Button(Content, "取消", 354, 374, 176, false); cancel.TabIndex = 5; cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save; CancelButton = cancel;
            Shown += delegate { titleBox.Focus(); titleBox.SelectionStart = titleBox.TextLength; };
        }
        private void Save(object sender, EventArgs e)
        {
            string title = titleBox.Text.Trim();
            if (title.Length == 0 || title.Length > 200) { error.Text = "请填写 1–200 字的目标名称。"; titleBox.Focus(); return; }
            var result = new GoalItem(); if (original != null) result.Id = original.Id;
            result.Title = title; result.Kind = kindBox.SelectedIndex == 1 ? "long" : "short";
            result.DueDate = duePicker.Checked ? duePicker.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            result.Completed = completedBox.Checked; Result = result; DialogResult = DialogResult.OK; Close();
        }
    }
}
