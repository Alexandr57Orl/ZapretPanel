using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

partial class PanelApp {
 static bool light;
 string theme="dark";
 bool compact;
 static bool Admin(){
  using(var identity=WindowsIdentity.GetCurrent())return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
 }
 bool AdminPage(string target,Action beforeRestart=null){
  if(Admin())return true;
  if(quitting||closed||aiBusy||switching||recovering||comparing)return false;
  if(!Notice(w,"Для этой функции нужны права администратора. Панель перезапустится с повышенными правами до выхода. После запуска повторите действие.","Разрешить перезапуск?","Продолжить"))return false;
  try{
   if(beforeRestart!=null)beforeRestart();
   if(target=="home"&&Selected!=saved)Save();
   using(var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--resume "+target){UseShellExecute=true,Verb="runas",WorkingDirectory=root})){
    if(p!=null){quitting=true;w.Close();}
   }
  }catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)Error(e);}
  catch(Exception e){Error(e);}
  return false;
 }
 static string Tint(string hex){
  if(!light)return hex;
  switch(hex){
   // Canvas, navigation and raised surfaces.
   case "#101116":return "#E4E6EA";
   case "#171820":return "#DCDFE5";
   case "#1B1C25":case "#1A1B23":case "#191A24":return "#F1F2F4";
   case "#152E2C":return "#DCEBE6";
   case "#B49AFF":case "#BCA6FF":return "#665398";
   case "#6DE4BE":return "#287361";
   case "#12372E":case "#201630":case "#211838":case "#DCDCE8":return "#F9FAFC";
   case "#464858":return "#9399A5";
   case "#367867":return "#659B8E";
   // Keep each service recognizable on the neutral cards.
   case "#37345B":return "#DFE0F2";
   case "#BEB3FF":return "#565596";
   case "#482532":return "#F1DFE1";
   case "#FF8E94":return "#A84350";
   case "#183D38":return "#DBEAE6";
   case "#253B52":return "#DCE7F1";
   case "#90CAFF":return "#35658E";
  }
  int r=Convert.ToInt32(hex.Substring(1,2),16),g=Convert.ToInt32(hex.Substring(3,2),16),b=Convert.ToInt32(hex.Substring(5,2),16);
  if(r+g+b<300)return r+g+b<155?"#E1E4E9":b>r+22?"#DAD5EB":"#CDD1D9";
  if(g>r+35)return "#246B5A";
  if(r>b+35)return "#904A2B";
  if(b>r+32)return "#574580";
  return r+g+b>650?"#363B46":"#565E6D";
 }
 void ReadAppearance(){
  try{
   var file=AiPath("appearance.ini");
   if(File.Exists(file)){
    var a=File.ReadAllLines(file);
    if(a.Length==2){theme=a[0];compact=a[1]=="1";}
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  light=theme=="light"||(theme=="auto"&&Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==1);
  brushes.Clear();
 }
 void StoreAppearance(){
  Directory.CreateDirectory(Path.GetDirectoryName(config));
  File.WriteAllLines(AiPath("appearance.ini"),new[]{theme,compact?"1":"0"});
 }
 void ApplySize(){
  var work=SystemParameters.WorkArea;
  w.MinWidth=Math.Min(956,work.Width);w.MinHeight=Math.Min(640,work.Height);
  w.Width=Math.Min(compact?956:1120,work.Width);w.Height=Math.Min(compact?640:746,work.Height);
 }
 static CheckBox Option(string text,bool value){
  return new CheckBox{Content=text,IsChecked=value,Foreground=Color("#D7D7E5"),Margin=new Thickness(0,5,0,9)};
 }
 void SettingsPage(){
  var group=Ui<StackPanel>("generalSettings");
  var size=Option("Компактное окно",compact);group.Children.Add(size);ApplySize();
  size.Click+=delegate{try{compact=size.IsChecked==true;ApplySize();StoreAppearance();}catch(Exception e){Error(e);}};
  var row=new WrapPanel{Margin=new Thickness(0,8,0,8)};group.Children.Add(row);
  var keys=new[]{"dark","light","auto"};var titles=new[]{"Тёмная","Светлая","Как в Windows"};
  var themes=new Button[3];
  Action show=()=>{for(int j=0;j<3;j++)themes[j].Background=Color(theme==keys[j]?"#44375F":"#282935");};
  for(int i=0;i<3;i++){
   int n=i;var button=AiButton(titles[i]);themes[i]=button;row.Children.Add(button);
   button.Click+=delegate{try{theme=keys[n];StoreAppearance();show();Note("Тема изменится при следующем запуске.");}catch(Exception e){Error(e);}};
  }
  show();group.Children.Add(AiLabel("Тема применяется при запуске. Ctrl + 1…8 переключает разделы по порядку, без Telegram."));
  hide.Click+=delegate{
   try{Save(true);Note("Поведение при закрытии сохранено.");}
   catch(Exception e){hide.IsChecked=savedHide;Error(e);}
  };
  var other=Ui<StackPanel>("settingsList");EnginePanel(other);
  DesktopOptions(group);
  var data=new StackPanel();var card=PanelCard(data);card.Margin=new Thickness(0,12,0,12);other.Children.Add(card);
  data.Children.Add(AiLabel("Резервная копия",17,"#F6F6FC"));
  data.Children.Add(AiLabel("Сохранённый профиль, режим трея, названия и избранное. Без путей к приложениям и данных VPN."));
  var tools=new WrapPanel{Margin=new Thickness(0,10,0,0)};data.Children.Add(tools);
  var export=AiButton("Экспорт");var import=AiButton("Импорт");tools.Children.Add(export);tools.Children.Add(import);
  export.Click+=delegate{
   var pick=new SaveFileDialog{FileName="ZapretPanel-settings.txt",Filter="Настройки панели|*.txt"};
   if(pick.ShowDialog(w)==true)try{File.WriteAllLines(pick.FileName,ExportPrefs(),Encoding.UTF8);Note("Настройки сохранены.");}catch(Exception e){Error(e);}
  };
  import.Click+=delegate{
   var pick=new OpenFileDialog{Filter="Настройки панели|*.txt"};
   if(pick.ShowDialog(w)!=true)return;
   try{
    if(new FileInfo(pick.FileName).Length>65536)throw new IOException("Слишком большой файл.");
    var lines=File.ReadAllLines(pick.FileName);
    ValidatePrefs(lines);
    if(!Notice(w,"Заменить сохранённый профиль, избранное и названия? Текущие параметры будут сохранены в before-import.txt.","Импорт настроек","Импортировать"))return;
    Directory.CreateDirectory(Path.GetDirectoryName(config));
    var backup=ExportPrefs();File.WriteAllLines(AiPath("before-import.txt"),backup,Encoding.UTF8);
    try{ApplyPrefs(lines);}catch{ApplyPrefs(backup);throw;}
    Note("Настройки импортированы. Активное подключение не изменено.");
   }catch(Exception e){Error(e);}
  };
  ReleaseControls(other);
  ServiceSettings(other);
  var about=new StackPanel();other.Children.Add(PanelCard(about));
  about.Children.Add(AiLabel("Что нового   /   "+BuildTag,17,"#F6F6FC"));
  about.Children.Add(AiLabel("Автоподбор проверяет до пяти профилей при запуске. На главной нажмите «Как выбираем?», чтобы увидеть порядок проверки. Ручной выбор сохраняется отдельно."));
  about.Children.Add(AiLabel(Admin()?"Панель запущена с правами администратора.":"Обычный режим. Для управления драйвером и правилами DNS понадобится подтверждение Windows.",13,"#C5AEFF"));
 }
 string[] ExportPrefs(){
  return new[]{"ZapretPanel/2",saved,savedHide?"1":"0"}.Concat(names.Where(n=>favorites.Contains(n)||aliases.ContainsKey(n)).Select(n=>n+"\t"+(favorites.Contains(n)?"1":"0")+"\t"+(aliases.ContainsKey(n)?aliases[n]:""))).ToArray();
 }
 void ValidatePrefs(string[] lines){
  if(lines.Length<3||lines[0]!="ZapretPanel/2"||!names.Contains(lines[1])||(lines[2]!="0"&&lines[2]!="1"))throw new InvalidDataException("Проверьте файл настроек и наличие профиля.");
  var keys=new System.Collections.Generic.HashSet<string>();
  foreach(string row in lines.Skip(3)){
   var a=row.Split('\t');
   if(a.Length!=3||!names.Contains(a[0])||!keys.Add(a[0])||(a[1]!="0"&&a[1]!="1")||a[2].Length>40||a[2].Any(char.IsControl))throw new InvalidDataException("Некорректная запись профиля.");
  }
 }
 void ApplyPrefs(string[] lines){
  aliases.Clear();favorites.Clear();
  foreach(string row in lines.Skip(3)){
   var a=row.Split('\t');if(a[1]=="1")favorites.Add(a[0]);if(a[2]!="")aliases[a[0]]=a[2];
  }
  WriteLibrary();hide.IsChecked=lines[2]=="1";Populate(lines[1]);Save();
 }
}
