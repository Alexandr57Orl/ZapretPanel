using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

partial class PanelApp {
 const string Repo="Alexandr57Orl/ZapretPanel";
 const string ReleasePage="https://github.com/"+Repo+"/releases";
 const string BuildTag="v"+BuildInfo.Version;
 public class Asset { public string name{get;set;} public string digest{get;set;} }
 public class Release {
  public string tag_name{get;set;}
  public bool prerelease{get;set;}
  public bool draft{get;set;}
  public Asset[] assets{get;set;}
 }
 static Version ReleaseVersion(string tag){
  var m=Regex.Match(tag??"",@"\Av?(\d+)\.(\d+)\.(\d+)(?:-beta\.(\d+))?\z");
  Version value;
  return m.Success&&Version.TryParse(m.Groups[1]+"."+m.Groups[2]+"."+m.Groups[3]+"."+(m.Groups[4].Success?m.Groups[4].Value:"2147483647"),out value)?value:null;
 }
 static Release Latest(Release[] rows,bool beta){
  return rows.Where(r=>r!=null&&!r.draft&&ReleaseVersion(r.tag_name)!=null&&(beta||!r.prerelease&&!r.tag_name.Contains("-")))
   .OrderByDescending(r=>ReleaseVersion(r.tag_name)).FirstOrDefault();
 }
 static Release[] PageTags(string html){
  var pattern=Regex.Escape("/"+Repo+"/releases/tag/")+@"(v?\d+\.\d+\.\d+(?:-beta\.\d+)?)[""']";
  return Regex.Matches(html,pattern,RegexOptions.IgnoreCase).Cast<Match>().Select(m=>m.Groups[1].Value).Distinct()
   .Select(tag=>new Release{tag_name=tag,prerelease=tag.Contains("-")}).ToArray();
 }
 static Release[] PageReleases(){
  var request=(HttpWebRequest)WebRequest.Create(ReleasePage);
  request.UserAgent="ZapretPanel/2.1";request.AllowAutoRedirect=false;request.Timeout=request.ReadWriteTimeout=5000;
  using(var response=(HttpWebResponse)request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())){
   char[] html=new char[2097152];int length=reader.ReadBlock(html,0,html.Length);
   var tags=PageTags(new string(html,0,length));
   if(tags.Length==0)throw new IOException("Не удалось распознать версии на странице GitHub.");
   return tags;
  }
 }
 static Release[] Releases(){
  var request=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+Repo+"/releases?per_page=30");
  request.AllowAutoRedirect=false;request.Method="GET";request.UserAgent="ZapretPanel/2.1";request.Timeout=request.ReadWriteTimeout=7000;
  try{
   using(var response=(HttpWebResponse)request.GetResponse())using(var stream=new StreamReader(response.GetResponseStream())){
    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("GitHub не вернул данные релизов.");
    var buffer=new char[2097152];int count=stream.ReadBlock(buffer,0,buffer.Length);
    if(count==buffer.Length)throw new IOException("Слишком большой ответ GitHub.");
    return new JavaScriptSerializer().Deserialize<Release[]>(new string(buffer,0,count))??new Release[0];
   }
  }catch(WebException e){
   using(var response=e.Response as HttpWebResponse){
    if(response!=null&&((int)response.StatusCode==403||(int)response.StatusCode==429))return PageReleases();
    throw new IOException("Не удалось получить релизы GitHub. Проверьте подключение.");
   }
  }
 }
 static bool MatchesAsset(Release release,string name,string sha){
  return (release.assets??new Asset[0]).Any(a=>a!=null&&String.Equals(name,a.name,StringComparison.OrdinalIgnoreCase)&&String.Equals(a.digest,"sha256:"+sha,StringComparison.OrdinalIgnoreCase));
 }
 static string VerifyDownload(Release release,string file){
  if(!MatchesAsset(release,Path.GetFileName(file),Digest(file)))return "Нет совпадения имени и SHA‑256 с файлами релиза. Не запускайте файл до проверки источника.";
  if(!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return "SHA‑256 архива совпадает. Подпись EXE внутри архива не проверялась.";
  var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
   "-NoProfile -NonInteractive -Command \"if ((Get-AuthenticodeSignature -LiteralPath $env:ZP_CHECK_FILE).Status -eq 'Valid') {exit 0} else {exit 1}\""){
    UseShellExecute=false,CreateNoWindow=true};
  info.EnvironmentVariables["ZP_CHECK_FILE"]=file;
  using(var p=Process.Start(info)){
   return p.WaitForExit(9000)&&p.ExitCode==0?"SHA‑256 совпадает. Windows подтверждает подпись. Перед запуском сверьте издателя.":"SHA‑256 совпадает. Windows не подтвердила цифровую подпись EXE.";
  }
 }
 void ReleaseControls(StackPanel panel){
  var group=new StackPanel();panel.Children.Add(PanelCard(group));
  group.Children.Add(AiLabel("Обновления   /   "+BuildTag,17,"#F6F6FC"));
  var beta=Option("Учитывать бета-версии",BuildTag.Contains("-beta"));group.Children.Add(beta);
  var tools=new WrapPanel();group.Children.Add(tools);
  var check=AiButton("Проверить");var open=AiButton("Страница релизов ↗");var verify=AiButton("Сверить файл");
  tools.Children.Add(check);tools.Children.Add(open);tools.Children.Add(verify);verify.IsEnabled=false;
  var result=AiLabel("GitHub   ·   "+Repo+"   ·   только по запросу");result.Margin=new Thickness(0,8,0,0);group.Children.Add(result);
  Release candidate=null;
  beta.Click+=delegate{candidate=null;verify.IsEnabled=false;result.Text="Проверьте выбранный канал.";};
  check.Click+=async delegate{
   check.IsEnabled=beta.IsEnabled=verify.IsEnabled=false;candidate=null;result.Text="Запрашиваем список релизов…";
   try{
    candidate=Latest(await Bounded(Task.Run((Func<Release[]>)Releases),11000),beta.IsChecked==true);
    if(candidate==null){result.Text="Нет опубликованных версий выбранного канала.";return;}
    result.Text=(ReleaseVersion(candidate.tag_name)>ReleaseVersion(BuildTag)?"Доступна новая версия ":"Обновлений нет. Последняя публикация ")+candidate.tag_name;
    verify.IsEnabled=(candidate.assets??new Asset[0]).Any(a=>a!=null&&Regex.IsMatch(a.digest??"","^sha256:[0-9a-fA-F]{64}$"));
    if(!verify.IsEnabled)result.Text+=". Контрольные суммы недоступны.";
   }catch(Exception e){result.Text=e.Message;}
   finally{beta.IsEnabled=check.IsEnabled=true;}
  };
  open.Click+=delegate{try{DesktopShell().ShellExecute(ReleasePage,"","","open",1);}catch{CopyText(ReleasePage);result.Text=ReleasePage;}};
  verify.Click+=async delegate{
   var pick=new Microsoft.Win32.OpenFileDialog{Filter="Релиз|*.exe;*.zip;*.7z;*.rar"};
   if(pick.ShowDialog(w)!=true)return;
   string path=pick.FileName;var release=candidate;
   check.IsEnabled=beta.IsEnabled=verify.IsEnabled=false;result.Text="Сверяем контрольную сумму…";
   try{result.Text=await Bounded(Task.Run(()=>VerifyDownload(release,path)),30000);}
   catch(Exception e){result.Text=e.Message;}
   finally{check.IsEnabled=beta.IsEnabled=verify.IsEnabled=true;}
  };
 }
}
