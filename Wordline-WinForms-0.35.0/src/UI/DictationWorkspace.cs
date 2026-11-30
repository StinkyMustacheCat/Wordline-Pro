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
  AudioCapture dictationCapture;
  bool dictationEnabled,dictationBusy,dictationStopping;
  double dictationProcessed,dictationNextAt=4;
  CancellationTokenSource dictationCancel;
  readonly StringBuilder dictationText=new StringBuilder();
  readonly System.Windows.Forms.Timer dictationTimer=new System.Windows.Forms.Timer();
  string dictationTemp;
  AudioCapture ActiveMicrophone(){return capture??dictationCapture;}
  void InitializeDictation(){dictationTimer.Interval=180;dictationTimer.Tick+=(s,e)=>TickDictation();}
  async void ToggleDictation(){
   if(dictationStopping)return;
   if(dictationEnabled){await CompleteDictation();return;}
   try{
    if(selectedInput==null)throw new Exception("Selecciona un micrófono en los ajustes del gadget.");
    dictationEnabled=true;dictationProcessed=capture==null?0:capture.Duration;dictationNextAt=4;
    if(capture==null)StartDictationOnlyCapture();dictationTimer.Start();status.Text="Dictado activado; el texto irá al campo editable activo o al panel del gadget";
   }catch(Exception error){dictationEnabled=false;MessageBox.Show(this,error.Message,"Dictado",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  }
  void StartDictationOnlyCapture(){
   if(!dictationEnabled||dictationStopping||capture!=null||dictationCapture!=null)return;
   dictationTemp=Path.Combine(Path.GetTempPath(),"Wordline-Dictation-"+Store.Id()+".wav");
   dictationCapture=new AudioCapture(selectedInput.Id,dictationTemp);dictationProcessed=0;dictationNextAt=4;
  }
  void StopDictationCapture(){
   if(dictationCancel!=null)dictationCancel.Cancel();
   var current=dictationCapture;dictationCapture=null;if(current==null)return;
   current.StopAsync().GetAwaiter().GetResult();current.Dispose();
   if(!dictationBusy)DeleteDictationTemp();
  }
  void SwitchDictationToRecording(){
   var old=dictationCapture;if(old==null)return;
   if(dictationCancel!=null)try{dictationCancel.Cancel();}catch{}
   old.StopAsync().GetAwaiter().GetResult();dictationCapture=null;
   double processed=dictationProcessed,duration=old.Duration;string file=old.Path;
   dictationTemp=null;old.Dispose();FlushDetachedDictation(file,processed,duration);
  }
  async void FlushDetachedDictation(string file,double processed,double duration){
   try{
    double from=Math.Max(0,processed-.65);
    if(duration-from>=.35){
     var result=await Task.Run(()=>VoiceAnalysis.RunFile(file,from,duration,"es",CancellationToken.None));
     if(!closing){var words=result.words.Where(w=>w.start/48000.0+from>=processed-.04).OrderBy(w=>w.start).Select(w=>w.text.Trim()).Where(x=>x.Length>0).ToList();if(words.Count>0)EmitDictation(String.Join(" ",words),dictationEnabled);}
    }
   }catch(Exception error){if(!closing)status.Text="No se completó el último bloque previo a grabar: "+error.Message;}
   finally{try{File.Delete(file);}catch(Exception error){if(!closing)status.Text="No se pudo borrar el audio temporal del dictado: "+error.Message;}}
  }
  void DeleteDictationTemp(){string file=dictationTemp;dictationTemp=null;if(file!=null)try{File.Delete(file);}catch(Exception error){if(!closing)status.Text="No se pudo borrar el audio temporal del dictado: "+error.Message;}}
  void StopDictation(){dictationEnabled=false;dictationTimer.Stop();StopDictationCapture();status.Text="Dictado detenido; el texto permanece en el gadget";}
  async Task CompleteDictation(){
   dictationStopping=true;dictationTimer.Stop();if(dictationCancel!=null)try{dictationCancel.Cancel();}catch{}
   var source=capture??dictationCapture;
   try{
    if(dictationCapture!=null)await dictationCapture.StopAsync();
    if(source!=null&&source.Error==null){
     double until=source==dictationCapture?source.Duration:Math.Floor(source.Duration-.2);
     double from=Math.Max(0,dictationProcessed-.65);
     if(until-from>=.35){
      status.Text="Terminando el último tramo de dictado…";
      var result=await Task.Run(()=>VoiceAnalysis.RunFile(source.Path,from,until,"es",CancellationToken.None));
      if(!closing)DeliverDictation(result.words,from,until);
     }
    }
   }catch(Exception error){if(!closing)status.Text="No se pudo procesar el último tramo: "+error.Message;}
   finally{
    dictationEnabled=false;dictationStopping=false;
    if(dictationCapture!=null){dictationCapture.Dispose();dictationCapture=null;}
    if(!dictationBusy)DeleteDictationTemp();
    if(!closing&&status.Text.StartsWith("Terminando"))status.Text="Dictado detenido; texto disponible en el gadget";
   }
  }
  void TickDictation(){
   if(!dictationEnabled||dictationCapture==null||dictationBusy)return;
   dictationCapture.TakePeaks();
   if(dictationCapture.IsFinished){status.Text="Se detuvo el micrófono del dictado: "+dictationCapture.Error;StopDictation();return;}
   if(dictationCapture.IsPaused||dictationCapture.IsMuted)return;
   if(dictationCapture.Duration>=dictationNextAt)AnalyzeDictationChunk(dictationCapture);
  }
  async void AnalyzeDictationChunk(AudioCapture current){
   if(dictationBusy)return;double from=Math.Max(0,dictationProcessed-.65),until=Math.Floor(current.Duration-.45);
   if(until-from<.8){dictationNextAt=current.Duration+1;return;}
   dictationBusy=true;var cancellation=new CancellationTokenSource();dictationCancel=cancellation;
   try{
    var result=await Task.Run(()=>VoiceAnalysis.RunFile(current.Path,from,until,"es",cancellation.Token));
    if(closing||!dictationEnabled||cancellation.IsCancellationRequested||!Object.ReferenceEquals(current,dictationCapture))return;
    DeliverDictation(result.words,from,until);
    dictationNextAt=until+3.5;
   }catch(OperationCanceledException){}
   catch(Exception error){if(!closing&&Object.ReferenceEquals(current,dictationCapture)){status.Text="Dictado provisional no disponible: "+error.Message;dictationNextAt=current.Duration+3;}}
   finally{if(Object.ReferenceEquals(dictationCancel,cancellation))dictationCancel=null;cancellation.Dispose();dictationBusy=false;if(dictationCapture==null&&dictationTemp!=null)DeleteDictationTemp();}
  }
  void DeliverDictation(System.Collections.Generic.IEnumerable<TranscriptWord> words,double offset,double until){
   if(!dictationEnabled)return;
   var added=words.Where(w=>w.start/48000.0+offset>=dictationProcessed-.04).OrderBy(w=>w.start).Select(w=>w.text.Trim()).Where(x=>x.Length>0).ToList();
   dictationProcessed=Math.Max(dictationProcessed,until);
   if(added.Count==0)return;
   EmitDictation(String.Join(" ",added),true);
  }
  void EmitDictation(string text,bool external){
   if(dictationText.Length>0)dictationText.Append(' ');dictationText.Append(text);
   bool sent=external&&DictationTarget.TryType(text);
   status.Text=sent?"Dictado escrito en el campo activo":"Sin campo editable seguro: texto disponible en el gadget";
  }
 }
}
