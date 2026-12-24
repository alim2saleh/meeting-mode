using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using System.Management;using System.Runtime.InteropServices;using System.Text;using System.Threading;using Microsoft.Win32;

public class AppItem{public string Path,Name,Title;public List<int> Pids=new List<int>();public long MB;public bool Browser,Frozen;}

public static class Core{
 public static string Dir=DataDir();
 // Beside the program, or in the user's own folder when it is installed in Program Files.
 static string DataDir(){string d=System.IO.Path.GetDirectoryName(typeof(Core).Assembly.Location);
  if(!d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),StringComparison.OrdinalIgnoreCase))return d;
  d=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MeetingMode");Directory.CreateDirectory(d);return d;}
 static string StateFile{get{return System.IO.Path.Combine(Dir,"state.txt");}}
 public static readonly string[] Work={"ms-teams","outlook","olk","winword","excel","powerpnt","claude"};
 static readonly string[] Hidden={"explorer","textinputhost","applicationframehost","systemsettings","forticlient","phoneexperiencehost","shellexperiencehost","startmenuexperiencehost","searchhost","lockapp","taskmgr","meetingmode","microsoft.surface.brightnesscontrol","widgets","powershell","cmd","conhost","windowsterminal","qemu-system-x86_64","snippingtool","livecaptions"};
 static readonly string[] Browsers={"chrome","msedge"};

 delegate bool EnumProc(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc p,IntPtr l);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowTextW(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int i);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr p,IntPtr a,string c,string t);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint a,bool i,int p);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageNameW(IntPtr h,int f,StringBuilder s,ref int n);
 [DllImport("kernel32.dll")]static extern bool GetProcessTimes(IntPtr h,out long c,out long e,out long k,out long u);
 [DllImport("kernel32.dll")]static extern bool SetProcessInformation(IntPtr h,int c,ref Throttle t,int n);
 [DllImport("kernel32.dll")]static extern uint GetPriorityClass(IntPtr h);
 [DllImport("kernel32.dll")]static extern bool SetPriorityClass(IntPtr h,uint c);
 [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemStat m);
 [DllImport("psapi.dll")]static extern bool EmptyWorkingSet(IntPtr h);
 [DllImport("ntdll.dll")]static extern int NtSuspendProcess(IntPtr h);
 [DllImport("ntdll.dll")]static extern int NtResumeProcess(IntPtr h);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateToolhelp32Snapshot(uint f,uint p);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool Process32FirstW(IntPtr h,ref PE e);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool Process32NextW(IntPtr h,ref PE e);
 [StructLayout(LayoutKind.Sequential)]struct Throttle{public uint Ver,Ctl,State;}
 [StructLayout(LayoutKind.Sequential)]struct MemStat{public uint len,load;public ulong total,avail,a,b,c,d,e;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct PE{public uint size,usage,pid;public IntPtr heap;public uint mod,threads,ppid;public int pri;public uint flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string exe;}

 class Proc{public int Pid,Ppid;public string Exe,Path;public long Start,WS;}
 [DllImport("psapi.dll")]static extern bool GetProcessMemoryInfo(IntPtr h,ref PMC c,int n);
 [StructLayout(LayoutKind.Sequential)]struct PMC{public uint cb,faults;public UIntPtr peak,ws,a,b,c,d,e,f;}
 static Dictionary<int,Proc> Snap(){
  var r=new Dictionary<int,Proc>();var h=CreateToolhelp32Snapshot(2,0);var e=new PE();e.size=(uint)Marshal.SizeOf(typeof(PE));
  if(Process32FirstW(h,ref e))do{var p=new Proc{Pid=(int)e.pid,Ppid=(int)e.ppid,Exe=System.IO.Path.GetFileNameWithoutExtension(e.exe).ToLowerInvariant()};
   var o=OpenProcess(0x1000,false,p.Pid);if(o!=IntPtr.Zero){var s=new StringBuilder(1024);int n=1024;if(QueryFullProcessImageNameW(o,0,s,ref n))p.Path=s.ToString();long c,x,k,u;if(GetProcessTimes(o,out c,out x,out k,out u))p.Start=c;var mc=new PMC();mc.cb=(uint)Marshal.SizeOf(typeof(PMC));if(GetProcessMemoryInfo(o,ref mc,(int)mc.cb))p.WS=(long)mc.ws/1048576;CloseHandle(o);}
   r[p.Pid]=p;}while(Process32NextW(h,ref e));
  CloseHandle(h);return r;}
 static Proc Host(Dictionary<int,Proc> s,Proc p){for(int i=0;i<10&&p!=null&&p.Exe=="msedgewebview2";i++){Proc q;if(!s.TryGetValue(p.Ppid,out q)||q.Start>p.Start)return null;p=q;}return p;}

 public static long FreeMB(){var m=new MemStat();m.len=(uint)Marshal.SizeOf(typeof(MemStat));GlobalMemoryStatusEx(ref m);return(long)(m.avail/1048576);}

 public static List<AppItem> List(){
  var snap=Snap();var titles=new Dictionary<string,string>();
  EnumWindows((h,l)=>{if(!IsWindowVisible(h)||(GetWindowLong(h,-20)&0x80)!=0)return true;var t=new StringBuilder(200);GetWindowTextW(h,t,200);if(t.Length==0)return true;
   int pid;GetWindowThreadProcessId(h,out pid);Proc p;if(!snap.TryGetValue(pid,out p))return true;p=Host(snap,p);if(p==null||p.Path==null||Hidden.Contains(p.Exe)||p.Exe.StartsWith("bd"))return true;
   if(!titles.ContainsKey(p.Path))titles[p.Path]=t.ToString();return true;},IntPtr.Zero);
  var frozen=new HashSet<int>(State().Where(x=>x.Kind=='S').Select(x=>x.Pid));var win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
  var res=new List<AppItem>();
  foreach(var kv in titles){var a=new AppItem{Path=kv.Key,Title=kv.Value};var exe=System.IO.Path.GetFileNameWithoutExtension(kv.Key).ToLowerInvariant();a.Browser=Browsers.Contains(exe);
   var dir=System.IO.Path.GetDirectoryName(kv.Key)+"\\";bool own=!dir.StartsWith(win,StringComparison.OrdinalIgnoreCase);
   foreach(var p in snap.Values){if(p.Path==null)continue;var h=Host(snap,p);if(h==null||h.Path==null)continue;
    if(string.Equals(h.Path,kv.Key,StringComparison.OrdinalIgnoreCase)||(own&&!a.Browser&&h.Exe!=exe&&!titles.ContainsKey(h.Path)&&h.Path.StartsWith(dir,StringComparison.OrdinalIgnoreCase)))a.Pids.Add(p.Pid);}
   foreach(var id in a.Pids)a.MB+=snap[id].WS;
   a.Frozen=a.Pids.Any(frozen.Contains);a.Name=Nice(exe,kv.Key);res.Add(a);}
  return res.OrderByDescending(x=>x.MB).ToList();}
 public static bool IsWork(AppItem a){return Work.Contains(System.IO.Path.GetFileNameWithoutExtension(a.Path).ToLowerInvariant());}
 public static bool Ar=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ar";
 // Texts follow the display language of Windows: Arabic, or English for any other.
 public static string T(string ar,string en){return Ar?ar:en;}
 static string Nice(string exe,string path){switch(exe){case "chrome":return T("كروم","Chrome");case "msedge":return T("الإيدج","Edge");case "ms-teams":return "Teams";case "outlook":case "olk":return T("الأوتلوك","Outlook");case "winword":return T("الوورد","Word");case "excel":return T("الإكسل","Excel");case "powerpnt":return T("الباوربوينت","PowerPoint");case "whatsapp.root":return T("واتساب","WhatsApp");case "photos":return T("الصور","Photos");case "notepad":return T("المفكرة","Notepad");case "microsoft.notes":return "Sticky Notes";case "claude":return "Claude";}
  try{var d=FileVersionInfo.GetVersionInfo(path).FileDescription;if(!string.IsNullOrWhiteSpace(d))return d.Trim();}catch{}return System.IO.Path.GetFileNameWithoutExtension(path);}

 public class Rec{public char Kind;public int Pid;public long Start;public uint Pri;public string Path;}
 static readonly object L=new object();
 public static List<Rec> State(){lock(L){var r=new List<Rec>();if(File.Exists(StateFile))foreach(var s in File.ReadAllLines(StateFile)){var f=s.Split('\t');if(f.Length==5)try{r.Add(new Rec{Kind=f[0][0],Pid=int.Parse(f[1]),Start=long.Parse(f[2]),Pri=uint.Parse(f[3]),Path=f[4]});}catch{}}return r;}}
 static void Save(List<Rec> r){lock(L){if(r.Count==0){if(File.Exists(StateFile))File.Delete(StateFile);}else{var t=StateFile+".new";File.WriteAllLines(t,r.Select(x=>x.Kind+"\t"+x.Pid+"\t"+x.Start+"\t"+x.Pri+"\t"+x.Path));if(File.Exists(StateFile))File.Replace(t,StateFile,null);else File.Move(t,StateFile);}}}
 static long StartOf(IntPtr h){long c,e,k,u;return GetProcessTimes(h,out c,out e,out k,out u)?c:0;}

 public static int Freeze(AppItem a){
  var st=State();var have=new HashSet<int>(st.Select(x=>x.Pid));int bad=0;var add=new List<Rec>();
  HashSet<int> only=null;if(a.Browser){only=new HashSet<int>();try{using(var q=new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='"+System.IO.Path.GetFileName(a.Path)+"'"))foreach(ManagementObject m in q.Get())if((""+m["CommandLine"]).Contains("--type=renderer"))only.Add(Convert.ToInt32(m["ProcessId"]));}catch{}}
  foreach(var id in a.Pids){if(have.Contains(id)||(only!=null&&!only.Contains(id)))continue;var h=OpenProcess(0x1F00,false,id);if(h==IntPtr.Zero){bad++;continue;}
   add.Add(new Rec{Kind=a.Browser?'C':'S',Pid=id,Start=StartOf(h),Pri=GetPriorityClass(h),Path=a.Path});CloseHandle(h);}
  st.AddRange(add);Save(st);
  foreach(var r in add){var h=OpenProcess(0x1F00,false,r.Pid);if(h==IntPtr.Zero)continue;
   if(r.Kind=='S'){if(NtSuspendProcess(h)!=0)bad++;}else{SetPriorityClass(h,0x40);Eco(h,true);}
   EmptyWorkingSet(h);CloseHandle(h);}
  return bad;}
 static void Eco(IntPtr h,bool on){var t=new Throttle{Ver=1,Ctl=on?1u:0u,State=on?1u:0u};SetProcessInformation(h,4,ref t,Marshal.SizeOf(typeof(Throttle)));}
 public static int Thaw(string path){
  var keep=new List<Rec>();int bad=0;
  foreach(var r in State()){if(path!=null&&!string.Equals(r.Path,path,StringComparison.OrdinalIgnoreCase)){keep.Add(r);continue;}
   var h=OpenProcess(0x1F00,false,r.Pid);if(h==IntPtr.Zero)continue;
   if(StartOf(h)==r.Start){if(r.Kind=='S'){if(NtResumeProcess(h)!=0){bad++;keep.Add(r);}}else{Eco(h,false);if(r.Pri!=0)SetPriorityClass(h,r.Pri);}}CloseHandle(h);}
  Save(keep);return bad;}

 const string VD=@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
 static List<string> Desks(out string cur){cur="";var l=new List<string>();using(var k=Registry.CurrentUser.OpenSubKey(VD)){if(k==null)return l;var a=k.GetValue("VirtualDesktopIDs") as byte[];var c=k.GetValue("CurrentVirtualDesktop") as byte[];if(c!=null&&c.Length==16)cur=new Guid(c).ToString();if(a!=null)for(int i=0;i+16<=a.Length;i+=16)l.Add(new Guid(a.Skip(i).Take(16).ToArray()).ToString());}return l;}
 [StructLayout(LayoutKind.Sequential)]struct INP{public int type;public KI ki;}
 [StructLayout(LayoutKind.Sequential)]struct KI{public ushort vk,scan;public uint flags,time;public IntPtr extra;public int p1,p2;}
 [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint n,INP[] i,int size);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int k);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 static bool QuickSettingsInFront(){int p;GetWindowThreadProcessId(GetForegroundWindow(),out p);try{using(var q=Process.GetProcessById(p))return q.ProcessName.Equals("ShellHost",StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 // Quick Settings draws above every window, so close it (Esc) before showing our panel.
 public static void CloseQuickSettings(){if(!QuickSettingsInFront())return;SendInput(2,new[]{K(0x1B,0),K(0x1B,2)},Marshal.SizeOf(typeof(INP)));Wait(()=>!QuickSettingsInFront(),1000);}
 static INP K(int vk,uint f){var i=new INP{type=1};i.ki.vk=(ushort)vk;i.ki.flags=f;return i;}
 static void Keys(byte k){Wait(()=>{for(int v=8;v<255;v++)if(GetAsyncKeyState(v)<0)return false;return true;},3000);uint x=(k==0x25||k==0x27)?1u:0u;
  var a=new[]{K(0x5B,1),K(0x11,0),K(k,x),K(k,x|2),K(0x11,2),K(0x5B,3)};if(SendInput(6,a,Marshal.SizeOf(typeof(INP)))!=6)Log("SendInput failed "+Marshal.GetLastWin32Error());}
 static string DeskFile{get{return System.IO.Path.Combine(Dir,"desktop.txt");}}
 public static bool InMeeting{get{return File.Exists(DeskFile);}}
 static bool Wait(Func<bool> f,int ms){for(int i=0;i<ms/100;i++){if(f())return true;Thread.Sleep(100);}return f();}
 public static bool NewDesktop(){string cur,c2;var d=Desks(out cur);if(cur==""&&d.Count>0)cur=d[0];bool icons=IconsVisible();Keys(0x44);
  string mine=null;if(!Wait(()=>{string c;var n=Desks(out c);mine=n.FirstOrDefault(x=>!d.Contains(x));return mine!=null&&c==mine;},5000)&&mine==null)return false;
  Desks(out c2);File.WriteAllLines(DeskFile,new[]{cur,mine,icons?"1":"0"});if(icons)ToggleIcons();return true;}
 static bool Go(string id){string c;var d=Desks(out c);int t=d.IndexOf(id);if(t<0)return false;for(int i=0;i<20;i++){d=Desks(out c);int n=d.IndexOf(c);if(n==t)return true;if(n<0)return false;Keys(n<t?(byte)0x27:(byte)0x25);string was=c;Wait(()=>{string x;Desks(out x);return x!=was;},2000);}return false;}
 public static void EndDesktop(){if(!InMeeting)return;var f=File.ReadAllLines(DeskFile);string c;var d=Desks(out c);
  if(d.Contains(f[1])&&d.Count>1&&Go(f[1])){Thread.Sleep(300);Keys(0x73);Wait(()=>{string x;return !Desks(out x).Contains(f[1]);},4000);Thread.Sleep(300);}
  Go(f[0]);if(f[2]=="1"&&!IconsVisible())ToggleIcons();File.Delete(DeskFile);}
 static IntPtr DefView(){var v=FindWindowEx(FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Progman",null),IntPtr.Zero,"SHELLDLL_DefView",null);var w=IntPtr.Zero;while(v==IntPtr.Zero&&(w=FindWindowEx(IntPtr.Zero,w,"WorkerW",null))!=IntPtr.Zero)v=FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null);return v;}
 static bool IconsVisible(){var l=FindWindowEx(DefView(),IntPtr.Zero,"SysListView32",null);return l!=IntPtr.Zero&&(GetWindowLong(l,-16)&0x10000000)!=0;}
 static void ToggleIcons(){PostMessage(DefView(),0x111,(IntPtr)0x7402,IntPtr.Zero);Thread.Sleep(300);}

 public static void OpenBrowser(string exe){Process.Start(new ProcessStartInfo(exe,"--new-window"){UseShellExecute=true});}
 public static void Log(string s){try{File.AppendAllText(System.IO.Path.Combine(Dir,"log.txt"),DateTime.Now.ToString("dd-MM HH:mm:ss ")+s+"\r\n");}catch{}}
}
