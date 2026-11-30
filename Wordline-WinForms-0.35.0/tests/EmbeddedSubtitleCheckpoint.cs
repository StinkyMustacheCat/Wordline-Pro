using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Wordline.Editing;

class EmbeddedSubtitleCheckpoint {
 static void Check(bool yes,string message){if(!yes)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static AudioExportPreset Preset(string id){return AudioRender.Formats.First(p=>p.Id==id);}
 static int Main(string[] args){
  try{
   Tools.Root=args[0];string sample=args[1],work=args[2];
   var project=Store.NewAudio();AudioMedia.Insert(project,AudioMedia.Inspect(sample,CancellationToken.None),project.Active.tracks[0].id,0);
   var data=new TranscriptData{language="es",complete=true};
   data.words.Add(new TranscriptWord{id=Store.Id(),start=6240,end=20160,text="Hola"});
   data.words.Add(new TranscriptWord{id=Store.Id(),start=20208,end=29760,text="canción"});
   data.words.Add(new TranscriptWord{id=Store.Id(),start=36000,end=50400,text="mundo"});
   data.reviews.Add(new ReviewSpan{id=Store.Id(),start=50400,end=62400,label="Pausa",resolved=true});
   string canonical=TranscriptExport.Render(data,2,"txt");
   string srt=Path.Combine(work,"embedded-cues.srt");File.WriteAllText(srt,TranscriptExport.Render(data,2,"srt"),new UTF8Encoding(false));
   foreach(string kind in new[]{"wav16","mp4-aac","mka-flac"}){
    var preset=Preset(kind);string file=Path.Combine(work,"embedded-canonical-"+kind+"."+preset.Extension);
    AudioRender.Export(project,file,0,CancellationToken.None,preset,preset.Muxer=="wav"?null:srt,preset.Muxer=="wav"?"riff-info":preset.Muxer=="mp4"?"mov_text":"subrip",canonical);
    var scan=EmbeddedSubtitleImport.Scan(file,2,CancellationToken.None);
    Check(scan.Options.Count==1&&scan.Options[0].Canonical,"prioridad del TXT canónico "+kind);
    var restored=EmbeddedSubtitleImport.Read(file,scan.Options[0],2,CancellationToken.None);
    Check(restored.words.Count==3&&restored.reviews.Any(r=>r.label=="Pausa")&&TranscriptStore.HasWordTiming(restored),"recupera palabras, pausa y precisión "+kind);
    var imported=AudioMedia.Inspect(file,CancellationToken.None);AssetTranscripts.Write(imported,restored);
    var receiver=Store.NewAudio();AudioMedia.Insert(receiver,AudioMedia.Inspect(sample,CancellationToken.None),receiver.Active.tracks[0].id,0);
    var edit=new Editor();edit.Reset(receiver);WaveformEditing.Insert(edit,imported,1);
    var onTimeline=TranscriptStore.Read(edit.Project);
    Check(onTimeline.words.Count==3&&onTimeline.words[0].start==restored.words[0].start+48000,"transcripción sigue al medio insertado en "+kind);
   }
   foreach(string format in TranscriptExport.Extensions){
    string wav=Path.Combine(work,"embedded-old-"+format+".wav");File.Copy(sample,wav,true);
    WaveSubtitleMetadata.AppendGrouped(wav,format,TranscriptExport.Render(data,2,format));
    var scan=EmbeddedSubtitleImport.Scan(wav,2,CancellationToken.None);
    Check(scan.Options.Count==1&&!scan.Options[0].Canonical&&scan.Options[0].Format==format,"detecta "+format.ToUpperInvariant()+" incrustado en WAV");
    var restored=EmbeddedSubtitleImport.Read(wav,scan.Options[0],2,CancellationToken.None);
    Check(restored.words.Count>0,"recupera "+format.ToUpperInvariant()+" incrustado en WAV");
    if(format!="txt")Check(!TranscriptStore.HasWordTiming(restored),format.ToUpperInvariant()+" conserva precisión por bloque");
   }
   foreach(string kind in new[]{"mp4-aac","mka-flac"}){
    var preset=Preset(kind);string file=Path.Combine(work,"embedded-grouped-"+kind+"."+preset.Extension);
    AudioRender.Export(project,file,0,CancellationToken.None,preset,srt,preset.Muxer=="mp4"?"mov_text":"subrip",null);
    var scan=EmbeddedSubtitleImport.Scan(file,2,CancellationToken.None);
    Check(scan.Options.Count==1&&!scan.Options[0].Canonical,"detecta pista sin TXT canónico "+kind);
    var restored=EmbeddedSubtitleImport.Read(file,scan.Options[0],2,CancellationToken.None);
    Check(restored.words.Count>0&&!TranscriptStore.HasWordTiming(restored),"importa bloques sin fingir palabras "+kind);
    var imported=AudioMedia.Inspect(file,CancellationToken.None);AssetTranscripts.Write(imported,restored);
    var receiver=new Editor();receiver.Reset(Store.NewAudio());WaveformEditing.Insert(receiver,imported,0);
    Check(!TranscriptStore.HasWordTiming(TranscriptStore.Read(receiver.Project)),"la pista conserva precisión por bloques al insertar "+kind);
    string saved=Path.Combine(work,"embedded-saved-"+kind+".wordline");Store.Save(receiver.Project,saved);
    Check(!TranscriptStore.HasWordTiming(TranscriptStore.Read(Store.Load(saved))),"la precisión por bloques sobrevive al guardado "+kind);
   }
   foreach(string description in new[]{"mka-flac:ass:ass","mka-opus:vtt:webvtt"}){
    string[] parts=description.Split(':');var preset=Preset(parts[0]);
    string source=Path.Combine(work,"embedded-track."+parts[1]);File.WriteAllText(source,TranscriptExport.Render(data,2,parts[1]),new UTF8Encoding(false));
    string file=Path.Combine(work,"embedded-track-"+parts[0]+"."+parts[1]+".mka");
    AudioRender.Export(project,file,0,CancellationToken.None,preset,source,parts[2],null);
    var scan=EmbeddedSubtitleImport.Scan(file,2,CancellationToken.None);
    Check(scan.Options.Count==1&&EmbeddedSubtitleImport.Read(file,scan.Options[0],2,CancellationToken.None).words.Count>0,"importa pista "+parts[1].ToUpperInvariant()+" desde MKA");
   }
   string vtt=Path.Combine(work,"embedded-cues.vtt");File.WriteAllText(vtt,TranscriptExport.Render(data,2,"vtt"),new UTF8Encoding(false));
   string multi=Path.Combine(work,"embedded-multi.mka");
   Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -nostdin -y -i "+Tools.Q(sample)+" -i "+Tools.Q(srt)+" -i "+Tools.Q(vtt)+" -map 0:a:0 -map 1:s:0 -map 2:s:0 -c:a flac -c:s subrip -f matroska "+Tools.Q(multi),CancellationToken.None);
   Check(EmbeddedSubtitleImport.Scan(multi,2,CancellationToken.None).Options.Count==2,"varias pistas se ofrecen para elegir");
   string groupedMp4=Path.Combine(work,"embedded-grouped-mp4-aac.mp4");
   string broken=Path.Combine(work,"embedded-broken-tag.mp4");
   Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -nostdin -y -i "+Tools.Q(groupedMp4)+" -map 0 -c copy -movflags +faststart+use_metadata_tags -metadata wordline_timed_text_v1=INVALIDO! "+Tools.Q(broken),CancellationToken.None);
   var fallback=EmbeddedSubtitleImport.Scan(broken,2,CancellationToken.None);
   Check(fallback.Warnings.Count>0&&fallback.Options.Count==1&&!fallback.Options[0].Canonical,"metadato dañado avisa y permite pista legible");
   string groupedWav=Path.Combine(work,"embedded-grouped-export.wav");
   AudioRender.Export(project,groupedWav,0,CancellationToken.None,Preset("wav16"),srt,"riff-info",null);
   string recoveredFormat;Check(WaveSubtitleMetadata.ReadGrouped(groupedWav,out recoveredFormat)==File.ReadAllText(srt)&&recoveredFormat=="srt","WAV exporta e importa subtítulos por bloques");
   var empty=EmbeddedSubtitleImport.Scan(sample,2,CancellationToken.None);Check(empty.Options.Count==0,"audio sin metadatos se importa sin texto");
   if(args.Length>3){
    foreach(string extension in new[]{"wav","mp4","mka"}){
     string file=Path.Combine(args[3],"wordline-ejemplo."+extension);
     var scan=EmbeddedSubtitleImport.Scan(file,2,CancellationToken.None);
     Check(scan.Options.Count==1&&scan.Options[0].Canonical&&EmbeddedSubtitleImport.Read(file,scan.Options[0],2,CancellationToken.None).words.Count==3,"recupera ejemplo real 0.34.4 "+extension.ToUpperInvariant());
    }
   }
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
