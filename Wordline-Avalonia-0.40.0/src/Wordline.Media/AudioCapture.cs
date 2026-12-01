using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Wordline.Editing {
 public sealed class InputDevice {
  public uint Id;public string Name;
  public override string ToString(){return Name;}
 }
 public sealed class AudioCapture:IDisposable {
  [StructLayout(LayoutKind.Sequential,Pack=2)]struct WaveFormat {
   public ushort tag,channels;public uint rate,bytesPerSecond;public ushort blockAlign,bits,extra;
  }
  [StructLayout(LayoutKind.Sequential)]struct WaveHeader {
   public IntPtr data;public uint length,recorded;public IntPtr user;public uint flags,loops;public IntPtr next,reserved;
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct WaveInCaps {
   public ushort manufacturer,product;public uint version;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
   public uint formats;public ushort channels,reserved;
  }
  [DllImport("winmm.dll")]static extern uint waveInGetNumDevs();
  [DllImport("winmm.dll",CharSet=CharSet.Unicode)]static extern int waveInGetDevCaps(uint id,out WaveInCaps caps,uint size);
  [DllImport("winmm.dll")]static extern int waveInOpen(out IntPtr handle,uint device,ref WaveFormat format,IntPtr callback,IntPtr instance,uint flags);
  [DllImport("winmm.dll")]static extern int waveInPrepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveInAddBuffer(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveInStart(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveInStop(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveInReset(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveInUnprepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")]static extern int waveInClose(IntPtr handle);
  const uint Done=1;
  sealed class Block {public IntPtr Data,Header;public bool Queued;}
  readonly uint device;readonly string path;readonly Task worker;
  readonly object peakLock=new object();readonly Queue<float> livePeaks=new Queue<float>();
  int peakFrames,peakValue;volatile bool clipped;
  volatile bool stopping,finished,paused,muted;volatile string error;volatile int level;
  long dataBytes;int rate=48000,channels=1;
  public string Path {get{return path;}}
  public string Error {get{return error;}}
  public bool IsFinished {get{return finished;}}
  public double Duration {get{return Interlocked.Read(ref dataBytes)/(double)(rate*channels*2);}}
  public int Level {get{return level;}}
  public bool Clipped {get{return clipped;}}
  public bool IsPaused {get{return paused;}set{paused=value;}}
  public bool IsMuted {get{return muted;}set{muted=value;}}
  public float[] TakePeaks(){lock(peakLock){var result=livePeaks.ToArray();livePeaks.Clear();return result;}}
  public static List<InputDevice> Devices(){
   var result=new List<InputDevice>();uint count=waveInGetNumDevs();
   for(uint id=0;id<count;id++){WaveInCaps caps;if(waveInGetDevCaps(id,out caps,(uint)Marshal.SizeOf(typeof(WaveInCaps)))==0)result.Add(new InputDevice{Id=id,Name=caps.name});}
   return result;
  }
  public static bool RepairInterruptedWav(string wavPath){
   if(!File.Exists(wavPath))return false;
   using(var file=new FileStream(wavPath,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    if(file.Length<=44||file.Length-44>uint.MaxValue-36)return false;
    using(var reader=new BinaryReader(file,Encoding.ASCII,true)){
     if(Encoding.ASCII.GetString(reader.ReadBytes(4))!="RIFF")return false;
     file.Position=8;if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="WAVEfmt ")return false;
     file.Position=36;if(Encoding.ASCII.GetString(reader.ReadBytes(4))!="data")return false;
    }
    uint bytes=(uint)(file.Length-44);using(var writer=new BinaryWriter(file,Encoding.ASCII,true)){
     file.Position=4;writer.Write(36+bytes);file.Position=40;writer.Write(bytes);writer.Flush();file.Flush(true);
    }
    return true;
   }
  }
  static void Require(int code,string message){if(code!=0)throw new Exception(message+" (Windows audio: "+code+")");}
  public AudioCapture(uint input,string wavPath){device=input;path=System.IO.Path.GetFullPath(wavPath);worker=Task.Run((Action)Run);}
  static void Header(BinaryWriter writer,int sampleRate,int channelCount,uint bytes){
   long cursor=Math.Max(44,writer.BaseStream.Position);
   writer.Seek(0,SeekOrigin.Begin);writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+bytes);
   writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)channelCount);
   writer.Write(sampleRate);writer.Write(sampleRate*channelCount*2);writer.Write((short)(channelCount*2));writer.Write((short)16);
   writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(bytes);writer.BaseStream.Position=cursor;
  }
  static bool IsDone(Block block){return (Marshal.PtrToStructure<WaveHeader>(block.Header).flags&Done)!=0;}
  void Run(){
   IntPtr handle=IntPtr.Zero;var blocks=new List<Block>();uint size=(uint)Marshal.SizeOf(typeof(WaveHeader));
   try{
    WaveFormat format=new WaveFormat();int result=-1;
    foreach(var candidate in new[]{new{Rate=48000,Channels=1},new{Rate=44100,Channels=1},new{Rate=48000,Channels=2},new{Rate=16000,Channels=1}}){
     format=new WaveFormat{tag=1,channels=(ushort)candidate.Channels,rate=(uint)candidate.Rate,bytesPerSecond=(uint)(candidate.Rate*candidate.Channels*2),blockAlign=(ushort)(candidate.Channels*2),bits=16};
     result=waveInOpen(out handle,device,ref format,IntPtr.Zero,IntPtr.Zero,0);
     if(result==0){rate=candidate.Rate;channels=candidate.Channels;break;}
    }
    Require(result,"No se pudo abrir el micrófono");
    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
    using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))using(var writer=new BinaryWriter(file)){
     Header(writer,rate,channels,0);
     for(int n=0;n<4;n++){
      var block=new Block{Data=Marshal.AllocHGlobal(rate*channels*2/20),Header=Marshal.AllocHGlobal((int)size)};
      blocks.Add(block);Marshal.StructureToPtr(new WaveHeader{data=block.Data,length=(uint)(rate*channels*2/20)},block.Header,false);
      Require(waveInPrepareHeader(handle,block.Header,size),"No se pudo preparar el micrófono");block.Queued=true;
      Require(waveInAddBuffer(handle,block.Header,size),"No se pudo iniciar una muestra");
     }
     Require(waveInStart(handle),"No se pudo empezar a grabar");
     var checkpoint=Stopwatch.StartNew();
     while(!stopping){
      foreach(var block in blocks)if(block.Queued&&IsDone(block))Drain(writer,handle,block,size,true);
      if(dataBytes>uint.MaxValue-36)throw new Exception("La toma superó el límite de WAV; detén y crea una nueva toma.");
      if(checkpoint.ElapsedMilliseconds>=500){Header(writer,rate,channels,(uint)dataBytes);writer.Flush();file.Flush(false);checkpoint.Restart();}
      Thread.Sleep(12);
     }
     waveInStop(handle);waveInReset(handle);
     foreach(var block in blocks)if(block.Queued)Drain(writer,handle,block,size,false);
     Header(writer,rate,channels,(uint)dataBytes);writer.Flush();file.Flush(true);
    }
   }catch(Exception ex){error=ex.Message;}
   finally{
    if(handle!=IntPtr.Zero){waveInReset(handle);foreach(var block in blocks)if(block.Queued)waveInUnprepareHeader(handle,block.Header,size);waveInClose(handle);}
    foreach(var block in blocks){if(block.Header!=IntPtr.Zero)Marshal.FreeHGlobal(block.Header);if(block.Data!=IntPtr.Zero)Marshal.FreeHGlobal(block.Data);}
    finished=true;
   }
  }
  void Drain(BinaryWriter writer,IntPtr handle,Block block,uint size,bool requeue){
   var header=Marshal.PtrToStructure<WaveHeader>(block.Header);int bytes=(int)header.recorded;
   Require(waveInUnprepareHeader(handle,block.Header,size),"No se pudo cerrar una muestra");block.Queued=false;
   if(bytes>0){
    if(paused){level=0;if(requeue&&!stopping){Marshal.StructureToPtr(new WaveHeader{data=block.Data,length=(uint)(rate*channels*2/20)},block.Header,false);Require(waveInPrepareHeader(handle,block.Header,size),"No se pudo preparar una muestra");Require(waveInAddBuffer(handle,block.Header,size),"No se pudo continuar la grabación");block.Queued=true;}return;}
    var data=new byte[bytes];Marshal.Copy(block.Data,data,0,bytes);if(muted)Array.Clear(data,0,data.Length);writer.Write(data);Interlocked.Add(ref dataBytes,bytes);
    int peak=0,frameBytes=channels*2;
    for(int i=0;i+frameBytes<=bytes;i+=frameBytes){
     int framePeak=0;for(int channel=0;channel<channels;channel++){int j=i+channel*2;short sample=(short)(data[j]|(data[j+1]<<8));framePeak=Math.Max(framePeak,Math.Abs((int)sample));}
     peak=Math.Max(peak,framePeak);peakValue=Math.Max(peakValue,framePeak);peakFrames++;
     if(framePeak>=32760)clipped=true;
     if(peakFrames>=rate/100){lock(peakLock)livePeaks.Enqueue(peakValue/32768f);peakFrames=0;peakValue=0;}
    }
    level=Math.Min(1000,peak*1000/32768);
   }
   if(requeue&&!stopping){Marshal.StructureToPtr(new WaveHeader{data=block.Data,length=(uint)(rate*channels*2/20)},block.Header,false);Require(waveInPrepareHeader(handle,block.Header,size),"No se pudo preparar una muestra");Require(waveInAddBuffer(handle,block.Header,size),"No se pudo continuar la grabación");block.Queued=true;}
  }
  public Task StopAsync(){stopping=true;return worker;}
  public void Dispose(){stopping=true;}
 }
}
