using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using Wordline.Editing;

namespace Wordline.Editing {
 public sealed class RecognitionWord {public double start,end;public string text;}
 public sealed class RecognitionReview {public double start,end;public string label,suggestion;}
 public sealed class RecognitionOutput {
  public string engine,language;
  public List<RecognitionWord> words=new List<RecognitionWord>();
  public List<RecognitionReview> reviews=new List<RecognitionReview>();
 }
 public static class VoiceAnalysis {
  static string N(double value){return value.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);}
  public static TranscriptData Run(Project project,double from,double until,string language,CancellationToken token){
   if(until-from<0.2)throw new Exception("Selecciona al menos 0,2 segundos para analizar.");
   string folder=Path.Combine(Path.GetTempPath(),"Wordline-ASR-"+Store.Id());
   Directory.CreateDirectory(folder);
   string wav=Path.Combine(folder,"audio.wav");
   try{
    AudioMedia.Verify(project,token);
    AudioRender.RenderRange(project,wav,from,until,token);
    return Recognize(wav,Path.Combine(folder,"result.json"),until-from,language,token);
   }finally{try{File.Delete(wav);}catch{}try{File.Delete(Path.Combine(folder,"result.json"));}catch{}try{Directory.Delete(folder);}catch{}}
  }
  public static TranscriptData RunFile(string file,double from,double until,string language,CancellationToken token){
   if(until-from<0.2)throw new Exception("La toma provisional es demasiado breve.");
   string folder=Path.Combine(Path.GetTempPath(),"Wordline-Live-"+Store.Id());
   Directory.CreateDirectory(folder);string wav=Path.Combine(folder,"audio.wav"),json=Path.Combine(folder,"result.json");
   try{
    string arguments="-hide_banner -loglevel error -nostdin -y -ss "+N(from)+" -t "+N(until-from)+" -i "+Tools.Q(file)+" -vn -ac 1 -ar 16000 -c:a pcm_s16le "+Tools.Q(wav);
    Tools.Run(Tools.FFmpeg,arguments,token);
    return Recognize(wav,json,until-from,language,token);
   }finally{try{File.Delete(wav);}catch{}try{File.Delete(json);}catch{}try{Directory.Delete(folder);}catch{}}
  }
  static TranscriptData Recognize(string wav,string json,double duration,string language,CancellationToken token){
    string root=Tools.Root;
    string python=Path.Combine(root,"runtime","python","python.exe");
    string script=Path.Combine(root,"runtime","asr","wordline_asr.pyc");
    string model=Path.Combine(root,"runtime","models","asr");
    if(!File.Exists(python)||!File.Exists(script)||!File.Exists(Path.Combine(model,"model.bin")))throw new Exception("Falta el motor local de transcripción. Consulta la guía de compilación para preparar Python, el módulo de voz y el modelo.");
    token.ThrowIfCancellationRequested();
    var errors=new StringBuilder();
    string arguments=Tools.Q(script)+" --input "+Tools.Q(wav)+" --output "+Tools.Q(json)+" --model "+Tools.Q(model)+" --language "+Tools.Q(language);
    using(var process=Tools.Start(python,arguments)){
     process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(errors)errors.AppendLine(e.Data);};
     process.BeginErrorReadLine();
     using(token.Register(()=>{try{if(!process.HasExited)process.Kill();}catch{}})){
      process.StandardOutput.ReadToEnd();process.WaitForExit();token.ThrowIfCancellationRequested();
      if(process.ExitCode!=0)throw new Exception("El reconocimiento local falló: "+errors.ToString().Trim());
     }
    }
    if(!File.Exists(json))throw new Exception("El motor no generó una transcripción.");
    var result=Store.Json().Deserialize<RecognitionOutput>(File.ReadAllText(json,Encoding.UTF8));
    if(result==null||result.words==null||result.reviews==null)throw new Exception("El resultado del reconocimiento es inválido.");
    var data=new TranscriptData{engine=result.engine??"Whisper local",language=result.language??language,complete=true};
    long length=(long)Math.Round(duration*48000);
    foreach(var word in result.words){
     long a=(long)Math.Round(word.start*48000),b=(long)Math.Round(word.end*48000);
     if(a>=0&&b>a&&a<length&&!String.IsNullOrWhiteSpace(word.text))data.words.Add(new TranscriptWord{id=Store.Id(),start=a,end=Math.Min(b,length),text=word.text.Trim(),corrected=false});
    }
    foreach(var review in result.reviews){
     long a=(long)Math.Round(review.start*48000),b=(long)Math.Round(review.end*48000);
     if(a>=0&&b>a&&a<length)data.reviews.Add(new ReviewSpan{id=Store.Id(),start=a,end=Math.Min(b,length),label=review.label??"Pendiente",suggestion=review.suggestion,resolved=false});
    }
    return data;
  }
 }
}
