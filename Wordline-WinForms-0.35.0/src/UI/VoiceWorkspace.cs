using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed class TextHit {
  public int first,last;
  public long start,end;
  public string id,kind;
 }
 public sealed class ReviewListItem {
  public ReviewSpan span;
  public override string ToString(){return TimeSpan.FromSeconds(span.start/48000.0).ToString(@"mm\:ss\.fff")+"  "+span.label+(String.IsNullOrWhiteSpace(span.suggestion)?"":" · ¿"+span.suggestion+"?")+(span.resolved?" ✓":" · revisar");}
 }
 public sealed partial class MainWindow {
  readonly RichTextBox voiceBox=new RichTextBox();
  readonly ListBox reviewList=new ListBox();
  readonly List<TextHit> textHits=new List<TextHit>();
  readonly Panel voicePanel=new Panel();
  readonly Button analyzeButton=new Button();
  readonly Button subtitleButton=new Button();
  CancellationTokenSource analysisCancel;
  CancellationTokenSource liveCancel;bool liveBusy;double liveNextAt=8,liveProcessedUntil;
  readonly StringBuilder liveText=new StringBuilder();
  bool changingText;
  int renderedRevision=-1;
  string renderedProjectId;
  string activeTextHitId;

  void InitializeVoiceWorkspace(Panel editing){
   voicePanel.Dock=DockStyle.Fill;voicePanel.BackColor=side;voicePanel.Padding=new Padding(8);
   voiceBox.Dock=DockStyle.Fill;voiceBox.ReadOnly=true;voiceBox.DetectUrls=false;voiceBox.BorderStyle=BorderStyle.None;
   voiceBox.BackColor=Color.FromArgb(23,36,47);voiceBox.ForeColor=ink;voiceBox.Font=new Font("Segoe UI",11);
   voiceBox.SelectionChanged+=(s,e)=>TextSelectionChanged();
   voiceBox.DoubleClick+=(s,e)=>Safe(CorrectText);
   var menu=new ContextMenuStrip();
   menu.Items.Add("Corregir palabra escrita…",null,(s,e)=>Safe(CorrectText));
   menu.Items.Add("Marcar tramo para revisar",null,(s,e)=>Safe(()=>MarkSelected("Pendiente")));
   voiceBox.ContextMenuStrip=menu;
   reviewList.Dock=DockStyle.Fill;reviewList.BorderStyle=BorderStyle.None;reviewList.BackColor=Color.FromArgb(29,45,58);reviewList.ForeColor=ink;
   reviewList.Font=new Font("Segoe UI",9);reviewList.SelectedIndexChanged+=(s,e)=>SelectReview();
   var reviewMenu=new ContextMenuStrip();
   foreach(var name in new[]{"Voz ininteligible","Posible voz","Sonido sin identificar","Pausa","Revisado"}){
    string label=name;reviewMenu.Items.Add(name,null,(s,e)=>Safe(()=>LabelReview(label)));
   }
   reviewList.ContextMenuStrip=reviewMenu;
   var reviewColumn=new Panel{Dock=DockStyle.Right,Width=235,BackColor=panel,Padding=new Padding(4)};
   var subtitleActions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=40,BackColor=panel,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0)};
   var importButton=Button("Importar…",ImportSubtitles,98);importButton.Margin=new Padding(0,2,4,0);
   Style(subtitleButton,118);subtitleButton.Text="Exportar…";subtitleButton.Click+=(s,e)=>Safe(ExportSubtitles);subtitleButton.Margin=new Padding(0,2,0,0);subtitleButton.Enabled=false;
   subtitleActions.Controls.Add(importButton);subtitleActions.Controls.Add(subtitleButton);
   reviewColumn.Controls.Add(reviewList);reviewColumn.Controls.Add(subtitleActions);
   voicePanel.Controls.Add(voiceBox);voicePanel.Controls.Add(reviewColumn);
   editing.Controls.Add(voicePanel);
   RefreshTranscript();
  }
  void RefreshTranscript(){
   if(voiceBox.IsDisposed)return;
   var data=TranscriptStore.Read(editor.Project);
   var events=new List<TextHit>();var builder=new StringBuilder();
   foreach(var word in data.words){events.Add(new TextHit{id=word.id,kind="word",start=word.start,end=word.end});}
   foreach(var review in data.reviews.Where(x=>!x.resolved)){events.Add(new TextHit{id=review.id,kind="review",start=review.start,end=review.end});}
   events=events.OrderBy(x=>x.start).ThenBy(x=>x.kind=="review"?0:1).ToList();
   changingText=true;
   try{
    textHits.Clear();long previous=-1;
    foreach(var hit in events){
     if(builder.Length>0)builder.Append(previous>=0&&hit.start-previous>2*48000?"\r\n":" ");
     hit.first=builder.Length;
     if(hit.kind=="word")builder.Append(data.words.First(x=>x.id==hit.id).text);
     else {var review=data.reviews.First(x=>x.id==hit.id);builder.Append("["+review.label+(String.IsNullOrWhiteSpace(review.suggestion)?"":" · ¿"+review.suggestion+"?")+" · revisar]");}
     hit.last=builder.Length;textHits.Add(hit);previous=hit.end;
    }
    voiceBox.Text=builder.Length>0?builder.ToString():"Sin transcripción. Usa «Analizar» para crearla; la onda seguirá siendo la fuente original.";
    reviewList.Items.Clear();foreach(var review in data.reviews.OrderBy(x=>x.start))reviewList.Items.Add(new ReviewListItem{span=review});
    subtitleButton.Enabled=editor.Project.Active.clips.Count>0&&data.words.Count>0;
    renderedRevision=editor.Project.revision;renderedProjectId=editor.Project.id;
    activeTextHitId=null;
   }finally{changingText=false;}
   HighlightPlaybackWord();
  }
  void SyncVoiceWorkspace(){
   if(renderedRevision!=editor.Project.revision||renderedProjectId!=editor.Project.id)RefreshTranscript();
   if(!voiceBox.Focused)SyncTextSelectionFromWaveform();
   HighlightPlaybackWord();
  }
  void HighlightPlaybackWord(){
   if(voiceBox.IsDisposed||textHits.Count==0)return;
   long sample=(long)Math.Round(timeline.Playhead*48000);
   var active=textHits.FirstOrDefault(x=>x.kind=="word"&&x.start<=sample&&x.end>sample);
   string id=active==null?null:active.id;if(id==activeTextHitId)return;
   var previous=textHits.FirstOrDefault(x=>x.id==activeTextHitId);
   int cursor=voiceBox.SelectionStart,length=voiceBox.SelectionLength;
   changingText=true;
   try{
    if(previous!=null){voiceBox.Select(previous.first,previous.last-previous.first);voiceBox.SelectionBackColor=voiceBox.BackColor;}
    if(active!=null){voiceBox.Select(active.first,active.last-active.first);voiceBox.SelectionBackColor=Color.FromArgb(75,111,137);if(!voiceBox.Focused)voiceBox.ScrollToCaret();}
    voiceBox.Select(cursor,length);activeTextHitId=id;
   }finally{changingText=false;}
  }
  List<TextHit> SelectedTextHits(){
   int a=voiceBox.SelectionStart,b=a+Math.Max(1,voiceBox.SelectionLength);
   return textHits.Where(x=>x.first<b&&x.last>a).ToList();
  }
  void TextSelectionChanged(){
   if(changingText||!voiceBox.Focused)return;
   var hits=SelectedTextHits();if(hits.Count==0)return;
   double a=hits.Min(x=>x.start)/48000.0,b=hits.Max(x=>x.end)/48000.0;
   timeline.SetSelection(a,b);timeline.Playhead=a;timeline.EnsurePlayhead();
   clock.Text=TimeSpan.FromSeconds(a).ToString(@"hh\:mm\:ss\.fff");
  }
  void SyncTextSelectionFromWaveform(){
   if(changingText||textHits.Count==0||!timeline.HasSelection)return;
   long a=(long)Math.Round(timeline.SelectionStart*48000),b=(long)Math.Round(timeline.SelectionEnd*48000);
   var hits=textHits.Where(x=>x.start<b&&x.end>a).ToList();if(hits.Count==0)return;
   changingText=true;try{voiceBox.Select(hits.Min(x=>x.first),hits.Max(x=>x.last)-hits.Min(x=>x.first));}finally{changingText=false;}
  }
  void SelectReview(){
   if(!(reviewList.SelectedItem is ReviewListItem))return;
   var item=(ReviewListItem)reviewList.SelectedItem;
   timeline.SetSelection(item.span.start/48000.0,item.span.end/48000.0);
   timeline.SetPlayhead(item.span.start/48000.0);
  }
  void LabelReview(string label){
   var item=reviewList.SelectedItem as ReviewListItem;if(item==null)return;
   TranscriptStore.SetReview(editor,item.span.id,label,label=="Revisado"||label=="Pausa");
   RefreshTranscript();timeline.Invalidate();status.Text="Tramo marcado: "+label;
  }
  void MarkSelected(string label){
   if(!timeline.HasSelection)throw new Exception("Selecciona un tramo en la onda o en el texto.");
   TranscriptStore.AddReview(editor,timeline.SelectionStart,timeline.SelectionEnd,label);
   RefreshTranscript();timeline.Invalidate();
  }
  void MarkPauseSelected(){
   if(!timeline.HasSelection)throw new Exception("Selecciona primero la pausa en la onda o en la franja de texto.");
   long a=(long)Math.Round(timeline.SelectionStart*48000),b=(long)Math.Round(timeline.SelectionEnd*48000);
   if(TranscriptStore.Read(editor.Project).words.Any(w=>w.start<b&&w.end>a))throw new Exception("La selección contiene palabras; una pausa verificada debe ocupar un hueco de texto.");
   TranscriptStore.AddReview(editor,timeline.SelectionStart,timeline.SelectionEnd,"Pausa",true);
   RefreshTranscript();timeline.Invalidate();status.Text="Pausa verificada; aparecerá diferenciada en el TXT";
  }
  void CreateTextInSelection(){
   if(!EditingAvailable())return;
   if(!timeline.HasSelection)throw new Exception("Selecciona un hueco en la franja de texto.");
   using(var dialog=new Form{Text="Crear texto en el tramo seleccionado",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(440,126),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var input=new TextBox{Left=16,Top=20,Width=408,Font=new Font("Segoe UI",11)};
    var ok=Button("Crear segmento",()=>{},138);ok.SetBounds(286,77,138,32);ok.DialogResult=DialogResult.OK;dialog.AcceptButton=ok;
    dialog.Controls.Add(input);dialog.Controls.Add(ok);
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    TranscriptStore.CreateWord(editor,timeline.SelectionStart,timeline.SelectionEnd,input.Text);
    RefreshTranscript();textTimeline.Invalidate();status.Text="Segmento de texto creado; el audio no cambió";
   }
  }
  void RemoveTranscriptWord(string id){
   if(!EditingAvailable())return;
   TranscriptStore.RemoveWord(editor,id);RefreshTranscript();textTimeline.Invalidate();timeline.Invalidate();status.Text="Texto eliminado; el audio permanece intacto. Ctrl+Z para restaurar.";
  }
  void ExportSubtitles(){
   if(editor.Project.Active.Length<=0)throw new Exception("Importa audio antes de exportar subtítulos.");
   var data=TranscriptStore.Read(editor.Project);
   if(data.words.Count==0)throw new Exception("No hay palabras para exportar. Analiza o crea segmentos de texto primero.");
   int uncertain=data.words.Count(w=>w.timing_uncertain);
   if(uncertain>0&&MessageBox.Show(this,uncertain+" segmento(s) tienen tiempos pendientes de revisión. ¿Exportar de todas formas?","Tiempos por revisar",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   string[] formats={"srt","vtt","ass","ssa","ttml","sbv","lrc","txt"};
   string[] choices={"SRT — uso general (recomendado)","WebVTT — web y reproductores compatibles","ASS — subtítulos con estilos","SSA — compatibilidad con proyectos antiguos","TTML — intercambio entre aplicaciones","SBV — YouTube","LRC — texto sincronizado","TXT — palabras, huecos y pausas"};
   int selected=0;
   using(var picker=new Form{Text="Exportar texto y subtítulos",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(560,455),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var heading=Label("Elige el formato antes de guardar",13,FontStyle.Bold,ink);heading.SetBounds(20,12,520,30);picker.Controls.Add(heading);
    var subtitles=Label("SUBTÍTULOS",9,FontStyle.Bold,muted);subtitles.SetBounds(22,47,510,20);picker.Controls.Add(subtitles);
    for(int i=0;i<choices.Length;i++){
     if(i==7){var textHeading=Label("TEXTO TEMPORIZADO",9,FontStyle.Bold,muted);textHeading.SetBounds(22,308,510,20);picker.Controls.Add(textHeading);}
     int index=i;var option=new RadioButton{Text=choices[i],Checked=i==0,Left=27,Top=i==7?335:70+i*33,Width=510,Height=29,ForeColor=ink,BackColor=side,Font=new Font("Segoe UI",10)};
     option.CheckedChanged+=(s,e)=>{if(option.Checked)selected=index;};picker.Controls.Add(option);
    }
    var note=Label("La extensión se asigna automáticamente al formato elegido.",9,FontStyle.Regular,muted);note.SetBounds(22,374,515,20);picker.Controls.Add(note);
    var cancel=Button("Cancelar",()=>{},100);cancel.SetBounds(316,409,100,32);cancel.DialogResult=DialogResult.Cancel;picker.Controls.Add(cancel);
    var next=Button("Guardar archivo…",()=>{},124);next.SetBounds(420,409,124,32);next.DialogResult=DialogResult.OK;picker.AcceptButton=next;picker.CancelButton=cancel;picker.Controls.Add(next);
    if(picker.ShowDialog(this)!=DialogResult.OK)return;
   }
   string format=formats[selected];
   using(var dialog=new SaveFileDialog{Title="Guardar "+format.ToUpperInvariant(),Filter=format.ToUpperInvariant()+" (*."+format+")|*."+format,DefaultExt=format,AddExtension=true,FileName=Path.GetFileNameWithoutExtension(editor.Project.name)+"."+format}){
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    string file=Path.ChangeExtension(dialog.FileName,format);
    string output=TranscriptExport.Render(data,editor.Project.Active.Length,format);
    File.WriteAllText(file,output,new UTF8Encoding(false));
    status.Text="Exportado "+Path.GetFileName(file)+" · "+data.words.Count+" palabras";
   }
  }
  void ImportSubtitles(){
   if(!EditingAvailable())return;
   if(editor.Project.Active.Length<=0)throw new Exception("Importa audio antes de los subtítulos.");
   using(var open=new OpenFileDialog{Title="Importar texto temporizado",Filter="Texto y subtítulos compatibles|*.srt;*.vtt;*.txt|TXT de Wordline|*.txt|SRT|*.srt|WebVTT|*.vtt"}){
    if(open.ShowDialog(this)!=DialogResult.OK)return;
    string source=File.ReadAllText(open.FileName,Encoding.UTF8);
    var incoming=TranscriptImport.Parse(source,Path.GetExtension(open.FileName),editor.Project.Active.Length);
    var existing=TranscriptStore.Read(editor.Project);
    using(var preview=new Form{Text="Vista previa de importación",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.Sizable,ClientSize=new Size(600,400),MinimumSize=new Size(480,300),BackColor=side,ForeColor=ink}){
     var note=Label(incoming.words.Count+" segmentos de texto · "+incoming.reviews.Count+" marcas · "+(existing.words.Count>0?"reemplazará la transcripción actual; deshacible con Ctrl+Z":"se añadirán al proyecto sin alterar el audio"),10,FontStyle.Regular,ink);note.Dock=DockStyle.Top;note.Height=54;note.Padding=new Padding(12,8,12,0);
     var list=new ListBox{Dock=DockStyle.Fill,BackColor=Color.FromArgb(23,36,47),ForeColor=ink,Font=new Font("Segoe UI",9)};
     foreach(var item in incoming.words.Select(w=>new{start=w.start,end=w.end,text=w.text}).Concat(incoming.reviews.Select(r=>new{start=r.start,end=r.end,text="["+r.label+"]"})).OrderBy(x=>x.start).Take(1000))list.Items.Add(TimeSpan.FromSeconds(item.start/48000.0).ToString(@"hh\:mm\:ss\.fff")+" — "+TimeSpan.FromSeconds(item.end/48000.0).ToString(@"hh\:mm\:ss\.fff")+"   "+item.text);
     var buttons=new Panel{Dock=DockStyle.Bottom,Height=47,BackColor=panel};
     var cancel=Button("Cancelar",()=>{},100);cancel.SetBounds(362,7,100,32);cancel.DialogResult=DialogResult.Cancel;
     var accept=Button("Importar",()=>{},110);accept.SetBounds(472,7,110,32);accept.DialogResult=DialogResult.OK;
     buttons.Controls.Add(cancel);buttons.Controls.Add(accept);preview.Controls.Add(list);preview.Controls.Add(note);preview.Controls.Add(buttons);preview.AcceptButton=accept;preview.CancelButton=cancel;
     if(preview.ShowDialog(this)!=DialogResult.OK)return;
    }
    TranscriptStore.Replace(editor,incoming);RefreshTranscript();textTimeline.Invalidate();status.Text="Texto temporizado importado: "+incoming.words.Count+" segmentos; audio intacto";
   }
  }
  void CorrectText(){
   var hits=SelectedTextHits().Where(x=>x.kind=="word").ToList();
   if(hits.Count!=1)throw new Exception("Selecciona una sola palabra para corregir el texto.");
   EditTranscriptWord(hits[0].id);
  }
  void EditTranscriptWord(string id){
   if(!EditingAvailable())return;
   var word=TranscriptStore.Read(editor.Project).words.FirstOrDefault(x=>x.id==id);
   if(word==null)throw new Exception("El segmento ya no existe.");
   using(var dialog=new Form{Text="Corregir transcripción (no cambia el audio)",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(420,116),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var input=new TextBox{Left=16,Top=18,Width=386,Text=word.text,Font=new Font("Segoe UI",11)};
    var ok=Button("Guardar texto",()=>{},125);ok.SetBounds(277,69,125,32);ok.DialogResult=DialogResult.OK;dialog.AcceptButton=ok;
    dialog.Controls.Add(input);dialog.Controls.Add(ok);
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    TranscriptStore.Correct(editor,word.id,input.Text);RefreshTranscript();textTimeline.Invalidate();status.Text="Texto corregido; el audio no cambió";
   }
  }
  void DeleteFromToolbar(){
   if(!EditingAvailable())return;
   if(!timeline.HasSelection)throw new Exception("Selecciona audio en la onda, un asset o un hueco de texto.");
   long a=(long)Math.Round(timeline.SelectionStart*48000),b=(long)Math.Round(timeline.SelectionEnd*48000);
   bool uncertain=TranscriptStore.Read(editor.Project).reviews.Any(r=>!r.resolved&&r.start<b&&r.end>a);
   string warning=uncertain?"La selección contiene audio sin revisar. ¿Eliminarlo y cerrar el hueco?":"¿Eliminar el audio seleccionado y cerrar el hueco? Podrás deshacerlo.";
   if(MessageBox.Show(this,warning,"Eliminar audio",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   DeleteSelection();
  }
  async void StartCleanup(){
   if(!EditingAvailable()||editor.Project.Active.Length<=0){status.Text="Importa audio antes de buscar recortes";return;}
   var snapshot=Store.Copy(editor.Project);var transcript=TranscriptStore.Read(snapshot);
   status.Text="Midiendo silencios y buscando muletillas y repeticiones…";
   try{
    var silence=await Task.Run(()=>AudioCleanup.Silence(snapshot,transcript,CancellationToken.None));
    if(closing||editor.Project.id!=snapshot.id||editor.Project.revision!=snapshot.revision){status.Text="El proyecto cambió; vuelve a buscar sugerencias";return;}
    var suggestions=silence.Concat(CleanupPlanner.TextSuggestions(transcript)).OrderBy(x=>x.Start).ToList();
    if(suggestions.Count==0){status.Text="No se encontraron sugerencias conservadoras de limpieza";return;}
    using(var dialog=new Form{Text="Limpieza asistida · revisar antes de cortar",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.Sizable,ClientSize=new Size(660,440),MinimumSize=new Size(540,330),BackColor=side,ForeColor=ink}){
     var note=Label("Escucha cada tramo antes de marcarlo. Ningún corte se aplica automáticamente; todos dejarán una marca de revisión.",10,FontStyle.Regular,ink);note.Dock=DockStyle.Top;note.Height=55;note.Padding=new Padding(12,8,12,0);
     var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,BackColor=Color.FromArgb(23,36,47),ForeColor=ink,Font=new Font("Segoe UI",10)};
     foreach(var item in suggestions)list.Items.Add(item,false);
     list.SelectedIndexChanged+=(s,e)=>{var item=list.SelectedItem as CleanupSuggestion;if(item!=null){timeline.SetSelection(item.Start,item.End);timeline.SetPlayhead(item.Start);}};
     var buttons=new Panel{Dock=DockStyle.Bottom,Height=50,BackColor=panel};
     var cancel=Button("Cancelar",()=>{},104);cancel.SetBounds(420,9,104,32);cancel.DialogResult=DialogResult.Cancel;
     var accept=Button("Aplicar marcados",()=>{},126);accept.SetBounds(526,9,126,32);accept.DialogResult=DialogResult.OK;
     buttons.Controls.Add(cancel);buttons.Controls.Add(accept);dialog.Controls.Add(list);dialog.Controls.Add(note);dialog.Controls.Add(buttons);dialog.AcceptButton=accept;dialog.CancelButton=cancel;
     if(dialog.ShowDialog(this)!=DialogResult.OK)return;
     if(editor.Project.id!=snapshot.id||editor.Project.revision!=snapshot.revision)throw new Exception("El proyecto cambió; las sugerencias ya no son válidas.");
     var chosen=list.CheckedItems.Cast<CleanupSuggestion>().ToList();if(chosen.Count==0){status.Text="No se aplicaron cortes";return;}
     int count=WaveformEditing.DeleteAssisted(editor,chosen);
     timeline.ClearSelection();timeline.RefreshProject();RefreshTranscript();status.Text=count+" cortes aplicados con marcadores; Ctrl+Z revierte el lote";
    }
   }catch(Exception error){if(!closing){status.Text="No se completó la limpieza";MessageBox.Show(this,error.Message,"Limpieza asistida",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  }
  async void AnalyzeVoice(bool selection){
   if(analysisCancel!=null){analysisCancel.Cancel();status.Text="Cancelando análisis…";return;}
   if(!EditingAvailable())return;
   double from=selection?timeline.SelectionStart:0,until=selection?timeline.SelectionEnd:editor.Project.Active.Length;
   await AnalyzeRange(from,until,!selection);
  }
  async void AnalyzeWord(string id){
   if(!EditingAvailable())return;
   var word=TranscriptStore.Read(editor.Project).words.FirstOrDefault(w=>w.id==id);
   if(word==null)return;
   timeline.SetSelection(word.start/48000.0,word.end/48000.0);
   await AnalyzeRange(word.start/48000.0,word.end/48000.0,false,id);
  }
  async void AnalyzeRecordedRange(double from,double until){
   if(closing||analysisCancel!=null)return;
   await AnalyzeRange(from,until,false);
  }
  async Task AnalyzeRange(double from,double until,bool whole,string replaceWordId=null){
   if(until-from<0.2){status.Text="Selecciona o importa al menos 0,2 segundos de audio";return;}
   var existing=TranscriptStore.Read(editor.Project);
   if(whole&&existing.words.Any(x=>x.corrected)&&MessageBox.Show(this,"Un análisis completo reemplazará las correcciones de texto. ¿Continuar?","Reanalizar todo",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   var snapshot=Store.Copy(editor.Project);analysisCancel=new CancellationTokenSource();var token=analysisCancel.Token;
   analyzeButton.Text="Cancelar";status.Text=whole?"Analizando audio y cobertura…":"Reanalizando el tramo…";
   try{
    var data=await Task.Run(()=>VoiceAnalysis.Run(snapshot,from,until,"es",token));
    if(closing||token.IsCancellationRequested)return;
    if(editor.Project.id!=snapshot.id||editor.Project.revision!=snapshot.revision)throw new Exception("El proyecto cambió durante el análisis. No se aplicó el resultado.");
    TranscriptStore.ApplyAnalysis(editor,data,from,until,whole,replaceWordId);
    RefreshTranscript();timeline.Invalidate();
    status.Text="Análisis listo: "+data.words.Count+" palabras; "+data.reviews.Count+" tramos por revisar. Guarda el proyecto.";
   }catch(OperationCanceledException){if(!closing)status.Text="Análisis cancelado";}
   catch(Exception error){if(!closing){status.Text="No se completó el análisis";MessageBox.Show(this,error.Message,"Transcripción",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
   finally{analysisCancel.Dispose();analysisCancel=null;if(!closing)analyzeButton.Text="Analizar";}
  }
  void ResetLiveText(){
   if(liveBusy)throw new Exception("Espera a que termine el análisis provisional anterior.");
   liveText.Clear();liveNextAt=8;liveProcessedUntil=0;
   changingText=true;try{voiceBox.Text="Grabando · la transcripción provisional aparecerá por bloques. Los picos avanzan en tiempo real.";}finally{changingText=false;}
  }
  async void StartLiveTranscription(AudioCapture current){
   if(liveBusy||current==null||analysisCancel!=null)return;
   double from=Math.Max(0,liveProcessedUntil-1),until=Math.Floor(current.Duration-.5);
   if(until-from<.5)return;
   liveBusy=true;var source=new CancellationTokenSource();liveCancel=source;
   try{
    var result=await Task.Run(()=>VoiceAnalysis.RunFile(current.Path,from,until,"es",source.Token));
    if(closing||source.IsCancellationRequested||!Object.ReferenceEquals(current,capture))return;
    foreach(var word in result.words.Where(w=>w.start/48000.0+from>=liveProcessedUntil-.02)){
     if(liveText.Length>0)liveText.Append(' ');liveText.Append(word.text);
    }
    liveProcessedUntil=until;liveNextAt=until+8;
    if(dictationEnabled)DeliverDictation(result.words,from,until);
    changingText=true;try{voiceBox.Text="Grabando · texto provisional (se alineará al detener):\r\n"+liveText.ToString();}finally{changingText=false;}
   }catch(OperationCanceledException){}
   catch(Exception error){if(!closing&&Object.ReferenceEquals(current,capture))status.Text="Texto provisional no disponible: "+error.Message;liveNextAt=current.Duration+8;}
   finally{liveBusy=false;if(Object.ReferenceEquals(liveCancel,source))liveCancel=null;source.Dispose();}
  }
 }
}
