using System;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Wordline.Editing;
using Wordline;
class UiSmoke {
 [STAThread]static void Main(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  Tools.Root=args.Length>2?System.IO.Path.GetFullPath(args[2]):System.IO.Path.GetDirectoryName(Application.ExecutablePath);
  using(var form=new MainWindow(new string[0])){
   form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
   var workspace=form.Controls.OfType<SplitContainer>().FirstOrDefault(x=>x.Orientation==Orientation.Vertical);
   if(workspace==null||workspace.Panel1MinSize<190)throw new Exception("La barra izquierda no se puede ajustar");
   var wavExport=(Button)typeof(MainWindow).GetField("exportButton",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
   if(wavExport.Enabled)throw new Exception("Exportar WAV debe estar inactivo sin audio en la pista");
   if(args.Length>1){
    var editor=(Editor)typeof(MainWindow).GetField("editor",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var timeline=(AudioTimeline)typeof(MainWindow).GetField("timeline",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var asset=AudioMedia.Inspect(args[1],CancellationToken.None);
    editor.Commit(p=>AudioMedia.Insert(p,asset,p.Active.tracks[0].id,0));
    var transcript=new TranscriptData{engine="prueba",language="es",complete=true};
    transcript.words.Add(new TranscriptWord{id=Store.Id(),text="hola",start=4800,end=14400});
    transcript.reviews.Add(new ReviewSpan{id=Store.Id(),label="Posible voz",start=24000,end=38400});
    TranscriptStore.ApplyAnalysis(editor,transcript,0,2,true);
    timeline.Waveforms[asset.id]=AudioWaveform.Detail(asset,1200,CancellationToken.None);timeline.Fit();timeline.RefreshProject();Application.DoEvents();
    typeof(MainWindow).GetMethod("RefreshDetails",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    if(!wavExport.Enabled)throw new Exception("Exportar WAV no se habilita al cargar audio");
    var mediaList=(ListBox)typeof(MainWindow).GetField("mediaList",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    mediaList.SelectedIndex=0;mediaList.ContextMenuStrip.Show(mediaList,new Point(20,20));Application.DoEvents();
    var mediaChoices=mediaList.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Select(x=>x.Text).ToArray();
    if(!mediaChoices.Contains("Transcribir medio en segundo plano")||!mediaChoices.Contains("Crear copia con transcripción")||!mediaChoices.Contains("Quitar del proyecto…"))throw new Exception("Faltan acciones del medio en su menú contextual");
    mediaList.ContextMenuStrip.Close();
    typeof(MainWindow).GetMethod("DuplicateMedia",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{asset.id,true});
    if(editor.Project.assets.Count!=2||AssetTranscripts.Read(editor.Project.assets[1])==null||editor.Project.assets[1].streams[0].id==asset.streams[0].id)throw new Exception("La copia con transcripción no conserva texto e identidad propia");
    editor.Undo();mediaList.Items.Clear();typeof(MainWindow).GetMethod("RefreshDetails",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    var waveformMenu=timeline.ContextMenuStrip;
    var menuLabels=waveformMenu.Items.OfType<ToolStripMenuItem>().Select(item=>item.Text).ToArray();
    if(!menuLabels.Contains("Conservar solo la selección")||!menuLabels.Contains("Añadir marcador aquí")||menuLabels.Contains("Regrabar selección")||menuLabels.Contains("Escuchar antes del corte")||menuLabels.Contains("Repetir selección"))throw new Exception("El menú de edición sigue cargado o perdió acciones importantes");
    var paste=waveformMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(item=>item.Text=="Pegar");
    waveformMenu.Show(timeline,new Point(30,60));Application.DoEvents();
    if(paste==null||paste.Enabled)throw new Exception("Pegar no se desactiva con portapapeles de audio vacío");
    waveformMenu.Close();
    typeof(MainWindow).GetField("copied",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(form,WaveformEditing.CopyRange(editor.Project,.1,.3));
    waveformMenu.Show(timeline,new Point(30,60));Application.DoEvents();
    if(!paste.Enabled)throw new Exception("Pegar no se activa después de copiar audio");
    waveformMenu.Close();
    var voice=(RichTextBox)typeof(MainWindow).GetField("voiceBox",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(!voice.Text.Contains("hola")||!voice.Text.Contains("Posible voz"))throw new Exception("Texto y tramos por revisar no aparecen en la interfaz");
    var textTimeline=(TextTimeline)typeof(MainWindow).GetField("textTimeline",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var effectTree=(TreeView)typeof(MainWindow).GetField("effectTree",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(effectTree.ImageList==null||effectTree.ImageList.Images.Count<2||effectTree.Nodes.Count==0||effectTree.Nodes[0].ImageKey!="folder")throw new Exception("Faltan iconos de carpetas en el panel de efectos");
    int oldWidth=effectTree.Width;workspace.SplitterDistance=275;Application.DoEvents();if(effectTree.Width<=oldWidth)throw new Exception("El panel de efectos no crece al mover el divisor");workspace.SplitterDistance=230;Application.DoEvents();
    if(textTimeline.Height<58||timeline.Height<110||voice.Height<110)throw new Exception("Las tres zonas ajustables no están visibles");
    var band=form.Controls.Find("audioToolBand",true);if(band.Length!=1||band[0].Height<44)throw new Exception("Falta la barra de herramientas entre onda y texto");
    int bandTop=band[0].PointToScreen(Point.Empty).Y;
    if(bandTop<timeline.PointToScreen(new Point(0,timeline.Height)).Y-3||bandTop>=voice.PointToScreen(Point.Empty).Y)throw new Exception("La barra no está entre la onda y el texto");
    form.Width=840;Application.DoEvents();
    var actionPanel=band[0].Controls.OfType<FlowLayoutPanel>().FirstOrDefault(x=>x.Controls.OfType<Button>().Any(b=>b.Text=="Analizar"));
    if(actionPanel==null||actionPanel.Width<=0||actionPanel.Controls.OfType<Button>().Any(b=>b.Bottom>actionPanel.ClientSize.Height||b.Right>actionPanel.ClientSize.Width))throw new Exception("Las herramientas no caben en la ventana estrecha");
    var bandScreen=band[0].RectangleToScreen(band[0].ClientRectangle);
    if(!band[0].Parent.RectangleToScreen(band[0].Parent.ClientRectangle).Contains(bandScreen))throw new Exception("La barra estrecha sale de su panel");
    if(actionPanel.Controls.OfType<Button>().Any(b=>!bandScreen.Contains(b.RectangleToScreen(b.ClientRectangle))))throw new Exception("Una herramienta se recorta fuera de la barra estrecha");
    var transportClock=(Label)typeof(MainWindow).GetField("clock",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(TextRenderer.MeasureText(transportClock.Text,transportClock.Font).Width>transportClock.Width)throw new Exception("El reloj se corta en la barra estrecha");
    form.Refresh();Application.DoEvents();
    using(var narrow=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(narrow,new Rectangle(0,0,narrow.Width,narrow.Height));narrow.Save(System.IO.Path.ChangeExtension(args[0],".narrow-final.png"));}
    form.Width=1206;Application.DoEvents();
    timeline.Playhead=.2;
    typeof(MainWindow).GetMethod("HighlightPlaybackWord",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    voice.Select(0,4);if(voice.SelectionBackColor==voice.BackColor)throw new Exception("La palabra activa no se destaca en el texto");
    timeline.BeginRecordingPreview(.5,.5);
    var live=new float[100];for(int i=0;i<live.Length;i++)live[i]=.2f+(float)i/live.Length*.6f;
    timeline.AppendRecordingPeaks(live,1);
    if(!timeline.RecordingActive||Math.Abs(timeline.Playhead-1.5)>.001)throw new Exception("La forma de onda en vivo no sigue la grabación");
    using(var preview=new Bitmap(timeline.Width,timeline.Height))timeline.DrawToBitmap(preview,new Rectangle(0,0,preview.Width,preview.Height));
    timeline.EndRecordingPreview();
    if(timeline.RecordingActive)throw new Exception("No se limpió la vista de grabación");
    int choices=-1;
    using(var timer=new System.Windows.Forms.Timer{Interval=75}){
     timer.Tick+=(sender,e)=>{
      Form picker=null;foreach(Form open in Application.OpenForms)if(open.Text=="Exportar texto y subtítulos"){picker=open;break;}
      if(picker==null)return;
      choices=0;foreach(Control control in picker.Controls)if(control is RadioButton)choices++;
      using(var image=new Bitmap(picker.Width,picker.Height)){picker.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));image.Save(System.IO.Path.ChangeExtension(args[0],".formats.png"));}
      timer.Stop();picker.DialogResult=DialogResult.Cancel;
     };
     timer.Start();typeof(MainWindow).GetMethod("ExportSubtitles",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);timer.Stop();
    }
    if(choices!=8)throw new Exception("El selector de exportación no muestra los ocho formatos");
    bool audioPickerReady=false;
    using(var timer=new System.Windows.Forms.Timer{Interval=75}){
     timer.Tick+=(sender,e)=>{
      var picker=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text=="Exportar audio · Wordline");if(picker==null)return;
      var format=picker.Controls.OfType<ComboBox>().FirstOrDefault(x=>x.Items.Count==AudioRender.Formats.Length);
      var embedded=picker.Controls.OfType<CheckBox>().FirstOrDefault();
      var subtitleFormat=picker.Controls.OfType<ComboBox>().FirstOrDefault(x=>x!=format);
      if(format==null||embedded==null||subtitleFormat==null)throw new Exception("Faltan opciones de formato o subtítulos en exportación");
      format.SelectedItem=AudioRender.Formats.First(x=>x.Id=="wav16");Application.DoEvents();
      if(!embedded.Enabled||subtitleFormat.Items.Count!=1||!subtitleFormat.Items[0].ToString().Contains("por palabra"))throw new Exception("WAV debe ofrecer el TXT Wordline por palabra");
      embedded.Checked=true;using(var shot=new Bitmap(picker.Width,picker.Height)){picker.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".audio-export.png"));}
      format.SelectedItem=AudioRender.Formats.First(x=>x.Id=="mp4-aac");Application.DoEvents();
      if(!embedded.Enabled||subtitleFormat.Items.Count!=1)throw new Exception("MP4 no ofrece su pista de subtítulos");
      format.SelectedItem=AudioRender.Formats.First(x=>x.Id=="mka-flac");Application.DoEvents();
      if(!embedded.Enabled||subtitleFormat.Items.Count!=3)throw new Exception("MKA no permite elegir los formatos de subtítulos");
      format.SelectedItem=AudioRender.Formats.First(x=>x.Id=="mp3");Application.DoEvents();
      if(embedded.Enabled)throw new Exception("MP3 promete subtítulos internos que no puede guardar");
      audioPickerReady=true;timer.Stop();picker.DialogResult=DialogResult.Cancel;
     };
     timer.Start();typeof(MainWindow).GetMethod("Export",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);timer.Stop();
    }
    if(!audioPickerReady)throw new Exception("No se comprobó el selector de audio");
    Console.WriteLine("UI_CHECK exportador");
    editor.Commit(p=>p.name="PRUEBA_ATAJO");
    typeof(MainWindow).GetMethod("Shortcuts",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{form,new KeyEventArgs(Keys.Control|Keys.Z)});
    if(editor.Project.name=="PRUEBA_ATAJO")throw new Exception("Ctrl+Z no deshace");
    typeof(MainWindow).GetMethod("Shortcuts",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{form,new KeyEventArgs(Keys.Control|Keys.Shift|Keys.Z)});
    if(editor.Project.name!="PRUEBA_ATAJO")throw new Exception("Ctrl+Mayús+Z no rehace");
    Console.WriteLine("UI_CHECK atajos");
    timeline.SetSelection(.2,.8);
    typeof(MainWindow).GetMethod("OpenEffectInspector",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{"compressor"});Application.DoEvents();
    var inspector=(Form)typeof(MainWindow).GetField("effectInspector",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(inspector==null||inspector.IsDisposed||inspector.Controls.OfType<NumericUpDown>().Count()!=4)throw new Exception("El panel de efecto no se abrió con todos los controles");
    using(var shot=new Bitmap(inspector.Width,inspector.Height)){inspector.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".effect.png"));}
    var applyEffect=inspector.Controls.OfType<Button>().FirstOrDefault(x=>x.Text=="Aplicar");if(applyEffect==null)throw new Exception("Falta Aplicar en el efecto");applyEffect.PerformClick();Application.DoEvents();
    if(!editor.Project.Active.clips.Any(c=>c.effects.Any(effect=>effect.kind=="compressor")))throw new Exception("El efecto de selección no se aplicó");
    Console.WriteLine("UI_CHECK compresor");
    timeline.SetSelection(.2,.8);
    typeof(MainWindow).GetMethod("OpenEffectInspector",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{"multiband"});Application.DoEvents();
    inspector=(Form)typeof(MainWindow).GetField("effectInspector",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var bandPanel=inspector.Controls.OfType<Panel>().FirstOrDefault(x=>x.AutoScroll);
    var preset=bandPanel==null?null:bandPanel.Controls.OfType<ComboBox>().FirstOrDefault();
    if(inspector==null||bandPanel==null||preset==null||preset.Items.Count<3||bandPanel.Controls.OfType<NumericUpDown>().Count()<20)throw new Exception("Faltan bandas, ajustes o presets del compresor multibanda");
    preset.SelectedIndex=1;Application.DoEvents();
    using(var shot=new Bitmap(inspector.Width,inspector.Height)){inspector.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".multiband.png"));}
    inspector.Close();Application.DoEvents();
    Console.WriteLine("UI_CHECK multibanda");
    timeline.SetSelection(.2,.8);
    typeof(MainWindow).GetMethod("OpenEffectInspector",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{"pitch-shift"});Application.DoEvents();
    inspector=(Form)typeof(MainWindow).GetField("effectInspector",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(inspector.Controls.OfType<NumericUpDown>().Count()!=2)throw new Exception("Cambiar tono debe separar semitonos y centésimas");
    inspector.Close();Application.DoEvents();
    Console.WriteLine("UI_CHECK tono");
    timeline.SetSelection(.2,.8);
    typeof(MainWindow).GetMethod("OpenEffectInspector",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{"denoise-profile"});Application.DoEvents();
    inspector=(Form)typeof(MainWindow).GetField("effectInspector",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(inspector==null||inspector.IsDisposed)throw new Exception("No se abrió la reducción con huella");
    var take=inspector.Controls.OfType<Button>().FirstOrDefault(x=>x.Text.StartsWith("Tomar huella"));
    var profileApply=inspector.Controls.OfType<Button>().FirstOrDefault(x=>x.Text=="Aplicar");
    if(take==null||profileApply==null||profileApply.Enabled)throw new Exception("La huella debe medirse antes de aplicar el efecto");
    take.PerformClick();var untilProfile=DateTime.UtcNow.AddSeconds(12);
    while(!profileApply.Enabled&&DateTime.UtcNow<untilProfile){Application.DoEvents();Thread.Sleep(30);}
    if(!profileApply.Enabled)throw new Exception("No se pudo tomar la huella de ruido desde la interfaz");
    using(var shot=new Bitmap(inspector.Width,inspector.Height)){inspector.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".noise-profile.png"));}
    inspector.Close();Application.DoEvents();
    Console.WriteLine("UI_CHECK ruido");
    typeof(MainWindow).GetMethod("OpenAppliedEffects",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);Application.DoEvents();
    var applied=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text.StartsWith("Efectos aplicados"));
    if(applied==null)throw new Exception("No se pueden revisar efectos aplicados");applied.Close();
    var nativeInput=typeof(DictationTarget).GetNestedType("Input",BindingFlags.NonPublic);
    if(nativeInput==null||Marshal.SizeOf(nativeInput)!=40||DictationTarget.TryType(""))throw new Exception("La escritura segura de Windows no está preparada");
    typeof(MainWindow).GetMethod("ShowGadget",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);Application.DoEvents();
    var gadget=(RecorderGadget)typeof(MainWindow).GetField("gadget",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(gadget==null||!gadget.TopMost||gadget.ViewMode!=0||gadget.Width>480||gadget.Height>70)throw new Exception("El gadget mínimo no está disponible");
    if(gadget.Controls.OfType<Button>().Count(x=>x.Visible)<7||!gadget.Controls.OfType<Button>().Any(x=>x.Text=="×"&&x.Visible))throw new Exception("Faltan controles o cierre visible en el gadget mínimo");
    gadget.SetMode(2);Application.DoEvents();if(gadget.Height<200||gadget.TopMost||gadget.Controls.OfType<TextBox>().Count(x=>x.Visible)!=1||!gadget.Controls.OfType<Button>().Any(x=>x.Text=="Copiar"&&x.Visible)||!gadget.Controls.OfType<Button>().Any(x=>x.Text=="Limpiar"&&x.Visible))throw new Exception("El panel de texto ampliado no se muestra completo");
    using(var shot=new Bitmap(gadget.Width,gadget.Height)){gadget.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".gadget.png"));}
    gadget.Close();Application.DoEvents();
    typeof(MainWindow).GetMethod("ShowGadget",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);Application.DoEvents();
    typeof(MainWindow).GetMethod("ToggleGadget",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);Application.DoEvents();
    if(typeof(MainWindow).GetField("gadget",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form)!=null)throw new Exception("El botón Gadget no cierra al repetir clic");
    var importMethod=typeof(MainWindow).GetMethod("ImportFiles",BindingFlags.Instance|BindingFlags.NonPublic);
    string examples=System.IO.Path.GetDirectoryName(args[0]);
    foreach(string name in new[]{"embedded-canonical-wav16.wav","embedded-grouped-mp4-aac.mp4"}){
     string file=System.IO.Path.Combine(examples,name);int before=editor.Project.assets.Count;
     importMethod.Invoke(form,new object[]{new[]{file},editor.Project.Active.Length});
     var limit=DateTime.UtcNow.AddSeconds(15);
     while(editor.Project.assets.Count==before&&DateTime.UtcNow<limit){Application.DoEvents();Thread.Sleep(25);}
     if(editor.Project.assets.Count!=before+1)throw new Exception("La interfaz no insertó el audio con subtítulos: "+name);
     var recovered=AssetTranscripts.Read(editor.Project.assets.Last());
     if(recovered==null||recovered.words.Count==0)throw new Exception("La interfaz no recuperó la transcripción incrustada: "+name);
     if(TranscriptStore.Read(editor.Project).words.Count<recovered.words.Count)throw new Exception("La transcripción no llegó a la línea de tiempo: "+name);
     var importing=typeof(MainWindow).GetField("importing",BindingFlags.Instance|BindingFlags.NonPublic);
     limit=DateTime.UtcNow.AddSeconds(15);
     while((bool)importing.GetValue(form)&&DateTime.UtcNow<limit){Application.DoEvents();Thread.Sleep(25);}
     if((bool)importing.GetValue(form))throw new Exception("La generación de onda no terminó tras importar: "+name);
    }
    if(TranscriptStore.HasWordTiming(TranscriptStore.Read(editor.Project)))throw new Exception("Importar pistas por bloque no conserva su precisión real");
    Console.WriteLine("UI_CHECK importación incrustada");
    typeof(MainWindow).GetMethod("OpenWordFinder",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);Application.DoEvents();
    var finder=(Form)typeof(MainWindow).GetField("wordFinderWindow",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var finderQuery=(TextBox)typeof(MainWindow).GetField("wordFinderQuery",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var finderPartial=(CheckBox)typeof(MainWindow).GetField("wordFinderPartial",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    var finderResults=(ListView)typeof(MainWindow).GetField("wordFinderResults",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(finder==null||!finder.Visible||finderQuery==null||finderResults==null||finderPartial==null||finderQuery.Right>=finderPartial.Left)throw new Exception("WordFinder no se abrió con todos sus controles visibles");
    var searchable=TranscriptStore.Read(editor.Project).words.First(w=>w.text.Any(char.IsLetter));
    finderQuery.Text=searchable.text;
    typeof(MainWindow).GetMethod("SearchWordFinder",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    if(finderResults.Items.Count==0||!finderResults.Items.Cast<ListViewItem>().Any(x=>((WordFinderHit)x.Tag).montage))throw new Exception("WordFinder no encontró el texto del montaje");
    using(var shot=new Bitmap(finder.Width,finder.Height)){finder.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));shot.Save(System.IO.Path.ChangeExtension(args[0],".wordfinder.png"));}
    var originalResult=finderResults.Items.Cast<ListViewItem>().FirstOrDefault(x=>!((WordFinderHit)x.Tag).montage);
    if(originalResult==null)throw new Exception("WordFinder no encontró un medio original");
    int revisionBeforeListen=editor.Project.revision;
    originalResult.Selected=true;
    typeof(MainWindow).GetMethod("PreviewWordFinder",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    if(typeof(MainWindow).GetField("wordFinderPlayback",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form)==null||editor.Project.revision!=revisionBeforeListen)throw new Exception("La escucha del original no es independiente de la edición");
    typeof(MainWindow).GetMethod("StopWordFinderPreview",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    var montageResult=finderResults.Items.Cast<ListViewItem>().First(x=>((WordFinderHit)x.Tag).montage);
    montageResult.Selected=true;
    typeof(MainWindow).GetMethod("NavigateWordFinder",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
    if(finder.Visible||!timeline.HasSelection)throw new Exception("WordFinder no llevó la selección al montaje");
    finder.Close();Application.DoEvents();
    Console.WriteLine("UI_CHECK WordFinder");
   }
   using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(args[0]);}
   Console.WriteLine("UI_OK "+form.Text+" "+form.Width+"x"+form.Height);
   var editorAtClose=(Editor)typeof(MainWindow).GetField("editor",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
   if(args.Length>2){
    var flags=BindingFlags.Instance|BindingFlags.NonPublic;
    string projectFile=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(args[0]),"ui-autosave-"+Store.Id()+".wordline");
    typeof(MainWindow).GetField("projectFile",flags).SetValue(form,projectFile);
    var save=typeof(MainWindow).GetMethod("SaveProject",flags);
    var autosave=typeof(MainWindow).GetMethod("AutosaveProject",flags);
    editorAtClose.Commit(p=>p.name="Rama guardada");save.Invoke(form,null);
    editorAtClose.Undo();editorAtClose.Commit(p=>p.name="Rama alternativa");
    autosave.Invoke(form,null);autosave.Invoke(form,null);
    if(Store.Load(projectFile).name!="Rama guardada"||Store.Load(projectFile+".autosave").name!="Rama alternativa"||System.IO.File.Exists(projectFile+".autosave.bak"))throw new Exception("La copia automática debe guardar la rama real y omitir escrituras repetidas");
    Console.WriteLine("UI_CHECK guardado automático de una rama nueva");
   }
   typeof(MainWindow).GetField("lastSavedRevision",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(form,editorAtClose.Project.revision);
   form.Close();
  }
 }
}
