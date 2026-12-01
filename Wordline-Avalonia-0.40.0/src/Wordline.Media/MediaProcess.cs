using System; using System.IO; using System.Diagnostics; using System.Globalization; using System.Threading;
namespace Wordline.Editing {
 public static class Tools {
  public static string Root=AppDomain.CurrentDomain.BaseDirectory;
  public static string FFmpeg{get{return Path.Combine(Root,"runtime","ffmpeg.exe");}}
  public static string FFprobe{get{return Path.Combine(Root,"runtime","ffprobe.exe");}}
  public static string Q(string s){return "\""+s.Replace("\"","\\\"")+"\"";}
  public static string N(double n){return n.ToString("0.#########",CultureInfo.InvariantCulture);}
  public static Process Start(string exe,string args){var p=new Process();p.StartInfo=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};p.Start();return p;}
  public static string Run(string exe,string args,CancellationToken token){using(var p=Start(exe,args)){string err="";p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)err+=e.Data+"\n";};p.BeginErrorReadLine();using(token.Register(()=>{try{p.Kill();}catch{}})){string data=p.StandardOutput.ReadToEnd();p.WaitForExit();token.ThrowIfCancellationRequested();if(p.ExitCode!=0)throw new Exception(err.Length>1800?err.Substring(err.Length-1800):err);return data;}}}
 }
}
