using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed partial class MainWindow {
  Form wordFinderWindow;
  TextBox wordFinderQuery;
  CheckBox wordFinderPartial;
  ListView wordFinderResults;
  Label wordFinderSummary;
  Button wordFinderGo,wordFinderListen;
  System.Windows.Forms.Timer wordFinderSearchTimer,wordFinderPlaybackTimer;
  WordFinderIndex wordFinderIndex;
  Project wordFinderIndexedProject;
  AudioPlayback wordFinderPlayback;

  void OpenWordFinder(){
   if(wordFinderWindow!=null&&!wordFinderWindow.IsDisposed){wordFinderWindow.Show();wordFinderWindow.Activate();wordFinderQuery.Focus();return;}
   wordFinderWindow=new Form{Text="WordFinder · buscar voz",Icon=Icon,ClientSize=new Size(790,460),MinimumSize=new Size(590,330),StartPosition=FormStartPosition.CenterParent,BackColor=bg,ForeColor=ink,Font=new Font("Segoe UI",9),ShowInTaskbar=false,KeyPreview=true};
   var searchArea=new Panel{Dock=DockStyle.Top,Height=82,Padding=new Padding(14,10,14,0),BackColor=side};
   var heading=Label("Buscar en las transcripciones del proyecto",10,FontStyle.Bold,ink);heading.Dock=DockStyle.Top;heading.Height=24;searchArea.Controls.Add(heading);
   wordFinderQuery=new TextBox{Name="wordFinderQuery",Left=14,Top=38,Width=570,Height=28,Anchor=AnchorStyles.Top|AnchorStyles.Left,BackColor=panel,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle};
   searchArea.Controls.Add(wordFinderQuery);
   wordFinderPartial=new CheckBox{Text="Coincidencias parciales",Left=598,Top=40,Width=175,Height=23,Anchor=AnchorStyles.Top|AnchorStyles.Left,ForeColor=muted,BackColor=side};searchArea.Controls.Add(wordFinderPartial);
   searchArea.Resize+=(s,e)=>{wordFinderQuery.Width=Math.Max(160,searchArea.ClientSize.Width-210);wordFinderPartial.Left=searchArea.ClientSize.Width-184;};
   wordFinderResults=new ListView{Name="wordFinderResults",Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false,BackColor=bg,ForeColor=ink,BorderStyle=BorderStyle.None};
   wordFinderResults.Columns.Add("Lugar",150);wordFinderResults.Columns.Add("Tiempo",96);wordFinderResults.Columns.Add("Fragmento y contexto",405);wordFinderResults.Columns.Add("Precisión",110);
   wordFinderResults.SelectedIndexChanged+=(s,e)=>UpdateWordFinderButtons();
   wordFinderResults.DoubleClick+=(s,e)=>NavigateWordFinder();
   var footer=new Panel{Dock=DockStyle.Bottom,Height=64,BackColor=side,Padding=new Padding(14,8,14,8)};
   wordFinderSummary=Label("Escribe una palabra o frase para buscar.",9,FontStyle.Regular,muted);wordFinderSummary.Dock=DockStyle.Fill;footer.Controls.Add(wordFinderSummary);
   wordFinderGo=Button("Ir al montaje",()=>NavigateWordFinder(),126);wordFinderGo.Dock=DockStyle.Right;wordFinderGo.Enabled=false;footer.Controls.Add(wordFinderGo);
   wordFinderListen=Button("Escuchar",()=>PreviewWordFinder(),92);wordFinderListen.Dock=DockStyle.Right;wordFinderListen.Enabled=false;footer.Controls.Add(wordFinderListen);
   wordFinderWindow.Controls.Add(wordFinderResults);wordFinderWindow.Controls.Add(footer);wordFinderWindow.Controls.Add(searchArea);
   wordFinderSearchTimer=new System.Windows.Forms.Timer{Interval=230};
   wordFinderSearchTimer.Tick+=(s,e)=>{wordFinderSearchTimer.Stop();Safe(SearchWordFinder);};
   wordFinderPlaybackTimer=new System.Windows.Forms.Timer{Interval=80};
   wordFinderPlaybackTimer.Tick+=(s,e)=>{
    if(wordFinderPlayback==null)return;
    if(wordFinderPlayback.IsFinished){string error=wordFinderPlayback.Error;StopWordFinderPreview();if(wordFinderSummary!=null&&!wordFinderSummary.IsDisposed)wordFinderSummary.Text=error==null?"Escucha terminada":"No se pudo escuchar: "+error;}
   };
   wordFinderQuery.TextChanged+=(s,e)=>ScheduleWordFinderSearch();wordFinderPartial.CheckedChanged+=(s,e)=>ScheduleWordFinderSearch();
   wordFinderWindow.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){wordFinderWindow.Close();e.Handled=true;}};
   wordFinderWindow.FormClosed+=(s,e)=>{StopWordFinderPreview();wordFinderSearchTimer.Dispose();wordFinderPlaybackTimer.Dispose();wordFinderSearchTimer=null;wordFinderPlaybackTimer=null;wordFinderWindow=null;wordFinderIndex=null;wordFinderIndexedProject=null;};
   wordFinderWindow.Show(this);wordFinderQuery.Focus();
  }
  void ScheduleWordFinderSearch(){if(wordFinderWindow==null||wordFinderWindow.IsDisposed)return;wordFinderSearchTimer.Stop();wordFinderSearchTimer.Start();}
  void RefreshWordFinderIfOpen(){if(wordFinderWindow!=null&&!wordFinderWindow.IsDisposed)ScheduleWordFinderSearch();}
  void SearchWordFinder(){
   if(wordFinderWindow==null||wordFinderWindow.IsDisposed)return;
   if(!Object.ReferenceEquals(wordFinderIndexedProject,editor.Project)){wordFinderIndex=WordFinderIndex.Build(editor.Project);wordFinderIndexedProject=editor.Project;}
   wordFinderResults.BeginUpdate();
   try{
    wordFinderResults.Items.Clear();
    if(String.IsNullOrWhiteSpace(wordFinderQuery.Text)){wordFinderSummary.Text="Escribe una palabra o frase. Busca en el montaje y en los medios originales transcritos.";return;}
    var hits=wordFinderIndex.Search(wordFinderQuery.Text,wordFinderPartial.Checked,200);
    foreach(var hit in hits){
     string time=TimeSpan.FromSeconds(hit.start).ToString(@"hh\:mm\:ss\.fff");
     var item=new ListViewItem(hit.location);item.SubItems.Add(time);item.SubItems.Add(hit.context);item.SubItems.Add(hit.timing_detail=="cue"?"Por bloque":"Por palabra");item.Tag=hit;wordFinderResults.Items.Add(item);
    }
    wordFinderSummary.Text=hits.Count==0?"Sin coincidencias. Comprueba la frase o transcribe el medio.":hits.Count+(hits.Count==200?" resultados (máximo mostrado)":" resultado(s)")+(wordFinderIndex.SkippedMedia>0?" · "+wordFinderIndex.SkippedMedia+" medio(s) con texto ilegible":"");
   }finally{wordFinderResults.EndUpdate();UpdateWordFinderButtons();}
  }
  WordFinderHit SelectedWordFinderHit(){return wordFinderResults==null||wordFinderResults.SelectedItems.Count==0?null:wordFinderResults.SelectedItems[0].Tag as WordFinderHit;}
  void UpdateWordFinderButtons(){
   var hit=SelectedWordFinderHit();double start,end;
   if(wordFinderListen!=null)wordFinderListen.Enabled=hit!=null;
   if(wordFinderGo!=null)wordFinderGo.Enabled=hit!=null&&WordFinderIndex.TryMapToMontage(editor.Project,hit,out start,out end);
  }
  void NavigateWordFinder(){
   var hit=SelectedWordFinderHit();double start,end;
   if(hit==null||!WordFinderIndex.TryMapToMontage(editor.Project,hit,out start,out end))return;
   StopPlayback();timeline.SetSelection(start,end);timeline.SetPlayhead(start);textTimeline.Invalidate();
   if(!hit.montage){int index=editor.Project.assets.FindIndex(a=>a.id==hit.asset_id);if(index>=0&&index<mediaList.Items.Count)mediaList.SelectedIndex=index;}
   status.Text="WordFinder: "+hit.location+" · "+hit.matched_text;
   wordFinderWindow.Hide();Activate();
  }
  void PreviewWordFinder(){
   var hit=SelectedWordFinderHit();if(hit==null)return;
   StopPlayback();
   if(hit.montage){
    double start,end;
    if(!WordFinderIndex.TryMapToMontage(editor.Project,hit,out start,out end)){wordFinderSummary.Text="El tramo ya no está en el montaje.";return;}
    timeline.SetSelection(start,end);timeline.SetPlayhead(start);TogglePlay();return;
   }
   var asset=editor.Project.assets.FirstOrDefault(a=>a.id==hit.asset_id);
   if(asset==null||asset.streams.Count==0){wordFinderSummary.Text="El medio ya no está en el proyecto.";return;}
   if(!System.IO.File.Exists(asset.locator.path)){wordFinderSummary.Text="No se encuentra el archivo original.";return;}
   double duration=Math.Floor(asset.streams[0].duration.Seconds*48000)/48000.0;
   var sample=Store.NewAudio();var copy=Store.Json().Deserialize<Asset>(Store.Json().Serialize(Store.Fields(asset)));sample.assets.Add(copy);
   sample.Active.clips.Add(new Clip{id=Store.Id(),name=copy.name,track_id=sample.Active.tracks[0].id,asset_id=copy.id,stream_id=copy.streams[0].id,timeline_start=Rational.Time(0),source_in=Rational.Time(0),duration=Rational.Time(duration)});
   Store.Validate(sample);
   double from=Math.Max(0,hit.start-.2),until=Math.Min(duration,hit.end+.3);
   if(until<=from){wordFinderSummary.Text="El tramo de texto está fuera del audio original.";return;}
   wordFinderPlayback=new AudioPlayback(sample,from,until,playbackSpeed);wordFinderPlaybackTimer.Start();
   wordFinderSummary.Text="Escuchando original: "+hit.location+" · "+TimeSpan.FromSeconds(hit.start).ToString(@"hh\:mm\:ss\.fff");
  }
  void StopWordFinderPreview(){if(wordFinderPlaybackTimer!=null)wordFinderPlaybackTimer.Stop();if(wordFinderPlayback!=null){wordFinderPlayback.Dispose();wordFinderPlayback=null;}}
 }
}
