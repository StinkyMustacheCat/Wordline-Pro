using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace Wordline.Editing {
 public sealed class EmbeddedSubtitleOption {
  public string Name, Format, Content;
  public int StreamIndex=-1;
  public bool Canonical;
  public override string ToString(){return Name;}
 }
 public sealed class EmbeddedSubtitleScan {
  public readonly List<EmbeddedSubtitleOption> Options=new List<EmbeddedSubtitleOption>();
  public readonly List<string> Warnings=new List<string>();
 }
 public static class EmbeddedSubtitleImport {
  static readonly string[] TrackCodecs={"mov_text","subrip","ass","ssa","webvtt","text"};
  public static EmbeddedSubtitleScan Scan(string file,double duration,System.Threading.CancellationToken token){
   var scan=new EmbeddedSubtitleScan();string extension=Path.GetExtension(file).ToLowerInvariant();
   string muxer=extension==".wav"?"wav":extension==".mp4"?"mp4":extension==".mka"?"matroska":null;
   if(muxer==null)return scan;
   try{
    string canonical=WordlineTimedText.Read(file,muxer,token);
    if(canonical!=null){
     TranscriptImport.Parse(canonical,"txt",duration);
     scan.Options.Add(new EmbeddedSubtitleOption{Name="Wordline TXT · tiempos por palabra",Format="txt",Content=canonical,Canonical=true});
     return scan;
    }
   }catch(Exception ex){scan.Warnings.Add("El TXT Wordline incrustado no se pudo leer: "+ex.Message);}
   if(muxer=="wav"){
    try{
     string format;string content=WaveSubtitleMetadata.ReadGrouped(file,out format);
     if(content!=null)scan.Options.Add(new EmbeddedSubtitleOption{Name=format.ToUpperInvariant()+" · subtítulos del WAV",Format=format,Content=content});
    }catch(Exception ex){scan.Warnings.Add("Los subtítulos del WAV no se pudieron leer: "+ex.Message);}
    return scan;
   }
   try{
    string json=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=index,codec_type,codec_name:stream_tags=language,title -of json "+Tools.Q(file),token);
    var root=Store.Json().Deserialize<Dictionary<string,object>>(json);
    foreach(var stream in ((IEnumerable)root["streams"]).Cast<Dictionary<string,object>>()){
     if(Convert.ToString(stream["codec_type"])!="subtitle")continue;
     string codec=Convert.ToString(stream["codec_name"]);if(!TrackCodecs.Contains(codec))continue;
     var tags=stream.ContainsKey("tags")?stream["tags"] as Dictionary<string,object>:null;
     string language=tags!=null&&tags.ContainsKey("language")?Convert.ToString(tags["language"]):"";
     string title=tags!=null&&tags.ContainsKey("title")?Convert.ToString(tags["title"]):"";
     int index=Convert.ToInt32(stream["index"]);
     scan.Options.Add(new EmbeddedSubtitleOption{Name="Pista "+index+" · "+codec+(language.Length>0?" · "+language:"")+(title.Length>0?" · "+title:""),Format="srt",StreamIndex=index});
    }
   }catch(Exception ex){scan.Warnings.Add("No se pudieron examinar las pistas de subtítulos: "+ex.Message);}
   return scan;
  }
  public static TranscriptData Read(string file,EmbeddedSubtitleOption option,double duration,System.Threading.CancellationToken token){
   if(option==null)throw new ArgumentNullException("option");
   string format=option.Format,content=option.Content;
   if(option.StreamIndex>=0){
    string output=Path.Combine(Path.GetTempPath(),"wordline-track-"+Store.Id()+".srt");
    try{
     Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -nostdin -y -i "+Tools.Q(file)+" -map 0:"+option.StreamIndex+" -c:s srt -f srt "+Tools.Q(output),token);
     content=File.ReadAllText(output,new UTF8Encoding(false,true));format="srt";
    }finally{if(File.Exists(output))File.Delete(output);}
   }
   if(format=="ass"||format=="ssa"){
    string input=Path.Combine(Path.GetTempPath(),"wordline-ass-"+Store.Id()+".ass");
    string output=Path.ChangeExtension(input,".srt");
    try{
     File.WriteAllText(input,content,new UTF8Encoding(false));
     Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -nostdin -y -f ass -i "+Tools.Q(input)+" -c:s srt -f srt "+Tools.Q(output),token);
     content=File.ReadAllText(output,new UTF8Encoding(false,true));format="srt";
    }finally{if(File.Exists(input))File.Delete(input);if(File.Exists(output))File.Delete(output);}
   }
   if(format=="ttml")content=TtmlToSrt(content);
   if(format=="sbv")content=SbvToSrt(content);
   if(format=="ttml"||format=="sbv")format="srt";
   if(format=="lrc")return ReadLrc(content,duration);
   var data=TranscriptImport.Parse(content,format,duration);
   data.engine=option.Canonical?"TXT Wordline incrustado":"Subtítulos incrustados: "+option.Name;
   if(!option.Canonical)data.timing_detail="cue";
   return data;
  }
  static string Clock(string raw){
   TimeSpan value;if(!TimeSpan.TryParse(raw.Trim().Replace(',','.'),CultureInfo.InvariantCulture,out value)||value<TimeSpan.Zero)throw new Exception("Marca temporal incrustada inválida.");
   long ms=(long)Math.Round(value.TotalMilliseconds);return String.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00},{3:000}",ms/3600000,ms/60000%60,ms/1000%60,ms%1000);
  }
  static string SrtCue(int index,string start,string end,string text){return index+"\r\n"+Clock(start)+" --> "+Clock(end)+"\r\n"+text.Trim()+"\r\n\r\n";}
  static string TtmlToSrt(string source){
   var result=new StringBuilder();int index=0;
   foreach(Match hit in Regex.Matches(source,@"<p\b[^>]*\bbegin=""([^""]+)""[^>]*\bend=""([^""]+)""[^>]*>(.*?)</p>",RegexOptions.Singleline|RegexOptions.IgnoreCase)){
    string value=Regex.Replace(hit.Groups[3].Value,@"<br\s*/?>"," ",RegexOptions.IgnoreCase);
    value=System.Net.WebUtility.HtmlDecode(Regex.Replace(value,@"<[^>]+>",""));
    result.Append(SrtCue(++index,hit.Groups[1].Value,hit.Groups[2].Value,value));
   }
   if(index==0)throw new Exception("El TTML no contiene subtítulos reconocibles.");
   return result.ToString();
  }
  static string SbvToSrt(string source){
   var result=new StringBuilder();int index=0;
   foreach(string block in Regex.Split(source.Replace("\r\n","\n").Trim(),@"\n\s*\n")){
    string[] lines=block.Split('\n');if(lines.Length<2)continue;
    var times=Regex.Match(lines[0].Trim(),@"^(\d+:\d{2}\.\d{3}),(\d+:\d{2}\.\d{3})$");if(!times.Success)continue;
    result.Append(SrtCue(++index,"0:"+times.Groups[1].Value,"0:"+times.Groups[2].Value,String.Join(" ",lines.Skip(1))));
   }
   if(index==0)throw new Exception("El SBV no contiene subtítulos reconocibles.");
   return result.ToString();
  }
  static TranscriptData ReadLrc(string source,double duration){
   var hits=new List<Tuple<long,string>>();
   foreach(string line in source.Replace("\r\n","\n").Split('\n')){
    var hit=Regex.Match(line.Trim(),@"^\[(\d+):(\d{2})\.(\d{2})\](.*)$");if(!hit.Success)continue;
    long start=(long.Parse(hit.Groups[1].Value)*60+long.Parse(hit.Groups[2].Value))*48000+long.Parse(hit.Groups[3].Value)*480;
    string value=hit.Groups[4].Value.Trim();if(value.Length>0)hits.Add(Tuple.Create(start,value));
   }
   hits=hits.OrderBy(h=>h.Item1).ToList();long limit=(long)Math.Round(duration*48000);
   var data=new TranscriptData{engine="LRC incrustado · fin estimado",timing_detail="cue",complete=false};
   for(int i=0;i<hits.Count;i++){
    long start=hits[i].Item1,end=Math.Min(limit,i+1<hits.Count?hits[i+1].Item1:start+96000);
    if(start<0||start>=limit||end<=start)continue;
    data.words.Add(new TranscriptWord{id=Store.Id(),text=hits[i].Item2,start=start,end=end,corrected=true,timing_uncertain=true});
   }
   if(data.words.Count==0)throw new Exception("El LRC no contiene texto temporizado dentro del audio.");
   return data;
  }
 }
}
