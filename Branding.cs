using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Wumetax Net Monitor")]
[assembly: AssemblyCompany("WUMETAX / 末特數位科技有限公司")]
[assembly: AssemblyProduct("Wumetax Net Monitor")]
[assembly: AssemblyCopyright("Copyright © 2026 WUMETAX")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]
[assembly: AssemblyInformationalVersion("1.0.2")]

namespace WumetaxNetMonitor {
 static class Branding {
  internal static readonly Icon AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
  internal static string DataDirectory() {
   var folder=Path.GetDirectoryName(Application.ExecutablePath);
   if(File.Exists(Path.Combine(folder,"portable.flag")))return Path.Combine(folder,"WumetaxNetMonitor-data");
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WumetaxNetMonitor");
  }
  internal static void Launch(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show("無法開啟連結。");}}
  internal static LinkLabel Link(){
   var link=new LinkLabel{Text="Powered by Wumetax",TextAlign=ContentAlignment.MiddleCenter,LinkColor=Color.FromArgb(33,110,70),AutoSize=false};
   link.LinkClicked+=delegate{Launch("https://wumetax.com/");};return link;
  }
  internal static FlowLayoutPanel Options(TabPage page){
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(14)};page.Controls.Add(p);return p;
  }
  internal static CheckBox Check(FlowLayoutPanel p,string text,bool value){var c=new CheckBox{Text=text,Checked=value,AutoSize=true,Margin=new Padding(3,5,3,5)};p.Controls.Add(c);return c;}
  internal static NumericUpDown Number(FlowLayoutPanel p,string text,int min,int max,int value){
   var r=new FlowLayoutPanel{Width=475,Height=34,WrapContents=false};r.Controls.Add(new Label{Text=text,Width=245,TextAlign=ContentAlignment.MiddleLeft,Height=25});var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,Width=85};r.Controls.Add(n);p.Controls.Add(r);return n;
  }
  internal static Button ColorButton(FlowLayoutPanel p,string text,Color initial){
   var r=new FlowLayoutPanel{Width=475,Height=35};r.Controls.Add(new Label{Text=text,Width=245,Height=25,TextAlign=ContentAlignment.MiddleLeft});
   var c=new Button{Width=85,Height=25,BackColor=initial,UseVisualStyleBackColor=false};c.Click+=delegate{using(var d=new ColorDialog{Color=c.BackColor})if(d.ShowDialog()==DialogResult.OK)c.BackColor=d.Color;};r.Controls.Add(c);p.Controls.Add(r);return c;
  }
 }
}
