using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordline.Editing {
 public sealed class CleanupSuggestion {
  public double Start,End;
  public string Kind,Description;
  public override string ToString(){return TimeSpan.FromSeconds(Start).ToString(@"hh\:mm\:ss\.fff")+"–"+TimeSpan.FromSeconds(End).ToString(@"hh\:mm\:ss\.fff")+"  "+Kind+" · "+Description;}
 }
 public static class CleanupPlanner {
  static string Normal(string text){return (text??"").Trim().Trim('.',',',';','?',':','!','¡','¿','…').ToLowerInvariant();}
  public static List<CleanupSuggestion> TextSuggestions(TranscriptData data){
   var result=new List<CleanupSuggestion>();if(data==null||data.words==null)return result;
   var words=data.words.OrderBy(w=>w.start).ToList();
   var fillers=new HashSet<string>{"eh","emm","mmm","um","este","esteee","pues","ajá"};
   for(int i=0;i<words.Count;i++){
    var word=words[i];string value=Normal(word.text);
    if(word.end<=word.start||value.Length==0)continue;
    if(fillers.Contains(value))result.Add(new CleanupSuggestion{Start=word.start/48000.0,End=word.end/48000.0,Kind="Muletilla",Description=word.text});
    else if(i>0&&value==Normal(words[i-1].text)&&value.Length>1&&word.start-words[i-1].end<48000)
     result.Add(new CleanupSuggestion{Start=word.start/48000.0,End=word.end/48000.0,Kind="Repetición",Description=word.text});
   }
   return result;
  }
  public static List<CleanupSuggestion> SelectNonOverlapping(IEnumerable<CleanupSuggestion> proposed,double duration){
   var chosen=proposed.OrderByDescending(x=>x.Start).ToList();double next=duration+1;
   foreach(var item in chosen){if(!double.IsFinite(item.Start)||!double.IsFinite(item.End)||item.Start<0||Math.Round(item.End*48000)<=Math.Round(item.Start*48000)||item.End>duration||item.End>next)throw new Exception("Hay sugerencias superpuestas, vacías o fuera del audio.");next=item.Start;}
   return chosen;
  }
 }
}
