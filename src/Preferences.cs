using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Qing {
    public sealed class ClockSnapshot {
        public string Mode { get; set; }
        public int Minutes { get; set; }
        public bool Running { get; set; }
        public long DeadlineUtcTicks { get; set; }
        public long RemainingTicks { get; set; }
        public string SessionId { get; set; }
    }
    public sealed class UiPreferences {
        public int Version { get; set; }
        public bool DesktopEnabled { get; set; }
        public bool TimerVisible { get; set; }
        public bool TimerPinned { get; set; }
        public int DesktopX { get; set; }
        public int DesktopY { get; set; }
        public int TimerX { get; set; }
        public int TimerY { get; set; }
        public ClockSnapshot Clock { get; set; }
        public UiPreferences(){Version=1;TimerPinned=true;DesktopX=int.MinValue;DesktopY=int.MinValue;TimerX=int.MinValue;TimerY=int.MinValue;}
    }
    public sealed class PreferenceStore {
        readonly string path;
        public PreferenceStore(string directory){path=Path.Combine(directory,"ui.json");}
        public UiPreferences Load(){
            if(!File.Exists(path))return new UiPreferences();
            if(new FileInfo(path).Length>65536)throw new InvalidDataException("界面设置文件过大。");
            var value=new JavaScriptSerializer().Deserialize<UiPreferences>(File.ReadAllText(path,Encoding.UTF8));
            if(value==null||value.Version!=1)throw new InvalidDataException("不支持的界面设置版本。");
            ValidateClock(value.Clock);return value;
        }
        public static void ValidateClock(ClockSnapshot c){
            if(c==null)return;
            Guid id;
            if((c.Mode!="focus"&&c.Mode!="break"&&c.Mode!="countdown")||c.Minutes<1||c.Minutes>1440||c.RemainingTicks<0||c.RemainingTicks>TimeSpan.FromMinutes(c.Minutes).Ticks||c.DeadlineUtcTicks<0||c.DeadlineUtcTicks>DateTime.MaxValue.Ticks||!Guid.TryParse(c.SessionId,out id))throw new InvalidDataException("计时设置无效。");
            if(c.Running&&c.DeadlineUtcTicks>DateTime.UtcNow.AddMinutes(c.Minutes+1).Ticks)throw new InvalidDataException("计时结束时间超出允许范围。");
        }
        public void Save(UiPreferences value){
            ValidateClock(value.Clock);Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                byte[] bytes=new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(value));
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                if(File.Exists(path))File.Replace(temp,path,path+".bak",true);else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        public string PreserveInvalid(){string backup=path+".invalid-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");if(File.Exists(path))File.Copy(path,backup);return backup;}
    }
}
