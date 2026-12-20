using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Reflection;
using Forms=System.Windows.Forms;

partial class PanelApp {
 readonly string root,config;
 readonly Window w;
 readonly ListBox profiles,history;
 readonly CheckBox hide;
 readonly Button power,undo;
 readonly List<string> names;
 bool archive;
 readonly List<Record> records=new List<Record>();
 Process owned;
 string running,saved;
 bool savedHide,loading,quitting;
 Forms.NotifyIcon tray;
 Forms.ToolStripItem toggle;
 readonly DispatcherTimer timer=new DispatcherTimer();
 class Record {public string Name,Date; public int Ok,Err,Skip,Ping,Fail;}
 T Ui<T>(string id) where T:class {return (T)w.FindName(id);}
 TextBlock Label(string id){return Ui<TextBlock>(id);}
 Button Btn(string id){return Ui<Button>(id);}
 string Selected {get{return profiles.SelectedIndex<0?null:names[profiles.SelectedIndex];}}
 string PathOf(string path){return Path.Combine(root,path);}
 void Note(string s){Label("note").Text=s;Label("note").ToolTip=s;}
 void Error(Exception e){Notice(w,e.Message,"Ошибка");}
 static string Original(string s){return s=="general"?"Основной":Regex.Replace(s,@"^general \((.+)\)$","$1");}
 static readonly Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
 static Brush Color(string s){
  s=Tint(s);Brush b;
  if(!brushes.TryGetValue(s,out b)){
   b=(Brush)new BrushConverter().ConvertFromString(s);b.Freeze();brushes.Add(s,b);
  }
  return b;
 }
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 static void Dark(Window window){
  window.SourceInitialized+=delegate{
   var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
   int on=light?0:1;
   if(DwmSetWindowAttribute(handle,20,ref on,4)!=0)DwmSetWindowAttribute(handle,19,ref on,4);
  };
 }
 PanelApp(string dir,string file) {
  root=dir;config=file;ReadAppearance();Discover();
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))
  using(var reader=new StreamReader(stream))w=(Window)XamlReader.Parse(Regex.Replace(reader.ReadToEnd(),"#[a-fA-F0-9]{6}",m=>Tint(m.Value)));
  Dark(w);profiles=Ui<ListBox>("profiles");history=Ui<ListBox>("history");hide=Ui<CheckBox>("hide");
  power=Btn("power");undo=Btn("undo");
  ReadEngine();names=EngineNames(modern).ToList();
  if(names.Count==0) throw new Exception("Поместите программу рядом с general.bat.");

  Label("count").Text=names.Count.ToString();
  profiles.SelectionChanged+=delegate{Label("chosen").Text="Профиль  ·  "+Short(Selected??"general");ShowHistory();Dirty();if(owned==null)power.CommandParameter=Short(Selected??"general");};
  hide.Click+=delegate{Dirty();};
  monitor.Tick+=async delegate{await MeasureGame();};
  Shell();
  Btn("settings").Click+=delegate{SettingsWindow();};

  Btn("compare").Click+=delegate{if(!Btn("compare").IsEnabled)return;if(trace!=null){Notice(w,"Остановите игровые замеры перед сравнением профилей.");return;}CompareWindow();};
  Btn("happ").Click+=delegate{Switch(true);};
  power.Click+=delegate{Toggle();};
  Btn("save").Click+=delegate{try{Save();}catch(Exception e){Error(e);}};
  undo.Click+=delegate{try{Restore();}catch(Exception e){Error(e);}};
  Btn("source").Click+=delegate{archive=!archive;ReadHistory();};
  Btn("refresh").Click+=delegate{ReadHistory();};
  Btn("telegram").Click+=async delegate{
   Btn("telegram").IsEnabled=false;
   try{await VerifyLaunch("utils");DesktopShell().ShellExecute(Path.Combine(root,"utils","TelegramPanel.exe"),"",Path.Combine(root,"utils"),"open",1);}
   catch(Exception e){Notice(w,e.Message,"Telegram");}finally{Btn("telegram").IsEnabled=true;}
  };
  Btn("probe").Click+=async delegate{await Probe();};
  ProfileControls();Cleanup();Load();ReadHistory();w.Loaded+=delegate{Reveal();Update();};
 }
 void Reveal(){
  profiles.UpdateLayout();
  var item=profiles.ItemContainerGenerator.ContainerFromIndex(profiles.SelectedIndex) as ListBoxItem;
  if(item!=null)item.BringIntoView();
 }
 void Dirty(){
  if(loading)return;
  Btn("save").IsEnabled=Selected!=saved || hide.IsChecked!=savedHide;
  undo.IsEnabled=File.Exists(ProfileSettings+".bak");
  Note(Btn("save").IsEnabled?"Есть изменения. Выбранный профиль применяется при следующем запуске.":"Профиль для запуска  ·  "+Short(saved));
 }
 string[] Settings(string file){
  var lines=File.ReadAllLines(file);
  if(lines.Length!=2 || !names.Contains(lines[0]) || (lines[1]!="1" && lines[1]!="0"))
   throw new Exception("Настройки повреждены или профиль отсутствует.");
  return lines;
 }
 void Load(){
  var original=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret","zapret-discord-youtube","") as string;
  saved=names.Contains(original)?original:names[0];savedHide=true;
  string warning=null;
  string loadFrom=modern&&!File.Exists(ProfileSettings)?config:ProfileSettings;
  if(File.Exists(loadFrom)){
   try{var lines=Settings(loadFrom);saved=lines[0];savedHide=lines[1]=="1";}
   catch(Exception e){warning=e.Message;}
  }
  names.Remove(saved);names.Insert(0,saved);
  originalOrder=names.ToArray();
  try{ReadLibrary();}catch(Exception e){warning=e.Message;}
  hide.IsChecked=savedHide;Populate(saved);
  if(warning!=null)Note(warning);
 }
 void Save(){
  if(Selected==null)return;
  Directory.CreateDirectory(Path.GetDirectoryName(ProfileSettings));
  if(!File.Exists(ProfileSettings))File.WriteAllLines(ProfileSettings,new[]{saved,savedHide?"1":"0"});
  if(Selected!=saved || hide.IsChecked!=savedHide){
   string temp=ProfileSettings+"."+Guid.NewGuid()+".tmp";
   try{
    File.WriteAllLines(temp,new[]{Selected,hide.IsChecked==true?"1":"0"});
    File.Replace(temp,ProfileSettings,ProfileSettings+".bak");
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  saved=Selected;savedHide=hide.IsChecked==true;Dirty();ShowSuggestion();
 }
 void Restore(){
  var lines=Settings(ProfileSettings+".bak");
  profiles.SelectedIndex=names.IndexOf(lines[0]);hide.IsChecked=lines[1]=="1";Save();profiles.ScrollIntoView(profiles.SelectedItem);
  Note("Восстановлены профиль и режим сворачивания. Работающий процесс не изменён.");
 }
 void ReadHistory(){
  UpdateSuggestions();records.Clear();
  try{
   if(!archive){
    foreach(string file in Reports().Where(p=>File.GetLastWriteTimeUtc(p)>DateTime.UtcNow.AddHours(-48)).OrderByDescending(p=>p).Take(100)){
     string when=File.GetLastWriteTime(file).ToString("dd.MM.yy HH:mm");
     foreach(var score in ReadScores(file)){
      records.Add(new Record{Name=score.Name,Date=when,Ok=score.Ok,Err=8-score.Ok,Skip=score.Discord,Ping=score.Youtube,Fail=score.Failed?1:0});
     }
    }
    ShowHistory();return;
   }
   var pattern=new Regex(@"^(general.*?)\.bat\s*:\s*HTTP OK:\s*(\d+), ERR:\s*(\d+), UNSUP:\s*(\d+), Ping OK:\s*(\d+), Fail:\s*(\d+)");
   foreach(string f in Directory.GetFiles(EnginePath("utils"),"test_results_*.txt",SearchOption.AllDirectories).OrderByDescending(x=>x).Take(100)){
    DateTime date;
    if(!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f).Substring(13),"yyyy-MM-dd_HH-mm-ss",null,System.Globalization.DateTimeStyles.None,out date)) continue;
    foreach(var line in File.ReadLines(f)){
     var m=pattern.Match(line);if(!m.Success)continue;
     var g=m.Groups;
     records.Add(new Record{Name=g[1].Value,Date=date.ToString("dd.MM.yy HH:mm"),Ok=int.Parse(g[2].Value),Err=int.Parse(g[3].Value),Skip=int.Parse(g[4].Value),Ping=int.Parse(g[5].Value),Fail=int.Parse(g[6].Value)});
    }
   }
  }catch(Exception e){Note(e.Message);}
  ShowHistory();
 }
 void ShowHistory(){
  history.Items.Clear();
  var rows=records.Where(x=>x.Name==Selected).ToList();
  Label("origin").Text=archive?"Архив service.bat  ·  до 100 тестов":"Панель  ·  последние 48 ч  ·  до 100 тестов";
  Btn("source").Content=archive?"Тесты панели":"Архив service.bat";
  Label("col3").Text=archive?"Пропуск":"Discord";
  Label("col4").Text=archive?"Ping OK":"YouTube";
  foreach(var r in rows)history.Items.Add(new {r.Date,r.Ok,r.Err,Skip=archive?r.Skip.ToString():r.Fail>0?"Сбой":r.Skip+"/4",Ping=archive?r.Ping+"/"+(r.Ping+r.Fail):r.Fail>0?"Сбой":r.Ping+"/4"});
  int ok=rows.Sum(x=>x.Ok),all=ok+rows.Sum(x=>x.Err);
  double ratio=all==0?0:(double)ok/all;
  Label("stats").Text=Short(Selected??"")+"   ·   "+(all==0?"Пока нет тестов":String.Format("Успешных запросов  {0} из {1}",ok,all));
  Label("ratio").Text=all==0?"—":ratio.ToString("P0");
  Ui<Border>("meter").RenderTransform=new ScaleTransform(ratio,1);
 }
 string Arguments(string name){
  if(!names.Contains(name))throw new Exception("Выберите профиль.");
  string tcp="12",udp="12",flag=EnginePath(@"utils\game_filter.enabled");
  if(File.Exists(flag)){
   var lines=File.ReadAllLines(flag);
   string mode=lines.Select(x=>x.Trim().ToLowerInvariant()).FirstOrDefault(x=>x.StartsWith("mode=")||x=="all"||x=="tcp"||x=="udp")??"disabled";
   mode=mode.Replace("mode=","");
   if(mode=="all"||mode=="tcp")tcp=Ports(lines,"tcp");
   if(mode=="all"||mode=="udp")udp=Ports(lines,"udp");
  }
  var script=modern?VerifiedLines(name+".bat"):File.ReadAllLines(EnginePath(name+".bat"));
  string marker="\"%BIN%"+EngineExe+"\"";
  int i=Array.FindIndex(script,x=>x.StartsWith("start ")&&x.Contains(marker));
  if(i<0)throw new Exception("Не найден запуск "+EngineExe+" в "+name);
  var parts=new List<string>();bool complete=false;
  for(;i<script.Length;i++){
   string line=script[i].Trim();if(line=="")continue;
   if(parts.Count==0)line=line.Substring(line.IndexOf(marker,StringComparison.Ordinal)+marker.Length).Trim();
   if(!line.StartsWith("--")&&!(modern&&line.StartsWith("%YoutubeWSProfile%")))throw new Exception("Неизвестный формат профиля "+name);
   parts.Add(line.TrimEnd('^',' '));
   if(!line.EndsWith("^")){complete=true;break;}
  }
  string args=String.Join(" ",parts).Replace("^!","!").Replace("%GameFilterTCP%",tcp).Replace("%GameFilterUDP%",udp);
  if(modern)args=ExpandWS(args);
  args=args.Replace("%BIN%",@".\").Replace("%LISTS%",@"..\lists\").Replace("%LUA%",@"..\lua\");
  if(!complete||args.Contains("%")||!args.StartsWith(modern?"--wf-tcp-out=":"--wf-tcp=")||args.EndsWith("--new"))throw new Exception("Неполный профиль "+name);
  foreach(Match m in Regex.Matches(args,@"(?:=@?|:)""([^""]+)""")){
   string path=m.Groups[1].Value;if(!path.Contains(@"\")&&!path.Contains("/"))continue;
   if(!File.Exists(Path.Combine(EngineBin,path)))throw new Exception("Нет файла "+path);
  }
  return args;
 }
 static string Ports(string[] lines,string key){
  var line=lines.FirstOrDefault(x=>x.StartsWith(key+"=",StringComparison.OrdinalIgnoreCase));
  if(line==null)return "1024-65535";
  string value=line.Substring(4).Trim();
  if(!Regex.IsMatch(value,@"^\d{1,5}(-\d{1,5})?(,\d{1,5}(-\d{1,5})?)*$"))throw new Exception("Проверьте порты "+key);
  foreach(var token in value.Split(',')){
   int[] p=token.Split('-').Select(int.Parse).ToArray();
   if(p[0]<1||p.Last()>65535||p[0]>p.Last())throw new Exception("Недопустимый диапазон "+token);
  }
  return value;
 }
 void StartProcess(string exe,string args,string folder){
  owned=Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true});
 }
 void Stop(){
  if(owned==null)return;
  if(!owned.HasExited){owned.Kill();if(!owned.WaitForExit(2000))throw new Exception("Процесс ещё завершается.");}
  owned.Dispose();owned=null;
 }
 static bool External(){
  foreach(string exe in new[]{"winws","winws2"}){
   var ps=Process.GetProcessesByName(exe);foreach(var p in ps)p.Dispose();if(ps.Length>0)return true;
  }
  return false;
 }
 async void Update(){
  Schedule();
  if(changingEngine||switching||comparing||recovering||closed)return;
  int ticket=++revision;
  try{
   var state=await Inspect();
   if(ticket!=revision||closed||switching||comparing)return;
   if(current==null||current.Vpn!=state.Vpn||current.External!=state.External)Log("state vpn="+state.Vpn+" winws="+state.External+" owned="+(owned!=null));
   TrackNetwork(state);current=state;
   Label("net").Text=state.Network;Label("net").ToolTip=state.Network;
  }catch(Exception e){
   if(ticket!=revision||closed)return;
   current=null;Note(e.Message);Log("poll "+e.GetType().Name);
  }
  if(!switching && owned!=null && owned.HasExited){
   string reason=EngineExe+" завершился. Код "+owned.ExitCode+". Проверьте драйвер и профиль.";
   owned.Dispose();owned=null;Note(reason);
   if(!w.IsVisible)tray.ShowBalloonTip(4000,"Zapret",reason,Forms.ToolTipIcon.Warning);
  }
  Modes();TrackAi();
 }
 static string Check(string host){
  try{
   var sw=Stopwatch.StartNew();
   var req=(HttpWebRequest)WebRequest.Create("https://"+host+"/");
   req.Method="HEAD";req.Timeout=6000;req.ReadWriteTimeout=6000;req.AllowAutoRedirect=false;
   using(var resp=(HttpWebResponse)req.GetResponse())return "HTTP "+(int)resp.StatusCode+"  ·  "+sw.ElapsedMilliseconds+" мс";
  }catch(WebException e){
   using(var resp=e.Response as HttpWebResponse)return resp==null?"Нет ответа":"HTTP "+(int)resp.StatusCode;
  }catch{return "Ошибка проверки";}
 }
 async Task Probe(){
  probing=true;
  try{
  Modes();
  Label("probeInfo").Text="Проверяем доступность…";
  var services=new[]{"discord","youtube","chatgpt","telegramStatus"};
  var hosts=new[]{"discord.com","www.youtube.com","chatgpt.com","telegram.org"};
  var results=await Bounded(Task.WhenAll(hosts.Select(host=>Task.Run(()=>Check(host)))),10000);
  for(int i=0;i<services.Length;i++){
   var l=Label(services[i]);l.Text=results[i];l.ToolTip=hosts[i]+"  ·  "+results[i];
   l.Foreground=Color(results[i].StartsWith("HTTP 2")?"#65E1C1":"#FFCA80");
  }
  Label("probeInfo").Text=DateTime.Now.ToString("HH:mm:ss")+"   ·   HTTPS через текущую сеть   ·   голос и видео не проверялись";
  }catch(Exception e){Label("probeInfo").Text="Проверка не завершена. Повторите позже.";Log("probe "+e.GetType().Name);}
  finally{probing=false;if(!closed)Modes();}
 }
 void Schedule(){
  var next=TimeSpan.FromSeconds(owned!=null||switching||relay!=null||aiPaused?2:w.IsVisible&&w.WindowState!=WindowState.Minimized?4:60);
  if(timer.Interval!=next)timer.Interval=next;
 }
 void OnTrayLoaded(object sender,RoutedEventArgs e){w.Loaded-=OnTrayLoaded;w.Dispatcher.BeginInvoke(new Action(()=>{w.Hide();w.ShowInTaskbar=true;}));}
 void Show(){w.Show();w.WindowState=WindowState.Normal;w.Activate();if(!comparing)Update();}
 void Run(){
  var app=Application.Current;
  tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Visible=true};
  var menu=new Forms.ContextMenuStrip();
  menu.Items.Add("Открыть Zapret",null,delegate{Show();});
  toggle=menu.Items.Add("Запустить",null,delegate{if(aiBox!=null)Navigate("home");Toggle();});
  menu.Items.Add("Выход",null,delegate{quitting=true;w.Close();});
  happMenu=new Forms.ToolStripMenuItem("Happ",null,delegate{if(aiBox!=null)Navigate("home");Switch(true);});menu.Items.Insert(2,happMenu);
  var quick=new Forms.ToolStripMenuItem("Избранные профили");
  menu.Items.Insert(3,quick);
  menu.Items.Insert(4,new Forms.ToolStripMenuItem("Мониторинг сети",null,delegate{Show();Navigate("network");}));
  menu.Items.Insert(5,new Forms.ToolStripMenuItem("Настройки Happ",null,delegate{Show();Navigate("preferences");SettingsWindow();}));
  menu.Items.Insert(5,new Forms.ToolStripMenuItem("AI DNS и диагностика",null,delegate{Show();Navigate("ai");}));
  menu.Opening+=delegate{
   if(!comparing)Update();
   while(quick.DropDownItems.Count>0){var old=quick.DropDownItems[0];quick.DropDownItems.RemoveAt(0);old.Dispose();}
   foreach(string key in names.Where(n=>favorites.Contains(n))){
    var profile=key;
    var pick=new Forms.ToolStripMenuItem(Short(profile).Replace("&","&&"));
    pick.Checked=Selected==profile;
    pick.Click+=delegate{
     if(comparing||switching||recovering||aiBusy||dialog!=null)return;
     profiles.SelectedIndex=names.IndexOf(profile);Reveal();Show();
     Note("Выбран профиль "+Short(profile)+". Применится при следующем запуске.");
    };
    quick.DropDownItems.Add(pick);
   }
   quick.Enabled=quick.DropDownItems.Count>0&&!switching&&!comparing&&dialog==null;
  };
  tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{Show();};
  w.Closing+=(s,e)=>{if(changingEngine||switching||aiBusy||recovering){e.Cancel=true;quitting=false;return;}
   if(comparing){e.Cancel=true;quitting=false;cancellation.Cancel();return;}
   if(!quitting && hide.IsChecked==true){e.Cancel=true;w.Hide();tray.ShowBalloonTip(2000,"Zapret","Панель доступна в трее. Двойной щелчок открывает окно.",Forms.ToolTipIcon.Info);return;}
   if(policy!=null){e.Cancel=true;ExitAi();return;}
   try{Stop();}catch(Exception ex){Error(ex);e.Cancel=true;quitting=false;return;}
   if(leaveAi!=null)leaveAi();
   closed=true;if(networkView!=null)networkView.Close();if(games!=null)games.Close();timer.Stop();tray.Dispose();menu.Dispose();
  };
  w.IsVisibleChanged+=delegate{Schedule();if(networkView!=null)networkView.Resume();};
  w.StateChanged+=delegate{Schedule();if(networkView!=null)networkView.Resume();if(w.WindowState!=WindowState.Minimized&&!comparing)Update();};
  timer.Tick+=delegate{
   Cleanup();
   Update();
   Schedule();
  };
  AiStatus(aiInfo);
  if(File.Exists(AiMarker)){aiDirty=true;if(Admin())w.Loaded+=async delegate{await ChangeAi(null,null);};else AiStatus("Откройте AI DNS для восстановления правил.");}
  DesktopEvents();WatchUi();Log("startup");Modes();Schedule();timer.Start();
  if(Environment.GetCommandLineArgs().Skip(1).Any(a=>a=="--tray")){
   w.WindowState=WindowState.Minimized;w.ShowInTaskbar=false;
 

   w.Loaded+=OnTrayLoaded;
  }
  app.Run(w);
 }
 [STAThread] static int Main(string[] args){
  if(args.Length==1&&args[0]=="--test-doh"&&Assembly.GetExecutingAssembly().GetName().Name=="CheckPanel")return TestDoh();
  bool checkBuild=Assembly.GetExecutingAssembly().GetName().Name=="CheckPanel";
  if(checkBuild&&args.Length==1&&args[0]=="--verify-engines"){
   try{
    new Application();
    string dir=Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).FullName;
    var checker=new PanelApp(dir,Path.Combine(Path.GetTempPath(),"ZapretPanelCheck-"+Guid.NewGuid(),"test.ini"));
    if(!Admin()||checker.VerifyFiles("")!="")return 2;
    checker.TestEngines(true);return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
  bool smoke=checkBuild&&args.Length==2&&args[0]=="--smoke";
  bool test=smoke||args.Length==2&&args[0]=="--test"&&checkBuild;
  try{
   using(var mutex=new Mutex(true,@"Local\ZapretPanelDS20"+(test?"Test":""),out created)){
    bool resume=args.Length==2&&args[0]=="--resume"&&Admin();
    if(!created&&resume){try{created=mutex.WaitOne(8000);}catch(AbandonedMutexException){created=true;}}
    if(!created){Notice(null,"Панель уже открыта. Проверьте системный трей.");return 0;}
    new Application();
    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    if(checkBuild&&args.Length==1&&args[0]=="--test-providers"){
     var ratings=Task.Run(async ()=>await Task.WhenAll(dnsUrls.Select((u,n)=>ProbeProvider(n,"example.org")))).GetAwaiter().GetResult();
     foreach(var row in ratings)Console.WriteLine(row.Description());return PickProvider(ratings)==null?1:0;
    }
    if(checkBuild&&args.Length==1&&args[0]=="--test-releases"){var release=Latest(Releases(),true);Console.WriteLine(release==null?"No tags":release.tag_name);return release==null?1:0;}
    string dir=test?args[1]:AppDomain.CurrentDomain.BaseDirectory;
    string file=test?Path.Combine(Path.GetTempPath(),"ZapretPanelCheck-"+Guid.NewGuid(),"demo.ini"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"ZapretPanel\settings.ini");
    Window splash=null;
    if(!test&&!args.Contains("--tray"))splash=Splash();
    if(test&&Environment.GetEnvironmentVariable("ZP_TEST_LIGHT")=="1"){Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllLines(Path.Combine(Path.GetDirectoryName(file),"appearance.ini"),new[]{"light","1"});}
    var panel=new PanelApp(dir,file);
    Application.Current.MainWindow=panel.w;Application.Current.ShutdownMode=ShutdownMode.OnMainWindowClose;
    if(resume&&panel.navigation.Contains(args[1]))panel.w.Loaded+=delegate{panel.resumeAi=args[1]=="ai";panel.Navigate(args[1]);};
    if(splash!=null)panel.w.ContentRendered+=delegate{if(splash.IsVisible)splash.Close();};
    if(smoke){
     panel.w.ShowInTaskbar=false;panel.w.Opacity=0;
     panel.w.ContentRendered+=async delegate{
      try{
       await Task.Delay(750);
       if(panel.current==null)throw new Exception("Startup poll failed");
       await panel.TestSwitchEngines();
       foreach(string id in panel.navigation){
        if(id=="network")continue;
        panel.Navigate(id);panel.w.UpdateLayout();
        if(panel.page!=id)throw new Exception("Failed to open "+id);
       }
       panel.Navigate("home");Console.WriteLine("Window startup, pages and poll OK");
      }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
      panel.quitting=true;panel.w.Close();
     };panel.Run();return Environment.ExitCode;
    }
    if(test)panel.Test();else panel.Run();
   }
   return 0;
  }catch(Exception e){if(checkBuild)Console.WriteLine(e);else Notice(null,e.Message,"Ошибка запуска");return 1;}
 }
 static bool created;
 void Test(){
  TestReleases();
  if(VerifyFiles("")!="")throw new Exception("Component mismatch");
  TestEngines(false);
  ValidatePrefs(ExportPrefs());
  TestV2();
  Relay.Test();AiWindow(true);Console.WriteLine("AI DNS relay and layout OK");
  TestControls();
  Splash(true);
  Notice(null,"Панель уже открыта. Проверьте системный трей.",preview:true);
  Notice(w,"Отключить Happ и запустить Zapret? Трафик пойдёт без VPN.","Переключение подключения","Перейти на Zapret",true);
  var modal=new Window{Title="Тест",Height=300,Content=new Grid()};Frame(modal);
  StartProcess(Path.Combine(Environment.SystemDirectory,"ping.exe"),"-n 10 127.0.0.1",Environment.SystemDirectory);
  if(owned.HasExited)throw new Exception("Test process failed");
  Stop();
  foreach(string name in names)Arguments(name);
  archive=true;ReadHistory();Console.WriteLine("Profiles "+names.Count+" records "+records.Count);
  TestDiscovery();
  var good=Evaluate(names[0],new List<int>{10,20,30,40,50,60,70,80});
  var faster=Evaluate(names[1],new List<int>{1,2,3,4,5,6,7,8});
  var partialResult=Evaluate(names[2],new List<int>{1,1,-1,1,1,1,1,-1});
  scores=SortResults(new[]{good,faster,partialResult});
  if(scores[0]!=faster||scores[1]!=good||good.Median!=45||partialResult.Youtube!=2||partialResult.Discord!=4)throw new Exception("Invalid ranking");
  current.Key="TEST";StoreReport("Сеть TEST");archive=false;ReadHistory();if(recommended!=faster.Name)throw new Exception("Recommendation");current.Key="another";ShowSuggestion();if(recommended!=null)throw new Exception("Network mismatch");if(records.Count!=3)throw new Exception("Panel history");archive=true;ReadHistory();progress=new TextBlock();LastReport();
  if(scores.Count!=3||scores[0].Name!=faster.Name)throw new Exception("Report mismatch");
  new NetworkView(this,true).Test();TestRating();TestModes();Games(true);CompareWindow(true);Console.WriteLine("Ranking and CSV OK");
  string tests=ReportDir;
  var oldReport=Path.Combine(tests,"20000101-000000.csv");
  var keep=Path.Combine(tests,"unrelated.csv");
  File.WriteAllText(oldReport,"Profile;Discord;YouTube;MedianMs;Failed;Network");
  File.WriteAllText(keep,"do not delete");
  File.SetLastWriteTimeUtc(oldReport,DateTime.UtcNow.AddHours(-49));
  File.SetLastWriteTimeUtc(keep,DateTime.UtcNow.AddHours(-49));
  nextCleanup=DateTime.MinValue;Cleanup();
  if(File.Exists(oldReport)||!File.Exists(keep))throw new Exception("Retention failed");
  if(!Numbers(new List<int>{-1,4,8,12}).ToString().Contains("1/4"))throw new Exception("Statistics failed");
  Console.WriteLine("Retention and ICMP statistics OK");
  File.WriteAllText(oldReport,"Different CSV header");
  var reports=Reports();
  if(reports.Count!=1 || DeleteReports(reports)!=1 || Reports().Count!=0 ||
     !File.Exists(keep)||!File.Exists(oldReport))throw new Exception("Manual cleanup failed");
  LastReport();Report();
  if(scores.Count!=0||choose.IsEnabled)throw new Exception("Stale rating");
  Console.WriteLine("Manual cleanup and empty ranking OK");
  var old=Selected;profiles.SelectedIndex=(profiles.SelectedIndex+1)%names.Count;Save();Restore();
  if(Selected!=old)throw new Exception("Restore failed");
  TestLibrary();
  var exported=ExportPrefs();ValidatePrefs(exported);ApplyPrefs(exported);if(!exported.SequenceEqual(ExportPrefs()))throw new Exception("Preferences round trip");
  Navigate("home");
  var grid=(Grid)w.Content;
  w.Content=null;
  grid.Resources=w.Resources;grid.Background=w.Background;
  System.Windows.Documents.TextElement.SetForeground(grid,w.Foreground);System.Windows.Documents.TextElement.SetFontSize(grid,14);System.Windows.Documents.TextElement.SetFontFamily(grid,w.FontFamily); power.Tag="Выключен";power.CommandParameter=Short(Selected);Btn("happ").Tag="Включён";Btn("happ").CommandParameter="VPN-туннель";Label("net").Text="Ethernet  /  VPN";
  grid.Measure(new Size(956,640));grid.Arrange(new Rect(0,0,956,640));grid.UpdateLayout();if(Ui<DockPanel>("dashboard").ActualHeight<480)throw new Exception("Home does not fit");
  grid.Measure(new Size(1020,690));grid.Arrange(new Rect(0,0,1020,690));grid.UpdateLayout();Reveal();grid.UpdateLayout();

  var image=new System.Windows.Media.Imaging.RenderTargetBitmap(1020,690,96,96,PixelFormats.Pbgra32);
  image.Render(grid);
  var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
  encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
  using(var f=File.Create("preview.png"))encoder.Save(f);
  Ui<Grid>("profilePage").Visibility=Visibility.Visible;Ui<DockPanel>("dashboard").Visibility=Visibility.Collapsed;grid.UpdateLayout();if(history.ActualHeight<40)throw new Exception("History does not fit");
  profiles.IsEnabled=false;power.IsEnabled=false;Btn("happ").IsEnabled=false;
  power.Tag="Запуск…";Btn("happ").Tag="Выключен";
  grid.UpdateLayout();
  var busyImage=new System.Windows.Media.Imaging.RenderTargetBitmap(1020,690,96,96,PixelFormats.Pbgra32);
  busyImage.Render(grid);
  var busyEncoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
  busyEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(busyImage));
  using(var f=File.Create("busy.png"))busyEncoder.Save(f);
  var pixels=new byte[1020*690*4];
  busyImage.CopyPixels(pixels,1020*4,0);
  int bright=0;
  for(int y=140;y<525;y++)for(int x=40;x<270;x++){
   int k=(y*1020+x)*4;
   if(pixels[k]>225&&pixels[k+1]>225&&pixels[k+2]>225)bright++;
  }
  if(!light&&bright>5000)throw new Exception("Light background during switch");
  power.Tag="Выключен";Btn("happ").Tag="Запуск…";grid.UpdateLayout();
  var backImage=new System.Windows.Media.Imaging.RenderTargetBitmap(1020,690,96,96,PixelFormats.Pbgra32);
  backImage.Render(grid);
  var backEncoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
  backEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(backImage));
  using(var f=File.Create("back.png"))backEncoder.Save(f);
  Console.WriteLine("Dark profile list during switch OK");
  profiles.IsEnabled=true;power.IsEnabled=true;Btn("happ").IsEnabled=true;
  var item=profiles.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;
  item.Tag="running";profiles.SelectedIndex=1;
  power.Tag="Включён";power.CommandParameter=Short(names[0]);Btn("happ").Tag="Выключен";
  grid.Measure(new Size(904,580));grid.Arrange(new Rect(0,0,904,580));grid.UpdateLayout();
  var alternate=new System.Windows.Media.Imaging.RenderTargetBitmap(904,580,96,96,PixelFormats.Pbgra32);
  alternate.Render(grid);
  var altEncoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
  altEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(alternate));
  using(var f=File.Create("alt.png"))altEncoder.Save(f);
  Console.WriteLine(Label("stats").Text);
 }
}
