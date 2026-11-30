using System;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline.Editing;

class SegmentExportCheckpoint {
 static int checks;
 static void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
 static long S(double value){return (long)Math.Round(value*48000);}
 static void Main(string[] args){
  Tools.Root=Path.GetFullPath(args[0]);
  var editor=new Editor();editor.Reset(Store.NewAudio());
  WaveformEditing.Insert(editor,AudioMedia.Inspect(args[1],CancellationToken.None),0);
  TranscriptStore.CreateWord(editor,.1,.5,"Hola mundo");
  TranscriptStore.CreateWord(editor,.8,1.1,"Wordline");
  var words=TranscriptStore.Read(editor.Project).words;
  Check(words.Count==2,"creación de segmentos en huecos");
  string id=words[0].id;
  TranscriptStore.SplitWord(editor,id,.3);
  words=TranscriptStore.Read(editor.Project).words;
  Check(words.Count==3&&words[0].text=="Hola"&&words[1].text=="mundo","división reparte las palabras sin duplicarlas");
  editor.Undo();Check(TranscriptStore.Read(editor.Project).words.Count==2,"división se puede deshacer");
  TranscriptStore.PlaceWord(editor,id,.15,.55,false);
  Check(!TranscriptStore.Read(editor.Project).words[0].timing_uncertain,"ajuste manual confirma el tiempo sin marcarlo en naranja");
  var replacement=new TranscriptData();replacement.words.Add(new TranscriptWord{text="nuevo",start=0,end=S(.2)});
  TranscriptStore.ApplyAnalysis(editor,replacement,.15,.55,false,id);
  Check(TranscriptStore.Read(editor.Project).words.Any(w=>w.text=="nuevo")&&!TranscriptStore.Read(editor.Project).words.Any(w=>w.id==id),"reanálisis específico reemplaza el segmento corregido");
  editor.Undo();
  bool rejected=false;try{TranscriptStore.PlaceWord(editor,id,.75,1.0,false);}catch(Exception){rejected=true;}
  Check(rejected,"colisión bloquea movimiento normal");
  TranscriptStore.PlaceWord(editor,id,.75,1.0,true);
  words=TranscriptStore.Read(editor.Project).words;
  Check(words.Count==2&&words[0].start==S(.75)&&words[1].start==S(1.0),"superposición recorta el texto cubierto");
  editor.Undo();
  TranscriptStore.AddReview(editor,1.2,1.4,"Pausa",true);
  TranscriptStore.AddReview(editor,1.5,1.7,"Voz ininteligible");
  string txt=TranscriptExport.Render(TranscriptStore.Read(editor.Project),2,"txt");
  Check(txt.Contains("1.200 1.400 [PAUSA 0.200]")&&txt.Contains("1.500 1.700 [VOZ ININTELIGIBLE 0.200]"),"TXT distingue pausa verificada de voz no entendida");
  Check(txt.Contains("[SIN TEXTO"),"TXT informa huecos sin llamarlos silencio");
  Check(!txt.Contains("TIEMPO POR REVISAR"),"TXT mantiene una línea simple por palabra");
  var txtImported=TranscriptImport.Parse(txt,"txt",2);
  Check(txtImported.words.Count==TranscriptStore.Read(editor.Project).words.Count,"TXT vuelve a importar todos los segmentos de texto");
  Check(txtImported.reviews.Any(r=>r.label=="Pausa"&&r.resolved)&&txtImported.reviews.Any(r=>r.label=="Voz ininteligible"),"TXT restaura pausas y voz ininteligible sin convertir huecos en silencio");
  Check(txtImported.words[0].start==S(.15)&&txtImported.words[0].text=="Hola mundo","TXT conserva tiempo y contenido por segmento");
  bool txtRejected=false;try{TranscriptImport.Parse(txt.Replace("0.150 0.550","0.150 9.550"),"txt",2);}catch(Exception){txtRejected=true;}
  Check(txtRejected,"TXT rechaza tiempos fuera del audio");
  var overlappingTxt=TranscriptImport.Parse("UNIDAD: segundos (precisión de milisegundos)\nFORMATO: inicio fin contenido\n\n0.100 0.300 hola\n0.250 0.410 mundo\n","txt",2);
  Check(overlappingTxt.words.Count==2,"TXT conserva palabras con alineamientos ligeramente solapados");
  string srt=TranscriptExport.Render(TranscriptStore.Read(editor.Project),2,"srt");
  Check(srt.Contains("[voz ininteligible]")&&!srt.Contains("[PAUSA]"),"subtítulos muestran voz ininteligible y omiten pausas");
  foreach(string format in TranscriptExport.Extensions){
   string value=TranscriptExport.Render(TranscriptStore.Read(editor.Project),2,format);
   Check(value.Length>20,"exportación "+format);
  }
  var imported=TranscriptImport.Parse("1\n00:00:00,100 --> 00:00:00,500\nHola mundo\n\n2\n00:00:00,800 --> 00:00:01,100\nWordline\n","srt",2);
  Check(imported.words.Count==2&&imported.words[0].text=="Hola mundo"&&imported.words[1].start==S(.8),"importación SRT conserva tiempos y texto");
  var vtt=TranscriptImport.Parse("WEBVTT\n\n00:00.100 --> 00:00.500\nHola mundo\n","vtt",2);
  Check(vtt.words.Count==1&&vtt.words[0].start==S(.1),"importación WebVTT");
  bool importRejected=false;try{TranscriptImport.Parse("1\n00:00:02,000 --> 00:00:03,000\nFuera\n","srt",2);}catch(Exception){importRejected=true;}
  Check(importRejected,"importación rechaza tiempos fuera del audio");
  importRejected=false;try{TranscriptImport.Parse("1\n00:00:00,100 --> 00:00:00,600\nUno\n\n2\n00:00:00,500 --> 00:00:00,900\nDos\n","srt",2);}catch(Exception){importRejected=true;}
  Check(importRejected,"importación rechaza superposiciones");
  var before=TranscriptStore.Read(editor.Project).words.First(x=>x.id==id);
  WaveformEditing.DeleteRange(editor,.25,.35);
  var after=TranscriptStore.Read(editor.Project).words.FirstOrDefault(x=>x.id==id);
  Check(after!=null&&after.timing_uncertain&&after.end<before.end,"corte parcial conserva segmento e indica tiempo dudoso");
  string saved=Path.Combine(args[2],"segment-export-checkpoint.wordline");Store.Save(editor.Project,saved);
  Check(TranscriptStore.Read(Store.Load(saved)).words.Any(w=>w.timing_uncertain),"revisión temporal sobrevive al guardado");
  var cleanupData=new TranscriptData();cleanupData.words.Add(new TranscriptWord{text="eh",start=S(.2),end=S(.3)});cleanupData.words.Add(new TranscriptWord{text="hola",start=S(.5),end=S(.7)});cleanupData.words.Add(new TranscriptWord{text="hola",start=S(.8),end=S(1)});
  var suggestions=CleanupPlanner.TextSuggestions(cleanupData);
  Check(suggestions.Count==2&&suggestions.Any(x=>x.Kind=="Muletilla")&&suggestions.Any(x=>x.Kind=="Repetición"),"limpieza propone muletillas y repeticiones");
  Check(AudioCleanup.Silence(editor.Project,TranscriptStore.Read(editor.Project),CancellationToken.None).Count==0,"tono continuo no se propone como silencio");
  double originalLength=editor.Project.Active.Length;int originalMarkers=MarkerStore.List(editor.Project).Count;
  Check(WaveformEditing.DeleteAssisted(editor,new[]{new CleanupSuggestion{Start=.6,End=.8,Kind="Prueba",Description="corte"}})==1,"corte asistido aplicado");
  Check(editor.Project.Active.Length<originalLength&&MarkerStore.List(editor.Project).Count==originalMarkers+1,"corte asistido deja marca visible");
  editor.Undo();Check(Math.Abs(editor.Project.Active.Length-originalLength)<.001&&MarkerStore.List(editor.Project).Count==originalMarkers,"un Ctrl+Z restaura todo el corte asistido");
  Console.WriteLine("PASS TOTAL "+checks);
 }
}
