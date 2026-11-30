using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using Wordline.Editing;

class Checkpoint {
 static int passed;
 static void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
 static void Main(string[] args){
  Tools.Root=Path.GetFullPath(args[0]);string input=Path.GetFullPath(args[1]),testFolder=Path.GetFullPath(args[2]);Directory.CreateDirectory(testFolder);
  var asset=AudioMedia.Inspect(input,CancellationToken.None);
  Check(asset.streams.Count==1&&asset.streams[0].kind=="audio"&&asset.streams[0].duration.Seconds>1.9,"inspección de audio y duración");
  var devices=AudioCapture.Devices();Check(devices.Select(x=>x.Id).Distinct().Count()==devices.Count,"enumeración segura de micrófonos disponibles");
  string interrupted=Path.Combine(testFolder,"interrupted-take.wav");
  using(var file=new FileStream(interrupted,FileMode.Create,FileAccess.Write,FileShare.None))using(var writer=new BinaryWriter(file)){
   writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));writer.Write((uint)36);writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
   writer.Write((uint)16);writer.Write((ushort)1);writer.Write((ushort)1);writer.Write((uint)48000);writer.Write((uint)96000);writer.Write((ushort)2);writer.Write((ushort)16);
   writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));writer.Write((uint)0);
   for(int i=0;i<96000;i++)writer.Write((short)(Math.Sin(i*2*Math.PI*440/48000)*12000));
  }
  Check(AudioCapture.RepairInterruptedWav(interrupted)&&AudioMedia.Inspect(interrupted,CancellationToken.None).streams[0].duration.Seconds>1.9,"recuperación de WAV interrumpido conserva las muestras");
  string originalHash=asset.sha256;
  var peaks=AudioWaveform.Peaks(asset,300,CancellationToken.None);
  Check(peaks.Length==300&&peaks.Any(x=>x>0.01f),"forma de onda con señal");
  var detail=AudioWaveform.Detail(asset,1200,CancellationToken.None);
  Check(detail.Length==1200&&detail.Rms.Any(x=>x>.01f)&&detail.Peak.Zip(detail.Rms,(p,r)=>p>=r).All(x=>x),"onda detallada conserva picos y nivel medio");
  var editor=new Editor();editor.Reset(Store.NewAudio());
  Check(editor.Project.format=="wordline-project"&&editor.Project.Active.tracks.All(t=>t.kind=="audio")&&editor.Project.Active.width==0,"proyecto Wordline independiente y sin secuencia visual");
  string track=editor.Project.Active.tracks[0].id,clipId=null;
  editor.Commit(p=>clipId=AudioMedia.Insert(p,asset,track,0));
  Check(editor.Project.Active.clips.Count==1,"importación a timeline");
  editor.Cut(clipId,.75);
  Check(editor.Project.Active.clips.Count==2&&Math.Abs(editor.Project.Active.clips.Min(c=>c.End)-.75)<.0001,"corte de audio en cuadrícula de muestras");
  editor.Undo();Check(editor.Project.Active.clips.Count==1,"deshacer corte");
  editor.Redo();Check(editor.Project.Active.clips.Count==2,"rehacer corte");
  var right=editor.Project.Active.clips.OrderBy(c=>c.timeline_start.Seconds).Last();
  editor.Trim(right.id,true,1.0);
  Check(Math.Abs(editor.Project.Active.clips.Find(c=>c.id==right.id).source_in.Seconds-1)<.0001,"trim no destructivo mantiene offset de fuente");
  string projectPath=Path.Combine(testFolder,"checkpoint.wordline-edit.json");Store.Save(editor.Project,projectPath);
  var reopened=Store.Load(projectPath);Check(reopened.format=="wordline-project"&&reopened.Active.clips.Count==2,"guardar y reabrir proyecto");
  string output=Path.Combine(testFolder,"checkpoint.wav");AudioRender.Export(reopened,output,0,CancellationToken.None);
  Check(File.Exists(output)&&new FileInfo(output).Length>1000,"exportación WAV del montaje");
  var rendered=AudioMedia.Inspect(output,CancellationToken.None);var renderedPeaks=AudioWaveform.Peaks(rendered,200,CancellationToken.None);
  Check(renderedPeaks.Take(60).Any(x=>x>.01f)&&renderedPeaks.Skip(82).Take(12).All(x=>x<.001f),"el WAV contiene señal y respeta el hueco editado");
  Check(AudioMedia.Hash(input,CancellationToken.None)==originalHash,"archivo original intacto");
  var unrelated=Store.Copy(editor.Project);unrelated.format="otro-formato";bool rejected=false;try{Store.Validate(unrelated);}catch{rejected=true;}Check(rejected,"Wordline rechaza formatos de proyecto ajenos");
  var visual=Store.Copy(editor.Project);visual.assets[0].streams[0].kind="video";bool visualRejected=false;try{Store.Validate(visual);}catch{visualRejected=true;}Check(visualRejected,"Wordline rechaza medios visuales");
  var waveform=new Editor();waveform.Reset(Store.NewAudio());WaveformEditing.Insert(waveform,asset,0);
  MarkerStore.Add(waveform,.25,"Inicio");MarkerStore.Add(waveform,1.25,"Seguimiento");
  Check(MarkerStore.List(Store.Copy(waveform.Project)).Count==2,"marcadores sobreviven a guardar y copiar proyecto");
  double zero=AudioPrecision.NearestZeroCrossing(waveform.Project,.503);
  Check(Math.Abs(zero-.503)<.02,"búsqueda de cruce por cero cercana al borde pedido");
  var preview=new Editor();preview.Reset(Store.Copy(waveform.Project));WaveformEditing.DeleteRange(preview,.5,1);
  Check(Math.Abs(preview.Project.Active.Length-1.5)<.0001&&Math.Abs(waveform.Project.Active.Length-2)<.0001,"preescucha de corte no modifica proyecto");
  Check(WaveformEditing.DeleteRange(waveform,.5,1.0),"eliminación de rango devuelve un cambio");
  Check(MarkerStore.List(waveform.Project).Any(x=>Math.Abs(x.Time-.75)<.0001),"marcador posterior acompaña el audio al cerrar el hueco");
  Check(Math.Abs(waveform.Project.Active.Length-1.5)<.0001&&waveform.Project.Active.clips.Count==2,"eliminación junta las partes en una sola línea temporal");
  var joined=waveform.Project.Active.clips.OrderBy(c=>c.timeline_start.Seconds).Last();
  Check(Math.Abs(joined.timeline_start.Seconds-.5)<.0001&&Math.Abs(joined.source_in.Seconds-1.0)<.0001,"la parte posterior conserva su posición en el original");
  string joinedPath=Path.Combine(testFolder,"joined.wav");AudioRender.Export(waveform.Project,joinedPath,0,CancellationToken.None);
  var joinedAudio=AudioMedia.Inspect(joinedPath,CancellationToken.None);
  Check(Math.Abs(joinedAudio.streams[0].duration.Seconds-1.5)<.01,"el WAV exportado tiene la duración del audio recompuesto");
  waveform.Undo();Check(Math.Abs(waveform.Project.Active.Length-2.0)<.0001,"deshacer restaura la onda completa");
  WaveformEditing.Insert(waveform,asset,.5);Check(Math.Abs(waveform.Project.Active.Length-4.0)<.0001&&waveform.Project.Active.clips.Count==3,"insertar otra toma desplaza el audio posterior");
  var fragment=WaveformEditing.CopyRange(waveform.Project,.25,.75);
  Check(Math.Abs(fragment.Length-.5)<.0001&&fragment.Clips.Count==2,"copiar selección conserva fragmentos y duración");
  double pasted=WaveformEditing.Paste(waveform,fragment,1,1.25);
  Check(Math.Abs(pasted-1.5)<.0001&&Math.Abs(waveform.Project.Active.Length-4.25)<.0001,"pegar reemplaza selección y desplaza audio posterior");
  waveform.Undo();Check(Math.Abs(waveform.Project.Active.Length-4.0)<.0001,"pegar es una operación deshacible");
  Check(WaveformEditing.Crop(waveform,.25,.75)&&Math.Abs(waveform.Project.Active.Length-.5)<.0001,"recortar conserva solo el intervalo elegido");
  waveform.Undo();Check(Math.Abs(waveform.Project.Active.Length-4.0)<.0001,"recortar se deshace en un paso");
  using(var process=Tools.Start(Tools.FFmpeg,AudioRender.StreamArguments(waveform.Project,.25,.75))){
   var data=new byte[8192];long bytes=0;int count;
   while((count=process.StandardOutput.BaseStream.Read(data,0,data.Length))>0)bytes+=count;
   process.WaitForExit();Check(process.ExitCode==0&&Math.Abs(bytes-96000)<10000,"reproducción por bloques entrega PCM del intervalo seleccionado");
  }
  using(var process=Tools.Start(Tools.FFmpeg,AudioRender.StreamArguments(waveform.Project,.25,.75,1.5))){
   var data=new byte[8192];long bytes=0;int count;
   while((count=process.StandardOutput.BaseStream.Read(data,0,data.Length))>0)bytes+=count;
   process.WaitForExit();Check(process.ExitCode==0&&Math.Abs(bytes-64000)<12000,"escucha acelerada altera la duración sin modificar el proyecto");
  }
  using(var process=Tools.Start(Tools.FFmpeg,AudioRender.StreamArguments(waveform.Project,.25,.75,3))){
   var data=new byte[8192];long bytes=0;int count;
   while((count=process.StandardOutput.BaseStream.Read(data,0,data.Length))>0)bytes+=count;
   process.WaitForExit();Check(process.ExitCode==0&&Math.Abs(bytes-32000)<9000,"escucha a 3× conserva el audio sin modificar el proyecto");
  }
  string longFile=Path.Combine(testFolder,"long-session.mp3");
  Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -y -f lavfi -i sine=frequency=660:duration=180 -c:a libmp3lame -q:a 9 "+Tools.Q(longFile),CancellationToken.None);
  var longAsset=AudioMedia.Inspect(longFile,CancellationToken.None);var longEditor=new Editor();longEditor.Reset(Store.NewAudio());WaveformEditing.Insert(longEditor,longAsset,0);
  var elapsed=Stopwatch.StartNew();
  using(var process=Tools.Start(Tools.FFmpeg,AudioRender.StreamArguments(longEditor.Project,178,179))){
   var data=new byte[8192];long bytes=0;int count;
   while((count=process.StandardOutput.BaseStream.Read(data,0,data.Length))>0)bytes+=count;
   process.WaitForExit();elapsed.Stop();Check(process.ExitCode==0&&Math.Abs(bytes-192000)<10000&&elapsed.Elapsed.TotalSeconds<15,"sesión larga reproduce desde el final sin prerender completo");
  }
  Console.WriteLine("PASS TOTAL "+passed);
 }
}
