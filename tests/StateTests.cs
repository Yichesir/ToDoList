using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Qing;

internal static class StateTests
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static int count;
    static T Field<T>(object obj,string name){return (T)obj.GetType().GetField(name,Private).GetValue(obj);}
    static void Set(object obj,string name,object value){obj.GetType().GetField(name,Private).SetValue(obj,value);}
    static object Invoke(object obj,string name,params object[] args){try{return obj.GetType().GetMethod(name,Private).Invoke(obj,args);}catch(TargetInvocationException ex){throw ex.InnerException??ex;}}
    static void Assert(bool condition,string title){if(!condition)throw new Exception("FAIL "+title);count++;Console.WriteLine("PASS "+title);}
    static void Pump(int ms){var until=DateTime.UtcNow.AddMilliseconds(ms);do{Application.DoEvents();Thread.Sleep(10);}while(DateTime.UtcNow<until);}
    static void Close(MainForm form){Invoke(form,"SavePreferences");Set(form,"exiting",true);form.Close();form.Dispose();Application.DoEvents();}
    [STAThread] static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string root=Path.GetFullPath(args[0]),data=Path.Combine(root,".build","state-tests","runs",Guid.NewGuid().ToString("N"));
            var store=new Store(data);var preferences=new PreferenceStore(data);long deadline;string session;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var form=new MainForm(store,data,false,signal))
            {
                form.Show();Pump(50);Invoke(form,"SetDesktopEnabled",true);Invoke(form,"SetTimerVisible",true);Invoke(form,"SetTimerPinned",true);Pump(50);
                var desktop=Field<DesktopWidget>(form,"desktopWidget");var timer=Field<TimerWidget>(form,"timerWidget");
                Assert(desktop!=null&&desktop.IsAttached,"MainForm enables real desktop-attached widget");Assert(timer!=null&&timer.Pinned,"MainForm enables pinned timer");
                var ui=preferences.Load();Assert(ui.DesktopEnabled&&ui.TimerVisible&&ui.TimerPinned,"component flags persist immediately");
                Invoke(form,"ToggleClock");var clock=Field<FocusClock>(form,"clock");session=clock.SessionId;deadline=clock.Snapshot().DeadlineUtcTicks;
                Invoke(form,"HideToTray");Pump(100);
                Assert(!form.Visible&&timer.Visible&&clock.Running,"independent timer remains active with hidden main window");
                Assert(Field<System.Windows.Forms.Timer>(form,"displayTimer").Enabled,"visible timer keeps display ticks while main is hidden");
                Invoke(form,"SetDesktopEnabled",false);Assert(Field<DesktopWidget>(form,"desktopWidget")==null&&clock.Running,"disabling desktop does not stop shared clock");
                Invoke(form,"SetTimerVisible",false);Assert(clock.Running&&!Field<System.Windows.Forms.Timer>(form,"displayTimer").Enabled,"closing timer preserves countdown and removes hidden display polling");
                Invoke(form,"SetDesktopEnabled",true);Invoke(form,"SetTimerVisible",true);Invoke(form,"SetTimerPinned",false);Invoke(form,"SetTimerPinned",true);
                var current=Field<UiPreferences>(form,"preferences");current.DesktopX=74;current.DesktopY=108;current.TimerX=470;current.TimerY=120;
                Close(form);ui=preferences.Load();Assert(ui.DesktopEnabled&&ui.TimerVisible&&ui.TimerPinned,"normal process shutdown preserves enabled component flags");Assert(ui.Clock.Running&&ui.Clock.SessionId==session&&ui.Clock.DeadlineUtcTicks==deadline,"saved clock preserves identity and absolute deadline");
            }
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var form=new MainForm(store,data,true,signal))
            {
                form.Show();Pump(100);var clock=Field<FocusClock>(form,"clock");var desktop=Field<DesktopWidget>(form,"desktopWidget");var timer=Field<TimerWidget>(form,"timerWidget");
                Assert(!form.Visible,"hidden restart keeps main window hidden");
                Assert(desktop!=null&&desktop.IsAttached,"restart restores actual desktop parent attachment");
                Assert(timer!=null&&timer.Visible&&timer.Pinned,"restart restores timer visibility and native pin state");
                Assert(clock.Running&&clock.SessionId==session&&clock.Snapshot().DeadlineUtcTicks==deadline,"restart resumes same countdown rather than a fresh session");
                Assert(desktop.DesktopLocation==new Point(74,108)&&timer.Location==new Point(470,120),"saved component positions restore");
                Invoke(form,"SetDesktopEnabled",false);Invoke(form,"SetTimerVisible",false);Invoke(form,"ResetClock");Close(form);
            }
            // A crash after the data transaction but before ui.json update must not count twice.
            string completed=Guid.NewGuid().ToString("N");store.Mutate(a=>{a.FocusSessions=7;a.FocusMinutes=175;a.LastFocusSessionId=completed;});
            var expired=new UiPreferences{Clock=new ClockSnapshot{Mode="focus",Minutes=25,Running=true,DeadlineUtcTicks=DateTime.UtcNow.AddSeconds(-1).Ticks,RemainingTicks=TimeSpan.FromMinutes(25).Ticks,SessionId=completed}};preferences.Save(expired);
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var form=new MainForm(store,data,true,signal))
            {
                form.Show();Pump(100);Assert(store.Read().FocusSessions==7&&store.Read().FocusMinutes==175,"restoring an already-committed completion does not count twice");Assert(!Field<FocusClock>(form,"clock").Running,"expired restored countdown settles once");Close(form);
            }
            var invalid=new ClockSnapshot{Mode="focus",Minutes=25,SessionId="invalid"};bool rejected=false;try{PreferenceStore.ValidateClock(invalid);}catch(InvalidDataException){rejected=true;}Assert(rejected,"invalid clock identity rejected");
            Assert(File.Exists(Path.Combine(data,"ui.json.bak")),"atomic preferences retain previous settings backup");
            Console.WriteLine("STATE_TESTS_PASS assertions="+count);return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
