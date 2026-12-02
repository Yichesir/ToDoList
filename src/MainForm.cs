using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Qing {
    public sealed class MainForm : ModernForm {
        static readonly Color Green=Color.FromArgb(98,90,232), Ink=Color.FromArgb(22,24,39), Muted=Color.FromArgb(128,129,141), Mint=Color.FromArgb(247,247,250), Line=Color.FromArgb(227,227,235);
        static readonly Color Coral=Color.FromArgb(235,118,94);
        readonly DayProgress dayProgress=new DayProgress();
        readonly Store store; readonly string directory; readonly bool startHidden;
        AppData data; readonly Panel main=new Panel(); readonly Panel side=new Panel();
        readonly List<Button> navigation=new List<Button>();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly System.Windows.Forms.Timer displayTimer=new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer searchTimer=new System.Windows.Forms.Timer();
        FileSystemWatcher watcher; RegisteredWaitHandle showWait; FocusClock clock;
        Ring ring; Button timerButton; Label focusStats; ComboBox mode; NumericUpDown minutes;
        DateTime selectedDate=DateTime.Today; ModernDatePicker datePicker; TextBox search,quick;
        ListBox rows; Label summary,pageLabel,empty; Button previousPage,nextPage; List<Button> filters=new List<Button>();
        int view,filter,page; string query=""; bool exiting,refreshQueued,pendingRefresh; bool balloonShown,changingMode;
        const int PageSize=100;
        readonly Dictionary<string,int[]> goalProgress=new Dictionary<string,int[]>();
        readonly PreferenceStore preferenceStore;
        UiPreferences preferences;
        DesktopWidget desktopWidget;
        TimerWidget timerWidget;
        bool initializing=true,closingWidgets;
        string preferenceWarning;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string text);
        static void Hint(TextBox box,string text){box.HandleCreated+=delegate{SendMessage(box.Handle,0x1501,new IntPtr(1),text);};}
        public MainForm(Store store,string directory,bool hidden,EventWaitHandle show) {
            this.store=store;this.directory=directory;startHidden=hidden;data=store.Read();Directory.CreateDirectory(directory);
            preferenceStore=new PreferenceStore(directory);
            try{preferences=preferenceStore.Load();}catch(Exception ex){string backup=preferenceStore.PreserveInvalid();preferences=new UiPreferences();preferenceWarning=ex.Message+"\n原设置已保留："+backup;}
            Text="ToDoList";AllowMaximize=true;ShowMinimize=true;Resizable=true; Size=new Size(1240,820); MinimumSize=new Size(1080,740);
            StartPosition=FormStartPosition.CenterScreen; BackColor=Color.White; ForeColor=Ink;
            Font=new Font("Microsoft YaHei UI",10f); AutoScaleMode=AutoScaleMode.Dpi; KeyPreview=true;
            string icon=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"logo.ico");
            if(File.Exists(icon))Icon=new Icon(icon);
            var shell=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,210)); shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,300));
            side.Dock=DockStyle.Fill;side.BackColor=Mint;side.Margin=Padding.Empty;
            main.Dock=DockStyle.Fill;main.Padding=new Padding(26,24,26,18);main.Margin=Padding.Empty;
            shell.Controls.Add(side,0,0);shell.Controls.Add(main,1,0);Content.Controls.Add(shell);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Qing.Logo")){if(stream!=null)using(var source=Image.FromStream(stream)){var picture=new PictureBox {Location=new Point(20,33),Size=new Size(36,36),Image=new Bitmap(source),SizeMode=PictureBoxSizeMode.Zoom};picture.Disposed+=delegate{picture.Image.Dispose();};side.Controls.Add(picture);}}
            side.Controls.Add(LabelAt("ToDoList",62,37,124,34,15,FontStyle.Bold));
            string[] names={"今日待办","日期回顾","长短期目标","专注时钟","连接与设置"};
            for(int i=0;i<names.Length;i++){int n=i;var b=new NavigationButton(i){Text=names[i],Left=14,Top=134+i*58,Width=182,Height=46,BackColor=Mint,ForeColor=Ink};b.Font=new Font(Font.FontFamily,12);b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(42,0,0,0);b.Click+=delegate{Navigate(n);};side.Controls.Add(b);navigation.Add(b);}
            var sideBottom=new Panel{Dock=DockStyle.Bottom,Height=180,BackColor=Mint};dayProgress.SetBounds(24,12,162,70);sideBottom.Controls.Add(dayProgress);var settingsButton=navigation[4];settingsButton.SetBounds(14,112,182,46);sideBottom.Controls.Add(settingsButton);sideBottom.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,24,92,186,92);};side.Controls.Add(sideBottom);

            var focus=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Color.White};
            focus.Paint+=delegate(object s,PaintEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var p=new Pen(Line))e.Graphics.DrawLine(p,0,0,0,focus.Height);using(var path=UiTheme.Round(new RectangleF(14,220,focus.Width-28,Math.Max(100,focus.Height-236)),20))using(var brush=new SolidBrush(Color.FromArgb(254,248,246)))e.Graphics.FillPath(brush,path);using(var pen=new Pen(Coral,2)){e.Graphics.DrawEllipse(pen,25,77,22,25);e.Graphics.DrawLine(pen,32,71,40,71);e.Graphics.DrawLine(pen,36,72,36,77);e.Graphics.DrawLine(pen,36,83,36,90);}};shell.Controls.Add(focus,2,0);
            focus.Controls.Add(LabelAt("番茄钟",58,66,220,42,24,FontStyle.Bold));
            var sub=LabelAt("",28,111,204,28,10,FontStyle.Regular);sub.ForeColor=Muted;focus.Controls.Add(sub);
            mode=new ModernComboBox{Left=28,Top=162,Width=252,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat};mode.Items.AddRange(new object[]{"番茄钟 · 25 分钟","短休息 · 5 分钟","自定义倒计时"});focus.Controls.Add(mode);
            minutes=new NumericUpDown{Left=28,Top=202,Width=252,Minimum=1,Maximum=1440,Value=25,Visible=false};focus.Controls.Add(minutes);
            ring=new Ring{Left=32,Top=246,Width=236,Height=236,BackColor=Color.FromArgb(254,248,246)};focus.Controls.Add(ring);
            timerButton=ButtonAt("开始专注",24,505,252,46,true);((ModernButton)timerButton).AccentColor=Coral;timerButton.Click+=delegate{ToggleClock();};focus.Controls.Add(timerButton);
            var reset=ButtonAt("重置计时",24,565,252,42,false);reset.Click+=delegate{if(!clock.Running||Confirm("重置正在进行的计时？")){ResetClock();UpdateClock();}};focus.Controls.Add(reset);
            focusStats=LabelAt("",28,650,252,66,11,FontStyle.Regular);focusStats.ForeColor=Muted;focus.Controls.Add(focusStats);
            focus.Resize+=delegate{int offset=Math.Max(0,740-focus.Height);focusStats.Top=650-offset;reset.Top=565-offset;timerButton.Top=505-offset;int size=Math.Min(236,Math.Max(180,timerButton.Top-260));ring.Size=new Size(size,size);ring.Left=(focus.Width-size)/2;};
            clock=new FocusClock(new WindowsFormsSynchronizationContext());clock.Finished+=OnTimerFinished;
            mode.SelectedIndexChanged+=delegate{if(changingMode)return;if(clock.Running){if(!Confirm("切换模式会重置当前计时，继续？")){changingMode=true;mode.SelectedIndex=clock.Mode=="focus"?0:clock.Mode=="break"?1:2;changingMode=false;return;}}minutes.Visible=mode.SelectedIndex==2;ResetClock();UpdateClock();};
            minutes.ValueChanged+=delegate{if(!changingMode&&!clock.Running&&mode.SelectedIndex==2){ResetClock();UpdateClock();}};mode.SelectedIndex=0;
            displayTimer.Interval=1000;displayTimer.Tick+=delegate{clock.Check();UpdateClock();};
            searchTimer.Interval=220;searchTimer.Tick+=delegate{searchTimer.Stop();page=0;RefreshRows();};
            var menu=new ContextMenuStrip();menu.Items.Add("显示 ToDoList",null,delegate{Restore();});menu.Items.Add("开始 / 暂停 / 继续计时",null,delegate{ToggleClock();});menu.Items.Add("桌面组件 开 / 关",null,delegate{SetDesktopEnabled(!preferences.DesktopEnabled);});menu.Items.Add("计时组件 开 / 关",null,delegate{SetTimerVisible(!preferences.TimerVisible);});menu.Items.Add(new ToolStripSeparator());menu.Items.Add("退出 ToDoList",null,delegate{ExitApp();});
            tray.Icon=Icon??SystemIcons.Application;tray.Text="ToDoList";tray.ContextMenuStrip=menu;tray.Visible=true;tray.DoubleClick+=delegate{Restore();};
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;HideToTray();}};
            Resize+=delegate{if(WindowState==FormWindowState.Minimized)HideToTray();};VisibleChanged+=delegate{if(clock!=null)UpdateClock();};
            Shown+=delegate{if(startHidden)HideToTray();RestoreWidgets();if(preferenceWarning!=null)ModernMessage.Show(this,"设置未恢复",preferenceWarning,false);};
            Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
            showWait=ThreadPool.RegisterWaitForSingleObject(show,delegate{SafeBegin(delegate{Restore();});},null,Timeout.Infinite,false);
            watcher=new FileSystemWatcher(directory,Path.GetFileName(store.DataPath));watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
            watcher.Changed+=OnDiskChanged;watcher.Created+=OnDiskChanged;watcher.Renamed+=OnDiskChanged;watcher.Error+=delegate{OnDiskChanged(this,null);};Shown+=delegate{watcher.EnableRaisingEvents=true;Reload();};
            if(preferences.Clock!=null){changingMode=true;mode.SelectedIndex=preferences.Clock.Mode=="focus"?0:preferences.Clock.Mode=="break"?1:2;minutes.Value=preferences.Clock.Minutes;minutes.Visible=mode.SelectedIndex==2;changingMode=false;clock.Restore(preferences.Clock);}
            initializing=false;Navigate(0);UpdateClock();
        }
        void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){if(e.Mode==Microsoft.Win32.PowerModes.Resume)SafeBegin(delegate{clock.Check();UpdateClock();});}
        void SafeBegin(Action action){if(!IsDisposed&&IsHandleCreated)try{BeginInvoke(action);}catch(InvalidOperationException){}}
        void OnDiskChanged(object sender,FileSystemEventArgs e){if(!IsHandleCreated||IsDisposed){pendingRefresh=true;return;}lock(this){if(refreshQueued)return;refreshQueued=true;}SafeBegin(delegate{lock(this){refreshQueued=false;}if(!Visible&&desktopWidget==null){pendingRefresh=true;return;}Reload();});}
        void Reload(){try{data=store.Read();pendingRefresh=false;if(view<=2)RefreshRows();if(desktopWidget!=null)desktopWidget.RefreshData(data);UpdateStats();}catch(Exception ex){ShowError(ex);}}
        bool Save(Action<AppData> action){try{store.Mutate(action);Reload();return true;}catch(Exception ex){ShowError(ex);return false;}}
        void ShowError(Exception ex){ModernMessage.Show(this,"操作未完成",ex.Message,false);}
        bool Confirm(string text){return ModernMessage.Show(this,"确认",text,true)==DialogResult.OK;}
        static Label LabelAt(string text,int x,int y,int w,int h,float size,FontStyle style){return new Label{Text=text,Left=x,Top=y,Width=w,Height=h,Font=new Font("Microsoft YaHei UI",size,style),ForeColor=Ink,BackColor=Color.Transparent,AutoEllipsis=true};}
        static Button ButtonAt(string text,int x,int y,int w,int h,bool primary){var b=new ModernButton{Primary=primary,Text=text,Left=x,Top=y,Width=w,Height=h,FlatStyle=FlatStyle.Flat,BackColor=primary?Green:Color.White,ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand,UseVisualStyleBackColor=false};b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Line;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(87,78,219):Mint;return b;}
        void Navigate(int n){view=n;page=0;filter=0;query="";searchTimer.Stop();if(n==0)selectedDate=DateTime.Today;foreach(var b in navigation){int i=navigation.IndexOf(b);b.BackColor=i==n?Color.FromArgb(238,236,252):Mint;b.ForeColor=i==n?Green:Ink;b.FlatAppearance.BorderSize=0;}
            main.SuspendLayout();foreach(Control c in main.Controls.Cast<Control>().ToArray())c.Dispose();main.Controls.Clear();filters.Clear();rows=null;search=null;datePicker=null;
            if(n<=2)BuildList(n==2);else if(n==3)BuildFocus();else BuildSettings();main.ResumeLayout(true);UpdateStats();}
        TableLayoutPanel BaseLayout(){var t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=8,Margin=Padding.Empty,Padding=Padding.Empty};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));main.Controls.Add(t);return t;}
        void BuildList(bool goals){
            var t=BaseLayout();float[] heights={88,50,54,48,0,44,36,30};for(int i=0;i<8;i++)t.RowStyles.Add(new RowStyle(i==4?SizeType.Percent:SizeType.Absolute,i==4?100:heights[i]));
            var header=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};header.Controls.Add(LabelAt(goals?"长短期目标":view==1?"日期回顾":"今日待办",0,0,260,48,28,FontStyle.Bold));
            var subtitle=LabelAt(goals?"":selectedDate.ToString("yyyy 年 M 月 d 日 · dddd"),0,50,480,28,10,FontStyle.Regular);subtitle.Name="subtitle";subtitle.ForeColor=Muted;header.Controls.Add(subtitle);t.Controls.Add(header,0,0);
            var toolbar=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,WrapContents=false};
            if(!goals){var back=ButtonAt("‹",0,0,34,32,false);back.Click+=delegate{if(datePicker.Value.Date>datePicker.MinDate.Date)datePicker.Value=datePicker.Value.AddDays(-1);};toolbar.Controls.Add(back);datePicker=new ModernDatePicker{Width=200,Height=36,Value=selectedDate};datePicker.ValueChanged+=delegate{selectedDate=datePicker.Value.Date;subtitle.Text=selectedDate.ToString("yyyy 年 M 月 d 日 · dddd");page=0;RefreshRows();};toolbar.Controls.Add(datePicker);var forward=ButtonAt("›",0,0,34,32,false);forward.Click+=delegate{if(datePicker.Value.Date<datePicker.MaxDate.Date)datePicker.Value=datePicker.Value.AddDays(1);};toolbar.Controls.Add(forward);var today=ButtonAt("今天",0,0,58,32,false);today.Click+=delegate{datePicker.Value=DateTime.Today;};toolbar.Controls.Add(today);}
            var searchFrame=new ModernInput{Width=goals?340:160,Height=38,Margin=new Padding(8,0,0,0)};search=searchFrame.Editor;search.AccessibleName="搜索任务或目标";search.TextChanged+=delegate{query=search.Text;searchTimer.Stop();searchTimer.Start();};Hint(search,"搜索任务    Ctrl + F");header.Controls.Add(searchFrame);searchFrame.Width=240;searchFrame.Top=10;searchFrame.Left=Math.Max(275,header.Width-240);searchFrame.Anchor=AnchorStyles.Top|AnchorStyles.Right;header.Resize+=delegate{searchFrame.Left=Math.Max(275,header.Width-searchFrame.Width);};var find=LabelAt("搜索",0,0,44,26,9,FontStyle.Regular);find.Margin=new Padding(5,6,0,0);find.ForeColor=Muted;t.Controls.Add(toolbar,0,1);
            var addbar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};addbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));addbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,104));
            var quickFrame=new ModernInput{Dock=DockStyle.Top,Height=40,Margin=new Padding(0,0,10,0)};quick=quickFrame.Editor;quick.MaxLength=200;quick.AccessibleName=goals?"新目标名称":"新任务标题";quick.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){AddQuick();e.SuppressKeyPress=true;}};Hint(quick,goals?"目标名称":"任务标题  (Enter 添加)");addbar.Controls.Add(quickFrame,0,0);var add=ButtonAt(goals?"＋ 新目标":"＋ 添加",0,0,100,40,true);add.Margin=new Padding(0,2,0,0);add.Click+=delegate{AddQuick();};addbar.Controls.Add(add,1,0);t.Controls.Add(addbar,0,2);
            var filterbar=new FlowLayoutPanel{Dock=DockStyle.Left,AutoSize=true,Margin=new Padding(0,3,0,5),BackColor=Mint,WrapContents=false};filterbar.Resize+=delegate{if(filterbar.Width>2&&filterbar.Height>2){using(var path=UiTheme.Round(new RectangleF(0,0,filterbar.Width,filterbar.Height),12)){var old=filterbar.Region;filterbar.Region=new Region(path);if(old!=null)old.Dispose();}}};string[] labels=goals?new[]{"全部目标","短期","长期","已完成"}:new[]{"全部","未完成","已完成"};for(int i=0;i<labels.Length;i++){int f=i;var b=ButtonAt(labels[i],0,0,goals?100:116,36,false);b.Click+=delegate{filter=f;page=0;RefreshRows();};filterbar.Controls.Add(b);filters.Add(b);}t.Controls.Add(filterbar,0,3);
            var listPanel=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};rows=new ListBox{Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=86,IntegralHeight=false,BackColor=Color.White,ForeColor=Ink,AccessibleName=goals?"目标列表":"任务列表"};rows.DrawItem+=DrawRow;rows.DoubleClick+=delegate{EditSelected();};rows.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Space){ToggleSelected();e.Handled=true;}else if(e.KeyCode==Keys.Delete){DeleteSelected();e.Handled=true;}else if(e.KeyCode==Keys.Enter){EditSelected();e.Handled=true;}};rows.MouseClick+=delegate(object s,MouseEventArgs e){int idx=rows.IndexFromPoint(e.Location);if(idx>=0&&e.X<42){rows.SelectedIndex=idx;ToggleSelected();}};listPanel.Controls.Add(rows);
            empty=LabelAt("",0,0,500,160,13,FontStyle.Regular);empty.Dock=DockStyle.Fill;empty.TextAlign=ContentAlignment.MiddleCenter;empty.ForeColor=Muted;empty.Visible=false;listPanel.Controls.Add(empty);t.Controls.Add(listPanel,0,4);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,WrapContents=false};var edit=ButtonAt("编辑",0,0,66,32,false);edit.Click+=delegate{EditSelected();};actions.Controls.Add(edit);var toggle=ButtonAt("完成 / 撤销",0,0,108,32,false);toggle.Click+=delegate{ToggleSelected();};actions.Controls.Add(toggle);var delete=ButtonAt("删除",0,0,66,32,false);delete.Click+=delegate{DeleteSelected();};actions.Controls.Add(delete);var detailed=ButtonAt("详细添加",0,0,96,32,false);detailed.Click+=delegate{AddDetailed();};actions.Controls.Add(detailed);t.Controls.Add(actions,0,5);
            var pagination=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,WrapContents=false};previousPage=ButtonAt("上一页",0,0,74,27,false);previousPage.Click+=delegate{page--;RefreshRows();};nextPage=ButtonAt("下一页",0,0,74,27,false);nextPage.Click+=delegate{page++;RefreshRows();};pageLabel=LabelAt("",0,0,230,27,9,FontStyle.Regular);pageLabel.Margin=new Padding(12,4,4,0);pagination.Controls.Add(previousPage);pagination.Controls.Add(nextPage);pagination.Controls.Add(pageLabel);t.Controls.Add(pagination,0,6);
            summary=LabelAt("",0,0,550,30,9,FontStyle.Regular);summary.Dock=DockStyle.Fill;summary.ForeColor=Muted;t.Controls.Add(summary,0,7);RefreshRows();
        }
        void RefreshRows(){if(rows==null)return;goalProgress.Clear();if(view==2)foreach(var task in data.Tasks){if(string.IsNullOrEmpty(task.GoalId))continue;int[] counts;if(!goalProgress.TryGetValue(task.GoalId,out counts)){counts=new int[2];goalProgress.Add(task.GoalId,counts);}counts[0]++;if(task.Completed)counts[1]++;}object selection=rows.SelectedItem;string selectedId=selection is TaskItem?((TaskItem)selection).Id:selection is GoalItem?((GoalItem)selection).Id:null;
            string dateKey=selectedDate.ToString("yyyy-MM-dd");List<object> items;
            if(view==2)items=data.Goals.Where(g=>(filter==0||filter==1&&g.Kind=="short"||filter==2&&g.Kind=="long"||filter==3&&g.Completed)&&Matches(g.Title)).OrderBy(g=>g.Completed).ThenBy(g=>g.DueDate).Cast<object>().ToList();
            else items=data.Tasks.Where(x=>x.Date==dateKey&&(filter==0||filter==1&&!x.Completed||filter==2&&x.Completed)&&(Matches(x.Title)||Matches(x.Notes))).OrderBy(x=>x.Completed).ThenBy(x=>x.Priority).ThenBy(x=>x.CreatedAt).Cast<object>().ToList();
            int max=Math.Max(1,(items.Count+PageSize-1)/PageSize);page=Math.Max(0,Math.Min(page,max-1));rows.BeginUpdate();rows.Items.Clear();foreach(var item in items.Skip(page*PageSize).Take(PageSize)){int idx=rows.Items.Add(item);if((item is TaskItem?((TaskItem)item).Id:((GoalItem)item).Id)==selectedId)rows.SelectedIndex=idx;}rows.EndUpdate();
            empty.Text=query.Length>0?"没有匹配的结果":view==2?"暂无目标":"当日暂无任务";empty.Visible=items.Count==0;if(empty.Visible)empty.BringToFront();
            previousPage.Enabled=page>0;nextPage.Enabled=page+1<max;pageLabel.Text=string.Format("{0} / {1} 页 · {2} 项",page+1,max,items.Count);
            for(int i=0;i<filters.Count;i++){((ModernButton)filters[i]).Primary=false;filters[i].BackColor=i==filter?Color.FromArgb(238,236,252):Mint;filters[i].ForeColor=i==filter?Green:Ink;filters[i].FlatAppearance.BorderSize=i==filter?1:0;}
            if(view==2)summary.Text=string.Format("{0} 个目标 · {1} 个已完成",data.Goals.Count,data.Goals.Count(g=>g.Completed));else{var all=data.Tasks.Where(x=>x.Date==dateKey&&(Matches(x.Title)||Matches(x.Notes))).ToList();filters[0].Text="全部 "+all.Count;filters[1].Text="未完成 "+all.Count(x=>!x.Completed);filters[2].Text="已完成 "+all.Count(x=>x.Completed);summary.Text="空格完成 · 双击编辑 · Ctrl + N 新建";}
        }
        static bool SameTask(TaskItem a,TaskItem b){return a.Title==b.Title&&a.Notes==b.Notes&&a.Date==b.Date&&a.Priority==b.Priority&&a.GoalId==b.GoalId&&a.Completed==b.Completed;}
        static bool SameGoal(GoalItem a,GoalItem b){return a.Title==b.Title&&a.Kind==b.Kind&&a.DueDate==b.DueDate&&a.Completed==b.Completed;}
        bool Matches(string text){return string.IsNullOrWhiteSpace(query)||(text??"").IndexOf(query.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0;}
        void DrawRow(object sender,DrawItemEventArgs e){if(e.Index<0)return;var obj=rows.Items[e.Index];TaskItem task=obj as TaskItem;GoalItem goal=obj as GoalItem;bool done=task!=null?task.Completed:goal.Completed;bool selected=(e.State&DrawItemState.Selected)!=0;var r=e.Bounds;
            using(var bg=new SolidBrush(selected?Mint:Color.White))e.Graphics.FillRectangle(bg,r);using(var p=new Pen(Line))e.Graphics.DrawLine(p,r.Left+4,r.Bottom-1,r.Right-4,r.Bottom-1);
            Rectangle check=new Rectangle(r.Left+10,r.Top+24,19,19);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var path=UiTheme.Round(check,4)){using(var p=new Pen(done?Green:Muted,1.6f))e.Graphics.DrawPath(p,path);if(done){using(var b=new SolidBrush(Green))e.Graphics.FillPath(b,path);using(var p=new Pen(Color.White,2))e.Graphics.DrawLines(p,new[]{new Point(check.X+4,check.Y+9),new Point(check.X+8,check.Y+13),new Point(check.X+15,check.Y+5)});}}
            string title=task!=null?task.Title:goal.Title;using(var f=new Font(Font.FontFamily,14,done?FontStyle.Strikeout:FontStyle.Bold))TextRenderer.DrawText(e.Graphics,title,f,new Rectangle(r.Left+44,r.Top+14,r.Width-134,27),done?Muted:Ink,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            string note=task!=null?(string.IsNullOrWhiteSpace(task.Notes)?"":task.Notes.Replace('\r',' ').Replace('\n',' ')):(goal.Kind=="long"?"长期目标":"短期目标")+" · 截止 "+goal.DueDate;
            if(goal!=null){int[] counts;if(!goalProgress.TryGetValue(goal.Id,out counts))counts=new int[2];note+=" · 进度 "+counts[1]+" / "+counts[0];}
            using(var f=new Font(Font.FontFamily,10))TextRenderer.DrawText(e.Graphics,note,f,new Rectangle(r.Left+44,r.Top+47,r.Width-56,24),Muted,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            string badge=task!=null?(task.Priority==1?"高优先级":task.Priority==2?"中优先级":"低优先级"):(goal.Completed?"已达成":"进行中");Color badgeColor=Green,badgeBg=Color.FromArgb(238,236,252);if(task!=null){badgeColor=task.Priority==1?Color.FromArgb(182,69,45):task.Priority==2?Color.FromArgb(151,97,21):Color.FromArgb(75,98,125);badgeBg=task.Priority==1?Color.FromArgb(255,229,224):task.Priority==2?Color.FromArgb(255,241,215):Color.FromArgb(233,237,245);}var badgeRect=new Rectangle(r.Right-88,r.Top+17,84,27);using(var path=UiTheme.Round(badgeRect,13))using(var brush=new SolidBrush(badgeBg))e.Graphics.FillPath(brush,path);using(var f=new Font(Font.FontFamily,10))TextRenderer.DrawText(e.Graphics,badge,f,badgeRect,badgeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
            if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(r.X+1,r.Y+1,r.Width-2,r.Height-2));
        }
        void AddQuick(){string title=quick.Text.Trim();if(title.Length==0){AddDetailed();return;}if(view==2){using(var d=new GoalDialog(null,title)){if(d.ShowDialog(this)==DialogResult.OK){if(Save(a=>a.Goals.Add(d.Result)))quick.Clear();}}}else{var task=new TaskItem{Title=title,Date=selectedDate.ToString("yyyy-MM-dd"),Priority=2};if(Save(a=>a.Tasks.Add(task)))quick.Clear();quick.Focus();}}
        void AddDetailed(){if(view==2){using(var d=new GoalDialog(null))if(d.ShowDialog(this)==DialogResult.OK)Save(a=>a.Goals.Add(d.Result));}else{using(var d=new TaskDialog(null,data.Goals,selectedDate))if(d.ShowDialog(this)==DialogResult.OK)Save(a=>a.Tasks.Add(d.Result));}}
        void EditSelected(){if(rows==null||rows.SelectedItem==null)return;var task=rows.SelectedItem as TaskItem;if(task!=null){using(var d=new TaskDialog(task,data.Goals,selectedDate))if(d.ShowDialog(this)==DialogResult.OK)Save(a=>{int i=a.Tasks.FindIndex(x=>x.Id==task.Id);if(i<0)throw new InvalidOperationException("此任务已被其他进程删除，请重新选择。");if(!SameTask(a.Tasks[i],task))throw new InvalidOperationException("任务已被其他进程修改。请重新打开后编辑。");a.Tasks[i]=d.Result;});}else{var goal=(GoalItem)rows.SelectedItem;using(var d=new GoalDialog(goal))if(d.ShowDialog(this)==DialogResult.OK)Save(a=>{int i=a.Goals.FindIndex(x=>x.Id==goal.Id);if(i<0)throw new InvalidOperationException("此目标已被其他进程删除。");if(!SameGoal(a.Goals[i],goal))throw new InvalidOperationException("目标已被其他进程修改。请重新打开后编辑。");a.Goals[i]=d.Result;});}}
        void ToggleSelected(){if(rows==null||rows.SelectedItem==null)return;var task=rows.SelectedItem as TaskItem;if(task!=null)Save(a=>{var item=a.Tasks.Find(x=>x.Id==task.Id);if(item!=null)item.Completed=!item.Completed;});else{var goal=(GoalItem)rows.SelectedItem;Save(a=>{var item=a.Goals.Find(x=>x.Id==goal.Id);if(item!=null)item.Completed=!item.Completed;});}}
        void DeleteSelected(){if(rows==null||rows.SelectedItem==null)return;var task=rows.SelectedItem as TaskItem;var goal=rows.SelectedItem as GoalItem;if(!Confirm(task!=null?"删除任务「"+task.Title+"」？":"删除目标「"+goal.Title+"」？关联任务将保留。"))return;Save(a=>{if(task!=null)a.Tasks.RemoveAll(x=>x.Id==task.Id);else{a.Goals.RemoveAll(x=>x.Id==goal.Id);foreach(var item in a.Tasks.Where(x=>x.GoalId==goal.Id))item.GoalId="";}});}
        void BuildFocus(){
            var body=new Panel{Dock=DockStyle.Fill};main.Controls.Add(body);
            body.Controls.Add(LabelAt("专注时钟",0,0,560,56,24,FontStyle.Bold));
            body.Controls.Add(LabelAt("计时模式",0,88,400,30,12,FontStyle.Bold));
            string[] labels={"番茄钟  25 分钟","休息  5 分钟","自定义倒计时"};
            for(int i=0;i<labels.Length;i++){int index=i;var choose=ButtonAt(labels[i],0,135+i*58,280,42,false);choose.Click+=delegate{mode.SelectedIndex=index;};body.Controls.Add(choose);}
            body.Controls.Add(LabelAt("独立窗口",0,342,400,30,12,FontStyle.Bold));
            var toggle=ButtonAt(preferences.TimerVisible?"关闭计时组件":"打开计时组件",0,392,200,42,true);toggle.Tag="timer-action";toggle.Click+=delegate{SetTimerVisible(!preferences.TimerVisible);toggle.Text=preferences.TimerVisible?"关闭计时组件":"打开计时组件";};body.Controls.Add(toggle);
            var pin=ButtonAt(preferences.TimerPinned?"始终置顶：开":"始终置顶：关",214,392,174,42,false);pin.Tag="pin-focus";pin.Click+=delegate{SetTimerPinned(!preferences.TimerPinned);pin.Text=preferences.TimerPinned?"始终置顶：开":"始终置顶：关";};body.Controls.Add(pin);
            var stats=LabelAt(string.Format("累计专注 {0} 次 · {1} 分钟",data.FocusSessions,data.FocusMinutes),0,480,500,32,11,FontStyle.Regular);stats.ForeColor=Muted;body.Controls.Add(stats);
        }
        void BuildSettings(){
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=9,Margin=Padding.Empty};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            float[] h={64,38,56,38,0,50,62,32,48};for(int i=0;i<h.Length;i++)layout.RowStyles.Add(new RowStyle(i==4?SizeType.Percent:SizeType.Absolute,i==4?100:h[i]));main.Controls.Add(layout);
            layout.Controls.Add(LabelAt("连接与设置",0,0,560,56,24,FontStyle.Bold),0,0);
            layout.Controls.Add(LabelAt("桌面与计时组件",0,0,520,30,12,FontStyle.Bold),0,1);
            var toggles=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,WrapContents=false};
            var desktop=ButtonAt(preferences.DesktopEnabled?"桌面组件：开":"桌面组件：关",0,0,156,40,false);desktop.Tag="desktop";desktop.Click+=delegate{SetDesktopEnabled(!preferences.DesktopEnabled);desktop.Text=preferences.DesktopEnabled?"桌面组件：开":"桌面组件：关";};toggles.Controls.Add(desktop);
            var timer=ButtonAt(preferences.TimerVisible?"计时组件：开":"计时组件：关",0,0,156,40,false);timer.Tag="timer";timer.Click+=delegate{SetTimerVisible(!preferences.TimerVisible);timer.Text=preferences.TimerVisible?"计时组件：开":"计时组件：关";};toggles.Controls.Add(timer);
            var pin=ButtonAt(preferences.TimerPinned?"计时置顶：开":"计时置顶：关",0,0,156,40,false);pin.Tag="pin";pin.Click+=delegate{SetTimerPinned(!preferences.TimerPinned);pin.Text=preferences.TimerPinned?"计时置顶：开":"计时置顶：关";};toggles.Controls.Add(pin);layout.Controls.Add(toggles,0,2);
            layout.Controls.Add(LabelAt("Codex MCP",0,0,520,32,12,FontStyle.Bold),0,3);
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Qing.Mcp.exe").Replace('\\','/');string dir=directory.Replace('\\','/');string config="[mcp_servers.qing]\r\ncommand = '"+exe+"'\r\nargs = ['--data-dir', '"+dir+"']\r\n";
            var frame=new ModernInput(true){Dock=DockStyle.Fill,Margin=new Padding(0,0,0,10)};var box=frame.Editor;box.ReadOnly=true;box.Text=config;box.Font=new Font("Consolas",10);box.ScrollBars=ScrollBars.Both;box.WordWrap=false;box.AccessibleName="Codex MCP 配置";layout.Controls.Add(frame,0,4);
            var copy=ButtonAt("复制 MCP 配置",0,0,156,38,false);copy.Click+=delegate{try{Clipboard.SetText(config);}catch(Exception ex){ShowError(ex);}};layout.Controls.Add(copy,0,5);
            var location=LabelAt("数据目录\n"+directory,0,0,620,58,9,FontStyle.Regular);location.ForeColor=Muted;location.Dock=DockStyle.Fill;layout.Controls.Add(location,0,6);
            layout.Controls.Add(LabelAt("版本 "+Application.ProductVersion,0,0,500,28,10,FontStyle.Regular),0,7);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty};var update=ButtonAt("从安装包更新",0,0,164,40,true);update.Click+=delegate{InstallUpdate();};actions.Controls.Add(update);var exit=ButtonAt("退出 ToDoList",0,0,130,40,false);exit.Click+=delegate{ExitApp();};actions.Controls.Add(exit);layout.Controls.Add(actions,0,8);
        }
        void ResetClock(){clock.Reset(mode.SelectedIndex==0?"focus":mode.SelectedIndex==1?"break":"countdown",mode.SelectedIndex==0?25:mode.SelectedIndex==1?5:(int)minutes.Value);SavePreferences();}
        void ToggleClock(){if(clock.Running)clock.Pause();else clock.Start();SavePreferences();UpdateClock();}
        void UpdateClock(){if(clock==null)return;double seconds=Math.Ceiling(clock.Remaining.TotalSeconds);ring.TimeText=string.Format("{0:00}:{1:00}",(int)seconds/60,(int)seconds%60);ring.Progress=1.0-seconds/(clock.DurationMinutes*60.0);ring.Invalidate();timerButton.Text=clock.Running?"暂停计时":seconds<=0?"重新开始":seconds<clock.DurationMinutes*60?"继续计时":clock.Mode=="focus"?"开始专注":"开始计时";minutes.Enabled=!clock.Running;
            if(timerWidget!=null)timerWidget.UpdateState(clock);
            if(clock.Running&&((Visible&&WindowState!=FormWindowState.Minimized)||(timerWidget!=null&&timerWidget.Visible)))displayTimer.Start();else displayTimer.Stop();
            tray.Text=clock.Running?"ToDoList · "+(clock.Mode=="focus"?"专注中":clock.Mode=="break"?"休息中":"倒计时中"):"ToDoList";
        }
        void OnTimerFinished(){if(clock.Mode=="focus")Save(a=>{if(a.LastFocusSessionId!=clock.SessionId){a.FocusSessions++;a.FocusMinutes+=clock.DurationMinutes;a.LastFocusSessionId=clock.SessionId;}});SavePreferences();tray.ShowBalloonTip(5000,"计时完成",clock.Mode=="focus"?"番茄钟已完成。":"倒计时已完成。",ToolTipIcon.Info);SystemSounds.Asterisk.Play();UpdateClock();}
        void UpdateStats(){focusStats.Text=string.Format("累计专注            已投入\n{0} 次                    {1} 分钟",data.FocusSessions,data.FocusMinutes);string today=DateTime.Today.ToString("yyyy-MM-dd");var items=data.Tasks.Where(x=>x.Date==today).ToList();dayProgress.Done=items.Count(x=>x.Completed);dayProgress.Total=items.Count;dayProgress.Invalidate();}
        void HideToTray(){Hide();if(!balloonShown){tray.ShowBalloonTip(3000,"已隐藏到托盘","已隐藏到托盘。双击勾图标恢复，右键可退出。",ToolTipIcon.Info);balloonShown=true;}UpdateClock();}
        void Restore(){Show();WindowState=FormWindowState.Normal;Activate();if(pendingRefresh)Reload();clock.Check();UpdateClock();}
        void ExitApp(){if(clock.Running&&!Confirm("退出 ToDoList？计时状态将在下次启动时恢复。"))return;if(!SavePreferences())return;exiting=true;Close();}
        bool SavePreferences(){if(initializing||closingWidgets||preferences==null)return true;RefreshComponentButtons(main);try{preferences.Clock=clock.Snapshot();preferenceStore.Save(preferences);return true;}catch(Exception ex){ShowError(ex);return false;}}
        void RefreshComponentButtons(Control root){foreach(Control control in root.Controls){var button=control as Button;if(button!=null&&button.Tag is string){switch((string)button.Tag){case "desktop":button.Text=preferences.DesktopEnabled?"桌面组件：开":"桌面组件：关";break;case "timer":button.Text=preferences.TimerVisible?"计时组件：开":"计时组件：关";break;case "timer-action":button.Text=preferences.TimerVisible?"关闭计时组件":"打开计时组件";break;case "pin":button.Text=preferences.TimerPinned?"计时置顶：开":"计时置顶：关";break;case "pin-focus":button.Text=preferences.TimerPinned?"始终置顶：开":"始终置顶：关";break;}}if(control.HasChildren)RefreshComponentButtons(control);}}
        void RestoreWidgets(){bool desktop=preferences.DesktopEnabled,timer=preferences.TimerVisible;if(desktop)SetDesktopEnabled(true);if(timer)SetTimerVisible(true);clock.Check();UpdateClock();}
        void SetDesktopEnabled(bool enabled){
            if(enabled&&desktopWidget==null){
                var widget=new DesktopWidget(store);desktopWidget=widget;
                if(preferences.DesktopX!=int.MinValue)widget.DesktopLocation=new Point(preferences.DesktopX,preferences.DesktopY);
                widget.DataChanged+=delegate{Reload();};widget.Error+=delegate(string error){SafeBegin(delegate{ShowError(new IOException(error));});};
                widget.PositionChanged+=delegate{preferences.DesktopX=widget.DesktopLocation.X;preferences.DesktopY=widget.DesktopLocation.Y;SavePreferences();};
                widget.FormClosed+=delegate{if(closingWidgets)return;desktopWidget=null;preferences.DesktopEnabled=false;SavePreferences();};
                string attachError;if(!widget.TryAttach(out attachError)){desktopWidget=null;widget.Dispose();preferences.DesktopEnabled=false;SavePreferences();ShowError(new InvalidOperationException(attachError));return;}
                widget.RefreshData(data);
            }else if(!enabled&&desktopWidget!=null){var widget=desktopWidget;desktopWidget=null;widget.Close();widget.Dispose();}
            preferences.DesktopEnabled=enabled;SavePreferences();
        }
        void SetTimerVisible(bool visible){
            if(visible&&timerWidget==null){
                var widget=new TimerWidget(ToggleClock,delegate{if(!clock.Running||Confirm("重置当前计时？")){ResetClock();UpdateClock();}});timerWidget=widget;
                widget.Pinned=preferences.TimerPinned;
                if(preferences.TimerX!=int.MinValue){var work=Screen.FromPoint(new Point(preferences.TimerX,preferences.TimerY)).WorkingArea;widget.StartPosition=FormStartPosition.Manual;widget.Location=new Point(Math.Max(work.Left,Math.Min(preferences.TimerX,work.Right-widget.Width)),Math.Max(work.Top,Math.Min(preferences.TimerY,work.Bottom-widget.Height)));}
                widget.PositionChanged+=delegate{preferences.TimerX=widget.Left;preferences.TimerY=widget.Top;SavePreferences();};widget.PinChanged+=delegate(bool pinned){preferences.TimerPinned=pinned;SavePreferences();};
                widget.FormClosed+=delegate{if(closingWidgets)return;timerWidget=null;preferences.TimerVisible=false;SavePreferences();UpdateClock();};
                widget.Show();widget.UpdateState(clock);
            }else if(!visible&&timerWidget!=null){var widget=timerWidget;timerWidget=null;widget.Close();widget.Dispose();}
            preferences.TimerVisible=visible;SavePreferences();UpdateClock();
        }
        void SetTimerPinned(bool value){preferences.TimerPinned=value;if(timerWidget!=null)timerWidget.Pinned=value;SavePreferences();}
        void InstallUpdate(){
            using(var dialog=new OpenFileDialog{Title="选择 ToDoList 新版安装包",Filter="ToDoList 安装包|ToDoList-*-Setup.exe;Qing-*-Setup.exe",InitialDirectory=Path.Combine(BuildInfo.WorkspaceRoot,"release"),CheckFileExists=true}){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try{Version version=UpdateClient.CheckPackage(dialog.FileName);if(!Confirm("更新到 "+version+"？应用会保存状态并自动重启。"))return;if(!SavePreferences())return;UpdateClient.Launch(dialog.FileName,AppDomain.CurrentDomain.BaseDirectory,directory,System.Diagnostics.Process.GetCurrentProcess().Id);exiting=true;Close();}catch(Exception ex){ShowError(ex);}
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==(Keys.Control|Keys.N)){if(view<=2)AddDetailed();return true;}if(keyData==(Keys.Control|Keys.F)){if(search!=null)search.Focus();return true;}if(keyData==Keys.Escape){HideToTray();return true;}return base.ProcessCmdKey(ref msg,keyData);}
        protected override void Dispose(bool disposing){if(disposing){closingWidgets=true;if(desktopWidget!=null){desktopWidget.Close();desktopWidget.Dispose();}if(timerWidget!=null){timerWidget.Close();timerWidget.Dispose();}Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChanged;if(showWait!=null)showWait.Unregister(null);if(watcher!=null)watcher.Dispose();displayTimer.Dispose();searchTimer.Dispose();if(clock!=null)clock.Dispose();tray.Visible=false;tray.Dispose();}base.Dispose(disposing);}
        sealed class Ring:Control {
            public string TimeText="25:00";public double Progress;
            Font timerFont;int fontWidth,fontLength,fontDpi;
            public Ring(){DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);BackColor=Color.White;AccessibleName="剩余时间";}
            void FitFont(Graphics graphics){
                if(timerFont!=null&&fontWidth==Width&&fontLength==TimeText.Length&&fontDpi==(int)graphics.DpiX)return;
                if(timerFont!=null)timerFont.Dispose();fontWidth=Width;fontLength=TimeText.Length;fontDpi=(int)graphics.DpiX;
                // Cache by available width/digit count, not each second. The all-8 sample reserves worst-case glyph width.
                for(float size=39;;size--){timerFont=new Font("Segoe UI",size,FontStyle.Bold);if(size<=12||TextRenderer.MeasureText(graphics,new string('8',TimeText.Length),timerFont,Size.Empty,TextFormatFlags.NoPadding).Width<=Width-42)break;timerFont.Dispose();}
            }
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;var rect=new Rectangle(8,8,Width-17,Height-17);using(var p=new Pen(Color.FromArgb(251,209,200),7))e.Graphics.DrawEllipse(p,rect);if(Progress>0)using(var p=new Pen(Coral,7))e.Graphics.DrawArc(p,rect,-90,(float)(Math.Min(1,Progress)*360));FitFont(e.Graphics);TextRenderer.DrawText(e.Graphics,TimeText,timerFont,ClientRectangle,Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);AccessibleDescription=TimeText;}
            protected override void Dispose(bool disposing){if(disposing&&timerFont!=null){timerFont.Dispose();timerFont=null;}base.Dispose(disposing);}
        }
        sealed class DayProgress:Control {
            internal int Done,Total;
            internal DayProgress(){DoubleBuffered=true;BackColor=Mint;}
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;TextRenderer.DrawText(e.Graphics,"今日进度",Font,new Rectangle(0,0,Width,28),Muted,TextFormatFlags.Left);TextRenderer.DrawText(e.Graphics,Done+" / "+Total,Font,new Rectangle(0,0,Width,28),Ink,TextFormatFlags.Right);using(var path=UiTheme.Round(new RectangleF(0,35,Width,12),6))using(var brush=new SolidBrush(Color.FromArgb(229,229,237)))e.Graphics.FillPath(brush,path);if(Total>0&&Done>0)using(var path=UiTheme.Round(new RectangleF(0,35,Math.Max(12,Width*(float)Done/Total),12),6))using(var brush=new SolidBrush(Green))e.Graphics.FillPath(brush,path);}
        }
        sealed class NavigationButton:ModernButton {
            readonly int kind;
            internal NavigationButton(int kind){this.kind=kind;}
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var p=new Pen(ForeColor,1.7f)){int x=16,y=(Height-19)/2;if(kind==0){using(var path=UiTheme.Round(new Rectangle(x,y,18,18),3))e.Graphics.DrawPath(p,path);e.Graphics.DrawLines(p,new[]{new Point(x+4,y+9),new Point(x+8,y+13),new Point(x+15,y+5)});}else if(kind==1){e.Graphics.DrawRectangle(p,x,y+3,19,16);e.Graphics.DrawLine(p,x,y+8,x+19,y+8);e.Graphics.DrawLine(p,x+5,y,x+5,y+5);e.Graphics.DrawLine(p,x+14,y,x+14,y+5);}else if(kind==2){e.Graphics.DrawEllipse(p,x,y,19,19);e.Graphics.DrawEllipse(p,x+5,y+5,9,9);e.Graphics.DrawLine(p,x+10,y+10,x+21,y-1);}else if(kind==3){e.Graphics.DrawEllipse(p,x+1,y+3,18,18);e.Graphics.DrawLine(p,x+6,y-1,x+14,y-1);e.Graphics.DrawLine(p,x+10,y-1,x+10,y+4);e.Graphics.DrawLine(p,x+10,y+7,x+10,y+12);}else{e.Graphics.DrawEllipse(p,x+2,y+2,16,16);e.Graphics.DrawEllipse(p,x+7,y+7,6,6);for(int i=0;i<8;i++){double a=i*Math.PI/4;e.Graphics.DrawLine(p,(float)(x+10+8*Math.Cos(a)),(float)(y+10+8*Math.Sin(a)),(float)(x+10+11*Math.Cos(a)),(float)(y+10+11*Math.Sin(a)));}}}}
        }
    }
}

