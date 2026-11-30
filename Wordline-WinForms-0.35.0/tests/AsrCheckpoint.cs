using System;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline;
using Wordline.Editing;

class AsrCheckpoint {
 static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);}
 [STAThread]static void Main(string[] args){
  Tools.Root=Path.GetFullPath(args[0]);
  string sample=Path.GetFullPath(args[1]);
  var asset=AudioMedia.Inspect(sample,CancellationToken.None);
  var editor=new Editor();editor.Reset(Store.NewAudio());WaveformEditing.Insert(editor,asset,0);
  var speech=VoiceAnalysis.Run(editor.Project,0,editor.Project.Active.Length,"es",CancellationToken.None);
  Check(speech.words.Count>=5,"voz transcrita y temporizada localmente");
  Check(speech.words.All(w=>w.end>w.start),"tiempos de palabra válidos");
  var live=VoiceAnalysis.RunFile(sample,0,Math.Min(5,asset.streams[0].duration.Seconds),"es",CancellationToken.None);
  Check(live.words.Count>=3,"análisis provisional de toma grabada");
  var tone=VoiceAnalysis.RunFile(Path.GetFullPath(args[2]),0,2,"es",CancellationToken.None);
  Check(tone.words.Count==0&&tone.reviews.Any(r=>r.label=="Sonido sin identificar"),"tono no se presenta como palabras inventadas");
 }
}
