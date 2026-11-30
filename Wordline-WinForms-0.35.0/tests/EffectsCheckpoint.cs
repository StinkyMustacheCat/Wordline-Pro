using System;
using System.IO;
using System.Linq;
using System.Threading;
using Wordline.Editing;

class EffectsCheckpoint {
 static void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static int Main(string[] args){
  try{
   string app=args[0],sample=args[1],work=args[2];Tools.Root=app;
   var asset=AudioMedia.Inspect(sample,CancellationToken.None);
   var project=Store.NewAudio();AudioMedia.Insert(project,asset,project.Active.tracks[0].id,0);
   var editor=new Editor();editor.Reset(project);string original=asset.sha256;
   var speech=new TranscriptData{engine="prueba",language="es",complete=true};
   speech.words.Add(new TranscriptWord{id=Store.Id(),text="hola",start=9600,end=28800});
   TranscriptStore.ApplyAnalysis(editor,speech,0,2,true);project=Store.Copy(editor.Project);
   string transcript=Store.Json().Serialize(Store.Fields(TranscriptStore.Read(project)));
   var pitch=AudioEffects.Create("pitch-shift");pitch.values["semitones"]=2;pitch.values["cents"]=50;
   Check(AudioEffects.Filter(pitch,1).Contains(Math.Pow(2,2.5/12).ToString("0.########",System.Globalization.CultureInfo.InvariantCulture)),"tono y centésimas se combinan en un solo proceso");
   Check(WaveformEditing.ApplyGain(editor,.2,1.2,3),"HUD de ganancia modifica solo la selección");
   Check(editor.Project.Active.clips.Count==3,"ganancia divide el clip sin alterar duración");
   Check(Math.Abs(editor.Project.Active.Length-2)<.001,"ganancia preserva tiempos");
   editor.Undo();Check(editor.Project.Active.clips.Count==1,"ganancia se deshace en un paso");
   int count=0;
   foreach(var definition in AudioEffects.Catalog){
    editor.Reset(Store.Copy(project));
    var effect=AudioEffects.Create(definition.Kind);
    if(definition.Kind=="denoise-profile"){
     double[] bands=AudioNoiseProfile.Measure(editor.Project,0,.5,CancellationToken.None);
     Check(bands.Length==15&&bands.All(x=>x>=-80&&x<=-20),"huella espectral medible en 15 bandas");
     for(int band=0;band<15;band++)effect.values["band"+band]=bands[band];
    }
    WaveformEditing.ApplyEffect(editor,.2,1.2,effect);
    Check(editor.Project.Active.clips.Count==3,"selección aislada para "+definition.Title);
    Check(Math.Abs(editor.Project.Active.Length-2)<.001,"duración estable: "+definition.Title);
    Check(Store.Json().Serialize(Store.Fields(TranscriptStore.Read(editor.Project)))==transcript,"texto intacto: "+definition.Title);
    string path=Path.Combine(work,"effect-"+definition.Kind+".wav");
    AudioRender.Export(editor.Project,path,0,CancellationToken.None);
    Check(new FileInfo(path).Length>1000,"FFmpeg procesa "+definition.Title);
    if(count==0){string saved=Path.Combine(work,"effects-save.wordline");Store.Save(editor.Project,saved);var reopened=Store.Load(saved);Check(reopened.Active.clips.Any(c=>c.effects.Any(x=>x.kind==definition.Kind)),"efecto persiste en proyecto");}
    Check(WaveformEditing.SetEffectEnabled(editor,effect.id,false),"bypass aplicado: "+definition.Title);
    Check(editor.Project.Active.clips.Where(c=>c.effects.Any(x=>x.id==effect.id)).All(c=>c.effects.First(x=>x.id==effect.id).enabled==false),"bypass cubre todos los fragmentos: "+definition.Title);
    editor.Undo();Check(editor.Project.Active.clips.Any(c=>c.effects.Any(x=>x.id==effect.id&&x.enabled)),"bypass se deshace: "+definition.Title);
    Check(WaveformEditing.RemoveEffect(editor,effect.id),"quitar efecto: "+definition.Title);
    Check(editor.Project.Active.clips.All(c=>c.effects.All(x=>x.id!=effect.id)),"efecto retirado sin borrar audio: "+definition.Title);
    count++;
   }
   Check(AudioMedia.Hash(sample,CancellationToken.None)==original,"efectos no tocan el original");
   Console.WriteLine("PASS TOTAL efectos "+count);return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
