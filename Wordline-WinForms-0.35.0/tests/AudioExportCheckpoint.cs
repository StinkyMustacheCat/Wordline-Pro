using System;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline.Editing;

class AudioExportCheckpoint {
 static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static int Main(string[] args){
  try{
   Tools.Root=args[0];string sample=args[1],work=args[2];
   var asset=AudioMedia.Inspect(sample,CancellationToken.None);
   var project=Store.NewAudio();AudioMedia.Insert(project,asset,project.Active.tracks[0].id,0);
   var original=AudioMedia.Hash(sample,CancellationToken.None);
   var text=new TranscriptData{engine="prueba",language="es",complete=true};
   text.words.Add(new TranscriptWord{id=Store.Id(),text="Hola,",start=6240,end=20160});
   text.words.Add(new TranscriptWord{id=Store.Id(),text="canción",start=20208,end=29760});
   text.words.Add(new TranscriptWord{id=Store.Id(),text="mundo.",start=36000,end=50400});
   text.reviews.Add(new ReviewSpan{id=Store.Id(),label="Pausa",start=50400,end=62400,resolved=true});
   var editor=new Editor();editor.Reset(project);TranscriptStore.Replace(editor,text);project=editor.Project;
   string canonical=TranscriptExport.Render(TranscriptStore.Read(project),project.Active.Length,"txt");
   Check(canonical.Contains("0.130 0.420 Hola,")&&canonical.Contains("0.421 0.620 canción")&&canonical.Contains("[PAUSA 0.250]")&&canonical.Contains("[SIN TEXTO"),"TXT conserva palabras, acento, pausa y huecos");
   foreach(var preset in AudioRender.Formats){
    string file=Path.Combine(work,"audio-export-"+preset.Id+"."+preset.Extension);
    AudioRender.Export(project,file,0,CancellationToken.None,preset,null,null,null);
    Check(new FileInfo(file).Length>1000,"exportación "+preset.Title);
    string streams=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=codec_type -of csv=p=0 "+Tools.Q(file),CancellationToken.None);
    Check(streams.Split('\n').Count(x=>x.Trim()=="audio")==1&&streams.IndexOf("video",StringComparison.OrdinalIgnoreCase)<0,"un audio sin video: "+preset.Id);
    if(preset.EmbeddedSubtitles)Check(WordlineTimedText.Read(file,preset.Muxer,CancellationToken.None)==null,"sin casilla, no incorpora texto: "+preset.Id);
   }
   string[] subtitles={"mp4-aac:srt:mov_text","mp4-alac:srt:mov_text","mka-flac:srt:subrip","mka-flac:ass:ass","mka-opus:vtt:webvtt"};
   foreach(string scenario in subtitles){var parts=scenario.Split(':');var preset=AudioRender.Formats.First(x=>x.Id==parts[0]);
    string sub=Path.Combine(work,"subtitle-"+parts[0]+"."+parts[1]);File.WriteAllText(sub,TranscriptExport.Render(TranscriptStore.Read(project),2,parts[1]));
    string file=Path.Combine(work,"audio-with-sub-"+parts[0]+"-"+parts[1]+"."+preset.Extension);
    AudioRender.Export(project,file,0,CancellationToken.None,preset,sub,parts[2],canonical);
    Check(WordlineTimedText.Read(file,preset.Muxer,CancellationToken.None)==canonical,"texto por palabra idéntico en "+parts[0]+"/"+parts[1]);
    string streams=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=codec_type,codec_name -of csv=p=0 "+Tools.Q(file),CancellationToken.None);
    Check(streams.IndexOf("audio",StringComparison.OrdinalIgnoreCase)>=0&&streams.IndexOf("subtitle",StringComparison.OrdinalIgnoreCase)>=0&&streams.IndexOf("video",StringComparison.OrdinalIgnoreCase)<0,"audio y subtítulo incorporado: "+parts[0]+"/"+parts[1]);
   }
   foreach(var preset in AudioRender.Formats.Where(x=>x.Muxer=="wav")){
    string file=Path.Combine(work,"audio-with-sub-"+preset.Id+".wav");
    AudioRender.Export(project,file,0,CancellationToken.None,preset,null,"riff-info",canonical);
    Check(WaveSubtitleMetadata.Read(file)==canonical,"WAV recupera el TXT exacto: "+preset.Id);
    string streams=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=codec_type -of csv=p=0 "+Tools.Q(file),CancellationToken.None);
    Check(streams.Trim()=="audio","WAV con metadatos sigue siendo audio válido");
   }
   bool invalid=false;try{AudioRender.Arguments(project,Path.Combine(work,"bad.mp3"),0,null,false,1,AudioRender.Formats.First(x=>x.Id=="mp3"),Path.Combine(work,"subtitle-mp4-aac.srt"),"subrip");}catch(Exception){invalid=true;}
   Check(invalid,"no promete subtítulos incorporados en MP3");
   string groupedOnly=Path.Combine(work,"grouped-contract.mp4");
   AudioRender.Export(project,groupedOnly,0,CancellationToken.None,AudioRender.Formats.First(x=>x.Id=="mp4-aac"),Path.Combine(work,"subtitle-mp4-aac.srt"),"mov_text",null);
   Check(WordlineTimedText.Read(groupedOnly,"mp4",CancellationToken.None)==null,"pista agrupada no se etiqueta como tiempos por palabra");
   string longText=canonical+new string('a',50000);
   string longFile=Path.Combine(work,"audio-long-contract.mp4");
   AudioRender.Export(project,longFile,0,CancellationToken.None,AudioRender.Formats.First(x=>x.Id=="mp4-aac"),Path.Combine(work,"subtitle-mp4-aac.srt"),"mov_text",longText);
   Check(WordlineTimedText.Read(longFile,"mp4",CancellationToken.None)==longText,"MP4 recupera metadatos extensos sin límite de línea de comandos");
   Check(AudioMedia.Hash(sample,CancellationToken.None)==original,"exportar no modifica el original");
   if(args.Length>3){
    string examples=args[3];Directory.CreateDirectory(examples);
    File.WriteAllText(Path.Combine(examples,"wordline-ejemplo.txt"),canonical,new System.Text.UTF8Encoding(false));
    File.Copy(Path.Combine(work,"audio-with-sub-wav16.wav"),Path.Combine(examples,"wordline-ejemplo.wav"),true);
    File.Copy(Path.Combine(work,"audio-with-sub-mp4-aac-srt.mp4"),Path.Combine(examples,"wordline-ejemplo.mp4"),true);
    File.Copy(Path.Combine(work,"audio-with-sub-mka-flac-srt.mka"),Path.Combine(examples,"wordline-ejemplo.mka"),true);
    Check(WordlineTimedText.Read(Path.Combine(examples,"wordline-ejemplo.wav"),"wav",CancellationToken.None)==canonical&&WordlineTimedText.Read(Path.Combine(examples,"wordline-ejemplo.mp4"),"mp4",CancellationToken.None)==canonical&&WordlineTimedText.Read(Path.Combine(examples,"wordline-ejemplo.mka"),"matroska",CancellationToken.None)==canonical,"cuatro ejemplos con contenido y tiempos idénticos");
   }
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
