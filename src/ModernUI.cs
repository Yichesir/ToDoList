using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Qing
{
    public static class UiTheme
    {
        public static readonly Color Accent = Color.FromArgb(98, 90, 232);
        // Compatibility aliases for existing controls; the visual palette is neutral/violet.
        public static readonly Color Green = Accent;
        public static readonly Color Ink = Color.FromArgb(22, 24, 39);
        public static readonly Color Muted = Color.FromArgb(128, 129, 141);
        public static readonly Color Mint = Color.FromArgb(247, 247, 250);
        public static readonly Color Line = Color.FromArgb(227, 227, 235);
        public static readonly Color Selected = Color.FromArgb(238, 236, 252);
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            GraphicsPath path = new GraphicsPath();
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure(); return path;
        }
    }

    public class ModernForm : Form
    {
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        private readonly HeaderPanel header;
        private readonly FrameButton close, minimize, maximize;
        private bool allowMaximize, showMinimize;
        private string caption;
        public Panel Content { get; private set; }
        public bool Resizable { get; set; }
        public bool AllowMaximize { get { return allowMaximize; } set { allowMaximize = value; maximize.Visible = value; LayoutHeader(); } }
        public bool ShowMinimize { get { return showMinimize; } set { showMinimize = value; minimize.Visible = value; LayoutHeader(); } }
        public string Caption { get { return caption ?? Text; } set { caption = value; header.Invalidate(); } }
        public ModernForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White; ForeColor = UiTheme.Ink;
            Font = new Font("Microsoft YaHei UI", 10F); Padding = new Padding(1);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Content = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            header = new HeaderPanel(this) { Dock = DockStyle.Top, Height = 48, BackColor = UiTheme.Mint };
            close = new FrameButton(2) { AccessibleName = "关闭窗口", TabStop = false };
            minimize = new FrameButton(0) { AccessibleName = "最小化", TabStop = false, Visible = false };
            maximize = new FrameButton(1) { AccessibleName = "最大化或还原", TabStop = false, Visible = false };
            close.Click += delegate { Close(); };
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            maximize.Click += delegate { ToggleMaximize(); };
            header.Controls.Add(close); header.Controls.Add(minimize); header.Controls.Add(maximize);
            header.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } };
            header.DoubleClick += delegate { if (AllowMaximize) ToggleMaximize(); };
            header.Resize += delegate { LayoutHeader(); };
            Controls.Add(Content); Controls.Add(header);
        }
        private void ToggleMaximize()
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }
        private void LayoutHeader()
        {
            if (header == null || close == null) return;
            int size = header.Height - 12, right = header.ClientSize.Width - 8;
            close.SetBounds(right - size, 6, size, size); right -= size + 3;
            if (allowMaximize) { maximize.SetBounds(right - size, 6, size, size); right -= size + 3; }
            if (showMinimize) minimize.SetBounds(right - size, 6, size, size);
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (header != null) header.Invalidate(); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)); int border = 0x00EBE3E3; DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int)); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(UiTheme.Line)) using (var path = UiTheme.Round(new RectangleF(0, 0, Width - 1, Height - 1), 12)) e.Graphics.DrawPath(pen, path);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && Resizable && WindowState == FormWindowState.Normal)
            {
                long packed = m.LParam.ToInt64(); Point p = PointToClient(new Point((short)(packed & 65535), (short)((packed >> 16) & 65535)));
                int edge = 7; bool l = p.X < edge, r = p.X >= ClientSize.Width - edge, t = p.Y < edge, b = p.Y >= ClientSize.Height - edge;
                int hit = t ? (l ? 13 : r ? 14 : 12) : b ? (l ? 16 : r ? 17 : 15) : l ? 10 : r ? 11 : 0;
                if (hit != 0) m.Result = new IntPtr(hit);
            }
        }
        private sealed class HeaderPanel : Panel
        {
            private readonly ModernForm owner;
            private Bitmap brandMark;
            public HeaderPanel(ModernForm form)
            {
                owner = form; DoubleBuffered = true;
                using (var stream = typeof(ModernForm).Assembly.GetManifestResourceStream("Qing.Logo"))
                    if (stream != null) using (var source = Image.FromStream(stream)) brandMark = new Bitmap(source);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (brandMark != null)
                {
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(brandMark, new Rectangle(15, 11, 28, 28));
                }
                else
                {
                    // Standalone controls/tests without the embedded image retain the same checklist identity.
                    using (var mark = UiTheme.Round(new RectangleF(18, 15, 20, 20), 5)) using (var brush = new SolidBrush(UiTheme.Accent)) e.Graphics.FillPath(brush, mark);
                    using (var pen = new Pen(Color.White, 1.8F))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        e.Graphics.DrawLine(pen, 22, 21, 30, 21); e.Graphics.DrawLine(pen, 22, 25, 28, 25);
                        e.Graphics.DrawLines(pen, new[] { new Point(22, 29), new Point(26, 32), new Point(33, 27) });
                    }
                    using (var brush = new SolidBrush(Color.FromArgb(235, 118, 94))) e.Graphics.FillEllipse(brush, 32, 18, 3.5F, 3.5F);
                }
                using (var font = new Font(Font.FontFamily, 10.5F, FontStyle.Bold)) TextRenderer.DrawText(e.Graphics, owner.Caption, font, new Rectangle(48, 0, Math.Max(0, Width - 190), Height), UiTheme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing && brandMark != null) { brandMark.Dispose(); brandMark = null; }
                base.Dispose(disposing);
            }
        }
        private sealed class FrameButton : Button
        {
            private readonly int kind; private bool hover;
            public FrameButton(int kind) { this.kind = kind; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(UiTheme.Mint); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (hover) using (var brush = new SolidBrush(kind == 2 ? Color.FromArgb(248, 228, 225) : Color.FromArgb(237, 237, 243))) using (var path = UiTheme.Round(new RectangleF(0, 0, Width - 1, Height - 1), 8)) e.Graphics.FillPath(brush, path);
                float x = Width / 2F, y = Height / 2F;
                using (var pen = new Pen(UiTheme.Ink, 1.4F)) { if (kind == 0) e.Graphics.DrawLine(pen, x - 5, y + 3, x + 5, y + 3); else if (kind == 1) e.Graphics.DrawRectangle(pen, x - 5, y - 5, 10, 10); else { e.Graphics.DrawLine(pen, x - 5, y - 5, x + 5, y + 5); e.Graphics.DrawLine(pen, x + 5, y - 5, x - 5, y + 5); } }
            }
        }
    }

    public class ModernButton : Button
    {
        private bool hover, down;
        private Color accentColor = UiTheme.Accent;
        public bool Primary { get; set; }
        public Color AccentColor { get { return accentColor; } set { accentColor = value; Invalidate(); } }
        public int CornerRadius { get; set; }
        public ModernButton() { CornerRadius = 10; Height = 42; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 1; BackColor = Color.White; ForeColor = UiTheme.Ink; Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Color.White : Parent.BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Primary ? AccentColor : BackColor;
            if (hover) bg = Primary ? ControlPaint.Dark(AccentColor, 0.08F) : UiTheme.Mint;
            if (down) bg = Primary ? ControlPaint.Dark(AccentColor, 0.18F) : UiTheme.Selected;
            if (!Enabled) bg = UiTheme.Mint;
            using (var path = UiTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), CornerRadius))
            {
                using (var brush = new SolidBrush(bg)) e.Graphics.FillPath(brush, path);
                if (!Primary && FlatAppearance.BorderSize > 0) using (var pen = new Pen(UiTheme.Line)) e.Graphics.DrawPath(pen, path);
            }
            bool left = TextAlign == ContentAlignment.MiddleLeft || TextAlign == ContentAlignment.TopLeft || TextAlign == ContentAlignment.BottomLeft;
            Rectangle textBounds = new Rectangle(Padding.Left, Padding.Top, Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - Padding.Vertical));
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, !Enabled ? UiTheme.Muted : Primary ? Color.White : ForeColor, (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) { using (var pen = new Pen(Primary ? Color.White : UiTheme.Green)) { pen.DashStyle = DashStyle.Dot; using (var path = UiTheme.Round(new RectangleF(5, 5, Width - 11, Height - 11), Math.Max(2, CornerRadius - 3))) e.Graphics.DrawPath(pen, path); } }
        }
    }

    public sealed class ModernInput : Panel
    {
        public TextBox Editor { get; private set; }
        public ModernInput(bool multiline = false)
        {
            DoubleBuffered = true; BackColor = Color.White; Height = multiline ? 100 : 44; Padding = new Padding(13, 11, 13, 10);
            Editor = new TextBox { BorderStyle = BorderStyle.None, Multiline = multiline, Dock = DockStyle.Fill, BackColor = Color.White, Font = new Font("Microsoft YaHei UI", 10.5F), ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
            Editor.Enter += delegate { Invalidate(); }; Editor.Leave += delegate { Invalidate(); }; Controls.Add(Editor);
        }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using (var path = UiTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 10)) using (var pen = new Pen(ContainsFocus ? UiTheme.Green : UiTheme.Line, ContainsFocus ? 1.6F : 1)) e.Graphics.DrawPath(pen, path); }
    }

    public class ModernComboBox : ComboBox
    {
        public ModernComboBox() { DropDownStyle = ComboBoxStyle.DropDownList; FlatStyle = FlatStyle.Flat; DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 36; BackColor = Color.White; ForeColor = UiTheme.Ink; Font = new Font("Microsoft YaHei UI", 10F); IntegralHeight = false; DropDownHeight = 272; }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Color bg = (e.State & DrawItemState.Selected) != 0 ? UiTheme.Selected : Color.White;
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 20, e.Bounds.Height), UiTheme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg != 0x317 && m.Msg != 0x318) base.WndProc(ref m);
            if ((m.Msg == 0xF || m.Msg == 0x317 || m.Msg == 0x318) && IsHandleCreated)
            {
                using (Graphics g = m.Msg == 0xF ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; using (var background = new SolidBrush(Color.White)) g.FillRectangle(background, new Rectangle(0, 0, Width, Height));
                    using (var p = UiTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 9)) using (var pen = new Pen(Focused ? UiTheme.Green : UiTheme.Line)) g.DrawPath(pen, p);
                    TextRenderer.DrawText(g, SelectedItem == null ? "" : GetItemText(SelectedItem), Font, new Rectangle(12, 0, Math.Max(0, Width - 42), Height), Enabled ? UiTheme.Ink : UiTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    using (var pen = new Pen(UiTheme.Muted, 1.5F)) g.DrawLines(pen, new[] { new Point(Width - 25, Height / 2 - 2), new Point(Width - 20, Height / 2 + 3), new Point(Width - 15, Height / 2 - 2) });
                }
            }
        }
    }

    public class ModernDatePicker : Control
    {
        private DateTime value = DateTime.Today;
        private bool isChecked = true;
        private CalendarPopup popup;
        public DateTime MinDate { get; set; }
        public DateTime MaxDate { get; set; }
        public bool ShowCheckBox { get; set; }
        public bool Checked { get { return isChecked; } set { if (isChecked == value) return; isChecked = value; Invalidate(); OnValueChanged(); } }
        public DateTime Value { get { return value; } set { DateTime next = value.Date; if (next < MinDate || next > MaxDate) throw new ArgumentOutOfRangeException("value"); if (this.value == next) return; this.value = next; Invalidate(); OnValueChanged(); } }
        public event EventHandler ValueChanged;
        public ModernDatePicker() { MinDate = new DateTime(1753, 1, 1); MaxDate = new DateTime(9998, 12, 31); Size = new Size(230, 44); BackColor = Color.White; ForeColor = UiTheme.Ink; Font = new Font("Microsoft YaHei UI", 10F); Cursor = Cursors.Hand; TabStop = true; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); AccessibleRole = AccessibleRole.DropList; }
        private void OnValueChanged() { if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = UiTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 10)) using (var pen = new Pen(Focused ? UiTheme.Green : UiTheme.Line, Focused ? 1.5F : 1)) e.Graphics.DrawPath(pen, p);
            int x = 14;
            if (ShowCheckBox) { Rectangle check = new Rectangle(x, Height / 2 - 8, 16, 16); using (var p = new Pen(UiTheme.Green)) e.Graphics.DrawRectangle(p, check); if (Checked) using (var b = new SolidBrush(UiTheme.Green)) e.Graphics.FillRectangle(b, Rectangle.Inflate(check, -3, -3)); x += 26; }
            else { using (var pen = new Pen(UiTheme.Muted, 1.4F)) { e.Graphics.DrawRectangle(pen, x, Height / 2 - 7, 16, 15); e.Graphics.DrawLine(pen, x, Height / 2 - 2, x + 16, Height / 2 - 2); e.Graphics.DrawLine(pen, x + 4, Height / 2 - 10, x + 4, Height / 2 - 5); e.Graphics.DrawLine(pen, x + 12, Height / 2 - 10, x + 12, Height / 2 - 5); } x += 27; }
            string text = ShowCheckBox && !Checked ? "不设截止日期" : value.ToString("yyyy / MM / dd", CultureInfo.InvariantCulture);
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(x, 0, Width - x - 27, Height), ShowCheckBox && !Checked ? UiTheme.Muted : ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            using (var pen = new Pen(UiTheme.Muted, 1.4F)) e.Graphics.DrawLines(pen, new[] { new Point(Width - 23, Height / 2 - 2), new Point(Width - 18, Height / 2 + 3), new Point(Width - 13, Height / 2 - 2) });
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (ShowCheckBox && e.X < 38) Checked = !Checked; else OpenCalendar(); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Down || keyData == Keys.Up || keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { OpenCalendar(); e.Handled = true; } else if (ShowCheckBox && e.KeyCode == Keys.Delete) { Checked = false; e.Handled = true; } }
        public void OpenCalendar()
        {
            if (popup != null && !popup.IsDisposed) { popup.Activate(); return; }
            popup = new CalendarPopup(value, MinDate, MaxDate);
            popup.DateChosen += delegate(object s, EventArgs e) { Value = popup.SelectedDate; if (ShowCheckBox) Checked = true; };
            Point position = PointToScreen(new Point(0, Height + 5)); Rectangle screen = Screen.FromControl(this).WorkingArea;
            position.X = Math.Max(screen.Left, Math.Min(position.X, screen.Right - popup.Width));
            if (position.Y + popup.Height > screen.Bottom) position.Y = PointToScreen(Point.Empty).Y - popup.Height - 5;
            position.Y = Math.Max(screen.Top, position.Y); popup.Location = position;
            popup.Show(FindForm()); popup.Focus();
        }
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing && popup != null) popup.Dispose(); base.Dispose(disposing); }
    }

    public sealed class CalendarPopup : Form
    {
        private DateTime month, selected; private readonly DateTime minimum, maximum;
        public DateTime SelectedDate { get { return selected; } }
        public DateTime DisplayMonth { get { return month; } }
        public event EventHandler DateChosen;
        public CalendarPopup(DateTime date, DateTime min, DateTime max)
        {
            selected = date.Date; month = new DateTime(date.Year, date.Month, 1); minimum = min; maximum = max;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            ClientSize = new Size(336, 354); Font = new Font("Microsoft YaHei UI", 10F); BackColor = Color.White; ForeColor = UiTheme.Ink; KeyPreview = true; DoubleBuffered = true; AccessibleName = "选择日期";
            Deactivate += delegate { Close(); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
        public int FirstDayColumn { get { return ((int)month.DayOfWeek + 6) % 7; } }
        public void MoveMonth(int offset)
        {
            int absolute = (month.Year - 1) * 12 + month.Month - 1 + offset;
            if (absolute < (minimum.Year - 1) * 12 + minimum.Month - 1 || absolute > (maximum.Year - 1) * 12 + maximum.Month - 1) return;
            DateTime next = month.AddMonths(offset); month = next;
            int day = Math.Min(selected.Day, DateTime.DaysInMonth(next.Year, next.Month)); selected = new DateTime(next.Year, next.Month, day); selected = Clamp(selected); Invalidate();
        }
        public void MoveDay(int days) { if ((days < 0 && selected.Ticks < minimum.Ticks - TimeSpan.FromDays(days).Ticks) || (days > 0 && maximum.Ticks - selected.Ticks < TimeSpan.FromDays(days).Ticks)) return; selected = Clamp(selected.AddDays(days)); month = new DateTime(selected.Year, selected.Month, 1); Invalidate(); }
        private DateTime Clamp(DateTime date) { return date < minimum ? minimum : date > maximum ? maximum : date; }
        public void ChooseDate(DateTime date) { if (date < minimum || date > maximum) return; selected = date.Date; if (DateChosen != null) DateChosen(this, EventArgs.Empty); Close(); }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            if (key == Keys.Enter || key == Keys.Space) { ChooseDate(selected); return true; }
            if (key == Keys.Left) { MoveDay(-1); return true; } if (key == Keys.Right) { MoveDay(1); return true; }
            if (key == Keys.Up) { MoveDay(-7); return true; } if (key == Keys.Down) { MoveDay(7); return true; }
            if (key == Keys.PageUp) { MoveMonth(-1); return true; } if (key == Keys.PageDown) { MoveMonth(1); return true; }
            if (key == Keys.Home) { selected = Clamp(DateTime.Today); month = new DateTime(selected.Year, selected.Month, 1); Invalidate(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Y < 56) { if (e.X < 60) MoveMonth(-1); else if (e.X > Width - 60) MoveMonth(1); return; }
            if (e.Y >= 310) { ChooseDate(Clamp(DateTime.Today)); return; }
            int row = (e.Y - 94) / 35, col = (e.X - 21) / 42;
            if (e.Y < 94 || e.X < 21 || row < 0 || row >= 6 || col < 0 || col >= 7) return;
            int day = row * 7 + col - FirstDayColumn + 1;
            if (day >= 1 && day <= DateTime.DaysInMonth(month.Year, month.Month)) ChooseDate(new DateTime(month.Year, month.Month, day));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(UiTheme.Line)) using (var path = UiTheme.Round(new RectangleF(0, 0, Width - 1, Height - 1), 12)) g.DrawPath(p, path);
            using (var font = new Font(Font.FontFamily, 13F, FontStyle.Bold)) TextRenderer.DrawText(g, month.ToString("yyyy 年 M 月"), font, new Rectangle(60, 8, Width - 120, 44), UiTheme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (var pen = new Pen(UiTheme.Green, 1.8F)) { g.DrawLines(pen, new[] { new Point(38, 23), new Point(32, 29), new Point(38, 35) }); g.DrawLines(pen, new[] { new Point(Width - 38, 23), new Point(Width - 32, 29), new Point(Width - 38, 35) }); }
            string[] weekdays = { "一", "二", "三", "四", "五", "六", "日" };
            for (int col = 0; col < 7; col++) TextRenderer.DrawText(g, weekdays[col], Font, new Rectangle(21 + col * 42, 58, 42, 30), UiTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            for (int day = 1; day <= DateTime.DaysInMonth(month.Year, month.Month); day++)
            {
                DateTime d = new DateTime(month.Year, month.Month, day); int cell = FirstDayColumn + day - 1;
                Rectangle r = new Rectangle(21 + cell % 7 * 42, 94 + cell / 7 * 35, 42, 35);
                if (d == selected) using (var b = new SolidBrush(UiTheme.Green)) g.FillEllipse(b, r.X + 5, r.Y + 2, 32, 32);
                else if (d == DateTime.Today) using (var p = new Pen(UiTheme.Green)) g.DrawEllipse(p, r.X + 5, r.Y + 2, 32, 32);
                TextRenderer.DrawText(g, day.ToString(), Font, r, d < minimum || d > maximum ? UiTheme.Line : d == selected ? Color.White : UiTheme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            using (var p = new Pen(UiTheme.Line)) g.DrawLine(p, 20, 310, Width - 20, 310);
            TextRenderer.DrawText(g, "今天", Font, new Rectangle(0, 312, Width, 40), UiTheme.Green, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public static class ModernMessage
    {
        public static DialogResult Show(IWin32Window owner, string title, string text, bool confirm)
        {
            using (var form = new ModernForm { Text = "ToDoList", ClientSize = new Size(460, 272), StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false })
            {
                form.Content.Controls.Add(new Label { Text = title, Left = 26, Top = 20, Width = 400, Height = 34, Font = new Font("Microsoft YaHei UI", 16, FontStyle.Bold) });
                form.Content.Controls.Add(new Label { Text = text, Left = 26, Top = 64, Width = 400, Height = 92, AutoEllipsis = true });
                var ok = new ModernButton { Text = confirm ? "确定" : "知道了", Primary = true, Left = 312, Top = 167, Width = 120, Height = 40, DialogResult = DialogResult.OK }; form.Content.Controls.Add(ok); form.AcceptButton = ok;
                if (confirm) { var cancel = new ModernButton { Text = "取消", Left = 182, Top = 167, Width = 116, Height = 40, DialogResult = DialogResult.Cancel }; form.Content.Controls.Add(cancel); form.CancelButton = cancel; }
                return owner == null ? form.ShowDialog() : form.ShowDialog(owner);
            }
        }
    }
}
