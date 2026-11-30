using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed partial class MainWindow {
  Project effectPreviewProject;
  Form effectInspector;
  TreeView effectTree;
  readonly ImageList effectIcons=new ImageList{ImageSize=new Size(16,16),ColorDepth=ColorDepth.Depth32Bit};
  TextBox effectSearch;

  void InitializeEffectsSidebar(TableLayoutPanel sidebarLayout){
   var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,SplitterWidth=6,BackColor=panel,Panel1MinSize=60,Panel2MinSize=110};
   sidebarLayout.Controls.Add(split,0,3);split.Panel1.Controls.Add(mediaList);
   var area=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,BackColor=side};
   area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   area.RowStyles.Add(new RowStyle(SizeType.Absolute,27));area.RowStyles.Add(new RowStyle(SizeType.Absolute,30));area.RowStyles.Add(new RowStyle(SizeType.Percent,100));area.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
   split.Panel2.Controls.Add(area);
   var heading=Label("EFECTOS DE AUDIO",9,FontStyle.Bold,muted);heading.Dock=DockStyle.Fill;area.Controls.Add(heading,0,0);
   effectSearch=new TextBox{Dock=DockStyle.Fill,BackColor=panel,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,Font=new Font("Segoe UI",9)};effectSearch.TextChanged+=(s,e)=>FillEffects();area.Controls.Add(effectSearch,0,1);
   effectTree=new TreeView{Dock=DockStyle.Fill,BackColor=side,ForeColor=ink,BorderStyle=BorderStyle.None,ShowLines=false,ShowPlusMinus=true,HideSelection=false,ShowNodeToolTips=true,FullRowSelect=true,ItemHeight=24,Font=new Font("Segoe UI",9)};
   var folder=new Bitmap(16,16);using(var g=Graphics.FromImage(folder)){
    g.Clear(Color.Transparent);using(var tab=new SolidBrush(Color.FromArgb(115,168,202)))using(var face=new SolidBrush(Color.FromArgb(134,196,239))){g.FillRectangle(tab,1,3,7,4);g.FillRectangle(face,1,6,14,8);}effectIcons.Images.Add("folder",folder);
   }
   var effectIcon=new Bitmap(16,16);using(var g=Graphics.FromImage(effectIcon)){
    g.Clear(Color.Transparent);using(var line=new Pen(Color.FromArgb(132,196,239),2)){
     g.DrawLine(line,2,11,5,11);g.DrawLine(line,5,5,8,5);g.DrawLine(line,8,9,14,9);g.DrawEllipse(line,4,9,3,3);g.DrawEllipse(line,7,3,3,3);
    }effectIcons.Images.Add("effect",effectIcon);
   }
   effectTree.ImageList=effectIcons;
   effectTree.NodeMouseDoubleClick+=(s,e)=>{if(e.Node.Tag!=null)Safe(()=>OpenEffectInspector(Convert.ToString(e.Node.Tag)));};
   area.Controls.Add(effectTree,0,2);
   var applied=Button("Efectos aplicados…",OpenAppliedEffects,175);applied.Dock=DockStyle.Fill;applied.BackColor=panel;area.Controls.Add(applied,0,3);
   bool sized=false;split.Layout+=(s,e)=>{if(sized||split.Height<180)return;sized=true;split.SplitterDistance=Math.Max(60,Math.Min(split.Height-116,(int)(split.Height*.43)));};
   FillEffects();
  }
  void FillEffects(){
   if(effectTree==null)return;
   string query=effectSearch==null?"":effectSearch.Text.Trim();effectTree.BeginUpdate();effectTree.Nodes.Clear();
   foreach(var group in AudioEffects.Catalog.Where(x=>query.Length==0||x.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||x.Category.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||x.Description.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).GroupBy(x=>x.Category)){
    var category=effectTree.Nodes.Add(group.Key);category.ForeColor=accent;category.ImageKey="folder";category.SelectedImageKey="folder";
    foreach(var definition in group){var node=category.Nodes.Add(definition.Title);node.Tag=definition.Kind;node.ToolTipText=definition.Description;node.ImageKey="effect";node.SelectedImageKey="effect";}
    if(query.Length>0)category.Expand();
   }
   effectTree.EndUpdate();
  }
  void OpenEffectInspector(string kind){
   if(!EditingAvailable())return;
   if(!timeline.HasSelection){status.Text="Selecciona un tramo de audio antes de abrir un efecto";return;}
   var definition=AudioEffects.Find(kind);if(definition==null)return;
   if(effectInspector!=null&&!effectInspector.IsDisposed)effectInspector.Close();
   if(kind=="multiband"){OpenMultibandInspector(definition);return;}
   double start=timeline.SelectionStart,end=timeline.SelectionEnd;string projectId=editor.Project.id;
   var effect=AudioEffects.Create(kind);
   bool profile=kind=="denoise-profile",profileReady=!profile;
   var noiseCancel=new CancellationTokenSource();
   var dialog=new Form{Text=definition.Title+" · Wordline",Icon=Icon,FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,ClientSize=new Size(392,176+definition.Settings.Length*42+(profile?112:0)),BackColor=side,ForeColor=ink,Font=Font,ShowInTaskbar=false,TopMost=false};
   dialog.Location=new Point(Math.Max(0,Right-dialog.Width-24),Math.Max(0,Top+96));effectInspector=dialog;
   var caption=Label(definition.Description,9,FontStyle.Regular,muted);caption.SetBounds(14,10,364,38);dialog.Controls.Add(caption);
   int y=54;Button playAll=null,listen=null,apply=null;
   Action updatePreview=()=>{if(profileReady&&effectPreviewProject!=null&&effectInspector==dialog&&!dialog.IsDisposed)Safe(()=>StartEffectPreview(start,end,effect,true));};
   foreach(var setting in definition.Settings){
    var current=setting;
    var label=Label(setting.Label+" ("+setting.Unit+")",9,FontStyle.Regular,ink);label.SetBounds(14,y,204,30);dialog.Controls.Add(label);
    var value=new NumericUpDown{Left=220,Top=y,Width=155,Height=27,DecimalPlaces=kind=="pitch-shift"?0:2,Minimum=(decimal)setting.Minimum,Maximum=(decimal)setting.Maximum,Value=(decimal)setting.Default,Increment=kind=="pitch-shift"?1M:setting.Maximum-setting.Minimum<=5?.01M:setting.Maximum-setting.Minimum<=100?.1M:1M,BackColor=panel,ForeColor=ink};
    value.ValueChanged+=(s,e)=>{effect.values[current.Key]=(double)value.Value;updatePreview();};dialog.Controls.Add(value);y+=42;
   }
   if(profile){
    var graph=new Panel{Left=14,Top=y,Width=362,Height=67,BackColor=panel};dialog.Controls.Add(graph);
    graph.Paint+=(s,e)=>{
     e.Graphics.Clear(panel);using(var pen=new Pen(accent,2))using(var grid=new Pen(Color.FromArgb(55,75,91),1)){
      for(int line=1;line<4;line++)e.Graphics.DrawLine(grid,0,line*graph.Height/4,graph.Width,line*graph.Height/4);
      for(int i=0;i<15;i++){double level=effect.values["band"+i];float x=(i+.5f)*graph.Width/15f;float height=(float)((level+80)/60*(graph.Height-23));e.Graphics.DrawLine(pen,x,graph.Height-19,x,graph.Height-19-height);}
     }
     using(var small=new Font("Segoe UI",7)){
      TextRenderer.DrawText(e.Graphics,"GRAVES",small,new Rectangle(5,graph.Height-16,95,14),muted);
      TextRenderer.DrawText(e.Graphics,"MEDIOS",small,new Rectangle(graph.Width/2-35,graph.Height-16,95,14),muted);
      TextRenderer.DrawText(e.Graphics,"AGUDOS",small,new Rectangle(graph.Width-78,graph.Height-16,75,14),muted);
     }
    };
    var take=Button("Tomar huella de la selección actual",()=>{},267);take.SetBounds(14,y+73,267,30);dialog.Controls.Add(take);
    var hint=Label("0,2–3 s de ruido",8,FontStyle.Regular,muted);hint.SetBounds(286,y+76,90,25);dialog.Controls.Add(hint);
    take.Click+=async (s,e)=>{
     if(!timeline.HasSelection){status.Text="Selecciona un tramo que contenga solo ruido y vuelve a tomar la huella";return;}
     double sampleStart=timeline.SelectionStart,sampleEnd=timeline.SelectionEnd;take.Enabled=false;take.Text="Midiendo huella…";
     try{
      var snapshot=Store.Copy(editor.Project);
      double[] bands=await Task.Run(()=>AudioNoiseProfile.Measure(snapshot,sampleStart,sampleEnd,noiseCancel.Token));
      if(dialog.IsDisposed||projectId!=editor.Project.id)return;
      for(int i=0;i<15;i++)effect.values["band"+i]=bands[i];profileReady=true;playAll.Enabled=listen.Enabled=apply.Enabled=true;graph.Invalidate();status.Text="Huella de ruido tomada; vuelve a escuchar antes de aplicar";updatePreview();
     }catch(OperationCanceledException){}catch(Exception error){if(!dialog.IsDisposed)MessageBox.Show(dialog,error.Message,"Huella de ruido",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
     finally{if(!dialog.IsDisposed){take.Enabled=true;take.Text="Volver a tomar huella";}}
    };
    y+=112;
   }
   var power=new CheckBox{Text="Efecto activado · comparar original",Left=14,Top=y+2,Width=340,Height=25,Checked=true,ForeColor=ink,BackColor=side};
   power.CheckedChanged+=(s,e)=>{effect.enabled=power.Checked;updatePreview();};dialog.Controls.Add(power);y+=37;
   playAll=Button("▶",()=>StartEffectPreview(start,end,effect,false),44);playAll.SetBounds(14,y,44,31);playAll.Font=new Font("Segoe UI Symbol",13,FontStyle.Bold);dialog.Controls.Add(playAll);
   listen=Button("Solo tramo",()=>StartEffectPreview(start,end,effect,true),143);listen.SetBounds(64,y,143,31);dialog.Controls.Add(listen);
   var previewHints=new ToolTip();previewHints.SetToolTip(playAll,"Reproducir en contexto desde el lector hasta el final, con este efecto provisional");previewHints.SetToolTip(listen,"Escuchar solamente el tramo afectado por este efecto");
   if(profile){playAll.Enabled=false;listen.Enabled=false;}
   apply=Button("Aplicar",()=>{
    if(projectId!=editor.Project.id)throw new Exception("El proyecto cambió; vuelve a seleccionar el tramo.");
    if(!profileReady)throw new Exception("Toma una huella de ruido antes de aplicar este efecto.");
    if(!EditingAvailable())return;
    StopPlayback();effectPreviewProject=null;WaveformEditing.ApplyEffect(editor,start,end,effect);timeline.RefreshProject();status.Text=definition.Title+" aplicado al tramo seleccionado";dialog.Close();
   },78);apply.SetBounds(213,y,78,31);apply.BackColor=accent;apply.ForeColor=bg;dialog.Controls.Add(apply);
   var cancel=Button("Cerrar",()=>dialog.Close(),80);cancel.SetBounds(297,y,80,31);dialog.Controls.Add(cancel);
   if(profile)apply.Enabled=false;
   dialog.FormClosed+=(s,e)=>{noiseCancel.Cancel();noiseCancel.Dispose();previewHints.Dispose();if(effectInspector==dialog){if(effectPreviewProject!=null)StopPlayback();effectPreviewProject=null;effectInspector=null;}};
   dialog.Show(this);
  }
  void OpenMultibandInspector(EffectDefinition definition){
   double start=timeline.SelectionStart,end=timeline.SelectionEnd;string projectId=editor.Project.id;
   var effect=AudioEffects.Create("multiband");
   var dialog=new Form{Text="Compresor multibanda · Wordline",Icon=Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(760,620),MinimumSize=new Size(680,540),BackColor=side,ForeColor=ink,Font=Font,ShowInTaskbar=false};effectInspector=dialog;
   var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=side};dialog.Controls.Add(body);
   var footer=new Panel{Dock=DockStyle.Bottom,Height=84,BackColor=side};dialog.Controls.Add(footer);
   var presetLabel=Label("AJUSTE INICIAL",9,FontStyle.Bold,muted);presetLabel.SetBounds(14,9,130,24);body.Controls.Add(presetLabel);
   var presets=new ComboBox{Left=145,Top=8,Width=230,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=panel,ForeColor=ink};presets.Items.AddRange(new object[]{"Equilibrado","Mejorar bajos · Wordline","Dar claridad a la voz · Wordline","Compresión suave · Wordline"});presets.SelectedIndex=0;body.Controls.Add(presets);
   var note=Label("Presets de Wordline · compara antes de aplicar",9,FontStyle.Regular,muted);note.SetBounds(385,8,350,28);body.Controls.Add(note);
   var graph=new Panel{Left=14,Top=48,Width=714,Height=133,BackColor=panel};body.Controls.Add(graph);
   graph.Paint+=(s,e)=>{
    e.Graphics.Clear(panel);double[] boundaries={20,effect.values["cross1"],effect.values["cross2"],effect.values["cross3"],22000};
    var colors=new[]{Color.FromArgb(74,141,202),Color.FromArgb(92,171,196),Color.FromArgb(143,178,210),Color.FromArgb(189,169,214)};
    Func<double,float> x=f=>(float)(14+Math.Log(f/20)/Math.Log(22000.0/20)*(graph.Width-28));
    using(var zero=new Pen(Color.FromArgb(95,130,152),1))e.Graphics.DrawLine(zero,12,67,graph.Width-12,67);
    for(int i=0;i<4;i++){
     float left=x(boundaries[i]),right=x(boundaries[i+1]);float gain=(float)effect.values["gain"+i];bool enabled=effect.values["bypass"+i]>=.5;
     using(var fill=new SolidBrush(Color.FromArgb(enabled?74:24,colors[i])))e.Graphics.FillRectangle(fill,left,12,right-left,108);
     using(var line=new Pen(enabled?colors[i]:muted,3))e.Graphics.DrawLine(line,left,67-gain*4,right,67-gain*4);
     using(var small=new Font("Segoe UI",8))TextRenderer.DrawText(e.Graphics,new[]{"GRAVES","BAJOS MEDIOS","MEDIOS ALTOS","AGUDOS"}[i],small,new Rectangle((int)left+3,100,Math.Max(20,(int)(right-left-3)),18),ink,TextFormatFlags.EndEllipsis);
     if(i>0)using(var cross=new Pen(Color.FromArgb(160,193,215),1))e.Graphics.DrawLine(cross,left,8,left,120);
    }
    using(var small=new Font("Segoe UI",7)){TextRenderer.DrawText(e.Graphics,"+12",small,new Rectangle(2,9,33,15),muted);TextRenderer.DrawText(e.Graphics,"0 dB",small,new Rectangle(2,65,36,15),muted);}
   };
   var controls=new Dictionary<string,NumericUpDown>();bool loading=false;
   Action changed=()=>{graph.Invalidate();if(!loading&&effectPreviewProject!=null&&effectInspector==dialog&&!dialog.IsDisposed)Safe(()=>StartEffectPreview(start,end,effect,true));};
   string[] names={"Graves","Bajos medios","Medios altos","Agudos"};
   for(int i=0;i<3;i++){
    string key="cross"+(i+1);var setting=definition.Settings.First(x=>x.Key==key);
    int left=14+i*240;var label=Label(new[]{"Cruce 1 (Hz)","Cruce 2 (Hz)","Cruce 3 (Hz)"}[i],9,FontStyle.Regular,ink);label.SetBounds(left,190,112,29);body.Controls.Add(label);
    var input=new NumericUpDown{Left=125+i*240,Top=190,Width=105,Minimum=(decimal)setting.Minimum,Maximum=(decimal)setting.Maximum,Value=(decimal)setting.Default,Increment=10,BackColor=panel,ForeColor=ink};
    input.ValueChanged+=(s,e)=>{effect.values[key]=(double)input.Value;changed();};controls[key]=input;body.Controls.Add(input);
   }
   for(int i=0;i<4;i++){
    int band=i,left=14+i*180;var heading=Label(names[i],10,FontStyle.Bold,accent);heading.SetBounds(left,231,169,26);body.Controls.Add(heading);
    var active=new CheckBox{Text="Banda activa",Left=left,Top=259,Width=166,Height=26,Checked=true,ForeColor=ink,BackColor=side};
    active.CheckedChanged+=(s,e)=>{effect.values["bypass"+band]=active.Checked?1:0;changed();};body.Controls.Add(active);
    string[] keys={"threshold","ratio","gain","attack","release"};string[] labels={"Umbral dB","Relación ×","Ganancia dB","Ataque ms","Liberación ms"};
    for(int row=0;row<keys.Length;row++){
     string key=keys[row]+i;var setting=definition.Settings.First(x=>x.Key==key);int y=291+row*40;
     var label=Label(labels[row],9,FontStyle.Regular,ink);label.SetBounds(left,y,87,27);body.Controls.Add(label);
     var input=new NumericUpDown{Left=left+88,Top=y,Width=78,Height=27,DecimalPlaces=key.StartsWith("ratio")?2:0,Minimum=(decimal)setting.Minimum,Maximum=(decimal)setting.Maximum,Value=(decimal)setting.Default,Increment=key.StartsWith("ratio")?.1M:1M,BackColor=panel,ForeColor=ink};
     input.ValueChanged+=(s,e)=>{effect.values[key]=(double)input.Value;changed();};controls[key]=input;body.Controls.Add(input);
    }
   }
   var outputLabel=Label("Salida general dB",9,FontStyle.Regular,ink);outputLabel.SetBounds(14,500,139,29);body.Controls.Add(outputLabel);
   var output=new NumericUpDown{Left=155,Top=500,Width=78,Minimum=-12,Maximum=6,Value=0,BackColor=panel,ForeColor=ink};output.ValueChanged+=(s,e)=>{effect.values["output"]=(double)output.Value;changed();};controls["output"]=output;body.Controls.Add(output);
   presets.SelectedIndexChanged+=(s,e)=>{
    loading=true;try{
     var defaults=AudioEffects.Create("multiband").values;
     foreach(var pair in defaults)effect.values[pair.Key]=pair.Value;
     if(presets.SelectedIndex==1){effect.values["gain0"]=4;effect.values["gain1"]=1;effect.values["threshold0"]=-25;effect.values["ratio0"]=1.5;}
     if(presets.SelectedIndex==2){effect.values["gain0"]=-2;effect.values["gain2"]=2;effect.values["gain3"]=1;effect.values["cross2"]=1500;}
     if(presets.SelectedIndex==3)for(int band=0;band<4;band++){effect.values["ratio"+band]=1.5;effect.values["threshold"+band]=-14;}
     foreach(var pair in controls)pair.Value.Value=(decimal)effect.values[pair.Key];
     foreach(var check in body.Controls.OfType<CheckBox>()){int index=Array.FindIndex(names,n=>check.Left==14+Array.IndexOf(names,n)*180);if(index>=0)check.Checked=effect.values["bypass"+index]>=.5;}
    }finally{loading=false;changed();}
   };
   var power=new CheckBox{Text="Efecto activado · comparar original",Left=14,Top=8,Width=320,Height=25,Checked=true,ForeColor=ink,BackColor=side};power.CheckedChanged+=(s,e)=>{effect.enabled=power.Checked;changed();};footer.Controls.Add(power);
   var play=Button("▶",()=>StartEffectPreview(start,end,effect,false),45);play.SetBounds(14,42,45,32);footer.Controls.Add(play);
   var listen=Button("Solo tramo",()=>StartEffectPreview(start,end,effect,true),135);listen.SetBounds(64,42,135,32);footer.Controls.Add(listen);
   var apply=Button("Aplicar",()=>{if(projectId!=editor.Project.id)throw new Exception("El proyecto cambió; selecciona de nuevo.");if(effect.values["cross1"]>=effect.values["cross2"]||effect.values["cross2"]>=effect.values["cross3"])throw new Exception("Los cruces deben ir de graves a agudos.");if(!EditingAvailable())return;StopPlayback();effectPreviewProject=null;WaveformEditing.ApplyEffect(editor,start,end,effect);timeline.RefreshProject();status.Text="Compresor multibanda aplicado al tramo";dialog.Close();},86);apply.SetBounds(555,42,86,32);apply.BackColor=accent;apply.ForeColor=bg;footer.Controls.Add(apply);
   var close=Button("Cerrar",()=>dialog.Close(),86);close.SetBounds(646,42,86,32);footer.Controls.Add(close);
   dialog.FormClosed+=(s,e)=>{if(effectInspector==dialog){if(effectPreviewProject!=null)StopPlayback();effectPreviewProject=null;effectInspector=null;}};
   dialog.Show(this);
  }
  void StartEffectPreview(double start,double end,AudioEffect effect,bool onlySelection){
   if(!EditingAvailable())return;
   StopPlayback();var scratch=new Editor();scratch.Reset(Store.Copy(editor.Project));WaveformEditing.ApplyEffect(scratch,start,end,effect);
   effectPreviewProject=scratch.Project;double from=onlySelection?start:Math.Min(timeline.Playhead,Math.Max(0,editor.Project.Active.Length-.001));playbackTo=onlySelection?end:editor.Project.Active.Length;
   timeline.Playhead=from;playback=new AudioPlayback(Store.Copy(effectPreviewProject),from,playbackTo,playbackSpeed);playbackTimer.Start();playButton.Text="Ⅱ";status.Text=effect.enabled?(onlySelection?"Escuchando solo el tramo afectado":"Preescuchando en contexto · puedes ajustar el efecto"):"Comparando con el audio original";
  }
  void OpenAppliedEffects(){
   if(!timeline.HasSelection){status.Text="Selecciona un tramo para ver sus efectos";return;}
   double start=timeline.SelectionStart,end=timeline.SelectionEnd;
   var entries=editor.Project.Active.clips.Where(c=>c.End>start&&c.timeline_start.Seconds<end).SelectMany(c=>c.effects).GroupBy(e=>e.id).Select(g=>g.First()).ToList();
   if(entries.Count==0){status.Text="La selección no tiene efectos aplicados";return;}
   var dialog=new Form{Text="Efectos aplicados · Wordline",Icon=Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(390,310),BackColor=side,ForeColor=ink,Font=Font,FormBorderStyle=FormBorderStyle.FixedToolWindow,ShowInTaskbar=false};
   var list=new ListBox{Left=12,Top=12,Width=366,Height=228,BackColor=panel,ForeColor=ink,BorderStyle=BorderStyle.None};dialog.Controls.Add(list);
   Action fill=()=>{list.Items.Clear();foreach(var effect in entries.Where(x=>editor.Project.Active.clips.Any(c=>c.effects.Any(e=>e.id==x.id)))){var definition=AudioEffects.Find(effect.kind);list.Items.Add((effect.enabled?"● ":"○ ")+(definition==null?effect.kind:definition.Title)+"   ["+effect.id.Substring(0,6)+"]");}if(list.Items.Count>0)list.SelectedIndex=0;};fill();
   Func<AudioEffect> selected=()=>{int index=list.SelectedIndex;if(index<0)return null;string text=Convert.ToString(list.Items[index]);int p=text.LastIndexOf('[');if(p<0)return null;string prefix=text.Substring(p+1,6);return entries.FirstOrDefault(x=>x.id.StartsWith(prefix,StringComparison.Ordinal));};
   var toggle=Button("Encender / apagar",()=>{var effect=selected();if(effect==null||!EditingAvailable())return;StopPlayback();WaveformEditing.SetEffectEnabled(editor,effect.id,!effect.enabled);effect.enabled=!effect.enabled;timeline.RefreshProject();fill();},155);toggle.SetBounds(12,257,155,32);dialog.Controls.Add(toggle);
   var remove=Button("Quitar efecto",()=>{var effect=selected();if(effect==null||!EditingAvailable())return;StopPlayback();WaveformEditing.RemoveEffect(editor,effect.id);timeline.RefreshProject();fill();if(list.Items.Count==0)dialog.Close();},135);remove.SetBounds(181,257,135,32);dialog.Controls.Add(remove);
   dialog.Show(this);
  }
 }
}
