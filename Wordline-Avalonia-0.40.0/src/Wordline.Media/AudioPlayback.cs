using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Wordline.Editing {
 // PCM is decoded in small blocks and queued directly to the Windows audio device.
 public sealed class AudioPlayback:IDisposable {
  [StructLayout(LayoutKind.Sequential,Pack=2)]struct WaveFormat {
   public ushort tag,channels;public uint rate,bytesPerSecond;public ushort blockAlign,bits,extra;
  }
  [StructLayout(LayoutKind.Sequential)]struct WaveHeader {
   public IntPtr data;public uint length,recorded;public IntPtr user;public uint flags,loops;public IntPtr next,reserved;
  }
  [DllImport("winmm.dll")]static extern int waveOutOpen(out IntPtr handle,uint device,ref WaveFormat format,IntPtr callback,IntPtr instance,uint flags);
  [DllImport("winmm.dll")]static extern int waveOutPrepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveOutWrite(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveOutUnprepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveOutReset(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutPause(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutRestart(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutClose(IntPtr handle);
  const uint Done=1;
  sealed class Block {public IntPtr Data,Header;public bool Queued;}
  readonly CancellationTokenSource cancel=new CancellationTokenSource();
  readonly Stopwatch clock=new Stopwatch();
  readonly object state=new object();
  readonly Project project;readonly double start,end,speed;
  IntPtr playbackHandle;bool started,paused;
  Process process;volatile bool finished;volatile string error;
  public bool IsFinished {get{return finished;}}
  public string Error {get{return error;}}
  public double PositionSeconds {get{lock(state)return start+(started?Math.Min(end-start,clock.Elapsed.TotalSeconds*speed):0);}}
  public bool HasStarted {get{lock(state)return started;}}
  public bool IsPaused {get{lock(state)return paused;}}
  public void Pause(){lock(state){if(finished||paused)return;if(playbackHandle!=IntPtr.Zero)Require(waveOutPause(playbackHandle),"No se pudo pausar audio");paused=true;clock.Stop();}}
  public void Resume(){lock(state){if(finished||!paused)return;if(playbackHandle!=IntPtr.Zero)Require(waveOutRestart(playbackHandle),"No se pudo reanudar audio");paused=false;if(started)clock.Start();}}
  public AudioPlayback(Project snapshot,double from,double until,double playbackSpeed=1){if(playbackSpeed<.5||playbackSpeed>3)throw new ArgumentOutOfRangeException("playbackSpeed");project=snapshot;start=from;end=until;speed=playbackSpeed;Task.Run((Action)Run);}
  static void Require(int code,string action){if(code!=0)throw new Exception(action+" (Windows audio: "+code+")");}
  static bool IsDone(Block block){return (Marshal.PtrToStructure<WaveHeader>(block.Header).flags&Done)!=0;}
  void Run(){
   IntPtr handle=IntPtr.Zero;var blocks=new List<Block>();uint headerSize=(uint)Marshal.SizeOf(typeof(WaveHeader));
   try{
    foreach(var asset in project.assets)if(project.Active.clips.Exists(c=>c.asset_id==asset.id)&&!System.IO.File.Exists(asset.locator.path))throw new Exception("Audio no encontrado: "+asset.name);
    process=AudioRender.StartStream(project,start,end,speed);
    var diagnostics=new StringBuilder();process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(diagnostics)diagnostics.AppendLine(e.Data);};process.BeginErrorReadLine();
    var format=new WaveFormat{tag=1,channels=2,rate=48000,bytesPerSecond=192000,blockAlign=4,bits=16,extra=0};
    Require(waveOutOpen(out handle,0xffffffff,ref format,IntPtr.Zero,IntPtr.Zero,0),"No se pudo abrir la salida de audio");
    lock(state){playbackHandle=handle;if(paused)Require(waveOutPause(handle),"No se pudo pausar audio");}
    for(int n=0;n<4;n++){var block=new Block{Data=Marshal.AllocHGlobal(38400),Header=Marshal.AllocHGlobal((int)headerSize)};blocks.Add(block);}
    bool eof=false;
    while(!cancel.IsCancellationRequested){
     bool active=false;
     foreach(var block in blocks){
      if(cancel.IsCancellationRequested)break;
      if(block.Queued&&!IsDone(block)){active=true;continue;}
      if(block.Queued){Require(waveOutUnprepareHeader(handle,block.Header,headerSize),"No se pudo liberar audio");block.Queued=false;}
      if(eof)continue;
      byte[] data=new byte[38400];int read=0;
      while(read<data.Length){int got=process.StandardOutput.BaseStream.Read(data,read,data.Length-read);if(got==0){eof=true;break;}read+=got;}
      read-=read%4;if(read==0)continue;
      Marshal.Copy(data,0,block.Data,read);
      Marshal.StructureToPtr(new WaveHeader{data=block.Data,length=(uint)read},block.Header,false);
      Require(waveOutPrepareHeader(handle,block.Header,headerSize),"No se pudo preparar audio");block.Queued=true;
      Require(waveOutWrite(handle,block.Header,headerSize),"No se pudo reproducir audio");
      active=true;lock(state){if(!started){started=true;if(!paused)clock.Start();}}
     }
     if(eof&&!active)break;
     Thread.Sleep(10);
    }
    if(!cancel.IsCancellationRequested){process.WaitForExit();if(process.ExitCode!=0)throw new Exception(diagnostics.Length>0?diagnostics.ToString():"Falló la decodificación del audio.");}
   }catch(Exception ex){if(!cancel.IsCancellationRequested)error=ex.Message;}
   finally{
    lock(state){clock.Stop();playbackHandle=IntPtr.Zero;}
    if(process!=null){try{if(!process.HasExited)process.Kill();process.WaitForExit();}catch{}try{process.Dispose();}catch{}}
    if(handle!=IntPtr.Zero){waveOutReset(handle);foreach(var block in blocks)if(block.Queued)waveOutUnprepareHeader(handle,block.Header,headerSize);waveOutClose(handle);}
    foreach(var block in blocks){if(block.Header!=IntPtr.Zero)Marshal.FreeHGlobal(block.Header);if(block.Data!=IntPtr.Zero)Marshal.FreeHGlobal(block.Data);}
    finished=true;
   }
  }
  public void Dispose(){cancel.Cancel();try{if(process!=null&&!process.HasExited)process.Kill();}catch{}}
 }
}
