using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class PanelApp {
 int view;
 readonly List<Button> filters=new List<Button>();
 TextBlock explanation;
 static int Percent(int hits,int attempts){
  return attempts>0?(int)Math.Round(100.0*hits/attempts,MidpointRounding.AwayFromZero):0;
 }
 static void Accumulate(Score sum,Score item){
  sum.Runs++;
  if(!item.Failed){
   sum.Discord+=item.Discord;sum.Youtube+=item.Youtube;sum.Completed++;
   if(item.Ok>0){sum.TimeTotal+=item.Median;sum.Timed++;sum.Median=(int)(sum.TimeTotal/sum.Timed);}
  }
 }
 static int Hits(Score row,int tab){return tab==2?row.Discord:tab==3?row.Youtube:row.Ok;}
 static int Rate(Score row,int tab){return Percent(Hits(row,tab),Math.Max(1,row.Runs)*(tab>=2?4:8));}
 List<Score> Aggregate(int tab){
  var groups=new Dictionary<string,Score>();
  foreach(string path in Reports().Where(p=>File.GetLastWriteTimeUtc(p)>DateTime.UtcNow.AddHours(-48)).OrderByDescending(p=>p)){
   try{
    foreach(var item in ReadScores(path)){
     Score total;
     if(!groups.TryGetValue(item.Name,out total)){
      total=new Score{Name=item.Name,View=tab,Latest=Rate(item,tab)};
      groups.Add(item.Name,total);
     }else if(total.Runs==1)total.Previous=Rate(item,tab);
     Accumulate(total,item);
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return groups.Values.OrderByDescending(r=>(double)Hits(r,tab)/r.Runs)
   .ThenByDescending(r=>r.Runs).ThenBy(r=>r.Timed==0?int.MaxValue:r.Median).ThenBy(r=>r.Name).ToList();
 }
 List<Score> ReadScores(string path){
  var rows=new List<Score>();var used=new HashSet<string>();
  foreach(string line in File.ReadLines(path).Skip(1).Take(names.Count+8)){
   var a=line.Split(';');
   int ds,yt,ms;bool failed;
   if(a.Length!=6||!names.Contains(a[0])||!int.TryParse(a[1],out ds)||ds<0||ds>4||
    !int.TryParse(a[2],out yt)||yt<0||yt>4||!int.TryParse(a[3],out ms)||ms<0||
    !bool.TryParse(a[4],out failed)||!used.Add(a[0]))continue;
   rows.Add(new Score{Name=a[0],Discord=ds,Youtube=yt,Median=ms,Failed=failed,Network=a[5]});
  }
  return rows;
 }
 void SetFilter(int tab){
  view=tab;
  for(int i=0;i<filters.Count;i++){
   filters[i].Background=Color(i==tab?"#44375F":"#262732");
   filters[i].Foreground=Color(i==tab?"#E2D6FF":"#BEC0D0");
   filters[i].IsEnabled=!comparing;
  }
  explanation.Text=tab==0?"Два раунда по 4 HTTPS-запроса. При равном числе успехов выше профиль с меньшей медианой времени ответа.":
   "Баллы — процент успешных запросов за 48 ч. Сбой запуска даёт 0. Стрелка показывает изменение между двумя последними тестами в процентных пунктах.";
  ranking.ItemTemplate=(DataTemplate)w.Resources[tab==0?"rankingRow":"rollRow"];
  tableHead.ContentTemplate=(DataTemplate)w.Resources[tab==0?"rankingHead":"rollHead"];
 }
 ContentControl tableHead;
 void SwitchReport(int tab){
  if(comparing)return;
  try{
   SetFilter(tab);
   if(tab==0){progress.Text="Нет свежих отчётов";LastReport();Report();return;}
   var results=Aggregate(tab);
   ranking.ItemsSource=results;
   var top=results.FirstOrDefault();
   bool ok=top!=null&&Hits(top,tab)>0;
   choose.IsEnabled=ok;
   summary.Text=ok?"Лидер  ·  "+Short(top.Name)+"    "+Rate(top,tab)+" / 100":"Недостаточно данных";
   progress.Text=top==null?"Сначала выполните сравнение.":"Проверок лидера — "+top.Runs+
    (top.Runs==1?". Один тест даёт предварительную оценку.":". При равенстве учитываются число тестов и среднее время ответа.");
   if(ok)ranking.SelectedIndex=0;
  }catch(Exception e){choose.IsEnabled=false;progress.Text=e.Message;}
 }
 void AddFilters(StackPanel parent){
  filters.Clear();
  var bar=new UniformGrid{Columns=4,Margin=new Thickness(0,12,0,9)};
  foreach(var title in new[]{"Последний тест","Рейтинг 48 ч","Discord 48 ч","YouTube 48 ч"}){
   int tab=filters.Count;
   var b=new Button{Content=title,Margin=new Thickness(0,0,5,0),Padding=new Thickness(6,8,6,8)};
   b.Click+=delegate{SwitchReport(tab);};bar.Children.Add(b);filters.Add(b);
  }
  parent.Children.Add(bar);
  explanation=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
  parent.Children.Add(explanation);
 }
 void TestRating(){
  var r=new Score();
  Accumulate(r,new Score{Discord=4,Youtube=2,Median=150});
  Accumulate(r,new Score{Discord=2,Youtube=2,Median=250});
  if(Rate(r,1)!=63||Rate(r,2)!=75||Rate(r,3)!=50||r.Median!=200)throw new Exception("Rate");
  Accumulate(r,new Score{Failed=true});
  if(Rate(r,2)!=50||r.Median!=200)throw new Exception("Failed profile");
  if(Aggregate(1).Count!=3)throw new Exception("Read reports");
  Console.WriteLine("48h ranking OK");
 }
}
