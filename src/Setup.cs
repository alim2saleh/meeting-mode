using System;using System.Diagnostics;using System.Drawing;using System.IO;using System.Linq;using System.Reflection;using System.Runtime.InteropServices;using System.Security.Cryptography;using System.Threading;using System.Windows.Forms;using Microsoft.Win32;
[assembly:AssemblyTitle("Meeting mode setup")][assembly:AssemblyProduct("Meeting mode")][assembly:AssemblyVersion("1.3.0.0")]
static class Setup{
 const string Ver="1.3",ModVer="1.0.16",Id="local@meeting-mode-tile",WindhawkSha="5116cc1703384aac88b8d7a3b57f172aea5da32b6df7355fb2f8247d23813c8f";
 const string ModKey=@"SOFTWARE\Windhawk\Engine\Mods\"+Id,OwnData=@"SOFTWARE\Windhawk\Engine\ModsWritable\"+Id,Uninst=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MeetingMode";
 static bool Ar=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ar";
 static string T(string ar,string en){return Ar?ar:en;}
 static readonly string PF=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Dir=Path.Combine(PF,"Meeting Mode"),Exe=Path.Combine(Dir,"MeetingMode.exe");
 static readonly string PD=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Windhawk"),Mods=Path.Combine(PD,@"Engine\Mods\64"),ModSrc=Path.Combine(PD,@"ModsSource\"+Id+".wh.cpp");
 static readonly string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),"Meeting mode.lnk");
 static RegistryKey HK(){return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);}
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool MoveFileEx(string a,string b,int f);

 static byte[] Res(string n){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(n))using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}}
 static void Put(string n,string path){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,Res(n));}
 static bool HasWindhawk(){using(var h=HK())using(var k=h.OpenSubKey(@"SOFTWARE\Windhawk\Engine"))return k!=null&&File.Exists(Path.Combine(PF,@"Windhawk\windhawk.exe"));}
 static int Build(){using(var h=HK())using(var k=h.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){int b;int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")),out b);return b;}}
 static void StopProgram(){foreach(var p in Process.GetProcessesByName("MeetingMode")){try{p.Kill();p.WaitForExit(4000);}catch{}}}
 // Programs stopped by a running meeting must be brought back before the program goes away.
 static bool InMeeting(){foreach(var p in Process.GetProcessesByName("MeetingMode")){try{var d=Path.GetDirectoryName(p.MainModule.FileName);if(File.Exists(Path.Combine(d,"state.txt")))return true;}catch{}}
  return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"MeetingMode\state.txt"));}

 public static string Install(Action<string> say){
  if(!Environment.Is64BitOperatingSystem||Build()<22000)return T("البرنامج محتاج ويندوز 11 (64 بت).","This needs Windows 11 (64-bit).");
  if(InMeeting())return T("في اجتماع شغال. اقفله الأول من البرنامج وبعدين سطّب.","A meeting is running. End it in the program first, then install.");
  if(!HasWindhawk()){
   say(T("بسطّب Windhawk من الإنترنت (ممكن ياخد كام دقيقة)...","Installing Windhawk from the internet (may take a few minutes)..."));
   string t=Path.Combine(Path.GetTempPath(),"mm-"+Guid.NewGuid().ToString("N"));var f=Path.Combine(t,"windhawk_setup.exe");
   try{Put("windhawk_setup.exe",f);string sum;using(var a=SHA256.Create())sum=BitConverter.ToString(a.ComputeHash(File.ReadAllBytes(f))).Replace("-","").ToLowerInvariant();
    if(sum!=WindhawkSha)return T("ملف التسطيب تالف. نزّله تاني.","This setup file is damaged. Get a new copy.");
    var p=Process.Start(new ProcessStartInfo(f,"/S"){UseShellExecute=false});
    if(!p.WaitForExit(900000))return T("Windhawk طوّل في التسطيب. جرّب تاني.","Windhawk took too long to install. Try again.");
    for(int i=0;i<60&&!HasWindhawk();i++)Thread.Sleep(500);
    if(!HasWindhawk())return T("Windhawk ما اتسطبش. اتأكد من الإنترنت وجرّب تاني.","Windhawk was not installed. Check the internet and try again.");
   }finally{try{Directory.Delete(t,true);}catch{}}
  }
  say(T("بسطّب Meeting mode...","Installing Meeting mode..."));
  StopProgram();
  Put("MeetingMode.exe",Exe);Put("tile.cpp",Path.Combine(Dir,@"source\meeting-mode-tile.wh.cpp"));Put("licenses.txt",Path.Combine(Dir,"licenses.txt"));
  var me=Assembly.GetExecutingAssembly().Location;var un=Path.Combine(Dir,"Uninstall.exe");if(!me.Equals(un,StringComparison.OrdinalIgnoreCase))File.Copy(me,un,true);
  foreach(var x in new[]{"libc++.whl","libunwind.whl","windhawk-mod-shim.dll"})if(!File.Exists(Path.Combine(Mods,x)))Put(x,Path.Combine(Mods,x));
  var name=Id+"_"+ModVer+"_"+new Random().Next(100000,999999)+".dll";Put("tile.dll",Path.Combine(Mods,name));Put("tile.cpp",ModSrc);
  using(var h=HK()){
   using(var s=h.CreateSubKey(ModKey+@"\Settings")){s.SetValue("programPath",Exe);if(s.GetValue("title")==null)s.SetValue("title","Meeting mode");s.SetValue("logTree",0,RegistryValueKind.DWord);}
   using(var k=h.CreateSubKey(ModKey)){
    foreach(var v in new[]{"Exclude","IncludeCustom","ExcludeCustom"})k.SetValue(v,"");
    k.SetValue("Include","ShellHost.exe");k.SetValue("Architecture","x86-64");k.SetValue("Version",ModVer);
    foreach(var v in new[]{"Disabled","LoggingEnabled","DebugLoggingEnabled","IncludeExcludeCustomOnly","PatternsMatchCriticalSystemProcesses"})k.SetValue(v,0,RegistryValueKind.DWord);
    k.SetValue("SettingsChangeTime",(int)((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds)&0x7fffffff,RegistryValueKind.DWord);k.SetValue("LibraryFileName",name);}
   using(var u=h.CreateSubKey(Uninst)){u.SetValue("DisplayName","Meeting mode");u.SetValue("DisplayVersion",Ver);u.SetValue("DisplayIcon",Exe);u.SetValue("InstallLocation",Dir);u.SetValue("UninstallString","\""+un+"\" /uninstall");u.SetValue("NoModify",1,RegistryValueKind.DWord);u.SetValue("NoRepair",1,RegistryValueKind.DWord);}
  }
  dynamic sh=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic l=sh.CreateShortcut(Link);l.TargetPath=Exe;l.WorkingDirectory=Dir;l.Save();
  Thread.Sleep(3000);OldDlls(name);return null;}

 static void OldDlls(string keep){if(!Directory.Exists(Mods))return;foreach(var f in Directory.GetFiles(Mods,Id+"_*.dll"))if(!Path.GetFileName(f).Equals(keep,StringComparison.OrdinalIgnoreCase)){try{File.Delete(f);}catch{MoveFileEx(f,null,4);}}}

 public static string Remove(Action<string> say){
  if(InMeeting())return T("في اجتماع شغال. اقفله الأول من البرنامج.","A meeting is running. End it in the program first.");
  say(T("بشيل Meeting mode...","Removing Meeting mode..."));StopProgram();
  using(var h=HK()){using(var k=h.OpenSubKey(ModKey,true))if(k!=null)k.SetValue("Disabled",1,RegistryValueKind.DWord);
   Thread.Sleep(4000);h.DeleteSubKeyTree(ModKey,false);h.DeleteSubKeyTree(OwnData,false);h.DeleteSubKeyTree(Uninst,false);}
  OldDlls("");try{File.Delete(ModSrc);}catch{}try{File.Delete(Link);}catch{}
  foreach(var f in new[]{Exe,Path.Combine(Dir,"licenses.txt"),Path.Combine(Dir,@"source\meeting-mode-tile.wh.cpp"),Path.Combine(Dir,"Uninstall.exe")}){try{File.Delete(f);}catch{MoveFileEx(f,null,4);}}
  foreach(var d in new[]{Path.Combine(Dir,"source"),Dir}){try{Directory.Delete(d,false);}catch{MoveFileEx(d,null,4);}}
  return null;}

 [STAThread]static int Main(string[] a){
  bool remove=a.Contains("/uninstall"),quiet=a.Contains("/S");
  if(quiet){string e;try{e=remove?Remove(x=>{}):Install(x=>{});}catch(Exception x){e=x.Message;}var o=a.FirstOrDefault(x=>x.StartsWith("/out:"));if(o!=null)File.WriteAllText(o.Substring(5),e??"ok");return e==null?0:1;}
  SetProcessDPIAware();Application.EnableVisualStyles();
  var pic=a.FirstOrDefault(x=>x.StartsWith("/shot:"));if(pic!=null){if(a.Contains("/ar"))Ar=true;using(var w=new Win(remove))w.Shot(pic.Substring(6));return 0;}
  Application.Run(new Win(remove));return 0;}

 class Win:Form{
  Label text;Button go,no;ProgressBar bar;bool done,busy;readonly bool remove;
  static readonly float K=Dpi();static float Dpi(){using(var g=Graphics.FromHwnd(IntPtr.Zero))return g.DpiX/96f;}static int S(int v){return (int)(v*K);}
  public Win(bool r){remove=r;AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(S(460),S(210));Font=new Font("Segoe UI",10);Text="Meeting mode";FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;StartPosition=FormStartPosition.CenterScreen;
   if(Ar){RightToLeft=RightToLeft.Yes;RightToLeftLayout=true;}try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
   text=new Label{Left=S(20),Top=S(18),Width=S(420),Height=S(108),Text=r?T("هنشيل Meeting mode والزرار بتاعه.\nبرنامج Windhawk هيفضل، وتقدر تشيله لوحده من Settings.","This removes Meeting mode and its button.\nWindhawk stays; you can remove it on its own from Settings."):T("هنسطّب Meeting mode ونحط زراره جنب الواي فاي والبلوتوث.\nالزرار محتاج برنامج مجاني اسمه Windhawk، ولو مش موجود هيتسطب معاه.","This installs Meeting mode and puts its button next to Wi-Fi and Bluetooth.\nThe button needs a free program called Windhawk, which is installed too if missing.")};
   bar=new ProgressBar{Left=S(20),Top=S(132),Width=S(420),Height=S(12),Style=ProgressBarStyle.Marquee,Visible=false};
   go=new Button{Left=S(220),Top=S(160),Width=S(110),Height=S(32),Text=r?T("شيل","Remove"):T("سطّب","Install")};no=new Button{Left=S(336),Top=S(160),Width=S(104),Height=S(32),Text=T("إلغاء","Cancel")};
   go.Click+=(s,e)=>{if(done)Close();else Run();};no.Click+=(s,e)=>Close();FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
   Controls.AddRange(new Control[]{text,bar,go,no});AcceptButton=go;}
  void Run(){busy=true;go.Enabled=no.Enabled=false;bar.Visible=true;
   var t=new Thread(()=>{string e;Action<string> say=x=>BeginInvoke((Action)(()=>text.Text=x));try{e=remove?Remove(say):Install(say);}catch(Exception x){e=x.Message;}
    BeginInvoke((Action)(()=>{busy=false;bar.Visible=false;go.Enabled=true;if(e==null){done=true;no.Visible=false;go.Text=T("تمام","Done");
      text.Text=remove?T("اتشال.","Removed."):T("اتسطب. افتح القايمة اللي فيها الواي فاي وهتلاقي زرار Meeting mode.\nأول مرة ممكن ياخد دقيقة والجهاز متوصل بالإنترنت.","Installed. Open the Wi-Fi and battery panel to find the Meeting mode button.\nThe first time it can take a minute, with the internet connected.");}
     else{no.Enabled=true;text.Text=e;go.Text=T("جرّب تاني","Try again");}}));});t.SetApartmentState(ApartmentState.STA);t.IsBackground=true;t.Start();}
  public void Shot(string f){Location=new Point(-5000,0);Show();Application.DoEvents();using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(f);}}
 }
}
