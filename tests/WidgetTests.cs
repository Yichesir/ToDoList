using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Qing;

internal static class WidgetTests
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr left,IntPtr right);
    static int count;
    static void Assert(bool value,string title){if(!value)throw new Exception("FAIL "+title);count++;Console.WriteLine("PASS "+title);}
    static T Field<T>(object obj,string name){return (T)obj.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(obj);}
    static void Invoke(object obj,string name){obj.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(obj,null);Application.DoEvents();}
    static void Shot(Form form,string path){using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(path,ImageFormat.Png);}}
    [STAThread] static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string root=Path.GetFullPath(args[0]);string data=Path.Combine(root,".build","widget-tests","runs",Guid.NewGuid().ToString("N"));
            var store=new Store(data);store.Mutate(a=>{a.Tasks.Add(new TaskItem{Title="整理会议资料"});a.Tasks.Add(new TaskItem{Title="完成项目日报"});a.Tasks.Add(new TaskItem{Title="回复重要邮件"});});
            using(var widget=new DesktopWidget(store))
            {
                widget.DesktopLocation=new Point(70,100);string error;
                IntPtr priorDpi=GetThreadDpiAwarenessContext();bool attached=widget.TryAttach(out error);Application.DoEvents();
                Assert(attached,"actual Explorer desktop attachment: "+error);
                Assert(AreDpiAwarenessContextsEqual(priorDpi,GetThreadDpiAwarenessContext()),"attachment restores caller DPI context");
                Assert(widget.IsAttached,"native parent remains valid after Show");
                Assert(widget.DesktopParent==DesktopHost.FindHost(),"parent is verified Explorer desktop host");
                Assert(DesktopHost.HasChildStyle(widget.Handle),"native window has WS_CHILD");
                Assert(!DesktopHost.IsTopmost(widget.Handle)&&!widget.TopMost,"desktop widget is not topmost");
                Assert(DesktopHost.IsChild(widget.DesktopParent,widget.Handle),"Explorer really owns widget as child");
                Console.WriteLine("HOST class="+DesktopHost.ClassName(widget.DesktopParent)+" hwnd="+widget.DesktopParent+" widget="+widget.Handle);
                Assert(Math.Abs(widget.DesktopLocation.X-70)<3&&Math.Abs(widget.DesktopLocation.Y-100)<3,"screen coordinates survive parenting");
                Field<TextBox>(widget,"input").Text="桌面快捷任务";Invoke(widget,"AddTask");Assert(store.Read().Tasks.Count==4,"desktop quick add persists through shared Store");
                var rows=Field<ListBox>(widget,"rows");rows.SelectedIndex=0;Invoke(widget,"ToggleSelected");Assert(store.Read().Tasks.Count(t=>t.Completed)==1,"desktop checkbox updates shared data");
                widget.DesktopLocation=new Point(-100000,-100000);Assert(DesktopHost.Bounds(widget.Handle).IntersectsWith(Screen.PrimaryScreen.Bounds),"offscreen position clamps to a monitor");
                widget.DesktopLocation=new Point(70,100);
                using(var ordinary=new Form{StartPosition=FormStartPosition.Manual,Location=new Point(60,90),Size=new Size(400,480),TopMost=false,Text="Qing widget coverage test"})
                {
                    ordinary.Show();SetWindowPos(ordinary.Handle,IntPtr.Zero,0,0,0,0,0x1|0x2|0x10);Application.DoEvents();Thread.Sleep(100);Application.DoEvents();
                    Rectangle bounds=DesktopHost.Bounds(ordinary.Handle);Point sample=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);IntPtr at=DesktopHost.WindowFromPoint(sample),rootAt=GetAncestor(at,2);Console.WriteLine("COVER ordinary="+ordinary.Handle+" bounds="+bounds+" point="+sample+" at="+at+" class="+DesktopHost.ClassName(at)+" root="+rootAt+" rootTopmost="+DesktopHost.IsTopmost(rootAt));
                    // A foreground app may retake focus during an automated run. Either our
                    // ordinary test window or another non-topmost application is valid evidence.
                    Assert(rootAt!=IntPtr.Zero&&rootAt!=widget.DesktopParent&&!DesktopHost.IsTopmost(rootAt)&&!DesktopHost.IsChild(widget.Handle,at),"ordinary non-topmost app covers desktop widget");ordinary.Close();
                }
                store.Mutate(a=>a.Tasks.RemoveAll(t=>t.Title=="桌面快捷任务"));widget.RefreshData(store.Read());rows.SelectedIndex=-1;rows.TopIndex=0;
                Shot(widget,Path.Combine(root,"assets","desktop-widget.png"));
                widget.Close();Assert(widget.IsDisposed,"desktop close disposes child without touching Explorer");
            }
            using(var clock=new FocusClock(new WindowsFormsSynchronizationContext()))
            using(var timer=new TimerWidget(delegate{if(clock.Running)clock.Pause();else clock.Start();},delegate{clock.Reset("focus",25);}))
            {
                timer.Location=new Point(450,100);timer.Show();Application.DoEvents();timer.Pinned=true;Assert(timer.TopMost&&DesktopHost.IsTopmost(timer.Handle),"timer pin changes real topmost window style");
                timer.Pinned=false;Assert(!timer.TopMost&&!DesktopHost.IsTopmost(timer.Handle),"timer pin can be disabled");
                Field<Button>(timer,"start").PerformClick();timer.UpdateState(clock);Assert(clock.Running,"timer button starts shared FocusClock");
                Field<Button>(timer,"start").PerformClick();timer.UpdateState(clock);Assert(!clock.Running,"timer button pauses shared FocusClock");
                clock.Reset("countdown",1440);timer.UpdateState(clock);Application.DoEvents();
                Control countdownRing=Field<Control>(timer,"ring");
                using(var bitmap=new Bitmap(countdownRing.Width,countdownRing.Height)){
                    countdownRing.DrawToBitmap(bitmap,new Rectangle(Point.Empty,countdownRing.Size));
                    using(var graphics=Graphics.FromImage(bitmap))Assert(TextRenderer.MeasureText(graphics,"1440:00",Field<Font>(countdownRing,"timerFont"),Size.Empty,TextFormatFlags.NoPadding).Width<=countdownRing.Width-42,"maximum countdown fits independent timer ring interior");
                }
                clock.Reset("focus",25);
                clock.Start();timer.UpdateState(clock);Shot(timer,Path.Combine(root,"assets","timer-widget.png"));
                timer.Close();Assert(clock.Running,"closing timer widget does not stop shared clock");clock.Pause();
            }
            Console.WriteLine("WIDGET_TESTS_PASS assertions="+count);return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
