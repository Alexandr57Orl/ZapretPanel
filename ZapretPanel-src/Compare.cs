using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Net.NetworkInformation;

partial class PanelApp {
 bool comparing;
 CancellationTokenSource cancellation;
 Window dialog;
 TextBlock progress,summary;
 ListBox ranking;
 Button begin,choose,clear;
 List<Score> scores;
 static readonly string[] urls={
  "https://discord.com/","https://discord.com/api/v10/gateway",
  "https://www.youtube.com/","https://i.ytimg.com/vi/aqz-KE-bpKQ/hqdefault.jpg"
 };
 class Score {
  public string Name;
  public int Discord,Youtube,Median,Runs,Completed,Timed,View,Latest,Previous=-1;
  public long TimeTotal;
  public string Network;
  public string Points {get{return Rate(this,View).ToString();}}
  public string Change {get{return Previous<0?"—":Latest==Previous?"0":(Latest>Previous?"↑ ":"↓ ")+Math.Abs(Latest-Previous);}}
  public string Attempts {get{return Runs.ToString();}}
  public string Mean {get{return Timed==0?"—":Median+" мс";}}
  public bool Failed;
  public string Title {get{return Short(Name);}}
  public string Ds {get{return Failed?"—":Discord+"/4";}}
  public string Yt {get{return Failed?"—":Youtube+"/4";}}
  public string Total {get{return Failed?"Ошибка":Ok+"/8";}}
  public string Latency {get{return Ok>0?Median+" мс":"—";}}
  public int Ok {get{return Discord+Youtube;}}
  public override string ToString(){
   string n=Short(Name);
   if(Failed)return n.PadRight(25)+"Ошибка запуска";
   return String.Format("{0,-25}{1,3}/4       {2,3}/4      {3,3}/8       {4,6}",n,Discord,Youtube,Ok,Ok>0?Median.ToString():"—");
  }
 }
 static List<Score> SortResults(IEnumerable<Score> items){
  return items.OrderByDescending(x=>x.Ok).ThenBy(x=>x.Failed).ThenBy(x=>x.Median).ThenBy(x=>x.Name).ToList();
 }
 void Report(){
  scores=SortResults(scores);
  ranking.ItemsSource=scores;
  var top=scores.FirstOrDefault();
  clear.IsEnabled=!comparing;
  choose.IsEnabled=!comparing && top!=null && top.Ok>0;
  if(top==null){summary.Text="Готово к сравнению";return;}
  if(top.Ok==0){summary.Text="Пока нет успешных подключений";return;}
  summary.Text=(comparing?"Лидирует  ·  ":"Лучший  ·  ")+Short(top.Name)+"    "+top.Ok+"/8    "+top.Median+" мс";
  if(!comparing)ranking.SelectedIndex=0;
 }
 const string Header="Profile;Discord;YouTube;MedianMs;Failed;Network";
 string ReportDir {get{return Path.Combine(Path.GetDirectoryName(config),"Tests");}}
 bool OwnReport(string path){
  return Path.GetDirectoryName(path)==ReportDir &&
   System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^\d{8}-\d{6}\.csv$") &&
   (File.GetAttributes(Path.GetDirectoryName(config))&FileAttributes.ReparsePoint)==0 &&
   (File.GetAttributes(ReportDir)&FileAttributes.ReparsePoint)==0 &&
   (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0 &&
   File.ReadLines(path).FirstOrDefault()==Header;
 }
 List<string> Reports(){
  var files=new List<string>();
  if(!Directory.Exists(ReportDir))return files;
  foreach(string path in Directory.GetFiles(ReportDir,"*.csv")){
   try{if(OwnReport(path))files.Add(path);}
   catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return files;
 }
 int DeleteReports(IEnumerable<string> paths){
  int deleted=0;
  foreach(var path in paths){
   try{if(OwnReport(path)){File.Delete(path);deleted++;}}
   catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return deleted;
 }
 void ClearReports(){
  if(comparing)return;
  try{
   var files=Reports();
   if(files.Count>0 && Notice(dialog,
    "Удалить все сохранённые отчёты сравнения профилей? Файлов — "+files.Count+".\n\nВосстановить их из панели нельзя. История service.bat и игровые замеры сохранятся.",
    "Очистка отчётов","Удалить отчёты")==false)return;
   int count=DeleteReports(files);if(!archive)ReadHistory();
   SetFilter(0);LastReport();Report();
   progress.Text=files.Count==0?"Нет доступных отчётов для удаления.":
    count==files.Count?"Удалено отчётов — "+count+".":"Удалено "+count+" из "+files.Count+". Проверьте доступ к файлам.";
  }catch(Exception e){progress.Text="Ошибка очистки. "+e.Message;}
 }
 void StoreReport(string network){
  string dir=Path.Combine(Path.GetDirectoryName(config),"Tests");
  Directory.CreateDirectory(dir);
  string path=Path.Combine(dir,DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv");
  var lines=new List<string>{Header};
  lines.AddRange(scores.Select(s=>String.Join(";",s.Name,s.Discord,s.Youtube,s.Median,s.Failed,network)));
  File.WriteAllLines(path+".tmp",lines,System.Text.Encoding.UTF8);
  File.Move(path+".tmp",path);
 }
 void LastReport(){
  scores=new List<Score>();
  string dir=Path.Combine(Path.GetDirectoryName(config),"Tests");
  if(!Directory.Exists(dir))return;
  string file=Reports().Where(x=>File.GetLastWriteTimeUtc(x)>DateTime.UtcNow.AddHours(-48)).OrderByDescending(x=>x).FirstOrDefault();
  if(file==null)return;
  scores=ReadScores(file);string net=scores.Count>0?scores[0].Network:"";
  progress.Text="Последнее сравнение  ·  "+File.GetLastWriteTime(file).ToString("dd.MM.yyyy HH:mm")+"  ·  "+net;
 }
 void CompareWindow(bool preview=false){
  if(dialog!=null){dialog.Activate();return;}
  dialog=new Window{Title="Zapret  /  Сравнение профилей",Width=820,Height=675,MinWidth=740,MinHeight=575,
   Background=w.Background,Foreground=w.Foreground,FontFamily=w.FontFamily,FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  Dark(dialog);dialog.Resources.MergedDictionaries.Add(w.Resources);
  var body=new DockPanel{Margin=new Thickness(24)};
  dialog.Content=body;
  var header=new StackPanel();
  DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
  summary=new TextBlock{FontSize=21,FontWeight=FontWeights.SemiBold,Foreground=Color("#65E1C1"),TextWrapping=TextWrapping.Wrap};
  header.Children.Add(summary);
  AddFilters(header);
  header.Children.Add(new TextBlock{Text=(Tunnel()?"Для теста сначала отключите Happ в главном окне. ":"")+"Тест временно переключает Zapret и может прервать связь. Голос и игровой пинг не проверяются.",Foreground=Color("#FFCA80"),TextWrapping=TextWrapping.Wrap});
  progress=new TextBlock{Text="Профилей для проверки  ·  "+names.Count,Margin=new Thickness(0,14,0,12),TextWrapping=TextWrapping.Wrap};
  header.Children.Add(progress);
  tableHead=new ContentControl{Content="header"};header.Children.Add(tableHead);
  var buttons=new DockPanel{Margin=new Thickness(0,14,0,0)};
  DockPanel.SetDock(buttons,Dock.Bottom);body.Children.Add(buttons);
  choose=new Button{Content="Выбрать профиль",Margin=new Thickness(12,0,0,0)};
  clear=new Button{Content="Очистить отчёты",Foreground=Color("#FFB6AD"),Margin=new Thickness(12,0,0,0),ToolTip="Удалить все CSV-отчёты сравнения профилей этой панели"};
  clear.Click+=delegate{ClearReports();};
  DockPanel.SetDock(clear,Dock.Right);buttons.Children.Add(clear);
  DockPanel.SetDock(choose,Dock.Right);buttons.Children.Add(choose);
  begin=new Button{Content="Начать сравнение",Background=Color("#BCA6FF"),Foreground=Color("#201630"),FontWeight=FontWeights.SemiBold};
  buttons.Children.Add(begin);
  ranking=new ListBox{ItemTemplate=(DataTemplate)w.Resources["rankingRow"],Background=Color("#1A1B23")};
  body.Children.Add(ranking);SetFilter(0);
  try{LastReport();}catch{scores=new List<Score>();progress.Text="Прошлый отчёт не удалось прочитать.";}
  Report();
  choose.Click+=delegate{
   var picked=ranking.SelectedItem as Score;
   if(picked==null||Hits(picked,view)==0){progress.Text="Выберите профиль с успешными подключениями.";return;}
   profiles.SelectedIndex=names.IndexOf(picked.Name);Reveal();dialog.Close();
   Note("Выбран "+Short(picked.Name)+". Применится при следующем запуске.");
  };
  begin.Click+=async delegate{if(comparing)cancellation.Cancel();else if(!Admin()){dialog.Close();await w.Dispatcher.InvokeAsync(()=>AdminPage("library"));}else await Compare();};
  dialog.Closing+=(s,e)=>{if(comparing){e.Cancel=true;cancellation.Cancel();progress.Text="Останавливаем тест…";}};
  if(preview){SwitchReport(1);
   dialog.Content=null;
   body.Resources=dialog.Resources;body.Background=w.Background;
   System.Windows.Documents.TextElement.SetForeground(body,w.Foreground);
   System.Windows.Documents.TextElement.SetFontSize(body,14);
   body.Measure(new Size(765,580));body.Arrange(new Rect(0,0,765,580));body.UpdateLayout();
   var image=new System.Windows.Media.Imaging.RenderTargetBitmap(765,580,96,96,PixelFormats.Pbgra32);
   image.Render(body);
   var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
   encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
   using(var f=File.Create("ranking.png"))encoder.Save(f);
  }else{dialog.Owner=w;Frame(dialog);dialog.ShowDialog();}
  dialog=null;filters.Clear();if(!preview){progress=summary=explanation=null;ranking=null;begin=choose=clear=null;tableHead=null;scores=null;}
 }
 static int Measure(string url,CancellationToken token){
  // Separate HTTP connections prevent reuse between profiles.
  var request=(HttpWebRequest)WebRequest.Create(url);
  request.KeepAlive=false;request.AllowAutoRedirect=false;
  request.Timeout=4500;request.ReadWriteTimeout=4500;
  request.ConnectionGroupName=Guid.NewGuid().ToString();
  using(token.Register(request.Abort)){
   try{
    token.ThrowIfCancellationRequested();
    var sw=Stopwatch.StartNew();
    using(var response=(HttpWebResponse)request.GetResponse()){
     if((int)response.StatusCode/100!=2)return -1;
     using(var stream=response.GetResponseStream())if(stream.ReadByte()<0)return -1;
     return (int)sw.ElapsedMilliseconds;
    }
   }catch(WebException ex){if(ex.Response!=null)ex.Response.Dispose();return -1;}
    catch(IOException){return -1;}
   finally{request.ServicePoint.CloseConnectionGroup(request.ConnectionGroupName);}
  }
 }
 static Score Evaluate(string name,List<int> samples){
  var times=samples.Where(x=>x>=0).OrderBy(x=>x).ToArray();
  int n=times.Length;
  return new Score{Name=name,Discord=samples.Where((x,i)=>i%4<2 && x>=0).Count(),
   Youtube=samples.Where((x,i)=>i%4>=2 && x>=0).Count(),Median=n==0?0:(times[(n-1)/2]+times[n/2])/2};
 }
 async Task<Score> MeasureProfile(string name,CancellationToken token){
  string args;
  try{args=Arguments(name);}catch{return new Score{Name=name,Failed=true};}
  StartProcess(PathOf(@"bin\winws.exe"),args,PathOf("bin"));
  try{
   await Task.Delay(1300,token);
   if(VpnState()!=VPN.Off)throw new Exception("Обнаружен Happ. Тест остановлен.");
   var data=new List<int>();
   for(int round=0;round<2;round++){
    if(VpnState()!=VPN.Off)throw new Exception("Обнаружен Happ. Тест остановлен.");
    if(owned.HasExited)return new Score{Name=name,Failed=true};
    data.AddRange(await Task.WhenAll(urls.Select(url=>Task.Run(()=>Measure(url,token),token))));
    token.ThrowIfCancellationRequested();
    if(round==0)await Task.Delay(350,token);
   }
   if(owned.HasExited)return new Score{Name=name,Failed=true};
   return Evaluate(name,data);
  }finally{Stop();}
 }
 async Task Compare(){
  if(VpnState()!=VPN.Off){progress.Text="Сначала отключите Happ в главном окне.";return;}
  if(owned==null && External()){progress.Text="Сначала остановите внешний winws.";return;}
  string previous=owned!=null&&!owned.HasExited?running:null;
  string network=current==null||String.IsNullOrEmpty(current.Key)?"Без привязки":"Сеть "+current.Key;
  string result="";
  ++revision;comparing=true;if(networkView!=null)networkView.Resume();SetFilter(0);timer.Stop();toggle.Enabled=false;
  cancellation=new CancellationTokenSource();
  var token=cancellation.Token;
  begin.Content="Отменить тест";
  scores=new List<Score>();Report();
  try{
   await VerifyLaunch("bin");
   token.ThrowIfCancellationRequested();
   Stop();
   for(int i=0;i<names.Count;i++){
    token.ThrowIfCancellationRequested();
    RequireFree();
    progress.Text=String.Format("{0} из {1}   ·   {2}   ·   {3}",i+1,names.Count,Short(names[i]),network);
    var score=await MeasureProfile(names[i],token);
    if(VpnState()!=VPN.Off)throw new Exception("Изменилось состояние Happ. Повторите тест.");
    scores.Add(score);Report();
    await Task.Delay(300,token);
   }
   if(network!="Без привязки"&&network!="Сеть "+(await Inspect()).Key)network="Сеть изменилась";
   StoreReport(network);archive=false;ReadHistory();
   result="Завершено в "+DateTime.Now.ToString("HH:mm")+"   ·   "+network+"   ·   отчёт сохранён";
  }catch(OperationCanceledException){result="Тест отменён. Неполные результаты не сохранены.";scores.Clear();}
   catch(Exception ex){result="Тест прерван. "+ex.Message;scores.Clear();}
  finally{
   try{
    if(previous!=null&&owned==null){
     RequireFree();
     StartProcess(PathOf(@"bin\winws.exe"),Arguments(previous),PathOf("bin"));running=previous;
    }
   }catch(Exception e){result+=" Не удалось вернуть профиль. "+e.Message;}
   comparing=false;if(networkView!=null)networkView.Resume();cancellation.Dispose();begin.Content="Начать сравнение";
   SetFilter(0);progress.Text=result;Report();Update();timer.Start();
  }
 }
}











