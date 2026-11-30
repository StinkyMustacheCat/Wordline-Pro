using System;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline.Editing;

class TranscriptCheckpoint {
 static int checks;
 static void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
 static long S(double value){return (long)Math.Round(value*48000);}
 static void Main(string[] args){
  Tools.Root=Path.GetFullPath(args[0]);
  var asset=AudioMedia.Inspect(args[1],CancellationToken.None);
  var editor=new Editor();editor.Reset(Store.NewAudio());WaveformEditing.Insert(editor,asset,0);
  var data=new TranscriptData{engine="prueba local",language="es",complete=true};
  data.words.Add(new TranscriptWord{id=Store.Id(),text="hola",start=S(.1),end=S(.3)});
  data.words.Add(new TranscriptWord{id=Store.Id(),text="mundo",start=S(.5),end=S(.8)});
  data.words.Add(new TranscriptWord{id=Store.Id(),text="otra",start=S(1.2),end=S(1.5)});
  data.reviews.Add(new ReviewSpan{id=Store.Id(),label="Posible voz",suggestion="quizá",start=S(1.6),end=S(1.8)});
  TranscriptStore.ApplyAnalysis(editor,data,0,2,true);
  Check(TranscriptStore.Read(editor.Project).words.Count==3,"transcripción vinculada al proyecto");
  string middle=TranscriptStore.Read(editor.Project).words[1].id;
  TranscriptStore.Correct(editor,middle,"Wordline");
  Check(TranscriptStore.Read(editor.Project).words[1].corrected,"corrección manual distinguible del audio");
  double audioBeforeTextRemoval=editor.Project.Active.Length;
  TranscriptStore.RemoveWord(editor,middle);
  Check(TranscriptStore.Read(editor.Project).words.Count==2&&Math.Abs(editor.Project.Active.Length-audioBeforeTextRemoval)<.001,"quitar asset de texto conserva todo el audio");
  editor.Undo();Check(TranscriptStore.Read(editor.Project).words.Any(w=>w.id==middle),"Ctrl+Z restaura solo el asset de texto");
  var proposal=new TranscriptData();proposal.words.Add(new TranscriptWord{text="incorrecto",start=S(.08),end=S(.25)});
  TranscriptStore.ApplyAnalysis(editor,proposal,.4,.9,false);
  Check(TranscriptStore.Read(editor.Project).words.Any(x=>x.text=="Wordline")&&!TranscriptStore.Read(editor.Project).words.Any(x=>x.text=="incorrecto"),"reanálisis local conserva correcciones humanas");
  string saved=Path.Combine(args[2],"voice-checkpoint.wordline");Store.Save(editor.Project,saved);
  Check(File.ReadAllText(saved).Contains("\"relative\":true"),"guardado usa referencia relativa al medio");
  var reopened=Store.Load(saved);
  Check(TranscriptStore.Read(reopened).words.Count==3&&TranscriptStore.Read(reopened).reviews.Count==1,"proyecto reabre texto y revisión");
  Check(TranscriptStore.Read(reopened).reviews[0].suggestion=="quizá","propuesta dudosa permanece visible tras guardar");
  Check(WaveformEditing.DeleteRange(editor,0,.4),"corte no destructivo desde tiempo");
  var shifted=TranscriptStore.Read(editor.Project);
  Check(shifted.words.Count==2&&Math.Abs(shifted.words[0].start-S(.1))<=1,"corte elimina palabras afectadas y desplaza las posteriores");
  Check(Math.Abs(shifted.reviews[0].start-S(1.2))<=1,"marca de revisión sigue el audio");
  editor.Undo();Check(TranscriptStore.Read(editor.Project).words.Count==3,"deshacer restaura transcripción");
  var fragment=WaveformEditing.CopyRange(editor.Project,.45,.85);
  WaveformEditing.Paste(editor,fragment,1.9,1.9);
  var pasted=TranscriptStore.Read(editor.Project);
  Check(pasted.words.Count==4&&pasted.words.Any(x=>x.text=="Wordline"&&x.start>S(1.9)),"copiar y pegar lleva texto con el audio");
  WaveformEditing.Insert(editor,asset,.2);
  Check(TranscriptStore.Read(editor.Project).reviews.Any(x=>x.label=="Pendiente"),"audio nuevo queda pendiente de revisión");
  var ready=AudioMedia.Inspect(args[1],CancellationToken.None);
  var assetText=new TranscriptData{engine="prueba",language="es",complete=true};
  assetText.words.Add(new TranscriptWord{id=Store.Id(),text="copiado",start=S(.2),end=S(.5)});
  AssetTranscripts.Write(ready,assetText);
  var withMediaText=new Editor();withMediaText.Reset(Store.NewAudio());WaveformEditing.Insert(withMediaText,ready,0);
  Check(TranscriptStore.Read(withMediaText.Project).words.Any(w=>w.text=="copiado"),"medio con transcripción inserta palabras con su audio");
  Check(AssetTranscripts.FromTimeline(withMediaText.Project,ready).words.Count==1,"transcripción de un medio completo se puede recuperar desde la línea de tiempo");
  string mediaSaved=Path.Combine(args[2],"asset-text.wordline");Store.Save(withMediaText.Project,mediaSaved);
  Check(AssetTranscripts.Read(Store.Load(mediaSaved).assets[0]).words.Count==1,"texto adjunto al medio sobrevive al guardado");
  Check(WaveformEditing.RemoveAsset(withMediaText,ready.id)==1,"retirar un medio elimina sus usos y ajusta la transcripción en una acción");
  Check(withMediaText.Project.assets.Count==0&&withMediaText.Project.Active.Length==0&&TranscriptStore.Read(withMediaText.Project).words.Count==0&&File.Exists(args[1]),"retirar medio conserva el original en disco");
  withMediaText.Undo();Check(withMediaText.Project.assets.Count==1&&TranscriptStore.Read(withMediaText.Project).words.Count==1,"un Ctrl+Z restaura medio, audio y texto");
  Console.WriteLine("PASS TOTAL "+checks);
 }
}
