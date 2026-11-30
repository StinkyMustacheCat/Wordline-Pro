using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline.Editing;

class StabilityCheckpoint {
 static readonly CancellationToken Token=CancellationToken.None;
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static void WaitFor(Func<bool> condition,int timeout){
  var clock=Stopwatch.StartNew();
  while(!condition()&&clock.ElapsedMilliseconds<timeout)Thread.Sleep(30);
 }
 static void Main(string[] args){
  Tools.Root=Path.GetFullPath(args[0]);
  string work=Path.GetFullPath(args[1]);Directory.CreateDirectory(work);
  string source=Path.Combine(work,"sesion-5-minutos.mp3");
  if(!File.Exists(source))Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -y -f lavfi -i sine=frequency=420:duration=300 -c:a libmp3lame -q:a 6 "+Tools.Q(source),Token);
  var asset=AudioMedia.Inspect(source,Token);
  var editor=new Editor();WaveformEditing.Insert(editor,asset,0);
  if(args.Length>2&&args[2]=="dense"){
   var dense=new Editor();
   for(int i=0;i<128;i++){
    var fragment=new WaveformFragment{LengthSamples=2400};
    fragment.Assets.Add(asset);
    fragment.Clips.Add(new Clip{asset_id=asset.id,stream_id=asset.streams[0].id,timeline_start=Rational.Time(0),source_in=Rational.Time(i*.07),duration=Rational.Time(.05)});
    WaveformEditing.Paste(dense,fragment,i*.05,i*.05);
   }
   string mixed=Path.Combine(work,"128-fragmentos.wav");
   var elapsed=Stopwatch.StartNew();AudioRender.Export(dense.Project,mixed,0,Token);elapsed.Stop();
   var rendered=AudioMedia.Inspect(mixed,Token);
   Check(Math.Abs(rendered.streams[0].duration.Seconds-6.4)<.001,"exporta 128 fragmentos contiguos en "+elapsed.ElapsedMilliseconds+" ms");
   Check(AudioWaveform.Peaks(rendered,128,Token).All(peak=>peak>.02),"los 128 fragmentos conservan señal audible");
   return;
  }
  if(args.Length>2&&args[2]=="play"){
   editor.Project.Active.tracks[0].gain_db=-55;
   using(var playback=new AudioPlayback(editor.Project,10,130,2)){
    WaitFor(()=>playback.HasStarted||playback.IsFinished,15000);
    Check(playback.HasStarted&&!playback.IsFinished,"salida de Windows inició: "+playback.Error);
    Thread.Sleep(14000);playback.Pause();double paused=playback.PositionSeconds;
    Thread.Sleep(800);Check(playback.IsPaused&&playback.PositionSeconds==paused,"cursor inmóvil durante la pausa");
    playback.Resume();WaitFor(()=>playback.IsFinished,80000);
    Check(playback.IsFinished&&playback.Error==null&&playback.PositionSeconds>=129,"120 s de material reproducidos a 2× con pausa y reanudación: "+playback.Error);
   }
   return;
  }
  string hash=AudioMedia.Hash(source,Token);
  var sw=Stopwatch.StartNew();
  var waveform=AudioWaveform.Detail(asset,90000,Token);sw.Stop();
  Check(waveform.Length>1000,"picos de 5 min en "+sw.ElapsedMilliseconds+" ms");
  var transcript=new TranscriptData{language="es",complete=true};
  transcript.words.Add(new TranscriptWord{id="t1",text="referencia",start=48000*41+5000,end=48000*42});
  TranscriptStore.Replace(editor,transcript);
  MarkerStore.Add(editor,43,"Revisar");
  string path=Path.Combine(work,"sesion.wordline");Store.Save(editor.Project,path);
  string original=Store.Encode(editor.Project);
  WaveformEditing.DeleteRange(editor,9,10);
  int abandoned=editor.Project.revision;
  editor.Undo();Check(Store.Encode(editor.Project)==original,"deshacer recupera palabras, marcas y clips");
  WaveformEditing.DeleteRange(editor,19,21);
  Check(editor.Project.revision!=abandoned,"las ramas distintas del historial tienen revisiones diferentes");
  Check(TranscriptStore.Read(editor.Project).words.Single().end==48000*40&&MarkerStore.List(editor.Project).Single().Sample==48000*41,"corte desplaza texto y marcador por las mismas muestras");
  string cut=Store.Encode(editor.Project);editor.Undo();editor.Redo();Check(Store.Encode(editor.Project)==cut,"rehacer recupera la rama vigente");
  WaveformEditing.ApplyGain(editor,30,33,-3);
  Store.Save(editor.Project,path);var reopened=Store.Load(path);
  Check(Store.Encode(reopened)==Store.Encode(editor.Project)&&Store.Encode(Store.Load(path+".bak"))==original,"guardar y reabrir conserva efectos y permite recuperar la copia anterior");
  string output=Path.Combine(work,"sesion-editada.flac");
  sw.Restart();AudioRender.Export(reopened,output,0,Token,AudioRender.Formats.Single(f=>f.Id=="flac"),null,null,null);sw.Stop();
  Check(Math.Abs(AudioMedia.Inspect(output,Token).streams[0].duration.Seconds-reopened.Active.Length)<.05,"exportación completa de 5 min con cortes y ganancia en "+sw.ElapsedMilliseconds+" ms");
  Check(AudioMedia.Hash(source,Token)==hash,"audio original intacto después del flujo completo");
 }
}
