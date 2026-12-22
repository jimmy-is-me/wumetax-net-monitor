using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WumetaxNetMonitor {
 static class Storage {
  internal static bool ValidSample(long before,long now,int interval,long oldUp,long up,long oldDown,long down) {
   return now>before && now-before<=Math.Max(15000,interval*3) && up>=oldUp && down>=oldDown;
  }
  internal static void AtomicLines(string path,string[] lines) {
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   string temp=path+".tmp";
   try { File.WriteAllLines(temp,lines,new UTF8Encoding(false)); if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path); }
   finally { if(File.Exists(temp)) File.Delete(temp); }
  }
  internal static IEnumerable<string> ReportFiles(string root) {
   var daily=Path.Combine(root,"daily");
   var files=Directory.Exists(daily)?Directory.GetFiles(daily,"*.txt",SearchOption.AllDirectories):new string[0];
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var f in files) {
    seen.Add(Path.GetFileName(Path.GetDirectoryName(f))+"/"+Path.GetFileName(f)); yield return f;
   }
   if(!Directory.Exists(root))yield break;
   foreach(var f in Directory.GetFiles(root,"*.txt")) {
    if(Path.GetFileName(f)=="settings.txt")continue;
    string date;
    try { using(var reader=new StreamReader(f)) date=reader.ReadLine(); } catch { continue; }
    if(!seen.Contains(date+"/"+Path.GetFileName(f)))yield return f;
   }
  }
  internal static string History(string root) {
   var rows=new List<string>();
   foreach(var f in ReportFiles(root))try {
    var a=File.ReadAllLines(f); long up,down;
    if(a.Length<4||!long.TryParse(a[2],out up)||!long.TryParse(a[3],out down))continue;
    var name=Encoding.UTF8.GetString(Convert.FromBase64String(a.Length>=5?a[4]:a[1]));
    rows.Add(a[0]+"  "+name+"  ↑ "+(up/1048576d).ToString("0.00")+" MB  ↓ "+(down/1048576d).ToString("0.00")+" MB");
   }catch{}
   return "各網卡及合計為不同觀測範圍，不應相加。\r\n舊版 history.csv 保留於資料夾，可透過原 CSV 匯出查閱。\r\n\r\n"+String.Join("\r\n",rows.OrderByDescending(x=>x).Take(300).ToArray());
  }
 }
 static class ReportWindow {
  internal static void Copy(string text) { try { if(!String.IsNullOrEmpty(text))Clipboard.SetText(text); }catch { MessageBox.Show("剪貼簿暫時忙碌，請稍後再試。"); } }
  static int busy;
  internal static void Open(Form owner,string title,Func<string> collect,Action extra=null,string extraLabel=null) {
   using(var f=new Form {Text=title,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(720,480),MinimumSize=new Size(500,320),Font=owner.Font}) {
    var box=new TextBox {Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,Text="準備讀取資料…"};
    var bar=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=44,Padding=new Padding(4)};
    var refresh=new Button {Text="重新整理",Width=110,Height=30};
    var copy=new Button {Text="複製報告",Width=110,Height=30,Enabled=false};copy.Click+=delegate{Copy(box.Text);};
    bar.Controls.AddRange(new Control[]{refresh,copy});
    if(extra!=null){var button=new Button {Text=extraLabel,Width=165,Height=30};button.Click+=delegate{extra();};bar.Controls.Add(button);}
    f.Controls.Add(box);f.Controls.Add(bar);
    bool running=false;
    EventHandler load=async delegate {
     if(running)return; if(System.Threading.Interlocked.CompareExchange(ref busy,1,0)!=0){box.Text="另一個系統查詢尚未完成，請稍後重試。";return;} running=true;refresh.Enabled=false;copy.Enabled=false;box.Text="讀取中…";
     // Do not start another request if the underlying WMI provider is slow.
     try { var result=await Task.Run(collect); if(!f.IsDisposed){box.Text=result;box.Select(0,0);copy.Enabled=true;} }
     catch {if(!f.IsDisposed)box.Text="無法讀取資料，請稍後再試。";}
     finally {System.Threading.Interlocked.Exchange(ref busy,0);running=false;if(!f.IsDisposed)refresh.Enabled=true;}
    };
    refresh.Click+=load;f.Shown+=load;
    f.ShowDialog(owner);
   }
  }
 }
 static class HardwareReport {
  internal static void Open(Form parent) { ReportWindow.Open(parent,"電腦資訊／複製給 AI",Collect); }
  static string TextValue(ManagementBaseObject obj,string field) {
   try { object v=obj[field]; if(v==null)return "未知"; var a=v as Array; if(a!=null)return String.Join(", ",a.Cast<object>().Select(x=>Convert.ToString(x)).ToArray());return Convert.ToString(v,CultureInfo.InvariantCulture); }catch{return "未知";}
  }
  static void Query(StringBuilder b,string heading,string scope,string table,string[] fields) {
   b.AppendLine("\r\n【"+heading+"】");
   try {
    var opt=new System.Management.EnumerationOptions {ReturnImmediately=true,Timeout=TimeSpan.FromSeconds(5)};
    using(var search=new ManagementObjectSearcher(new ManagementScope(scope),new ObjectQuery("SELECT "+String.Join(",",fields)+" FROM "+table),opt))
    using(var results=search.Get()) {
     int i=0;
     foreach(ManagementObject obj in results)using(obj) {
      if(++i>32){b.AppendLine("結果過多，僅列前 32 項");break;}
      b.AppendLine(String.Join(" | ",fields.Select(k=>k+": "+TextValue(obj,k)).ToArray()));
     }
     if(i==0)b.AppendLine("未偵測到資料");
    }
   }catch{b.AppendLine("系統未提供資料或權限不足");}
  }
  static string Collect() {
   const string cim=@"root\CIMV2"; var b=new StringBuilder();
   b.AppendLine("WUMETAX｜硬體升級 AI 報告（本機唯讀，不包含序號、UUID、IP、MAC、使用者名稱）");
   Query(b,"整機",cim,"Win32_ComputerSystem",new[]{"Manufacturer","Model","TotalPhysicalMemory","SystemType"});
   Query(b,"Windows",cim,"Win32_OperatingSystem",new[]{"Caption","Version","BuildNumber","OSArchitecture"});
   Query(b,"主機板",cim,"Win32_BaseBoard",new[]{"Manufacturer","Product","Version"});
   Query(b,"BIOS",cim,"Win32_BIOS",new[]{"Manufacturer","SMBIOSBIOSVersion"});
   Query(b,"CPU",cim,"Win32_Processor",new[]{"Name","NumberOfCores","NumberOfLogicalProcessors","MaxClockSpeed","SocketDesignation"});
   Query(b,"RAM（容量以 bytes 顯示）",cim,"Win32_PhysicalMemory",new[]{"Manufacturer","PartNumber","Capacity","Speed","ConfiguredClockSpeed","SMBIOSMemoryType","DeviceLocator"});
   Query(b,"RAM 插槽資訊（韌體回報）",cim,"Win32_PhysicalMemoryArray",new[]{"MemoryDevices","MaxCapacity","MaxCapacityEx"});
   Query(b,"顯示卡",cim,"Win32_VideoController",new[]{"Name","DriverVersion"});
   Query(b,"磁碟（介面可能經 RAID/USB 轉接）",cim,"Win32_DiskDrive",new[]{"Model","InterfaceType","MediaType","Size","FirmwareRevision"});
   Query(b,"實體磁碟（BusType: 11 SATA、17 NVMe、7 USB、8 RAID）",@"root\Microsoft\Windows\Storage","MSFT_PhysicalDisk",new[]{"FriendlyName","MediaType","BusType","Size","HealthStatus"});
   b.AppendLine("\r\n【需另行確認】空閒 M.2/SATA 插槽、PCIe 世代、M.2 長度、機殼空間與散熱。請依主機板或整機型號查閱原廠規格；不要由已安裝磁碟推論空閒插槽。");
   b.AppendLine("請依上述硬體資料評估 SSD/RAM 升級相容性，並列出必須向原廠確認的規格。");
   return b.ToString();
  }
 }
 static class ProcessConnections {
  internal static void Open(Form parent) {ReportWindow.Open(parent,"程序網路連線（非流量速率）",Collect,OpenResourceMonitor,"開啟 Windows 資源監視器");}
  static void OpenResourceMonitor(){try{Process.Start(Path.Combine(Environment.SystemDirectory,"resmon.exe"));}catch{MessageBox.Show("無法開啟 Windows 資源監視器。");}}
  static string Collect(){
   var b=new StringBuilder("TCP/UDP 連線快照（全部網卡）。連線存在不代表正在傳輸；以下不推算各程序的上下傳速率。\r\n如需查看即時程序傳送/接收 B/s，請開啟 Windows 資源監視器 → 網路。\r\n複製前注意端點 IP 可能含私人資訊。\r\n\r\n");
   var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"netstat.exe"),"-ano"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
   using(var p=Process.Start(start)){
    var read=p.StandardOutput.ReadToEndAsync();
    if(!p.WaitForExit(8000)){try{p.Kill();}catch{}return b+"讀取逾時，請重試。";}
    if(!read.Wait(2000))return b+"輸出讀取逾時。";
    var rows=new Dictionary<int,List<string>>();
    foreach(var line in read.Result.Split('\n')){
     var parts=line.Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
     int pid;if(parts.Length<4||!(parts[0]=="TCP"||parts[0]=="UDP")||!Int32.TryParse(parts[parts.Length-1],out pid))continue;
     List<string> list;if(!rows.TryGetValue(pid,out list)){list=new List<string>();rows.Add(pid,list);}list.Add(line.Trim());
    }
    foreach(var row in rows.OrderByDescending(x=>x.Value.Count).Take(200)){
     string name="未知";try{using(var process=Process.GetProcessById(row.Key))name=process.ProcessName;}catch{}
     b.AppendLine(name+" (PID "+row.Key+") · "+row.Value.Count+" 個端點");
     foreach(var line in row.Value.Take(20))b.AppendLine("  "+line);
    }
    if(rows.Count==0)b.AppendLine("未取得連線資料。");
   }
   return b.ToString();
  }
 }
 static class MonitorTests {
  internal static int Run(){
   string root=Path.Combine(Path.GetTempPath(),"WumetaxTest-"+Guid.NewGuid().ToString("N"));
   try{
    if(!Storage.ValidSample(1000,3000,2000,100,200,100,300))return 1;
    if(Storage.ValidSample(1000,90000,2000,100,200,100,300))return 2;
    if(Storage.ValidSample(1000,3000,2000,100,20,100,300))return 3;
    string p=Path.Combine(root,"daily","2026-12-23","test.txt");
    Storage.AtomicLines(p,new[]{"first"});Storage.AtomicLines(p,new[]{"second"});
    if(File.ReadAllText(p).Trim()!="second")return 4;
    return 0;
   }catch{return 5;}finally{try{Directory.Delete(root,true);}catch{}}
  }
 }
}
