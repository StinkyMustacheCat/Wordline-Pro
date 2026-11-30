using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;

namespace Wordline.Editing {
 public static class TranscriptExport {
  const long Rate=48000;
  static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
  public static readonly string[] Extensions={"txt","srt","vtt","ass","ssa","ttml","sbv","lrc"};
  sealed class Cue {public long start,end;public string text;}
  static string Sec(long sample){return (sample/(double)Rate).ToString("0.000",Inv);}
  static string Clock(long sample,char separator){
   long ms=(long)Math.Round(sample*1000.0/Rate);long hours=ms/3600000;ms%=3600000;
   long minutes=ms/60000;ms%=60000;long seconds=ms/1000;ms%=1000;
   return String.Format(Inv,"{0:00}:{1:00}:{2:00}{3}{4:000}",hours,minutes,seconds,separator,ms);
  }
  static string SbvClock(long sample){long ms=(long)Math.Round(sample*1000.0/Rate);return String.Format(Inv,"{0}:{1:00}.{2:000}",ms/60000,(ms/1000)%60,ms%1000);}
  static string AssClock(long sample){long cs=(long)Math.Round(sample*100.0/Rate);return String.Format(Inv,"{0}:{1:00}:{2:00}.{3:00}",cs/360000,cs/6000%60,cs/100%60,cs%100);}
  static string LrcClock(long sample){long cs=(long)Math.Round(sample*100.0/Rate);return String.Format(Inv,"[{0:00}:{1:00}.{2:00}]",cs/6000,cs/100%60,cs%100);}
  static string Clean(string value){return (value??"").Replace('\r',' ').Replace('\n',' ').Trim();}
  static string EmptyLabel(TranscriptData data,long start,long end){
   var review=data.reviews.Where(r=>r.start<end&&r.end>start)
    .OrderByDescending(r=>r.label=="Pausa"&&r.resolved?4:r.label=="Voz ininteligible"?3:r.label=="Posible voz"?2:r.label=="Sonido sin identificar"?1:0)
    .ThenByDescending(r=>Math.Min(end,r.end)-Math.Max(start,r.start)).FirstOrDefault();
   if(review==null)return "SIN TEXTO";
   if(review.label=="Pausa"&&review.resolved)return "PAUSA";
   if(review.label=="Voz ininteligible")return "VOZ ININTELIGIBLE";
   if(review.label=="Posible voz")return "POSIBLE VOZ";
   if(review.label=="Sonido sin identificar")return "SONIDO SIN IDENTIFICAR";
   return "SIN TEXTO";
  }
  static void Gap(StringBuilder result,TranscriptData data,long start,long end){
   if(end<=start)return;
   var boundaries=new SortedSet<long>{start,end};
   foreach(var r in data.reviews.Where(r=>r.start<end&&r.end>start)){
    boundaries.Add(Math.Max(start,r.start));boundaries.Add(Math.Min(end,r.end));
   }
   var points=boundaries.ToArray();
   for(int i=0;i<points.Length-1;i++){
    long a=points[i],b=points[i+1];if(b<=a)continue;
    result.Append(Sec(a)).Append(' ').Append(Sec(b)).Append(" [").Append(EmptyLabel(data,a,b)).Append(' ')
     .Append(Sec(b-a)).Append("]\r\n");
   }
  }
  static string Txt(TranscriptData data,long duration){
   var result=new StringBuilder("UNIDAD: segundos (precisión de milisegundos)\r\nFORMATO: inicio fin contenido\r\n\r\n");
   long cursor=0;
   foreach(var word in data.words.OrderBy(w=>w.start).ThenBy(w=>w.end)){
    long start=Math.Max(0,Math.Min(duration,word.start)),end=Math.Max(start,Math.Min(duration,word.end));
    if(start>=end)continue;
    Gap(result,data,cursor,start);
    result.Append(Sec(start)).Append(' ').Append(Sec(end)).Append(' ').Append(Clean(word.text)).Append("\r\n");cursor=Math.Max(cursor,end);
   }
   Gap(result,data,cursor,duration);return result.ToString();
  }
  static List<Cue> Cues(TranscriptData data,long duration){
   var result=new List<Cue>();Cue current=null;
   foreach(var word in data.words.OrderBy(w=>w.start).ThenBy(w=>w.end)){
    long start=Math.Max(0,Math.Min(duration,word.start)),end=Math.Max(start,Math.Min(duration,word.end));
    string value=Clean(word.text);if(end<=start||value.Length==0)continue;
    bool labelBetween=current!=null&&data.reviews.Any(r=>r.label=="Voz ininteligible"&&r.start<start&&r.end>current.end);
    if(current==null||labelBetween||start-current.end>Rate*7/10||end-current.start>Rate*6||current.text.Length+value.Length+1>78){
     current=new Cue{start=start,end=end,text=value};result.Add(current);
    }else{current.text+=" "+value;current.end=Math.Max(current.end,end);}
    if(value.EndsWith(".")||value.EndsWith("?")||value.EndsWith("!"))current=null;
   }
   foreach(var review in data.reviews.Where(r=>r.label=="Voz ininteligible")){
    long begin=Math.Max(0,Math.Min(duration,review.start)),finish=Math.Max(begin,Math.Min(duration,review.end));
    var pieces=new List<Cue>{new Cue{start=begin,end=finish,text="[voz ininteligible]"}};
    foreach(var word in data.words.Where(w=>w.start<finish&&w.end>begin)){
     var next=new List<Cue>();
     foreach(var piece in pieces){
      if(word.end<=piece.start||word.start>=piece.end){next.Add(piece);continue;}
      if(word.start>piece.start)next.Add(new Cue{start=piece.start,end=word.start,text=piece.text});
      if(word.end<piece.end)next.Add(new Cue{start=word.end,end=piece.end,text=piece.text});
     }
     pieces=next;
    }
    result.AddRange(pieces.Where(p=>p.end>p.start));
   }
   return result.OrderBy(c=>c.start).ThenBy(c=>c.end).ToList();
  }
  static string Wrap(string value){
   var lines=new List<string>();var line=new StringBuilder();
   foreach(string token in value.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)){
    if(line.Length>0&&line.Length+token.Length+1>42){lines.Add(line.ToString());line.Clear();}
    if(line.Length>0)line.Append(' ');line.Append(token);
   }
   if(line.Length>0)lines.Add(line.ToString());return String.Join("\n",lines);
  }
  public static string Render(TranscriptData data,double durationSeconds,string extension){
   if(data==null)throw new ArgumentNullException("data");
   string format=(extension??"").TrimStart('.').ToLowerInvariant();
   if(!Extensions.Contains(format))throw new Exception("Formato de subtítulos no admitido.");
   long duration=Math.Max(0,(long)Math.Round(durationSeconds*Rate));
   if(format=="txt")return Txt(data,duration);
   var cues=Cues(data,duration);var output=new StringBuilder();
   if(format=="vtt")output.Append("WEBVTT\r\n\r\n");
   if(format=="ass"){
    output.Append("[Script Info]\r\nScriptType: v4.00+\r\n\r\n[V4+ Styles]\r\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\r\nStyle: Default,Arial,24,&H00FFFFFF,&H000000FF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,2,0,2,10,10,10,1\r\n\r\n[Events]\r\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\r\n");
   }
   if(format=="ssa")output.Append("[Script Info]\r\nScriptType: v4.00\r\n\r\n[V4 Styles]\r\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, TertiaryColour, BackColour, Bold, Italic, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, AlphaLevel, Encoding\r\nStyle: Default,Arial,24,&H00FFFFFF,&H000000FF,&H00000000,&H00000000,0,0,1,2,0,2,10,10,10,0,1\r\n\r\n[Events]\r\nFormat: Marked, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\r\n");
   if(format=="ttml")output.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<tt xmlns=\"http://www.w3.org/ns/ttml\"><body><div>\r\n");
   int index=0;
   foreach(var cue in cues){index++;string caption=Wrap(cue.text);
    if(format=="srt")output.Append(index).Append("\r\n").Append(Clock(cue.start,',')).Append(" --> ").Append(Clock(cue.end,',')).Append("\r\n").Append(caption).Append("\r\n\r\n");
    else if(format=="vtt")output.Append(Clock(cue.start,'.')).Append(" --> ").Append(Clock(cue.end,'.')).Append("\r\n").Append(caption).Append("\r\n\r\n");
    else if(format=="sbv")output.Append(SbvClock(cue.start)).Append(',').Append(SbvClock(cue.end)).Append("\r\n").Append(caption).Append("\r\n\r\n");
    else if(format=="lrc")output.Append(LrcClock(cue.start)).Append(cue.text).Append("\r\n");
    else if(format=="ttml")output.Append("<p begin=\"").Append(Clock(cue.start,'.')).Append("\" end=\"").Append(Clock(cue.end,'.')).Append("\">").Append(SecurityElement.Escape(caption).Replace("\n","<br/>")).Append("</p>\r\n");
    else output.Append(format=="ssa"?"Dialogue: Marked=0,":"Dialogue: 0,").Append(AssClock(cue.start)).Append(',').Append(AssClock(cue.end)).Append(",Default,,0,0,0,,").Append(caption.Replace("{","\\{").Replace("}","\\}").Replace("\n","\\N")).Append("\r\n");
   }
   if(format=="ttml")output.Append("</div></body></tt>\r\n");
   return output.ToString();
  }
 }
}
