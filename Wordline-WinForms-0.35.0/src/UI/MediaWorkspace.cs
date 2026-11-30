using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed partial class MainWindow {
  CancellationTokenSource mediaAnalysisCancel;
  void InitializeMediaMenu(){
   var menu=new ContextMenuStrip();mediaList.ContextMenuStrip=menu;
   menu.Opening+=(s,e)=>{
    menu.Items.Clear();int index=mediaList.SelectedIndex;
    if(index<0||index>=editor.Project.assets.Count){e.Cancel=true;return;}
    var asset=editor.Project.assets[index];string id=asset.id;
    menu.Items.Add("Mostrar ubicación del original",null,(x,y)=>Safe(()=>ShowMediaLocation(id)));
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add("Insertar al comienzo",null,(x,y)=>Safe(()=>InsertMedia(id,true)));
    menu.Items.Add("Insertar al final",null,(x,y)=>Safe(()=>InsertMedia(id,false)));
    var transcribe=menu.Items.Add("Transcribir medio en segundo plano",null,(x,y)=>TranscribeMedia(id));
    transcribe.Enabled=mediaAnalysisCancel==null;
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add("Crear copia del medio",null,(x,y)=>Safe(()=>DuplicateMedia(id,false)));
    menu.Items.Add("Crear copia con transcripción",null,(x,y)=>Safe(()=>DuplicateMedia(id,true)));
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add("Quitar del proyecto…",null,(x,y)=>Safe(()=>RemoveMedia(id)));
   };
  }
  Asset FindMedia(string id){var asset=editor.Project.assets.FirstOrDefault(a=>a.id==id);if(asset==null)throw new Exception("El medio ya no está en este proyecto.");return asset;}
  void ShowMediaLocation(string id){
   var asset=FindMedia(id);string path=Path.GetFullPath(asset.locator.path);
   if(!File.Exists(path))throw new Exception("El archivo original ya no está en su ubicación: "+path);
   System.Diagnostics.Process.Start("explorer.exe","/select,\""+path+"\"");
  }
  void InsertMedia(string id,bool atStart){
   if(!EditingAvailable())return;FindMedia(id);
   PlaceProjectAsset(id,atStart?0:editor.Project.Active.Length);timeline.Fit();RefreshDetails();
  }
  TranscriptData AvailableMediaText(Asset asset){return AssetTranscripts.Read(asset)??AssetTranscripts.FromTimeline(editor.Project,asset);}
  void DuplicateMedia(string id,bool withText){
   if(!EditingAvailable())return;var source=FindMedia(id);
   TranscriptData text=withText?AvailableMediaText(source):null;
   if(withText&&text==null){MessageBox.Show(this,"Este medio aún no tiene una transcripción recuperable. Transcríbelo primero; si analizaste una versión editada en la línea de tiempo, puede que sus tiempos ya no correspondan al original.","Copia con transcripción",MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
   editor.Commit(project=>{
    var original=project.assets.First(a=>a.id==id);
    var copy=Store.Json().Deserialize<Asset>(Store.Json().Serialize(Store.Fields(original)));
    copy.id=Store.Id();copy.name="Copia de "+original.name;
    foreach(var stream in copy.streams)stream.id=Store.Id();
    AssetTranscripts.Remove(copy);if(withText)AssetTranscripts.Write(copy,text);
    project.assets.Add(copy);
   });
   mediaList.Items.Clear();RefreshDetails();status.Text=withText?"Copia con transcripción creada; comparte el archivo original":"Copia del medio creada; comparte el archivo original";
  }
  void RemoveMedia(string id){
   if(!EditingAvailable())return;var asset=FindMedia(id);
   int uses=editor.Project.Active.clips.Count(c=>c.asset_id==id);
   string warning=uses>0?"Se eliminarán sus "+uses+" uso(s) de la línea de tiempo, se cerrarán los huecos y se ajustará la transcripción.":"No tiene usos en la línea de tiempo.";
   if(MessageBox.Show(this,"¿Quitar «"+asset.name+"» del proyecto?\n\n"+warning+"\n\nEl archivo original en el disco NO se borrará. Todo el cambio puede deshacerse con Ctrl+Z.","Quitar medio",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   StopPlayback();WaveformEditing.RemoveAsset(editor,id);timeline.Waveforms.Remove(id);mediaList.Items.Clear();timeline.RefreshProject();timeline.Fit();RefreshDetails();status.Text="Medio quitado del proyecto; original conservado en disco";
  }
  async void TranscribeMedia(string id){
   if(mediaAnalysisCancel!=null){status.Text="Ya se está transcribiendo otro medio";return;}
   if(!EditingAvailable())return;
   Asset source;try{source=FindMedia(id);}catch(Exception error){MessageBox.Show(this,error.Message,"Medios",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
   var current=AvailableMediaText(source);
   if(current!=null&&MessageBox.Show(this,"Este medio ya tiene una transcripción. ¿Reemplazarla por un nuevo análisis del archivo original?","Transcribir medio",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   string projectId=editor.Project.id,path=source.locator.path;double duration=source.streams.Single().duration.Seconds;
   mediaAnalysisCancel=new CancellationTokenSource();var token=mediaAnalysisCancel.Token;
   status.Text="Transcribiendo "+source.name+" en segundo plano…";
   try{
    var result=await Task.Run(()=>VoiceAnalysis.RunFile(path,0,duration,"es",token));
    if(closing||token.IsCancellationRequested||editor.Project.id!=projectId) return;
    var target=editor.Project.assets.FirstOrDefault(a=>a.id==id);if(target==null) return;
    editor.Commit(project=>AssetTranscripts.Write(project.assets.First(a=>a.id==id),result));
    mediaList.Items.Clear();RefreshDetails();
    status.Text="Transcripción del medio lista: "+result.words.Count+" palabras. Puedes crear una copia con texto o insertarlo.";
   }catch(OperationCanceledException){if(!closing)status.Text="Transcripción del medio cancelada";}
   catch(Exception error){if(!closing){status.Text="No se completó la transcripción del medio";MessageBox.Show(this,error.Message,"Transcribir medio",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
   finally{mediaAnalysisCancel.Dispose();mediaAnalysisCancel=null;}
  }
 }
}
