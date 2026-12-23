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
  internal static void Open(Form owner,string title,Func<string> collect,Action extra=null,string extraLabel=null,Func<string,string> simplify=null,bool privateEndpoints=false) {
   using(var f=new Form {Text=title,Icon=Branding.AppIcon,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(720,480),MinimumSize=new Size(500,320),Font=owner.Font}) {
    var box=new TextBox {Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,Text="準備讀取資料…",BackColor=Color.White};
    string raw="",simple="";
    var mode=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};mode.Items.AddRange(new object[]{"簡易資訊（推薦）","AI／工程師完整報告"});mode.SelectedIndex=0;mode.Enabled=false;
    mode.SelectedIndexChanged+=delegate{box.WordWrap=mode.SelectedIndex==0;box.ScrollBars=mode.SelectedIndex==0?ScrollBars.Vertical:ScrollBars.Both;box.Text=mode.SelectedIndex==0?simple:raw;box.Select(0,0);};
    var bar=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=44,Padding=new Padding(4)};
    var refresh=new Button {Text="重新整理",Width=110,Height=30};
    var copy=new Button {Text="複製簡易資訊",Width=120,Height=30,Enabled=false};copy.Click+=delegate{Copy(simple);};
    var tech=new Button {Text="複製給 AI／工程師",Width=153,Height=30,Enabled=false};tech.Click+=delegate{if(!privateEndpoints||MessageBox.Show("完整報告包含本機及遠端 IP / 連接埠，確定複製？","隱私提醒",MessageBoxButtons.YesNo)==DialogResult.Yes)Copy(raw);};
    bar.Controls.AddRange(new Control[]{refresh,copy,tech});
    if(extra!=null){var button=new Button {Text=extraLabel,Width=165,Height=30};button.Click+=delegate{extra();};bar.Controls.Add(button);}
    f.Controls.Add(box);f.Controls.Add(mode);f.Controls.Add(bar);
    bool running=false;
    EventHandler load=async delegate {
     if(running)return; if(System.Threading.Interlocked.CompareExchange(ref busy,1,0)!=0){box.Text="另一個系統查詢尚未完成，請稍後重試。";return;} running=true;refresh.Enabled=false;copy.Enabled=false;tech.Enabled=false;mode.Enabled=false;box.Text="讀取中…";
     // Do not start another request if the underlying WMI provider is slow.
     try { var result=await Task.Run(collect); if(!f.IsDisposed){raw=result;simple=simplify==null?result:simplify(result);box.Text=mode.SelectedIndex==0?simple:raw;box.Select(0,0);copy.Enabled=true;tech.Enabled=true;mode.Enabled=true;} }
     catch {if(!f.IsDisposed)box.Text="無法讀取資料，請稍後再試。";}
     finally {System.Threading.Interlocked.Exchange(ref busy,0);running=false;if(!f.IsDisposed)refresh.Enabled=true;}
    };
    refresh.Click+=load;f.Shown+=load;
    f.ShowDialog(owner);
   }
  }
 }
 static class HardwareReport {
  internal static void Open(Form parent) { ReportWindow.Open(parent,"電腦硬體資訊",Collect,null,null,Simplify); }
  static readonly Dictionary<string,string> Titles=new Dictionary<string,string>{
   {"Manufacturer","品牌"},{"Model","型號"},{"TotalPhysicalMemory","總記憶體"},{"SystemType","系統類型"},{"Caption","作業系統"},{"Version","版本"},{"BuildNumber","組建"},{"OSArchitecture","架構"},{"Product","主機板型號"},{"SMBIOSBIOSVersion","BIOS 版本"},{"Name","名稱"},{"NumberOfCores","核心數"},{"NumberOfLogicalProcessors","執行緒數"},{"MaxClockSpeed","最高時脈 (MHz)"},{"SocketDesignation","CPU 插槽"},{"PartNumber","料號"},{"Capacity","容量"},{"Speed","標示速度"},{"ConfiguredClockSpeed","實際設定速度"},{"SMBIOSMemoryType","記憶體類型"},{"DeviceLocator","插槽位置"},{"MemoryDevices","記憶體插槽數"},{"MaxCapacity","韌體最大容量 (KB)"},{"MaxCapacityEx","韌體最大容量 (KB)"},{"DriverVersion","驅動版本"},{"InterfaceType","介面"},{"MediaType","媒體類型"},{"Size","容量"},{"FirmwareRevision","韌體版本"},{"FriendlyName","磁碟名稱"},{"BusType","連接介面"},{"HealthStatus","健康狀態"}};
  internal static string Simplify(string raw){
   var b=new StringBuilder("電腦硬體資訊\r\n可用插槽與相容性須另查原廠規格。\r\n");
   bool physical=false;
   foreach(var line in raw.Split('\n')){
    var l=line.Trim(); if(l.Length==0||l.StartsWith("WUMETAX")||l.StartsWith("請依上述"))continue;
    if(l.StartsWith("【")){physical=l.StartsWith("【實體磁碟");b.AppendLine();b.AppendLine(l.Replace("（容量以 bytes 顯示）",""));continue;}
    foreach(var seg in l.Split(new[]{" | "},StringSplitOptions.None)){
     int i=seg.IndexOf(": ");if(i<0){b.AppendLine(seg);continue;}
     string key=seg.Substring(0,i),value=seg.Substring(i+2),name;long n;
     if(!Titles.TryGetValue(key,out name))name=key;
     if(long.TryParse(value,out n)){
      if(key=="Size"||key=="Capacity"||key=="TotalPhysicalMemory")value=(n/1073741824d).ToString("0.##")+" GiB";
      else if(key=="MaxCapacity"||key=="MaxCapacityEx")value=(n/1048576d).ToString("0.##")+" GiB";
      else if(key=="SMBIOSMemoryType")value=n==26?"DDR4":n==34?"DDR5":n==24?"DDR3":"未辨識 ("+n+")";
      else if(key=="BusType")value=n==11?"SATA":n==17?"NVMe":n==7?"USB":n==8?"RAID":n==3?"ATA":"系統代碼 "+n;
      else if(key=="MediaType"&&physical)value=n==3?"HDD":n==4?"SSD":n==5?"SCM":"未知";
      else if(key=="HealthStatus"&&physical)value=n==0?"正常":n==1?"警告":n==2?"異常":"未知";
     }
     b.AppendLine(name+"："+value);
    }
   }
   return b.ToString();
  }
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
  internal static void Open(Form parent) {ReportWindow.Open(parent,"程序網路連線（非流量速率）",Collect,OpenResourceMonitor,"開啟 Windows 資源監視器",Simplify,true);}
  internal static string Simplify(string raw){
   var b=new StringBuilder("程序網路活動（依端點數排序，並非傳輸速度）\r\n\r\n此清單不顯示 IP / 連接埠。要查看哪個程式正在上傳或下載，請開啟 Windows 資源監視器的網路頁。\r\n\r\n");
   foreach(var line in raw.Split('\n')){var l=line.Trim();if(l.Contains(" (PID ")&&l.Contains(" 個端點"))b.AppendLine(l);else if(l.Contains("逾時")||l.Contains("未取得"))b.AppendLine(l);}
   return b.ToString();
  }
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
    if(!HardwareReport.Simplify("Capacity: 17179869184 | SMBIOSMemoryType: 26").Contains("16 GiB"))return 6;
    if(ProcessConnections.Simplify("chrome (PID 12) · 1 個端點\nTCP 192.168.0.1:1234 8.8.8.8:80 ESTABLISHED 12").Contains("192.168.0.1"))return 7;
    using(var panel=new CornerPanel(delegate{})){
     panel.Configure(true,false,100,false);panel.UpdateReadings("上傳 1.2 KB/s\n下載 3.4 MB/s","","");int small=panel.ClientSize.Height;
     panel.UpdateReadings("上傳 1.2 KB/s\n下載 3.4 MB/s","CPU 12%   記憶體 15.6 GB (49%)","今日 ↑ 143.4 MB   ↓ 2.0 GB");
     if(panel.ClientSize.Height<=small||panel.BackColor!=Color.White)return 8;
     foreach(Control c in panel.Controls)if(c.Bottom>panel.ClientSize.Height||c.Right>panel.ClientSize.Width)return 9;
     panel.Configure(true,true,100,true);if(panel.BackColor!=Color.FromArgb(36,39,46))return 10;
    }
    if(!MonitorForm.FormatRate(1000,2,true).Contains("8.0 Kbps"))return 11;
    if(!MonitorForm.FormatRate(1024,2,true).Contains("1.0 KB/s"))return 12;
    var dual=MonitorForm.ComposePanelRates(1024,2048,2,true,false,true,true).Split('\n');if(dual.Length!=2||!dual[0].Contains("↑ 1.0 KB/s    ↓ 2.0 KB/s")||!dual[1].Contains("↑ 8.2 Kbps    ↓ 16.4 Kbps"))return 13;
    return 0;
   }catch{return 5;}finally{try{Directory.Delete(root,true);}catch{}}
  }
 }
}
