using System;
using System.Linq;
using Wordline.Editing;

class WordFinderCheckpoint {
 static void Check(bool good,string message){if(!good)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static TranscriptWord W(string text,double start,double end){return new TranscriptWord{id=Store.Id(),text=text,start=(long)(start*48000),end=(long)(end*48000)};}
 static void Main(){
  var project=Store.NewAudio();
  var asset=new Asset{id=Store.Id(),name="toma original.wav",locator=new Locator{path="toma original.wav",relative=false},presentation_origin=Rational.Time(0)};
  asset.streams.Add(new StreamInfo{id=Store.Id(),ordinal=0,kind="audio",codec="pcm_s16le",pts_origin=Rational.Time(0),time_base=new Rational(1,48000),duration=Rational.Time(10),sample_rate=48000,channels=1});
  AssetTranscripts.Write(asset,new TranscriptData{complete=true,words={W("¿Cómo,",.2,.5),W("estás?",.5,.9),W("Steam",1,1.5),W("me",1.5,1.8),W("gusta",1.8,2.2),W("otra",8,8.3)}});
  project.assets.Add(asset);
  project.Active.clips.Add(new Clip{id=Store.Id(),name="Toma",asset_id=asset.id,stream_id=asset.streams[0].id,track_id=project.Active.tracks[0].id,timeline_start=Rational.Time(2),source_in=Rational.Time(0),duration=Rational.Time(4)});
  var editor=new Editor();editor.Reset(project);
  TranscriptStore.Replace(editor,new TranscriptData{complete=true,words={W("la",2.2,2.5),W("limpieza",2.5,3),W("sigue",3,3.4)}});
  var index=WordFinderIndex.Build(editor.Project);
  Check(index.DocumentCount==2,"indexa montaje y medio original por separado");
  var accents=index.Search("COMO estas");
  Check(accents.Count==1&&Math.Abs(accents[0].start-.2)<.001&&accents[0].location==asset.name,"frase exacta ignora acentos, puntuación y mayúsculas");
  Check(index.Search("stea").Count==0&&index.Search("stea",true).Count==1,"coincidencia parcial solo cuando se solicita");
  Check(index.Search("Steam me gusta").Count==1&&index.Search("Steam gusta").Count==0,"la frase respeta el orden y las palabras contiguas");
  var source=index.Search("Steam").Single();double start,end;
  Check(WordFinderIndex.TryMapToMontage(editor.Project,source,out start,out end)&&Math.Abs(start-3)<.001&&Math.Abs(end-3.5)<.001,"una toma original insertada lleva a su posición en el montaje");
  Check(!WordFinderIndex.TryMapToMontage(editor.Project,index.Search("otra").Single(),out start,out end),"no inventa posición para material fuera del montaje");
  var montage=index.Search("limpieza").Single();
  Check(montage.montage&&WordFinderIndex.TryMapToMontage(editor.Project,montage,out start,out end)&&Math.Abs(start-2.5)<.001,"encuentra también correcciones del montaje actual");
  Check(index.Search("  ").Count==0&&index.Search("a",true,1).Count<=1,"consulta vacía y límite de resultados son seguros");
  var cueAsset=new Asset{id=Store.Id(),name="subtítulos por bloque",locator=new Locator{path="otra toma.wav",relative=false},presentation_origin=Rational.Time(0)};
  AssetTranscripts.Write(cueAsset,new TranscriptData{timing_detail="cue",words={W("Bueno, vamos a probar",5,6)}});
  editor.Commit(p=>p.assets.Add(cueAsset));
  var cue=WordFinderIndex.Build(editor.Project).Search("vamos a probar").Single();
  Check(cue.timing_detail=="cue"&&cue.start==5&&cue.end==6,"un bloque conserva su precisión y su tiempo completo");
  Console.WriteLine("PASS WordFinder completo");
 }
}
