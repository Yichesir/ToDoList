using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Qing {
    static class Program {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static void Main(string[] args) {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            bool hidden = false;
            for (int i=0;i<args.Length;i++) {
                if(args[i]=="--data-dir" && i+1<args.Length) dataDir=Path.GetFullPath(args[++i]);
                else if(args[i]=="--hidden") hidden=true;
            }
            string key;
            using(var sha=SHA256.Create()) key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(dataDir).ToUpperInvariant()))).Replace("-", "").Substring(0,24);
            bool first;
            using(var single = new Mutex(true, "Local\\Qing.UI."+key, out first)) {
                if(!first) {
                    try { using(var ev=EventWaitHandle.OpenExisting("Local\\Qing.Show."+key)) ev.Set(); } catch { }
                    return;
                }
                using(var show = new EventWaitHandle(false, EventResetMode.AutoReset,"Local\\Qing.Show."+key)) {
                    try { Application.Run(new MainForm(new Store(dataDir), dataDir, hidden, show)); }
                    catch(Exception ex) { ModernMessage.Show(null,"无法启动", "数据未被清空。\n\n"+ex.Message,false); }
                }
            }
        }
    }
    // Absolute UTC deadlines remain correct after sleep; paused time never advances.
    public sealed class FocusClock : IDisposable {
        readonly SynchronizationContext context;
        System.Threading.Timer alarm;
        DateTime deadline;
        TimeSpan remaining;
        public event Action Finished;
        public bool Running { get; private set; }
        public int DurationMinutes { get; private set; }
        public string Mode { get; private set; }
        public string SessionId { get; private set; }
        public TimeSpan Remaining { get { return Running ? TimeSpan.FromTicks(Math.Max(0,(deadline-DateTime.UtcNow).Ticks)) : remaining; } }
        public FocusClock(SynchronizationContext ctx) { context=ctx; Reset("focus",25); }
        public void Reset(string mode,int minutes) { StopAlarm(); Running=false; Mode=mode; DurationMinutes=minutes; remaining=TimeSpan.FromMinutes(minutes);SessionId=Guid.NewGuid().ToString("N"); }
        public void Start() { if(Running)return; if(remaining<=TimeSpan.Zero){remaining=TimeSpan.FromMinutes(DurationMinutes);SessionId=Guid.NewGuid().ToString("N");} deadline=DateTime.UtcNow+remaining; Running=true; Arm(); }
        public ClockSnapshot Snapshot(){return new ClockSnapshot{Mode=Mode,Minutes=DurationMinutes,Running=Running,RemainingTicks=Remaining.Ticks,DeadlineUtcTicks=deadline.Ticks,SessionId=SessionId};}
        public void Restore(ClockSnapshot value){if(value==null)return;PreferenceStore.ValidateClock(value);StopAlarm();Mode=value.Mode;DurationMinutes=value.Minutes;SessionId=value.SessionId;remaining=TimeSpan.FromTicks(value.RemainingTicks);deadline=new DateTime(value.DeadlineUtcTicks,DateTimeKind.Utc);Running=value.Running;if(Running)Arm();}
        void Arm() { StopAlarm(); alarm=new System.Threading.Timer(delegate { context.Post(delegate { Check(); if(Running)Arm(); }, null); },null,Math.Max(1,(long)Remaining.TotalMilliseconds),Timeout.Infinite); }
        public void Check() { if(!Running||Remaining>TimeSpan.Zero)return; Running=false; remaining=TimeSpan.Zero; StopAlarm(); if(Finished!=null)Finished(); }
        public void Pause() { Check(); if(!Running)return; remaining=Remaining; Running=false; StopAlarm(); }
        void StopAlarm() { if(alarm!=null){alarm.Dispose();alarm=null;} }
        public void Dispose() { StopAlarm(); }
    }
}
