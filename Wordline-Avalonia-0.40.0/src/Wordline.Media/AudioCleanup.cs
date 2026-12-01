using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Wordline.Editing {
 public static class AudioCleanup {
  public static List<CleanupSuggestion> Silence(Project project,TranscriptData transcript,CancellationToken token,out IReadOnlyList<double> levels){
   var result=new List<CleanupSuggestion>();double duration=project.Active.Length;
   var measured = new List<double>();levels=measured;
   if(duration<.8)return result;
   AudioMedia.Verify(project,token);
   double sum=0;int frames=0,carry=0;var buffer=new byte[32768];
   using(var process=AudioRender.StartStream(project,0,duration)){
    string error="";process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)error+=e.Data+"\n";};process.BeginErrorReadLine();
    using(token.Register(()=>{try{if(!process.HasExited)process.Kill();}catch{}})){
     int read;var pending=new byte[4];
     while((read=process.StandardOutput.BaseStream.Read(buffer,0,buffer.Length))>0){
      token.ThrowIfCancellationRequested();int index=0;
      if(carry>0){while(carry<4&&index<read)pending[carry++]=buffer[index++];if(carry==4){Accumulate(pending,0,ref sum,ref frames,measured);carry=0;}}
      for(;index+3<read;index+=4)Accumulate(buffer,index,ref sum,ref frames,measured);
      while(index<read)pending[carry++]=buffer[index++];
     }
     if(frames>0)measured.Add(Math.Sqrt(sum/frames));
     process.WaitForExit();token.ThrowIfCancellationRequested();if(process.ExitCode!=0)throw new Exception("No se pudo analizar el silencio: "+error);
    }
   }
   int first=-1;
   for(int i=0;i<=levels.Count;i++){
    bool quiet=i<levels.Count&&levels[i]<.007;
    if(quiet&&first<0)first=i;
    if(!quiet&&first>=0){
     double start=first*.1,end=Math.Min(duration,i*.1);first=-1;
     if(end-start<.65)continue;
     double cutStart=start+.15,cutEnd=end-.15;
     if(cutEnd-cutStart<.35)continue;
     long a=(long)Math.Round(cutStart*48000),b=(long)Math.Round(cutEnd*48000);
     if(transcript.words.Any(w=>w.start<b&&w.end>a)||transcript.reviews.Any(r=>!r.resolved&&r.start<b&&r.end>a))continue;
     result.Add(new CleanupSuggestion{Start=cutStart,End=cutEnd,Kind="Silencio medido",Description="Conservar 150 ms a cada lado"});
    }
   }
   return result;
  }
  static void Accumulate(byte[] data,int at,ref double sum,ref int frames,List<double> levels){
   short left=(short)(data[at]|data[at+1]<<8),right=(short)(data[at+2]|data[at+3]<<8);
   double a=left/32768.0,b=right/32768.0;sum+=(a*a+b*b)/2;frames++;
   if(frames>=4800){levels.Add(Math.Sqrt(sum/frames));sum=0;frames=0;}
  }
 }
}
