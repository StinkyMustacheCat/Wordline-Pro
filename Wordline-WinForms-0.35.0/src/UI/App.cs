using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed partial class MainWindow:Form {
  readonly Editor editor=new Editor();readonly AudioTimeline timeline=new AudioTimeline();readonly TextTimeline textTimeline=new TextTimeline();
  readonly ListBox mediaList=new ListBox();readonly Label status=new Label(),clock=new Label(),title=new Label();
  readonly Button playButton=new Button();
  readonly Button exportButton=new Button();
  readonly Button recordButton=new Button();readonly Label recordClock=new Label(),clipAlert=new Label();
  readonly List<InputDevice> inputDevices=new List<InputDevice>();InputDevice selectedInput;double preRollSeconds;
  readonly System.Windows.Forms.Timer playbackTimer=new System.Windows.Forms.Timer();
  readonly System.Windows.Forms.Timer captureTimer=new System.Windows.Forms.Timer();
  readonly System.Windows.Forms.Timer autosaveTimer=new System.Windows.Forms.Timer();int lastSavedRevision;int? lastAutosavedRevision;bool exporting;
  WaveformFragment copied;
  readonly Color bg=Color.FromArgb(14,22,29),side=Color.FromArgb(21,32,42),panel=Color.FromArgb(29,45,58),ink=Color.FromArgb(232,239,247),muted=Color.FromArgb(145,181,220),accent=Color.FromArgb(132,196,239);
  AudioPlayback playback;double playbackTo,playbackSpeed=1;bool punchPending,pendingIgnoreSelection;string projectFile;
  AudioCapture capture;Task finishingCapture;double captureAt,captureEnd,captureLimit=Double.PositiveInfinity;bool finalizingCapture,importing,closing;
  RecorderGadget gadget;bool closingGadget;
  public MainWindow(string[] args){
   editor.Reset(Store.NewAudio());
   Text="Wordline Pro · 0.35.0 · Estabilidad";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);ClientSize=new Size(1190,720);MinimumSize=new Size(840,600);StartPosition=FormStartPosition.CenterScreen;BackColor=bg;ForeColor=ink;Font=new Font("Segoe UI",10);KeyPreview=true;AllowDrop=true;
   var sidebar=new Panel{Dock=DockStyle.Fill,BackColor=side,Padding=new Padding(14)};
   var sidebarLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5};sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(float h in new[]{66f,116f,34f})sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,84));sidebar.Controls.Add(sidebarLayout);
   var brand=Label("Wordline",20,FontStyle.Bold,accent);brand.Dock=DockStyle.Fill;sidebarLayout.Controls.Add(brand,0,0);
   var fileButtons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false};
   fileButtons.Controls.Add(Button("+ Importar audio",()=>ChooseAudio(),178));fileButtons.Controls.Add(Button("Abrir proyecto",OpenProject,178));fileButtons.Controls.Add(Button("Guardar proyecto",SaveProject,178));sidebarLayout.Controls.Add(fileButtons,0,1);
   var mediaHeading=Label("MEDIOS DEL PROYECTO",9,FontStyle.Bold,muted);mediaHeading.Dock=DockStyle.Fill;sidebarLayout.Controls.Add(mediaHeading,0,2);
   mediaList.Dock=DockStyle.Fill;mediaList.BorderStyle=BorderStyle.None;mediaList.BackColor=side;mediaList.ForeColor=ink;mediaList.Font=new Font("Segoe UI",9);mediaList.IntegralHeight=false;mediaList.AllowDrop=true;InitializeEffectsSidebar(sidebarLayout);
   var hint=Label("Suelta un audio aquí o en la línea de tiempo. Los originales permanecen intactos.",9,FontStyle.Regular,muted);hint.Dock=DockStyle.Fill;sidebarLayout.Controls.Add(hint,0,4);
   mediaList.MouseDown+=(s,e)=>{int index=mediaList.IndexFromPoint(e.Location);if(index>=0&&index<editor.Project.assets.Count){mediaList.SelectedIndex=index;if(e.Button==MouseButtons.Left){var data=new DataObject();data.SetData(DataFormats.Text,editor.Project.assets[index].id);mediaList.DoDragDrop(data,DragDropEffects.Copy);}}};
   InitializeMediaMenu();
   mediaList.DragEnter+=(s,e)=>e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
   mediaList.DragDrop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null)ImportFiles(files,editor.Project.Active.Length);};
   var main=new Panel{Dock=DockStyle.Fill,BackColor=bg};
   var top=new TableLayoutPanel{Dock=DockStyle.Top,Height=72,Padding=new Padding(18,12,18,8),BackColor=bg,ColumnCount=4,RowCount=1};
   top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,106));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,152));top.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   title=Label("Forma de onda",18,FontStyle.Bold,ink);title.Dock=DockStyle.Fill;top.Controls.Add(title,0,0);
   Style(exportButton,152);exportButton.Text="Exportar audio…";exportButton.Click+=(s,e)=>Export();exportButton.Dock=DockStyle.Fill;exportButton.BackColor=accent;exportButton.ForeColor=Color.FromArgb(18,35,49);exportButton.Enabled=false;top.Controls.Add(exportButton,3,0);
   var finderOpen=Button("Buscar voz",OpenWordFinder,106);finderOpen.Dock=DockStyle.Fill;top.Controls.Add(finderOpen,1,0);
   var gadgetOpen=Button("Gadget",ToggleGadget,96);gadgetOpen.Dock=DockStyle.Fill;top.Controls.Add(gadgetOpen,2,0);
   var toolBand=new TableLayoutPanel{Name="audioToolBand",Dock=DockStyle.Bottom,Height=66,ColumnCount=3,RowCount=1,BackColor=side,Padding=new Padding(6,4,6,4)};
   toolBand.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   toolBand.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,270));toolBand.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));toolBand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var transport=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=side,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0,5,0,0)};
   playButton=Button("▶",TogglePlay,42);playButton.Font=new Font("Segoe UI Symbol",15,FontStyle.Bold);playButton.BackColor=panel;transport.Controls.Add(playButton);
   recordButton=Button("",ToggleRecord,42);recordButton.BackColor=panel;recordButton.Paint+=(s,e)=>{e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var brush=new SolidBrush(Color.FromArgb(238,77,83))){if(capture!=null||punchPending)e.Graphics.FillRectangle(brush,(recordButton.Width-14)/2,(recordButton.Height-14)/2,14,14);else e.Graphics.FillEllipse(brush,(recordButton.Width-17)/2,(recordButton.Height-17)/2,17,17);}};transport.Controls.Add(recordButton);
   var recordOptions=Button("⚙",()=>{},33);recordOptions.Font=new Font("Segoe UI Symbol",14);recordOptions.BackColor=panel;recordOptions.Margin=new Padding(0,0,3,0);transport.Controls.Add(recordOptions);
   var clockStack=new Panel{Width=124,Height=42,BackColor=side,Margin=new Padding(0)};
   clock=Label("00:00.000",10,FontStyle.Bold,accent);clock.SetBounds(0,0,124,24);clockStack.Controls.Add(clock);
   recordClock=Label("",8,FontStyle.Bold,Color.FromArgb(238,77,83));recordClock.SetBounds(0,24,73,16);clockStack.Controls.Add(recordClock);
   clipAlert=Label("",8,FontStyle.Bold,Color.FromArgb(255,112,90));clipAlert.SetBounds(74,24,38,16);clockStack.Controls.Add(clipAlert);transport.Controls.Add(clockStack);
   var markerTools=new Panel{Dock=DockStyle.Fill,BackColor=side,Margin=new Padding(0)};
   var markerTitle=Label("MARCADORES",8,FontStyle.Bold,muted);markerTitle.TextAlign=ContentAlignment.MiddleCenter;markerTitle.SetBounds(0,0,95,15);markerTools.Controls.Add(markerTitle);
   var previousMarker=Button("←",PreviousMarker,44);previousMarker.Font=new Font("Segoe UI Symbol",14,FontStyle.Bold);previousMarker.BackColor=panel;previousMarker.SetBounds(0,16,44,28);markerTools.Controls.Add(previousMarker);
   var nextMarker=Button("→",NextMarker,44);nextMarker.Font=new Font("Segoe UI Symbol",14,FontStyle.Bold);nextMarker.BackColor=panel;nextMarker.SetBounds(49,16,44,28);markerTools.Controls.Add(nextMarker);
   var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=side,WrapContents=true,AutoScroll=false,Margin=new Padding(0),Padding=new Padding(0,5,0,0)};
   Style(analyzeButton,74);analyzeButton.Text="Analizar";analyzeButton.BackColor=panel;analyzeButton.Click+=(s,e)=>AnalyzeVoice(false);actions.Controls.Add(analyzeButton);
   var reanalyze=Button("Reanalizar",()=>AnalyzeVoice(true),90);reanalyze.BackColor=panel;actions.Controls.Add(reanalyze);
   var deleteAudio=Button("Eliminar audio",DeleteFromToolbar,112);deleteAudio.BackColor=panel;actions.Controls.Add(deleteAudio);
   var cleanup=Button("Limpieza…",StartCleanup,92);cleanup.BackColor=panel;actions.Controls.Add(cleanup);
   var speeds=new[]{1.0,1.25,1.5,1.75,2.0,2.5,3.0};
   var speedButton=Button("1×",()=>{},53);speedButton.BackColor=panel;actions.Controls.Add(speedButton);
   speedButton.Click+=(s,e)=>{int index=Array.FindIndex(speeds,x=>Math.Abs(x-playbackSpeed)<.001);SetPlaybackSpeed(speeds[(index+1)%speeds.Length],speedButton);};
   var speedSlider=new TrackBar{Minimum=50,Maximum=300,TickFrequency=25,SmallChange=5,LargeChange=25,Value=100,Width=210};
   speedSlider.ValueChanged+=(s,e)=>SetPlaybackSpeed(speedSlider.Value/100.0,speedButton);
   var speedMenu=new ContextMenuStrip();speedMenu.Items.Add(new ToolStripLabel("Velocidad de escucha: 0,50×–3×"));speedMenu.Items.Add(new ToolStripControlHost(speedSlider));
   speedMenu.Opening+=(s,e)=>speedSlider.Value=(int)Math.Round(playbackSpeed*100);speedButton.ContextMenuStrip=speedMenu;
   toolBand.Controls.Add(transport,0,0);toolBand.Controls.Add(markerTools,1,0);toolBand.Controls.Add(actions,2,0);
   toolBand.SizeChanged+=(s,e)=>{int desired=toolBand.Width<790?116:66;if(toolBand.Height!=desired){toolBand.Height=desired;if(toolBand.Parent!=null){toolBand.Top=Math.Max(0,toolBand.Parent.ClientSize.Height-desired);toolBand.Parent.PerformLayout();}}};
   var tooltips=new ToolTip();tooltips.SetToolTip(playButton,"Reproducir / pausar · Espacio");tooltips.SetToolTip(recordButton,"Grabar desde el lector; dentro de una selección reemplaza hasta su final");tooltips.SetToolTip(recordOptions,"Micrófono, entrada previa y grabación libre");tooltips.SetToolTip(speedButton,"Clic: siguiente velocidad · clic derecho: ajuste fino");tooltips.SetToolTip(previousMarker,"Marcador anterior · Ctrl+M");tooltips.SetToolTip(nextMarker,"Marcador siguiente · Mayús+M");tooltips.SetToolTip(analyzeButton,"Analizar todo el audio");tooltips.SetToolTip(reanalyze,"Reanalizar el tramo seleccionado");tooltips.SetToolTip(deleteAudio,"Eliminar el audio seleccionado y cerrar el hueco");
   var recordMenu=new ContextMenuStrip();recordMenu.Opening+=(s,e)=>{
    recordMenu.Items.Clear();
    recordMenu.Items.Add("Grabar aquí (ignorar selección)",null,(x,y)=>Safe(()=>StartConfiguredRecording(true)));
    var entry=(ToolStripMenuItem)recordMenu.Items.Add("Entrada previa");
    foreach(double seconds in new[]{0.0,3.0,5.0}){double selected=seconds;var item=(ToolStripMenuItem)entry.DropDownItems.Add(seconds==0?"Sin entrada previa":seconds.ToString("0",CultureInfo.InvariantCulture)+" segundos",null,(x,y)=>preRollSeconds=selected);item.Checked=Math.Abs(preRollSeconds-seconds)<.001;}
    recordMenu.Items.Add(new ToolStripSeparator());recordMenu.Items.Add("Actualizar micrófonos",null,(x,y)=>RefreshInputs());
    foreach(var device in inputDevices){var item=(ToolStripMenuItem)recordMenu.Items.Add(device.Name,null,(x,y)=>selectedInput=device);item.Checked=selectedInput!=null&&selectedInput.Id==device.Id;}
   };recordOptions.ContextMenuStrip=recordMenu;recordOptions.Click+=(s,e)=>recordMenu.Show(recordOptions,new Point(0,recordOptions.Height));
   var editing=new Panel{Dock=DockStyle.Fill,Padding=new Padding(18,12,18,18),BackColor=bg};
   var lowerSplit=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,SplitterWidth=6,BackColor=panel};
   var upperSplit=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,SplitterWidth=6,BackColor=panel};
   timeline.Dock=DockStyle.Fill;timeline.Editor=editor;timeline.Seek=OnSeek;timeline.Changed=RefreshDetails;timeline.ViewChanged=SyncZoom;timeline.ImportDroppedFiles=ImportFiles;timeline.PlaceProjectAsset=PlaceProjectAsset;
   timeline.ApplySelectionGain=(start,end,gain)=>Safe(()=>{if(!EditingAvailable())return;StopPlayback();if(WaveformEditing.ApplyGain(editor,start,end,gain)){timeline.RefreshProject();status.Text="Ganancia aplicada: "+gain.ToString("+0.0;-0.0;0.0",CultureInfo.CurrentCulture)+" dB";}});
   textTimeline.Dock=DockStyle.Fill;textTimeline.Editor=editor;textTimeline.Audio=timeline;textTimeline.SelectRange=(a,b)=>{timeline.SetSelection(a,b);timeline.SetPlayhead(a);};
   textTimeline.CanEdit=EditingAvailable;textTimeline.Changed=RefreshDetails;textTimeline.EditWord=id=>Safe(()=>EditTranscriptWord(id));textTimeline.RemoveWord=id=>Safe(()=>RemoveTranscriptWord(id));textTimeline.ReanalyzeWord=AnalyzeWord;textTimeline.CreateAtSelection=()=>Safe(CreateTextInSelection);textTimeline.ReanalyzeSelection=()=>AnalyzeVoice(true);
   upperSplit.Panel1.Controls.Add(textTimeline);upperSplit.Panel2.Controls.Add(timeline);lowerSplit.Panel1.Controls.Add(upperSplit);lowerSplit.Panel1.Controls.Add(toolBand);InitializeVoiceWorkspace(lowerSplit.Panel2);editing.Controls.Add(lowerSplit);
   bool workspaceSized=false;
   editing.Layout+=(s,e)=>{if(workspaceSized||lowerSplit.Height<380||upperSplit.Height<150)return;workspaceSized=true;lowerSplit.SplitterDistance=Math.Max(235,(int)(lowerSplit.Height*.68));upperSplit.SplitterDistance=Math.Max(60,(int)(upperSplit.Height*.23));};
   lowerSplit.SplitterMoving+=(s,e)=>{if(e.SplitY<235)e.SplitY=235;if(e.SplitY>lowerSplit.Height-130)e.SplitY=lowerSplit.Height-130;};
   upperSplit.SplitterMoving+=(s,e)=>{if(e.SplitY<58)e.SplitY=58;if(e.SplitY>upperSplit.Height-120)e.SplitY=upperSplit.Height-120;};
   var waveformMenu=new ContextMenuStrip();
   waveformMenu.Items.Add("Cortar",null,(s,e)=>Safe(CutSelection));waveformMenu.Items.Add("Copiar",null,(s,e)=>Safe(CopySelection));
   var pasteItem=waveformMenu.Items.Add("Pegar",null,(s,e)=>Safe(PasteSelection));
   waveformMenu.Items.Add("Eliminar selección",null,(s,e)=>Safe(DeleteSelection));waveformMenu.Items.Add("Conservar solo la selección",null,(s,e)=>Safe(CropSelection));waveformMenu.Items.Add(new ToolStripSeparator());
   waveformMenu.Items.Add("Selección por tiempo…",null,(s,e)=>Safe(SelectByTime));
   var advanced=(ToolStripMenuItem)waveformMenu.Items.Add("Ajustes de corte");advanced.DropDownItems.Add("Ajustar bordes para evitar chasquidos",null,(s,e)=>SnapSelectionToZero());waveformMenu.Items.Add(new ToolStripSeparator());
   waveformMenu.Items.Add("Deshacer",null,(s,e)=>Safe(Undo));waveformMenu.Items.Add("Rehacer",null,(s,e)=>Safe(Redo));waveformMenu.Items.Add("Seleccionar todo",null,(s,e)=>SelectAllAudio());waveformMenu.Items.Add("Ajustar vista",null,(s,e)=>timeline.Fit());waveformMenu.Items.Add(new ToolStripSeparator());
   double contextTime=0;AudioMarker contextMarker=null;
   waveformMenu.Items.Add("Añadir marcador aquí",null,(s,e)=>Safe(()=>AddMarkerAt(contextTime)));
   waveformMenu.Items.Add("Marcar tramo para revisar",null,(s,e)=>Safe(()=>MarkSelected("Pendiente")));
   waveformMenu.Items.Add("Marcar pausa verificada",null,(s,e)=>Safe(MarkPauseSelected));
   waveformMenu.Opening+=(s,e)=>pasteItem.Enabled=copied!=null&&copied.LengthSamples>0&&EditingAvailable();
   var markerMenu=new ContextMenuStrip();markerMenu.Items.Add("Ir a este marcador",null,(s,e)=>{if(contextMarker!=null)timeline.SetPlayhead(contextMarker.Time);});
   markerMenu.Items.Add("Eliminar este marcador",null,(s,e)=>Safe(()=>RemoveMarker(contextMarker)));
   timeline.ContextMenuStrip=waveformMenu;
   timeline.MouseDown+=(s,e)=>{if(e.Button!=MouseButtons.Right)return;contextTime=timeline.TimeAt(e.X);contextMarker=timeline.MarkerAt(e.X,e.Y);timeline.ContextMenuStrip=contextMarker==null?waveformMenu:markerMenu;};
   var footer=new Panel{Dock=DockStyle.Bottom,Height=31,Padding=new Padding(15,4,15,0),BackColor=side};status.Dock=DockStyle.Fill;status.ForeColor=muted;status.Text="Listo para importar audio";footer.Controls.Add(status);
   main.Controls.Add(editing);main.Controls.Add(top);main.Controls.Add(footer);
   var workspace=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Vertical,SplitterWidth=7,BackColor=panel};
   workspace.Panel1.Controls.Add(sidebar);workspace.Panel2.Controls.Add(main);Controls.Add(workspace);
   bool sidebarSized=false;workspace.Layout+=(s,e)=>{if(sidebarSized||workspace.Width<817)return;sidebarSized=true;workspace.SplitterDistance=Math.Min(230,workspace.Width-607);workspace.Panel1MinSize=210;workspace.Panel2MinSize=600;};
   playbackTimer.Interval=40;playbackTimer.Tick+=(s,e)=>TickPlayback();
   captureTimer.Interval=60;captureTimer.Tick+=(s,e)=>TickCapture();RefreshInputs();InitializeDictation();
   autosaveTimer.Interval=90000;autosaveTimer.Tick+=(s,e)=>AutosaveProject();autosaveTimer.Start();
   KeyDown+=Shortcuts;DragEnter+=(s,e)=>e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
   DragDrop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null)ImportFiles(files,editor.Project.Active.Length);};
   FormClosing+=HandleClosing;Shown+=(s,e)=>{if(args.Length>0){if(args.Length==1&&(args[0].EndsWith(".wordline",StringComparison.OrdinalIgnoreCase)||args[0].EndsWith(".wordline-edit.json",StringComparison.OrdinalIgnoreCase)))Safe(()=>OpenProjectPath(args[0]));else ImportFiles(args,0);}RecoverInterruptedTakes();};
  }
  Label Label(string text,int size,FontStyle weight,Color color){return new Label{Text=text,ForeColor=color,BackColor=Color.Transparent,Font=new Font("Segoe UI",size,weight),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};}
  void Style(Button button,int width){button.Width=width;button.Height=32;button.Margin=new Padding(0,0,7,0);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.BackColor=side;button.ForeColor=ink;button.Cursor=Cursors.Hand;}
  Button Button(string text,Action action,int width){var button=new Button{Text=text};Style(button,width);button.Click+=(s,e)=>Safe(action);return button;}
  void Safe(Action action){try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Wordline",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  bool EditingAvailable(){if(capture==null&&!finalizingCapture&&!importing&&analysisCancel==null)return true;status.Text=analysisCancel!=null?"Espera o cancela el análisis":importing?"Espera a que termine la importación":"Detén la toma antes de modificar o guardar el proyecto";return false;}
  void SyncZoom(){textTimeline.Invalidate();}
  void OnSeek(double at){clock.Text=TimeSpan.FromSeconds(at).ToString(@"hh\:mm\:ss\.fff");if(playback!=null)StopPlayback();HighlightPlaybackWord();textTimeline.Invalidate();}
  void RefreshDetails(){if(mediaList.Items.Count!=editor.Project.assets.Count){mediaList.Items.Clear();foreach(var asset in editor.Project.assets)mediaList.Items.Add(asset.name+(AssetTranscripts.Read(asset)!=null?" · texto":""));}title.Text="Forma de onda · "+editor.Project.name;clock.Text=TimeSpan.FromSeconds(timeline.Playhead).ToString(@"hh\:mm\:ss\.fff");exportButton.Enabled=!exporting&&editor.Project.Active.clips.Count>0&&editor.Project.Active.Length>0;SyncVoiceWorkspace();textTimeline.Invalidate();RefreshWordFinderIfOpen();}
  void ChooseAudio(){using(var dialog=new OpenFileDialog{Filter="Audio|*.wav;*.mp3;*.m4a;*.mp4;*.mka;*.flac;*.ogg;*.aac;*.wma|Todos los archivos|*.*",Multiselect=true})if(dialog.ShowDialog(this)==DialogResult.OK)ImportFiles(dialog.FileNames,editor.Project.Active.Length);}
  async void ImportFiles(string[] files,double at){
   if(files==null||files.Length==0||!EditingAvailable())return;StopPlayback();status.Text="Importando audio…";importing=true;
   try{
   foreach(var file in files){
    try{
     var asset=await Task.Run(()=>AudioMedia.Inspect(file,CancellationToken.None));if(closing)return;
     var embedded=await Task.Run(()=>EmbeddedSubtitleImport.Scan(file,asset.streams[0].duration.Seconds,CancellationToken.None));if(closing)return;
     var selected=ChooseEmbeddedSubtitle(embedded);
     if(selected!=null){
      try{
       var transcript=await Task.Run(()=>EmbeddedSubtitleImport.Read(file,selected,asset.streams[0].duration.Seconds,CancellationToken.None));if(closing)return;
       AssetTranscripts.Write(asset,transcript);
      }catch(Exception error){embedded.Warnings.Add("No se pudo importar «"+selected.Name+"»: "+error.Message);}
     }
     var clipId=WaveformEditing.Insert(editor,asset,at);
     at=editor.Project.Active.clips.Find(c=>c.id==clipId).End;timeline.SetSelection(at,at);timeline.RefreshProject();RefreshDetails();timeline.Fit();SyncZoom();
     status.Text="Generando forma de onda: "+asset.name;
     var peaks=await Task.Run(()=>AudioWaveform.Detail(asset,Math.Max(1200,Math.Min(300000,(int)(asset.streams[0].duration.Seconds*300))),CancellationToken.None));if(closing)return;
     timeline.Waveforms[asset.id]=peaks;timeline.Invalidate();status.Text="Audio listo: "+asset.name+(AssetTranscripts.Read(asset)!=null?" · transcripción recuperada":"");
     if(embedded.Warnings.Count>0)MessageBox.Show(this,String.Join("\n",embedded.Warnings),"Subtítulos incrustados",MessageBoxButtons.OK,MessageBoxIcon.Warning);
     string marker=file+".recover";if(File.Exists(marker))try{File.Delete(marker);}catch{}
    }catch(Exception ex){if(closing)return;MessageBox.Show(this,Path.GetFileName(file)+": "+ex.Message,"Importación",MessageBoxButtons.OK,MessageBoxIcon.Warning);status.Text="Algunos archivos no se importaron";}
   }
   }finally{importing=false;}
  }
  EmbeddedSubtitleOption ChooseEmbeddedSubtitle(EmbeddedSubtitleScan scan){
   if(scan.Options.Count==0)return null;
   if(scan.Options.Count==1)return scan.Options[0];
   using(var dialog=new Form{Text="Elegir subtítulos incrustados",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(520,285),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var label=Label("El archivo contiene varias pistas de texto. Elige una para este medio.",10,FontStyle.Regular,ink);label.SetBounds(16,14,490,44);dialog.Controls.Add(label);
    var list=new ListBox{Left=16,Top=64,Width=488,Height=150,BackColor=panel,ForeColor=ink};list.Items.Add("Solo audio");foreach(var option in scan.Options)list.Items.Add(option);list.SelectedIndex=1;dialog.Controls.Add(list);
    var cancel=Button("Solo audio",()=>{},110);cancel.SetBounds(271,236,110,32);cancel.DialogResult=DialogResult.Cancel;dialog.Controls.Add(cancel);
    var accept=Button("Importar",()=>{},110);accept.SetBounds(394,236,110,32);accept.DialogResult=DialogResult.OK;dialog.AcceptButton=accept;dialog.Controls.Add(accept);
    return dialog.ShowDialog(this)==DialogResult.OK?list.SelectedItem as EmbeddedSubtitleOption:null;
   }
  }
  void PlaceProjectAsset(string id,double at){if(!EditingAvailable())return;var asset=editor.Project.assets.Find(a=>a.id==id);if(asset==null)return;StopPlayback();WaveformEditing.Insert(editor,asset,at);timeline.ClearSelection();timeline.RefreshProject();status.Text="Audio insertado en la forma de onda";}
  void SaveProject(){
   if(!EditingAvailable())return;
   string target=projectFile;
   if(target==null||!target.EndsWith(".wordline",StringComparison.OrdinalIgnoreCase)){
    using(var dialog=new SaveFileDialog{Filter="Proyecto Wordline|*.wordline",DefaultExt="wordline",AddExtension=true,FileName=projectFile==null?"Proyecto.wordline":Path.GetFileNameWithoutExtension(projectFile)+".wordline"}){
     if(dialog.ShowDialog(this)!=DialogResult.OK)return;target=dialog.FileName;
    }
   }
   Store.Save(editor.Project,target);projectFile=target;lastSavedRevision=editor.Project.revision;lastAutosavedRevision=null;status.Text="Proyecto guardado: "+Path.GetFileName(projectFile);
  }
  void AutosaveProject(){
   if(projectFile==null||editor.Project.revision==lastSavedRevision||editor.Project.revision==lastAutosavedRevision||capture!=null||finalizingCapture||importing||analysisCancel!=null)return;
   try{Store.Save(editor.Project,projectFile+".autosave");lastAutosavedRevision=editor.Project.revision;status.Text="Copia automática del proyecto guardada";}catch(Exception ex){status.Text="No se pudo guardar copia automática: "+ex.Message;}
  }
  bool ConfirmLeavingProject(){
   if(editor.Project.revision==lastSavedRevision)return true;
   var choice=MessageBox.Show(this,"Hay cambios sin guardar. ¿Guardar el proyecto?","Wordline",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
   if(choice==DialogResult.Cancel)return false;
   if(choice==DialogResult.No){AutosaveProject();return true;}
   SaveProject();return editor.Project.revision==lastSavedRevision;
  }
  void HandleClosing(object sender,FormClosingEventArgs e){
   if(exporting){e.Cancel=true;status.Text="Espera a que termine la exportación";return;}
   if(mediaAnalysisCancel!=null){mediaAnalysisCancel.Cancel();e.Cancel=true;status.Text="Espera a que termine el análisis del medio";return;}
   if(analysisCancel!=null){analysisCancel.Cancel();e.Cancel=true;status.Text="Espera a que termine la cancelación del análisis";return;}
   if(capture!=null||finalizingCapture){if(capture!=null)FinishRecording();e.Cancel=true;status.Text="Espera a que se guarde la toma y vuelve a cerrar";return;}
   if(importing){e.Cancel=true;status.Text="Espera a que termine la importación";return;}
   try{if(!ConfirmLeavingProject()){e.Cancel=true;return;}}
   catch(Exception ex){e.Cancel=true;MessageBox.Show(this,ex.Message,"Guardar proyecto",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
   closing=true;autosaveTimer.Stop();StopPlayback();if(dictationEnabled)StopDictation();
   if(gadget!=null&&!gadget.IsDisposed){gadget.AllowClose=true;gadget.Close();}
  }
  void OpenProject(){
   if(!EditingAvailable())return;
   using(var dialog=new OpenFileDialog{Filter="Proyecto Wordline|*.wordline;*.wordline-edit.json|Todos los JSON|*.json"}){
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    if(ConfirmLeavingProject())OpenProjectPath(dialog.FileName);
   }
  }
  void OpenProjectPath(string file){
    if(!EditingAvailable())return;
    string chosen=Path.GetFullPath(file),auto=chosen+".autosave";
    if(File.Exists(auto)&&File.GetLastWriteTimeUtc(auto)>File.GetLastWriteTimeUtc(chosen)&&MessageBox.Show(this,"Hay una copia automática más reciente. ¿Quieres recuperarla?","Recuperación",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)chosen=auto;
    var project=Store.Load(chosen);if(project.format!="wordline-project")throw new Exception("Elige un proyecto de Wordline.");
    foreach(var asset in project.assets.Where(a=>project.Active.clips.Any(c=>c.asset_id==a.id))){
     if(File.Exists(asset.locator.path))continue;
     using(var locate=new OpenFileDialog{Title="Buscar medio: "+asset.name,Filter="Audio|*.wav;*.mp3;*.m4a;*.mp4;*.mka;*.flac;*.ogg;*.aac;*.wma|Todos|*.*"}){
      if(locate.ShowDialog(this)!=DialogResult.OK)throw new Exception("No se abrió el proyecto porque falta: "+asset.name);
      if(AudioMedia.Hash(locate.FileName,CancellationToken.None)!=asset.sha256)throw new Exception("El archivo elegido no coincide con el original: "+asset.name);
      asset.locator.path=Path.GetFullPath(locate.FileName);asset.locator.relative=false;
     }
    }
    StopPlayback();editor.Reset(project);projectFile=Path.GetFullPath(file);lastSavedRevision=chosen==auto?-1:project.revision;lastAutosavedRevision=chosen==auto?(int?)project.revision:null;timeline.Playhead=0;timeline.ClearSelection();timeline.Waveforms.Clear();mediaList.Items.Clear();timeline.RefreshProject();RefreshDetails();timeline.Fit();SyncZoom();foreach(var asset in project.assets)LoadWaveform(asset);status.Text="Proyecto abierto: "+Path.GetFileName(projectFile)+(chosen==auto?" · copia recuperada":"");
  }
  async void LoadWaveform(Asset asset){try{var peaks=await Task.Run(()=>AudioWaveform.Detail(asset,Math.Max(1200,Math.Min(300000,(int)(asset.streams[0].duration.Seconds*300))),CancellationToken.None));if(!closing&&editor.Project.assets.Any(a=>a.id==asset.id)){timeline.Waveforms[asset.id]=peaks;timeline.Invalidate();}}catch(Exception ex){if(!closing)status.Text="Forma de onda no disponible: "+ex.Message;}}
  void DeleteSelection(){if(!EditingAvailable())return;if(!timeline.HasSelection){status.Text="Arrastra sobre la onda para seleccionar un intervalo";return;}StopPlayback();double at=timeline.SelectionStart;WaveformEditing.DeleteRange(editor,timeline.SelectionStart,timeline.SelectionEnd);timeline.SetPlayhead(at);timeline.ClearSelection();timeline.RefreshProject();status.Text="Intervalo eliminado; el audio posterior se juntó";}
  void CopySelection(){if(!timeline.HasSelection){status.Text="Selecciona un intervalo para copiar";return;}copied=WaveformEditing.CopyRange(editor.Project,timeline.SelectionStart,timeline.SelectionEnd);status.Text="Audio copiado: "+TimeSpan.FromSeconds(copied.Length).ToString(@"mm\:ss\.fff");}
  void CutSelection(){if(!EditingAvailable())return;if(!timeline.HasSelection){status.Text="Selecciona un intervalo para cortar";return;}CopySelection();DeleteSelection();status.Text="Audio cortado; listo para pegar";}
  void PasteSelection(){if(!EditingAvailable())return;if(copied==null){status.Text="No hay audio copiado";return;}StopPlayback();double at=timeline.HasSelection?timeline.SelectionStart:timeline.Playhead;double end=timeline.HasSelection?timeline.SelectionEnd:at;double after=WaveformEditing.Paste(editor,copied,at,end);foreach(var asset in copied.Assets)if(!timeline.Waveforms.ContainsKey(asset.id))LoadWaveform(asset);timeline.SetPlayhead(after);timeline.ClearSelection();timeline.RefreshProject();status.Text="Audio pegado";}
  void CropSelection(){if(!EditingAvailable())return;if(!timeline.HasSelection){status.Text="Selecciona el intervalo que quieres conservar";return;}StopPlayback();WaveformEditing.Crop(editor,timeline.SelectionStart,timeline.SelectionEnd);timeline.SetPlayhead(0);timeline.ClearSelection();timeline.RefreshProject();status.Text="Se conservó solo el intervalo seleccionado";}
  void SelectAllAudio(){if(editor.Project.Active.Length>0){timeline.SetSelection(0,editor.Project.Active.Length);status.Text="Todo el audio seleccionado";}}
  void AddMarker(){AddMarkerAt(timeline.HasSelection?timeline.SelectionStart:timeline.Playhead);}
  void AddMarkerAt(double at){if(!EditingAvailable())return;string name="Marca "+(MarkerStore.List(editor.Project).Count+1);MarkerStore.Add(editor,at,name);timeline.Invalidate();status.Text="Marcador añadido en "+TimeSpan.FromSeconds(at).ToString(@"hh\:mm\:ss\.fff");}
  void NextMarker(){var marker=MarkerStore.List(editor.Project).FirstOrDefault(x=>x.Time>timeline.Playhead+.0001);if(marker==null){status.Text="No hay otro marcador";return;}timeline.SetPlayhead(marker.Time);status.Text=marker.Name;}
  void PreviousMarker(){var marker=MarkerStore.List(editor.Project).LastOrDefault(x=>x.Time<timeline.Playhead-.0001);if(marker==null){status.Text="No hay un marcador anterior";return;}timeline.SetPlayhead(marker.Time);status.Text=marker.Name;}
  void RemoveNearestMarker(){if(!EditingAvailable())return;var marker=MarkerStore.List(editor.Project).OrderBy(x=>Math.Abs(x.Time-timeline.Playhead)).FirstOrDefault();if(marker==null||Math.Abs(marker.Time-timeline.Playhead)>.2){status.Text="Sitúa el cursor junto al marcador que quieras quitar";return;}MarkerStore.Remove(editor,marker.Id);timeline.Invalidate();status.Text="Marcador quitado";}
  void RemoveMarker(AudioMarker marker){if(!EditingAvailable()||marker==null)return;MarkerStore.Remove(editor,marker.Id);timeline.Invalidate();status.Text="Marcador quitado: "+marker.Name;}
  void StartConfiguredRecording(bool ignoreSelection=false){
   if(!EditingAvailable())return;
   if(selectedInput==null)throw new Exception("Selecciona un micrófono en la tuerca junto a Grabar.");
   if(punchPending){StopPlayback();status.Text="Entrada previa cancelada";return;}
   double start=timeline.Playhead,from=Math.Max(0,start-preRollSeconds);
   if(preRollSeconds<=0||start-from<.01){BeginRecording(ignoreSelection);return;}
   StopPlayback();pendingIgnoreSelection=ignoreSelection;playbackTo=start;punchPending=true;
   playback=new AudioPlayback(Store.Copy(editor.Project),from,start);
   timeline.Playhead=from;playbackTimer.Start();playButton.Text="Ⅱ";status.Text="Entrada previa de "+preRollSeconds.ToString("0",CultureInfo.InvariantCulture)+" segundos";
  }
  static bool ParseTime(string raw,out double seconds){
   seconds=0;string[] parts=raw.Trim().Replace(',','.').Split(':');if(parts.Length<1||parts.Length>3)return false;
   double unit=1;for(int i=parts.Length-1;i>=0;i--){double value;if(!Double.TryParse(parts[i],NumberStyles.Float,CultureInfo.InvariantCulture,out value)||value<0||Double.IsNaN(value)||Double.IsInfinity(value))return false;seconds+=value*unit;unit*=60;}
   return seconds>=0;
  }
  void SelectByTime(){
   if(!EditingAvailable()||editor.Project.Active.Length<=0){status.Text="Importa audio antes de elegir tiempos";return;}
   using(var dialog=new Form{Text="Selección por tiempo",Icon=Icon,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(360,160),MaximizeBox=false,MinimizeBox=false,BackColor=side,ForeColor=ink,Font=Font}){
    var first=new TextBox{Left=95,Top=18,Width=238,Text=TimeSpan.FromSeconds(timeline.SelectionStart).ToString(@"hh\:mm\:ss\.fff")};
    var last=new TextBox{Left=95,Top=58,Width=238,Text=TimeSpan.FromSeconds(timeline.HasSelection?timeline.SelectionEnd:editor.Project.Active.Length).ToString(@"hh\:mm\:ss\.fff")};
    var a=Label("Inicio",10,FontStyle.Regular,ink);a.SetBounds(16,18,72,28);var b=Label("Fin",10,FontStyle.Regular,ink);b.SetBounds(16,58,72,28);
    var accept=Button("Seleccionar",()=>{},112);accept.SetBounds(220,105,112,32);accept.DialogResult=DialogResult.OK;dialog.AcceptButton=accept;
    dialog.Controls.AddRange(new Control[]{a,b,first,last,accept});
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    double start,end;if(!ParseTime(first.Text,out start)||!ParseTime(last.Text,out end)||end<=start||end>editor.Project.Active.Length+1.0/48000)throw new Exception("Introduce un inicio y fin válidos dentro del audio (hh:mm:ss.fff).");
    timeline.SetSelection(start,end);timeline.SetPlayhead(start);status.Text="Selección exacta: "+first.Text+" — "+last.Text;
   }
  }
  async void SnapSelectionToZero(){
   if(!EditingAvailable()||!timeline.HasSelection){status.Text="Selecciona un intervalo para ajustar sus bordes";return;}
   var project=editor.Project;double from=timeline.SelectionStart,to=timeline.SelectionEnd;status.Text="Buscando cruces por cero…";
   try{var result=await Task.Run(()=>new[]{AudioPrecision.NearestZeroCrossing(project,from),AudioPrecision.NearestZeroCrossing(project,to)});
    if(closing||!Object.ReferenceEquals(project,editor.Project))return;
    if(result[1]<=result[0])throw new Exception("El intervalo es demasiado corto para ajustar ambos bordes.");
    timeline.SetSelection(result[0],result[1]);status.Text="Bordes ajustados a cruces por cero";
   }catch(Exception ex){if(!closing){status.Text="No se pudieron ajustar los bordes";MessageBox.Show(this,ex.Message,"Edición precisa",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  }
  void Undo(){if(!EditingAvailable())return;StopPlayback();editor.Undo();timeline.RefreshProject();status.Text="Deshecho";}
  void Redo(){if(!EditingAvailable())return;StopPlayback();editor.Redo();timeline.RefreshProject();status.Text="Rehecho";}
  async void Export(){
   if(!EditingAvailable())return;
   if(exporting){status.Text="Ya hay una exportación en curso";return;}
   if(editor.Project.Active.clips.Count==0||editor.Project.Active.Length<=0){status.Text="La pista no contiene audio para exportar";return;}
   AudioExportPreset chosen=null;string path=null,subtitleFormat=null,subtitleCodec=null;bool includeSubtitles=false;
   using(var dialog=new Form{Text="Exportar audio · Wordline",Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(590,330),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var heading=Label("Archivo de audio",14,FontStyle.Bold,ink);heading.SetBounds(20,15,550,32);dialog.Controls.Add(heading);
    var formatLabel=Label("Formato",9,FontStyle.Regular,muted);formatLabel.SetBounds(21,55,90,23);dialog.Controls.Add(formatLabel);
    var format=new ComboBox{Left=112,Top=53,Width=448,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=panel,ForeColor=ink};format.Items.AddRange(AudioRender.Formats.Cast<object>().ToArray());dialog.Controls.Add(format);
    var destinationLabel=Label("Guardar en",9,FontStyle.Regular,muted);destinationLabel.SetBounds(21,98,90,25);dialog.Controls.Add(destinationLabel);
    var destination=new TextBox{Left=112,Top=96,Width=346,ReadOnly=true,BackColor=panel,ForeColor=ink};dialog.Controls.Add(destination);
    var browse=Button("Examinar…",()=>{},97);browse.SetBounds(464,94,97,30);dialog.Controls.Add(browse);
    var embedded=new CheckBox{Text="Incluir subtítulos dentro del archivo",Left=112,Top=151,Width=365,Height=27,BackColor=side,ForeColor=ink};dialog.Controls.Add(embedded);
    var subtitleLabel=Label("Formato de subtítulos",9,FontStyle.Regular,muted);subtitleLabel.SetBounds(112,188,160,25);dialog.Controls.Add(subtitleLabel);
    var subtitles=new ComboBox{Left=275,Top=186,Width=286,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=panel,ForeColor=ink};dialog.Controls.Add(subtitles);
    var note=Label("",9,FontStyle.Regular,muted);note.SetBounds(112,222,450,40);dialog.Controls.Add(note);
    Action refresh=()=>{
     var preset=format.SelectedItem as AudioExportPreset;if(preset==null)return;
     bool hasText=TranscriptStore.Read(editor.Project).words.Count>0;
     embedded.Enabled=preset.EmbeddedSubtitles&&hasText;if(!embedded.Enabled)embedded.Checked=false;
     bool byWord=TranscriptStore.HasWordTiming(TranscriptStore.Read(editor.Project));
     subtitles.Items.Clear();if(preset.Muxer=="wav")subtitles.Items.Add(byWord?"Wordline TXT · por palabra":"SRT · por bloques");
     else if(preset.Muxer=="mp4")subtitles.Items.Add("MOV_TEXT · MP4");
     else if(preset.Muxer=="matroska")subtitles.Items.AddRange(new object[]{"SRT","ASS","WebVTT"});
     if(subtitles.Items.Count>0)subtitles.SelectedIndex=0;
     subtitles.Enabled=embedded.Enabled&&embedded.Checked;subtitleLabel.Enabled=subtitles.Enabled;
     note.Text=!hasText?"No hay transcripción para incluir.":!preset.EmbeddedSubtitles?"Este formato no admite subtítulos internos; usa Exportar… en el panel de texto.":!byWord?"Se conservarán bloques con sus tiempos; no se inventarán tiempos por palabra.":preset.Muxer=="wav"?"WAV conserva el TXT por palabra en metadatos RIFF INFO.":preset.Muxer=="mp4"?"MP4: texto por palabra y pista legible MOV_TEXT.":"MKA: texto por palabra y pista legible elegida.";
     if(destination.Text.Length>0)destination.Text=Path.ChangeExtension(destination.Text,preset.Extension);
    };
    format.SelectedIndexChanged+=(s,e)=>refresh();embedded.CheckedChanged+=(s,e)=>{subtitles.Enabled=embedded.Enabled&&embedded.Checked;subtitleLabel.Enabled=subtitles.Enabled;};
    browse.Click+=(s,e)=>{var preset=format.SelectedItem as AudioExportPreset;if(preset==null)return;using(var save=new SaveFileDialog{Title="Guardar audio",Filter=preset.Extension.ToUpperInvariant()+" (*."+preset.Extension+")|*."+preset.Extension,DefaultExt=preset.Extension,AddExtension=true,FileName=destination.Text.Length>0?Path.GetFileName(destination.Text):"Wordline-export."+preset.Extension})if(save.ShowDialog(dialog)==DialogResult.OK)destination.Text=Path.ChangeExtension(save.FileName,preset.Extension);};
    var cancel=Button("Cancelar",()=>{},100);cancel.SetBounds(342,281,100,32);cancel.DialogResult=DialogResult.Cancel;dialog.CancelButton=cancel;dialog.Controls.Add(cancel);
    var accept=Button("Exportar",()=>{},118);accept.SetBounds(448,281,118,32);accept.DialogResult=DialogResult.OK;dialog.AcceptButton=accept;dialog.Controls.Add(accept);
    format.SelectedIndex=0;
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    chosen=(AudioExportPreset)format.SelectedItem;path=destination.Text;includeSubtitles=embedded.Checked&&embedded.Enabled;
    if(includeSubtitles){int selected=subtitles.SelectedIndex;
     if(chosen.Muxer=="wav"){subtitleFormat=TranscriptStore.HasWordTiming(TranscriptStore.Read(editor.Project))?"txt":"srt";subtitleCodec="riff-info";}
     else{subtitleFormat=chosen.Muxer=="mp4"?"srt":selected==1?"ass":selected==2?"vtt":"srt";subtitleCodec=chosen.Muxer=="mp4"?"mov_text":selected==1?"ass":selected==2?"webvtt":"subrip";}
    }
   }
   if(String.IsNullOrWhiteSpace(path)){MessageBox.Show(this,"Elige una ubicación con Examinar…","Exportar audio",MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
   try{
    path=Path.GetFullPath(path);if(editor.Project.assets.Any(a=>String.Equals(Path.GetFullPath(a.locator.path),path,StringComparison.OrdinalIgnoreCase)))throw new Exception("No se puede reemplazar un audio original.");
    if(File.Exists(path)&&MessageBox.Show(this,"El archivo ya existe. ¿Reemplazarlo?\n"+path,"Exportar audio",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
    var snapshot=Store.Copy(editor.Project);string subtitleFile=null,canonicalText=null;
    try{
     if(includeSubtitles){var data=TranscriptStore.Read(snapshot);int uncertain=data.words.Count(w=>w.timing_uncertain);if(uncertain>0&&MessageBox.Show(this,uncertain+" segmento(s) tienen tiempos pendientes de revisión. ¿Incluirlos igualmente?","Subtítulos",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
      if(TranscriptStore.HasWordTiming(data))canonicalText=TranscriptExport.Render(data,snapshot.Active.Length,"txt");
      if(chosen.Muxer!="wav"||canonicalText==null){
       subtitleFile=Path.Combine(Path.GetTempPath(),"wordline-sub-"+Store.Id()+"."+subtitleFormat);
       File.WriteAllText(subtitleFile,TranscriptExport.Render(data,snapshot.Active.Length,subtitleFormat),new UTF8Encoding(false));
      }
     }
     StopPlayback();exporting=true;exportButton.Enabled=false;status.Text="Exportando audio…";
     await Task.Run(()=>AudioRender.Export(snapshot,path,0,CancellationToken.None,chosen,subtitleFile,subtitleCodec,canonicalText));
     if(!closing){status.Text="Exportado: "+Path.GetFileName(path);MessageBox.Show(this,"Audio exportado:\n"+path+(includeSubtitles?canonicalText!=null?chosen.Muxer=="wav"?"\nIncluye texto por palabra en metadatos RIFF INFO.":"\nIncluye texto por palabra y una pista legible.":chosen.Muxer=="wav"?"\nIncluye subtítulos por bloques en metadatos RIFF INFO.":"\nIncluye una pista de subtítulos por bloques.":""),"Wordline",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    }finally{exporting=false;if(!closing)exportButton.Enabled=editor.Project.Active.clips.Count>0;if(subtitleFile!=null&&File.Exists(subtitleFile))File.Delete(subtitleFile);}
   }catch(Exception ex){if(!closing){status.Text="Falló la exportación";MessageBox.Show(this,ex.Message,"Exportación",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  }
  void TogglePlay(){
   if(!EditingAvailable())return;
   StopWordFinderPreview();
   if(playback!=null){if(playback.IsPaused){playback.Resume();playButton.Text="Ⅱ";status.Text="Reproduciendo";}else{playback.Pause();playButton.Text="▶";status.Text="En pausa";}return;}
   if(editor.Project.Active.Length<=0){status.Text="Importa audio para reproducir";return;}
   double from=timeline.HasSelection?timeline.SelectionStart:timeline.Playhead>=editor.Project.Active.Length?0:timeline.Playhead;
   playbackTo=timeline.HasSelection?timeline.SelectionEnd:editor.Project.Active.Length;
   playback=new AudioPlayback(Store.Copy(effectPreviewProject??editor.Project),from,playbackTo,playbackSpeed);
   timeline.Playhead=from;playbackTimer.Start();playButton.Text="Ⅱ";status.Text="Preparando audio…";
  }
  void SetPlaybackSpeed(double speed,Button indicator){
   speed=Math.Max(.5,Math.Min(3,Math.Round(speed*100)/100));
   if(Math.Abs(playbackSpeed-speed)<.001){indicator.Text=speed.ToString("0.##",CultureInfo.InvariantCulture)+"×";return;}
   bool restart=playback!=null&&!punchPending,wasPaused=restart&&playback.IsPaused;
   double at=restart?Math.Min(playbackTo,playback.PositionSeconds):0,to=playbackTo;
   if(restart)StopPlayback();
   playbackSpeed=speed;indicator.Text=speed.ToString("0.##",CultureInfo.InvariantCulture)+"×";
   if(restart&&to-at>.001){playbackTo=to;playback=new AudioPlayback(Store.Copy(effectPreviewProject??editor.Project),at,to,speed);if(wasPaused)playback.Pause();playbackTimer.Start();playButton.Text=wasPaused?"▶":"Ⅱ";}
   status.Text="Velocidad de escucha: "+indicator.Text;
  }
  void TickPlayback(){
   if(playback==null)return;
   if(playback.IsFinished){
    string error=playback.Error;bool beginTake=punchPending&&error==null,ignore=pendingIgnoreSelection;
    double final=playbackTo;StopPlayback();
    if(error!=null)status.Text="No se pudo reproducir: "+error;
    else if(beginTake){timeline.Playhead=final;Safe(()=>BeginRecording(ignore));return;}
    else{timeline.Playhead=final;status.Text="Reproducción terminada";}
    timeline.EnsurePlayhead();return;
   }
   if(playback.HasStarted){double at=Math.Min(playbackTo,playback.PositionSeconds);timeline.Playhead=at;timeline.EnsurePlayhead();clock.Text=TimeSpan.FromSeconds(timeline.Playhead).ToString(@"hh\:mm\:ss\.fff");HighlightPlaybackWord();textTimeline.Invalidate();if(!playback.IsPaused)status.Text="Reproduciendo";}
  }
  void StopPlayback(){playbackTimer.Stop();if(playback!=null){playback.Dispose();playback=null;}StopWordFinderPreview();punchPending=false;pendingIgnoreSelection=false;playButton.Text="▶";}
  void RefreshInputs(){
   if(capture!=null)return;
   uint prior=selectedInput==null?uint.MaxValue:selectedInput.Id;
   inputDevices.Clear();inputDevices.AddRange(AudioCapture.Devices());selectedInput=inputDevices.FirstOrDefault(d=>d.Id==prior)??inputDevices.FirstOrDefault();
   if(selectedInput==null)status.Text="No se detectó un micrófono; abre la tuerca junto a Grabar para actualizar";
  }
  void ShowGadget(){
   if(closingGadget)return;
   if(gadget==null||gadget.IsDisposed){
    gadget=new RecorderGadget{CurrentCapture=ActiveMicrophone,IsRecording=()=>capture!=null,PreparingRecording=()=>punchPending,FinalizingRecording=()=>finalizingCapture,DictationActive=()=>dictationEnabled&&!dictationStopping,LiveText=()=>dictationText.ToString(),ToggleCapture=()=>Safe(ToggleRecord),TogglePause=()=>Safe(TogglePauseCapture),ToggleMute=()=>Safe(ToggleMuteCapture),ToggleDictation=()=>Safe(ToggleDictation),OpenSettings=()=>Safe(OpenGadgetSettings),RequestClose=CloseGadget,ClearText=ClearGadgetText};
    gadget.FormClosed+=(s,e)=>{if(ReferenceEquals(gadget,s))gadget=null;};gadget.Show();
   }else{gadget.Show();gadget.BringToFront();}
  }
  void ToggleGadget(){if(closingGadget)return;if(gadget!=null&&!gadget.IsDisposed){CloseGadget();return;}ShowGadget();}
  void CloseGadget(){
   if(closingGadget||gadget==null||gadget.IsDisposed)return;
   var closingWindow=gadget;closingGadget=true;
   try{
    if(dictationEnabled&&!dictationStopping&&MessageBox.Show(closingWindow,"La T seguirá escribiendo en segundo plano. Puedes reabrir el gadget para apagarla. ¿Cerrar el gadget?","Dictado activo",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return;
    if(!closingWindow.IsDisposed){closingWindow.AllowClose=true;closingWindow.Close();}
   }
   finally{closingGadget=false;}
  }
  void ClearGadgetText(){
   if(dictationText.Length==0)return;
   if(MessageBox.Show(gadget,"¿Limpiar el texto mostrado en el gadget? No modifica el audio ni la transcripción del proyecto.","Limpiar dictado",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   dictationText.Clear();status.Text="Texto del gadget limpiado";
  }
  void TogglePauseCapture(){var microphone=ActiveMicrophone();if(microphone==null)return;microphone.IsPaused=!microphone.IsPaused;status.Text=microphone.IsPaused?"Micrófono en pausa":"Micrófono reanudado";}
  void ToggleMuteCapture(){var microphone=ActiveMicrophone();if(microphone==null)return;microphone.IsMuted=!microphone.IsMuted;status.Text=microphone.IsMuted?"Micrófono silenciado":"Micrófono activo";}
  void OpenGadgetSettings(){
   if(ActiveMicrophone()!=null)throw new Exception("Detén la toma o el dictado antes de cambiar de micrófono.");
   RefreshInputs();if(inputDevices.Count==0)throw new Exception("No se detectó un micrófono.");
   using(var dialog=new Form{Text="Micrófono del gadget",Icon=Icon,StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(390,124),BackColor=side,ForeColor=ink,MaximizeBox=false,MinimizeBox=false}){
    var list=new ComboBox{Left=16,Top=18,Width=358,DropDownStyle=ComboBoxStyle.DropDownList};foreach(var device in inputDevices)list.Items.Add(device);list.SelectedItem=selectedInput;
    var ok=Button("Usar micrófono",()=>{},145);ok.SetBounds(229,75,145,32);ok.DialogResult=DialogResult.OK;dialog.AcceptButton=ok;dialog.Controls.Add(list);dialog.Controls.Add(ok);
    if(dialog.ShowDialog(gadget)!=DialogResult.OK)return;selectedInput=list.SelectedItem as InputDevice;status.Text="Micrófono: "+selectedInput.Name;
   }
  }
  void RecoverInterruptedTakes(){
   string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Recordings");if(importing||!Directory.Exists(folder))return;
   foreach(string marker in Directory.GetFiles(folder,"*.wav.recover")){
    string wav=marker.Substring(0,marker.Length-".recover".Length);if(!File.Exists(wav)||new FileInfo(wav).Length<=44)continue;
    try{if(!AudioCapture.RepairInterruptedWav(wav))continue;}catch(Exception ex){status.Text="No se pudo recuperar "+Path.GetFileName(wav)+": "+ex.Message;continue;}
    if(MessageBox.Show(this,"Se encontró una toma interrumpida:\n"+Path.GetFileName(wav)+"\n\n¿Quieres importarla ahora? El WAV permanecerá en Recordings.","Recuperar grabación",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)ImportFiles(new[]{wav},editor.Project.Active.Length);
   }
  }
  void ToggleRecord(){if(capture!=null){FinishRecording();return;}StartConfiguredRecording();}
  void BeginRecording(bool ignoreSelection=false){
   if(!EditingAvailable())return;
   if(selectedInput==null)throw new Exception("Selecciona un micrófono en la tuerca junto a Grabar.");
   bool keepMute=dictationCapture!=null&&dictationCapture.IsMuted;if(dictationCapture!=null)SwitchDictationToRecording();
   ResetLiveText();StopPlayback();captureAt=timeline.Playhead;
   bool bounded=!ignoreSelection&&timeline.HasSelection&&InteractionMath.RecordWithinSelection(captureAt,timeline.SelectionStart,timeline.SelectionEnd);
   captureEnd=bounded?timeline.SelectionEnd:captureAt;captureLimit=bounded?captureEnd-captureAt:Double.PositiveInfinity;
   string name="Toma-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Store.Id().Substring(0,8)+".wav";
   string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Recordings",name);
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   File.WriteAllText(path+".recover","Wordline Pro: toma pendiente de incorporar al proyecto");
   capture=new AudioCapture(selectedInput.Id,path);capture.IsMuted=keepMute;dictationProcessed=0;
   ShowGadget();
   recordButton.Invalidate();
   timeline.BeginRecordingPreview(captureAt,captureEnd);clipAlert.Text="";
   captureTimer.Start();status.Text=bounded?"Regrabando hasta el final de la selección":"Grabando desde el lector; la toma se guardará en Recordings";
  }
  void TickCapture(){
   if(capture==null)return;
   timeline.AppendRecordingPeaks(capture.TakePeaks(),capture.Duration);
   recordClock.Text=TimeSpan.FromSeconds(capture.Duration).ToString(@"mm\:ss\.fff");
   clipAlert.Text=capture.Clipped?"CLIP":"";
   if(capture.Duration>=liveNextAt&&!liveBusy)StartLiveTranscription(capture);
   if((capture.IsFinished||capture.Duration>=captureLimit)&&!finalizingCapture)FinishRecording();
  }
  void FinishRecording(){finishingCapture=EnsureRecordingStoppedAsync();}
  Task EnsureRecordingStoppedAsync(){
   if(finishingCapture!=null&&!finishingCapture.IsCompleted)return finishingCapture;
   if(capture==null)return Task.FromResult(0);
   finishingCapture=FinishRecordingAsync();return finishingCapture;
  }
  async Task FinishRecordingAsync(){
   if(capture==null||finalizingCapture)return;finalizingCapture=true;captureTimer.Stop();recordButton.Enabled=false;
   if(liveCancel!=null)liveCancel.Cancel();
   double finalStart=0,finalEnd=0;bool analyzeTake=false;
   var current=capture;string path=current.Path;
   try{
    await current.StopAsync();
    if(closing)return;
    if(current.Error!=null)throw new Exception(current.Error);
    if(current.Duration<.05)throw new Exception("La toma fue demasiado breve; el WAV quedó en Recordings para recuperarlo.");
    if(dictationEnabled&&current.Duration-dictationProcessed>.35){
     try{double from=Math.Max(0,dictationProcessed-.65);var finalWords=await Task.Run(()=>VoiceAnalysis.RunFile(path,from,current.Duration,"es",CancellationToken.None));if(!closing)DeliverDictation(finalWords.words,from,current.Duration);}
     catch(Exception error){if(!closing)status.Text="Último bloque de dictado pendiente: "+error.Message;}
    }
    status.Text="Preparando toma…";
    var asset=await Task.Run(()=>AudioMedia.Inspect(path,CancellationToken.None));
    if(closing)return;
    double recordedLength=Math.Min(asset.streams[0].duration.Seconds,captureLimit);
    var fragment=new WaveformFragment{LengthSamples=(long)Math.Round(recordedLength*48000)};
    fragment.Assets.Add(asset);fragment.Clips.Add(new Clip{asset_id=asset.id,stream_id=asset.streams[0].id,timeline_start=new Rational(0,1),source_in=new Rational(0,1),duration=Rational.Time(fragment.Length),name=asset.name});
    double replaceEnd=Double.IsPositiveInfinity(captureLimit)?captureAt:InteractionMath.RecordedReplacementEnd(captureAt,captureEnd,fragment.Length);
    double after=WaveformEditing.Paste(editor,fragment,captureAt,replaceEnd);
    finalStart=captureAt;finalEnd=captureAt+fragment.Length;analyzeTake=true;
    timeline.EndRecordingPreview();
    timeline.SetPlayhead(after);timeline.ClearSelection();timeline.RefreshProject();LoadWaveform(asset);
    if(File.Exists(path+".recover"))try{File.Delete(path+".recover");}catch{}
    status.Text="Toma conservada en Recordings; guarda el proyecto para mantenerla en la sesión";
   }catch(Exception ex){if(!closing){status.Text="La toma no se añadió: "+ex.Message;MessageBox.Show(this,"La grabación permanece en:\n"+path+"\n\n"+ex.Message,"Grabación",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
   finally{capture=null;finalizingCapture=false;if(!closing){timeline.EndRecordingPreview();recordButton.Enabled=true;recordButton.Invalidate();recordClock.Text="";clipAlert.Text="";RefreshTranscript();if(dictationEnabled)StartDictationOnlyCapture();}}
   if(analyzeTake&&!closing)AnalyzeRecordedRange(finalStart,finalEnd);
  }
  void Shortcuts(object sender,KeyEventArgs e){
   if(e.Control&&e.KeyCode==Keys.F){OpenWordFinder();e.SuppressKeyPress=true;return;}
   if(voiceBox.Focused&&(e.Control&&(e.KeyCode==Keys.A||e.KeyCode==Keys.C)||e.KeyCode==Keys.Delete||e.KeyCode==Keys.Back))return;
   if(e.KeyCode==Keys.F2&&textTimeline.Focused&&textTimeline.SelectedWordId!=null){string id=textTimeline.SelectedWordId;Safe(()=>EditTranscriptWord(id));e.SuppressKeyPress=true;return;}
   if((e.KeyCode==Keys.Delete||e.KeyCode==Keys.Back)&&textTimeline.Focused&&textTimeline.SelectedWordId!=null){string id=textTimeline.SelectedWordId;Safe(()=>RemoveTranscriptWord(id));e.SuppressKeyPress=true;return;}
   if(e.Control&&e.KeyCode==Keys.A){SelectAllAudio();e.SuppressKeyPress=true;return;}
   if(e.Control&&e.KeyCode==Keys.C){CopySelection();e.SuppressKeyPress=true;return;}
   if(e.Control&&e.KeyCode==Keys.X){CutSelection();e.SuppressKeyPress=true;return;}
   if(e.Control&&e.KeyCode==Keys.V){PasteSelection();e.SuppressKeyPress=true;return;}
   if(e.Control&&e.Shift&&e.KeyCode==Keys.T){CropSelection();e.SuppressKeyPress=true;return;}
   if(e.Control&&e.Shift&&e.KeyCode==Keys.Z){Redo();e.Handled=true;return;}
   if(e.Control&&e.KeyCode==Keys.Z){Undo();e.Handled=true;return;}
   if(e.Control&&e.KeyCode==Keys.S){SaveProject();e.Handled=true;return;}
   if(e.Control&&e.KeyCode==Keys.O){ChooseAudio();e.Handled=true;return;}
   if(e.Control&&e.KeyCode==Keys.G){SelectByTime();e.Handled=true;return;}
   if(e.KeyCode==Keys.M){if(e.Control&&e.Shift)RemoveNearestMarker();else if(e.Control)PreviousMarker();else if(e.Shift)NextMarker();else AddMarker();e.Handled=true;return;}
   if(e.KeyCode==Keys.Space){TogglePlay();e.Handled=true;return;}
   if(e.KeyCode==Keys.Escape){StopPlayback();e.Handled=true;return;}
   if(e.KeyCode==Keys.Delete||e.KeyCode==Keys.Back){DeleteSelection();e.Handled=true;return;}
  }
 }
 static class Program {
  [STAThread]static void Main(string[] args){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new MainWindow(args));}
 }
}
