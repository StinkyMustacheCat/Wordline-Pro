using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wordline.Editing {
 public static class TranscriptImport {
  static readonly Regex Timing=new Regex(@"^\s*(\d{1,2}:)?\d{1,2}:\d{2}[.,]\d{3}\s+-->\s+(\d{1,2}:)?\d{1,2}:\d{2}[.,]\d{3}(\s+.*)?$",RegexOptions.CultureInvariant);
  static long ReadTime(string raw){
   string[] pieces=raw.Trim().Replace(',','.').Split(':');if(pieces.Length<2||pieces.Length>3)throw new Exception("Marca temporal de subtítulo inválida.");
   double total=0,multiplier=1;
   for(int i=pieces.Length-1;i>=0;i--){double part;if(!Double.TryParse(pieces[i],NumberStyles.Float,CultureInfo.InvariantCulture,out part)||part<0||Double.IsInfinity(part)||Double.IsNaN(part))throw new Exception("Marca temporal de subtítulo inválida.");total+=part*multiplier;multiplier*=60;}
   return (long)Math.Round(total*48000);
  }
  public static TranscriptData Parse(string source,string extension,double audioSeconds){
   string kind=(extension??"").TrimStart('.').ToLowerInvariant();if(kind!="srt"&&kind!="vtt"&&kind!="txt")throw new Exception("Importa un archivo SRT, WebVTT o TXT de Wordline.");
   if(String.IsNullOrWhiteSpace(source))throw new Exception("El archivo de subtítulos está vacío.");
   if(kind=="txt")return ParseWordlineText(source,audioSeconds);
   string normalized=source.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n');
   if(kind=="vtt"){
    if(!normalized.StartsWith("WEBVTT",StringComparison.Ordinal))throw new Exception("Falta la cabecera WEBVTT.");
    int newline=normalized.IndexOf('\n');normalized=newline<0?"":normalized.Substring(newline+1);
   }
   var data=new TranscriptData{engine="Subtítulos importados",language="",complete=false,timing_detail="cue"};
   long limit=(long)Math.Round(audioSeconds*48000);
   foreach(string block in Regex.Split(normalized.Trim(),@"\n\s*\n")){
    string[] lines=block.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();if(lines.Length==0)continue;
    if(kind=="vtt"&&(lines[0].StartsWith("NOTE")||lines[0]=="STYLE"||lines[0]=="REGION"))continue;
    int timingIndex=Array.FindIndex(lines,x=>x.Contains("-->"));
    if(timingIndex<0||timingIndex>1||!Timing.IsMatch(lines[timingIndex])||timingIndex==lines.Length-1)throw new Exception("Bloque de subtítulo inválido: "+lines[0]);
    string[] edges=lines[timingIndex].Split(new[]{"-->"},StringSplitOptions.None);
    long start=ReadTime(edges[0]);long end=ReadTime(Regex.Split(edges[1].Trim(),@"\s+")[0]);
    if(start<0||end<=start||end>limit)throw new Exception("Un subtítulo queda fuera del audio o tiene tiempos inválidos.");
    string value=String.Join(" ",lines.Skip(timingIndex+1)).Trim();
    value=Regex.Replace(value,@"<[^>]+>","").Trim();
    if(value.Length==0)throw new Exception("Hay un subtítulo sin texto.");
    data.words.Add(new TranscriptWord{id=Store.Id(),start=start,end=end,text=value,corrected=true});
   }
   if(data.words.Count==0)throw new Exception("No se encontraron subtítulos con tiempo.");
   data.words=data.words.OrderBy(w=>w.start).ToList();
   for(int i=1;i<data.words.Count;i++)if(data.words[i].start<data.words[i-1].end)throw new Exception("Los subtítulos se superponen. Corrige el archivo antes de importar.");
   return data;
  }
  static TranscriptData ParseWordlineText(string source,double audioSeconds){
   string[] lines=source.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n').Split('\n');
   var data=new TranscriptData{engine="TXT de Wordline importado",language="",complete=false,timing_detail="word"};
   long limit=(long)Math.Round(audioSeconds*48000),previousEnd=0,previousStart=-1;
   bool unit=false,format=false,content=false,previousTag=false;
   var timed=new Regex(@"^(\d+\.\d{3})\s+(\d+\.\d{3})\s+(.+)$",RegexOptions.CultureInvariant);
   var marker=new Regex(@"^\[(PAUSA|VOZ ININTELIGIBLE|POSIBLE VOZ|SONIDO SIN IDENTIFICAR|SIN TEXTO)\s+(\d+\.\d{3})\]$",RegexOptions.CultureInvariant);
   for(int i=0;i<lines.Length;i++){
    string line=lines[i].Trim();if(line.Length==0)continue;
    if(!content&&line=="UNIDAD: segundos (precisión de milisegundos)"){unit=true;continue;}
    if(!content&&line=="FORMATO: inicio fin contenido"){format=true;continue;}
    if(!unit||!format)throw new Exception("Falta la cabecera del TXT de Wordline (línea "+(i+1)+").");
    content=true;var hit=timed.Match(line);
    if(!hit.Success)throw new Exception("Línea de tiempo inválida en la línea "+(i+1)+".");
    long start=Milliseconds(hit.Groups[1].Value),end=Milliseconds(hit.Groups[2].Value);
    if(end<=start||start<previousStart||end>limit+24)throw new Exception("Tiempos fuera de orden o del audio en la línea "+(i+1)+".");
    // The TXT stores milliseconds, while the editor uses 48 kHz samples.
    end=Math.Min(end,limit);if(end<=start)throw new Exception("Intervalo demasiado corto en la línea "+(i+1)+".");
    string value=hit.Groups[3].Value.Trim();var tag=marker.Match(value);
    if(value.StartsWith("[",StringComparison.Ordinal)&&!tag.Success)throw new Exception("Etiqueta de revisión desconocida en la línea "+(i+1)+".");
    if(previousTag&&start<previousEnd)throw new Exception("La línea se superpone a una marca de revisión en la línea "+(i+1)+".");
    if(tag.Success){
     if(start<previousEnd)throw new Exception("La marca de revisión se superpone a otra línea en la línea "+(i+1)+".");
     if(Math.Abs((end-start)-Milliseconds(tag.Groups[2].Value))>48)throw new Exception("Duración de la etiqueta incoherente en la línea "+(i+1)+".");
     string label=tag.Groups[1].Value;
     if(label!="SIN TEXTO")data.reviews.Add(new ReviewSpan{id=Store.Id(),start=start,end=end,label=label=="PAUSA"?"Pausa":label=="VOZ ININTELIGIBLE"?"Voz ininteligible":label=="POSIBLE VOZ"?"Posible voz":"Sonido sin identificar",resolved=label=="PAUSA"});
    }else data.words.Add(new TranscriptWord{id=Store.Id(),start=start,end=end,text=value,corrected=true});
    previousStart=start;previousEnd=Math.Max(previousEnd,end);previousTag=tag.Success;
   }
   if(!unit||!format||!content||data.words.Count==0)throw new Exception("No se encontraron palabras en un TXT válido de Wordline.");
   if(data.words.Any(w=>w.text.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Length!=1))data.timing_detail="cue";
   return data;
  }
  static long Milliseconds(string text){
   double seconds;
   if(!Double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out seconds)||Double.IsNaN(seconds)||Double.IsInfinity(seconds)||seconds<0||seconds>long.MaxValue/48000.0)throw new Exception("Marca temporal inválida en TXT de Wordline.");
   return (long)Math.Round(seconds*48000);
  }
 }
}
