using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Qing
{
    // A desktop widget must be an actual child of Explorer's desktop host, never a
    // topmost window. Only known visible desktop roots owned by the Shell qualify.
    public static class DesktopHost
    {
        const int GwlStyle = -16, GwlExStyle = -20;
        const long WsChild = 0x40000000L, WsPopup = 0x80000000L, WsExTopmost = 8;
        internal delegate bool EnumCallback(IntPtr window, IntPtr argument);
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct NativePoint { internal int X,Y; internal NativePoint(Point point){X=point.X;Y=point.Y;} }
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback callback, IntPtr argument);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumCallback callback, IntPtr argument);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", SetLastError=true)] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetLong64(IntPtr window,int index);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetLong32(IntPtr window,int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW", SetLastError=true)] static extern IntPtr SetLong64(IntPtr window,int index,IntPtr value);
        [DllImport("user32.dll", EntryPoint="SetWindowLongW", SetLastError=true)] static extern int SetLong32(IntPtr window,int index,int value);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect rect);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out Rect rect);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref NativePoint point);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window,ref NativePoint point);
        [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] public static extern bool IsChild(IntPtr parent,IntPtr child);
        static long GetLong(IntPtr window,int index){return IntPtr.Size==8?GetLong64(window,index).ToInt64():unchecked((uint)GetLong32(window,index));}
        static void SetLong(IntPtr window,int index,long value){if(IntPtr.Size==8)SetLong64(window,index,new IntPtr(value));else SetLong32(window,index,unchecked((int)value));}
        public static string ClassName(IntPtr window){var name=new StringBuilder(256);GetClassName(window,name,name.Capacity);return name.ToString();}
        public static bool HasChildStyle(IntPtr window){return (GetLong(window,GwlStyle)&WsChild)!=0;}
        public static bool IsTopmost(IntPtr window){return (GetLong(window,GwlExStyle)&WsExTopmost)!=0;}
        static bool HasDesktopView(IntPtr window){bool found=false;EnumChildWindows(window,delegate(IntPtr child,IntPtr unused){if(ClassName(child)=="SHELLDLL_DefView"){found=true;return false;}return true;},IntPtr.Zero);return found;}
        static bool ValidHost(IntPtr window)
        {
            if(!IsWindow(window)||!IsWindowVisible(window))return false;
            string name=ClassName(window);if(name!="WorkerW"&&name!="Progman")return false;
            uint shellPid,hostPid;IntPtr shell=GetShellWindow();if(shell==IntPtr.Zero)return false;
            GetWindowThreadProcessId(shell,out shellPid);GetWindowThreadProcessId(window,out hostPid);
            if(shellPid==0||hostPid!=shellPid)return false;
            Rect rect;if(!GetClientRect(window,out rect)||rect.Right-rect.Left<300||rect.Bottom-rect.Top<250)return false;
            return HasDesktopView(window);
        }
        public static IntPtr FindHost()
        {
            IntPtr host=IntPtr.Zero;EnumWindows(delegate(IntPtr window,IntPtr unused){if(ValidHost(window)){host=window;return false;}return true;},IntPtr.Zero);return host;
        }
        public static bool IsAttached(IntPtr child,IntPtr parent){return parent!=IntPtr.Zero&&GetParent(child)==parent&&HasChildStyle(child)&&!IsTopmost(child)&&ValidHost(parent);}
        public static Rectangle Bounds(IntPtr window){Rect rect;if(!GetWindowRect(window,out rect))return Rectangle.Empty;return Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);}
        public static Point KeepVisible(Point position,Size size)
        {
            Rectangle area=Screen.FromRectangle(new Rectangle(position,size)).WorkingArea;
            return new Point(Math.Max(area.Left,Math.Min(position.X,area.Right-size.Width)),Math.Max(area.Top,Math.Min(position.Y,area.Bottom-size.Height)));
        }
        internal static bool Attach(Form form,Point screenLocation,out IntPtr parent,out string error)
        {
            error=null;parent=FindHost();if(parent==IntPtr.Zero){error="未找到可用的 Explorer 桌面图层。请确认 Windows 桌面正在运行。";return false;}
            IntPtr oldContext=IntPtr.Zero;
            try
            {
                // Match the host while creating this HWND; mixed-mode DPI support avoids
                // asking SetParent to join unlike-awareness windows on recent Windows.
                try{IntPtr context=GetWindowDpiAwarenessContext(parent);if(context!=IntPtr.Zero)oldContext=SetThreadDpiAwarenessContext(context);}catch(EntryPointNotFoundException){}
                IntPtr window=form.Handle;long style=GetLong(window,GwlStyle),extended=GetLong(window,GwlExStyle);
                IntPtr previous=GetParent(window);
                // SetParent does not adjust window styles (Microsoft Win32 API contract).
                SetLong(window,GwlStyle,(style&~WsPopup)|WsChild);SetLong(window,GwlExStyle,extended&~WsExTopmost);
                SetParent(window,parent);int nativeError=Marshal.GetLastWin32Error();
                if(!IsAttached(window,parent))
                {
                    SetParent(window,previous);SetLong(window,GwlStyle,style);SetLong(window,GwlExStyle,extended);
                    error="桌面宿主状态校验未通过"+(nativeError==0?"":"（Windows 错误 "+nativeError+"）")+"。组件保持关闭。";parent=IntPtr.Zero;return false;
                }
                Move(form,parent,screenLocation);ShowWindow(window,4);return true;
            }
            finally{if(oldContext!=IntPtr.Zero)SetThreadDpiAwarenessContext(oldContext);}
        }
        internal static void Move(Form form,IntPtr parent,Point screenLocation)
        {
            Point safe=KeepVisible(screenLocation,form.Size);var point=new NativePoint(safe);ScreenToClient(parent,ref point);
            // HWND_TOP is only within the parent's child stack; it does not make the window topmost.
            SetWindowPos(form.Handle,IntPtr.Zero,point.X,point.Y,form.Width,form.Height,0x10|0x20|0x40);
        }
        internal static void Detach(Form form)
        {
            if(!form.IsHandleCreated)return;ShowWindow(form.Handle,0);SetParent(form.Handle,IntPtr.Zero);
            SetLong(form.Handle,GwlStyle,(GetLong(form.Handle,GwlStyle)&~WsChild)|WsPopup);
        }
    }

    public sealed class DesktopWidget : Form
    {
        readonly Store store;readonly ListBox rows=new ListBox();readonly TextBox input=new TextBox();readonly Label date=new Label();readonly Label empty=new Label();
        readonly ShellEvents shell;readonly System.Windows.Forms.Timer recovery=new System.Windows.Forms.Timer();readonly System.Windows.Forms.Timer dayChange=new System.Windows.Forms.Timer();
        IntPtr parent;Point position=new Point(40,80),dragCursor,dragPosition;bool dragging,recovering,closing;int retries;
        public event Action DataChanged;
        public event Action<string> Error;
        public event EventHandler PositionChanged;
        public IntPtr DesktopParent {get{return parent;}}
        public bool IsAttached {get{return IsHandleCreated&&DesktopHost.IsAttached(Handle,parent);}}
        public new Point DesktopLocation {get{return IsAttached?DesktopHost.Bounds(Handle).Location:position;}set{position=DesktopHost.KeepVisible(value,Size);if(IsAttached)DesktopHost.Move(this,parent,position);}}
        public DesktopWidget(Store store)
        {
            this.store=store;Text="ToDoList · 桌面待办";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=false;StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(344,430);BackColor=Color.White;ForeColor=WidgetStyle.Ink;Font=new Font("Microsoft YaHei UI",10);DoubleBuffered=true;
            var titlebar=new Panel{Dock=DockStyle.Top,Height=48,BackColor=WidgetStyle.Surface};
            var title=new Label{Text="ToDoList",Left=52,Top=13,Width=160,Height=26,Font=new Font(Font,FontStyle.Bold),ForeColor=WidgetStyle.Ink};titlebar.Controls.Add(title);WidgetStyle.BrandMark(titlebar);
            var close=WidgetStyle.Button("×",300,8,32,32,false);close.Click+=delegate{Close();};titlebar.Controls.Add(close);Controls.Add(titlebar);
            WireDrag(titlebar);WireDrag(title);
            var heading=new Label{Text="今日待办",Left=22,Top=68,Width=190,Height=40,Font=new Font("Microsoft YaHei UI",18,FontStyle.Bold)};Controls.Add(heading);
            date.SetBounds(22,112,300,24);date.ForeColor=WidgetStyle.Muted;date.Font=new Font(Font.FontFamily,9);Controls.Add(date);
            rows.SetBounds(18,147,308,207);rows.BorderStyle=BorderStyle.None;rows.DrawMode=DrawMode.OwnerDrawFixed;rows.ItemHeight=58;rows.IntegralHeight=false;rows.AccessibleName="桌面当日任务";
            rows.DrawItem+=DrawTask;rows.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.X<42&&rows.IndexFromPoint(e.Location)>=0)ToggleSelected();};rows.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Space){ToggleSelected();e.SuppressKeyPress=true;}};Controls.Add(rows);
            empty.SetBounds(22,177,300,80);empty.Text="今日暂无待办";empty.ForeColor=WidgetStyle.Muted;empty.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(empty);
            var field=new WidgetField{Left=20,Top=372,Width=250,Height=40};input.BorderStyle=BorderStyle.None;input.SetBounds(12,10,226,25);input.MaxLength=200;input.AccessibleName="桌面新任务";WidgetStyle.Hint(input,"添加待办…");field.Controls.Add(input);Controls.Add(field);
            var add=WidgetStyle.Button("＋",278,372,46,40,true);add.Click+=delegate{AddTask();};Controls.Add(add);input.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){AddTask();e.SuppressKeyPress=true;}};
            recovery.Interval=750;recovery.Tick+=delegate{recovery.Stop();Recover();};
            shell=new ShellEvents(delegate{if(!closing){retries=0;recovering=true;recovery.Start();}});
            dayChange.Tick+=delegate{dayChange.Stop();try{RefreshData(store.Read());}catch(Exception ex){Report(ex.Message);}ScheduleDay();};ScheduleDay();
            FormClosing+=delegate{closing=true;};
            RefreshData(store.Read());
        }
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);using(var path=WidgetStyle.Round(new Rectangle(0,0,Width,Height),12)){Region old=Region;Region=new Region(path);if(old!=null)old.Dispose();}}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var pen=new Pen(WidgetStyle.Line))e.Graphics.DrawRectangle(pen,0,0,ClientSize.Width-1,ClientSize.Height-1);}
        public bool TryAttach(out string error)
        {
            closing=false;bool attached=DesktopHost.Attach(this,position,out parent,out error);
            if(attached){Show();DesktopHost.Move(this,parent,position);position=DesktopLocation;}else Hide();return attached;
        }
        public void RefreshData(AppData data)
        {
            string key=DateTime.Today.ToString("yyyy-MM-dd");date.Text=DateTime.Today.ToString("M 月 d 日 · dddd");
            string selected=rows.SelectedItem is TaskItem?((TaskItem)rows.SelectedItem).Id:null;rows.BeginUpdate();rows.Items.Clear();
            foreach(var task in data.Tasks.Where(x=>x.Date==key).OrderBy(x=>x.Completed).ThenBy(x=>x.Priority).ThenBy(x=>x.CreatedAt).Take(100))
            {int index=rows.Items.Add(task);if(task.Id==selected)rows.SelectedIndex=index;}
            rows.EndUpdate();empty.Visible=rows.Items.Count==0;if(empty.Visible)empty.BringToFront();
        }
        void AddTask()
        {
            string title=input.Text.Trim();if(title.Length==0)return;
            try{store.Mutate(a=>a.Tasks.Add(new TaskItem{Title=title,Date=DateTime.Today.ToString("yyyy-MM-dd")}));input.Clear();RefreshData(store.Read());if(DataChanged!=null)DataChanged();}
            catch(Exception ex){Report(ex.Message);}
        }
        void ToggleSelected()
        {
            var selected=rows.SelectedItem as TaskItem;if(selected==null)return;
            try{store.Mutate(a=>{var item=a.Tasks.Find(x=>x.Id==selected.Id);if(item!=null)item.Completed=!item.Completed;});RefreshData(store.Read());if(DataChanged!=null)DataChanged();}
            catch(Exception ex){Report(ex.Message);}
        }
        void DrawTask(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0)return;var task=(TaskItem)rows.Items[e.Index];Rectangle rect=e.Bounds;
            using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?WidgetStyle.Selected:Color.White))e.Graphics.FillRectangle(brush,rect);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;Rectangle check=new Rectangle(rect.Left+8,rect.Top+18,20,20);
            using(var shape=WidgetStyle.Round(check,5))using(var pen=new Pen(task.Completed?WidgetStyle.Violet:WidgetStyle.Muted,1.3f))
            {if(task.Completed)using(var brush=new SolidBrush(WidgetStyle.Violet))e.Graphics.FillPath(brush,shape);else e.Graphics.DrawPath(pen,shape);}
            if(task.Completed)using(var pen=new Pen(Color.White,2))e.Graphics.DrawLines(pen,new[]{new Point(check.X+4,check.Y+10),new Point(check.X+8,check.Y+14),new Point(check.X+16,check.Y+5)});
            using(var font=new Font(Font,task.Completed?FontStyle.Strikeout:FontStyle.Regular))TextRenderer.DrawText(e.Graphics,task.Title,font,new Rectangle(rect.X+42,rect.Y+15,rect.Width-50,28),task.Completed?WidgetStyle.Muted:WidgetStyle.Ink,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using(var pen=new Pen(WidgetStyle.Line))e.Graphics.DrawLine(pen,rect.Left+5,rect.Bottom-1,rect.Right-5,rect.Bottom-1);
            if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(rect,-2,-2));
        }
        void WireDrag(Control control)
        {
            control.MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left||!IsAttached)return;dragging=true;dragCursor=Cursor.Position;dragPosition=DesktopLocation;control.Capture=true;};
            control.MouseMove+=delegate{if(dragging){Point current=Cursor.Position;DesktopLocation=new Point(dragPosition.X+current.X-dragCursor.X,dragPosition.Y+current.Y-dragCursor.Y);}};
            control.MouseUp+=delegate{if(!dragging)return;dragging=false;control.Capture=false;position=DesktopLocation;if(PositionChanged!=null)PositionChanged(this,EventArgs.Empty);};
            control.MouseCaptureChanged+=delegate{if(dragging&&!control.Capture){dragging=false;position=DesktopLocation;if(PositionChanged!=null)PositionChanged(this,EventArgs.Empty);}};
        }
        void Recover()
        {
            if(closing||IsDisposed||!recovering)return;string error;
            if(TryAttach(out error)){recovering=false;try{RefreshData(store.Read());}catch(Exception ex){Report(ex.Message);}if(PositionChanged!=null)PositionChanged(this,EventArgs.Empty);return;}
            if(++retries<3){recovery.Start();return;}recovering=false;Report("桌面组件恢复失败："+error);Close();
        }
        void Report(string text){if(Error!=null)Error(text);}
        void ScheduleDay(){dayChange.Interval=Math.Max(1000,(int)Math.Min(int.MaxValue,(DateTime.Today.AddDays(1)-DateTime.Now).TotalMilliseconds+100));dayChange.Start();}
        protected override void Dispose(bool disposing)
        {
            if(disposing){closing=true;recovery.Dispose();dayChange.Dispose();if(shell!=null)shell.Dispose();if(IsHandleCreated)DesktopHost.Detach(this);}base.Dispose(disposing);
        }
        sealed class ShellEvents:NativeWindow,IDisposable
        {
            readonly Action changed;readonly uint taskbar=DesktopHost.RegisterWindowMessage("TaskbarCreated");
            internal ShellEvents(Action changed){this.changed=changed;CreateHandle(new CreateParams{Caption="Qing.DesktopEvents",Style=0,ExStyle=0x80});}
            protected override void WndProc(ref Message message){if(message.Msg==(int)taskbar||message.Msg==0x7E)changed();base.WndProc(ref message);}
            public void Dispose(){DestroyHandle();}
        }
    }

    public sealed class TimerWidget : Form
    {
        readonly Action toggle,reset;readonly TimerRing ring=new TimerRing();readonly Button start;readonly Button pin;readonly Label mode=new Label();
        bool dragging;Point dragCursor,dragPosition;
        public event Action<bool> PinChanged;
        public event EventHandler PositionChanged;
        public bool Pinned {get{return TopMost;}set{TopMost=value;pin.Text=value?"置顶 ✓":"置顶";WidgetStyle.Select(pin,value);}}
        public TimerWidget(Action toggle,Action reset)
        {
            this.toggle=toggle;this.reset=reset;Text="ToDoList · 独立计时器";ClientSize=new Size(300,368);FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            BackColor=WidgetStyle.CoralPanel;ForeColor=WidgetStyle.Ink;Font=new Font("Microsoft YaHei UI",10);DoubleBuffered=true;
            var title=new Panel{Dock=DockStyle.Top,Height=46,BackColor=WidgetStyle.Surface};var name=new Label{Text="ToDoList",Left=52,Top=12,Width=130,Height=24,Font=new Font(Font,FontStyle.Bold)};title.Controls.Add(name);WidgetStyle.BrandMark(title);
            var close=WidgetStyle.Button("×",260,7,32,32,false);close.Click+=delegate{Close();};title.Controls.Add(close);Controls.Add(title);WireDrag(title);WireDrag(name);
            mode.SetBounds(20,61,174,35);mode.Font=new Font("Microsoft YaHei UI",16,FontStyle.Bold);mode.Text="番茄钟";Controls.Add(mode);
            pin=WidgetStyle.Button("置顶",210,60,70,33,false,WidgetStyle.Coral,WidgetStyle.CoralSelected);pin.Click+=delegate{Pinned=!Pinned;if(PinChanged!=null)PinChanged(Pinned);};Controls.Add(pin);
            ring.SetBounds(55,104,190,190);Controls.Add(ring);
            start=WidgetStyle.Button("开始",36,310,112,40,true,WidgetStyle.Coral,WidgetStyle.CoralSelected);start.Click+=delegate{this.toggle();};Controls.Add(start);
            var resetButton=WidgetStyle.Button("重置",158,310,106,40,false,WidgetStyle.Coral,WidgetStyle.CoralSelected);resetButton.Click+=delegate{this.reset();};Controls.Add(resetButton);
        }
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);WidgetStyle.RoundWindow(Handle);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var pen=new Pen(WidgetStyle.Line))e.Graphics.DrawRectangle(pen,0,0,ClientSize.Width-1,ClientSize.Height-1);}
        public void UpdateState(FocusClock clock)
        {
            int seconds=(int)Math.Ceiling(clock.Remaining.TotalSeconds);ring.TimeText=string.Format("{0:00}:{1:00}",seconds/60,seconds%60);ring.Progress=1-seconds/(clock.DurationMinutes*60.0);ring.Invalidate();
            mode.Text=clock.Mode=="focus"?"番茄钟":clock.Mode=="break"?"短休息":"倒计时";start.Text=clock.Running?"暂停":seconds>0&&seconds<clock.DurationMinutes*60?"继续":"开始";
        }
        void WireDrag(Control control)
        {
            control.MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;dragging=true;dragCursor=Cursor.Position;dragPosition=Location;control.Capture=true;};
            control.MouseMove+=delegate{if(dragging){Point current=Cursor.Position;Location=DesktopHost.KeepVisible(new Point(dragPosition.X+current.X-dragCursor.X,dragPosition.Y+current.Y-dragCursor.Y),Size);}};
            control.MouseUp+=delegate{if(!dragging)return;dragging=false;control.Capture=false;if(PositionChanged!=null)PositionChanged(this,EventArgs.Empty);};
            control.MouseCaptureChanged+=delegate{if(dragging&&!control.Capture){dragging=false;if(PositionChanged!=null)PositionChanged(this,EventArgs.Empty);}};
        }
        sealed class TimerRing:Control
        {
            internal string TimeText="25:00";internal double Progress;
            Font timerFont;int fontWidth,fontLength,fontDpi;
            internal TimerRing(){DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);BackColor=WidgetStyle.CoralPanel;AccessibleName="独立计时器剩余时间";}
            void FitFont(Graphics graphics){
                if(timerFont!=null&&fontWidth==Width&&fontLength==TimeText.Length&&fontDpi==(int)graphics.DpiX)return;
                if(timerFont!=null)timerFont.Dispose();fontWidth=Width;fontLength=TimeText.Length;fontDpi=(int)graphics.DpiX;
                for(float size=30;;size--){timerFont=new Font("Segoe UI",size,FontStyle.Bold);if(size<=12||TextRenderer.MeasureText(graphics,new string('8',TimeText.Length),timerFont,Size.Empty,TextFormatFlags.NoPadding).Width<=Width-42)break;timerFont.Dispose();}
            }
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;var rect=new Rectangle(8,8,Width-17,Height-17);using(var pen=new Pen(WidgetStyle.CoralTrack,7))e.Graphics.DrawEllipse(pen,rect);if(Progress>0)using(var pen=new Pen(WidgetStyle.Coral,7))e.Graphics.DrawArc(pen,rect,-90,(float)(Math.Min(1,Progress)*360));FitFont(e.Graphics);TextRenderer.DrawText(e.Graphics,TimeText,timerFont,ClientRectangle,WidgetStyle.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);AccessibleDescription=TimeText;}
            protected override void Dispose(bool disposing){if(disposing&&timerFont!=null){timerFont.Dispose();timerFont=null;}base.Dispose(disposing);}
        }
    }

    internal static class WidgetStyle
    {
        internal static readonly Color Violet=Color.FromArgb(98,90,232),Ink=Color.FromArgb(22,24,39),Surface=Color.FromArgb(247,247,249),Selected=Color.FromArgb(238,236,252),Muted=Color.FromArgb(117,119,132),Line=Color.FromArgb(225,225,232);
        internal static readonly Color Coral=Color.FromArgb(235,118,94),CoralTrack=Color.FromArgb(251,209,200),CoralPanel=Color.FromArgb(254,248,246),CoralSelected=Color.FromArgb(253,232,225);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr parameter,string text);
        internal static void Hint(TextBox input,string text){input.HandleCreated+=delegate{SendMessage(input.Handle,0x1501,new IntPtr(1),text);};}
        internal static void BrandMark(Control titlebar){using(var stream=typeof(FocusClock).Assembly.GetManifestResourceStream("Qing.Logo")){if(stream==null)return;using(var source=Image.FromStream(stream)){var picture=new PictureBox{Left=20,Top=12,Width=24,Height=24,Image=new Bitmap(source),SizeMode=PictureBoxSizeMode.Zoom};picture.Disposed+=delegate{picture.Image.Dispose();};titlebar.Controls.Add(picture);}}}
        internal static void RoundWindow(IntPtr handle){try{int value=2;DwmSetWindowAttribute(handle,33,ref value,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}}
        internal static GraphicsPath Round(Rectangle rect,int radius){var path=new GraphicsPath();int diameter=radius*2;path.AddArc(rect.X,rect.Y,diameter,diameter,180,90);path.AddArc(rect.Right-diameter,rect.Y,diameter,diameter,270,90);path.AddArc(rect.Right-diameter,rect.Bottom-diameter,diameter,diameter,0,90);path.AddArc(rect.X,rect.Bottom-diameter,diameter,diameter,90,90);path.CloseFigure();return path;}
        internal static Button Button(string text,int x,int y,int width,int height,bool primary,Color? accent=null,Color? tint=null){return new WidgetButton{Text=text,Left=x,Top=y,Width=width,Height=height,Primary=primary,Accent=accent??Violet,HoverTint=tint??Selected};}
        internal static void Select(Button button,bool selected){var widget=button as WidgetButton;if(widget!=null){widget.Selected=selected;widget.Invalidate();}}
        sealed class WidgetButton:Button
        {
            internal bool Primary,Selected;internal Color Accent,HoverTint;bool hover;
            internal WidgetButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnPaint(PaintEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(Parent==null?Color.White:Parent.BackColor);var rect=new Rectangle(0,0,Width-1,Height-1);using(var path=Round(rect,9))using(var brush=new SolidBrush(Primary?Accent:hover||Selected?HoverTint:Color.White))using(var pen=new Pen(Line)){e.Graphics.FillPath(brush,path);if(!Primary)e.Graphics.DrawPath(pen,path);}TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Primary?Color.White:Selected?Accent:Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(Focused)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-4,-4));}
        }
    }
    internal sealed class WidgetField:Panel
    {
        internal WidgetField(){DoubleBuffered=true;BackColor=Color.White;}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var path=WidgetStyle.Round(new Rectangle(0,0,Width-1,Height-1),10))using(var pen=new Pen(WidgetStyle.Line))e.Graphics.DrawPath(pen,path);}
    }
}
