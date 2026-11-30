using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Wordline.Editing;
using Wordline;

class InteractionCheckpoint {
 static int passed;
 static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);passed++;}
 static void Mouse(Control control,string method,int x,int y){var info=control.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic);info.Invoke(control,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});}
 [STAThread]static void Main(string[] args){
  Application.EnableVisualStyles();Tools.Root=Path.GetFullPath(args[0]);
  var viewport=new TimelineViewport();viewport.Fit(7200,1000,16,24,2,.001,300);
  Check(viewport.Zoom<5&&viewport.Scroll==0,"ajustar todo incluye una sesión larga");
  viewport.ZoomAt(7000,500,10,.001,12000,7200,984);
  viewport.Pan(10000000,7200,984);
  Check(viewport.Scroll<=viewport.MaximumScroll(7200,984)&&viewport.Scroll>0,"la navegación se detiene al final real");
  viewport.Fit(2,1000,16,24,2,.001,300);viewport.Pan(100000,2,984);
  Check(viewport.Scroll==0,"no se navega fuera de un audio que cabe completo");
  double fit=TimelineViewport.FitScale(2,1000,16,24,2,.001,300);
  viewport.ZoomAt(1,500,.000001,fit,3000,2,984);
  Check(Math.Abs(viewport.Zoom-fit)<.000001&&viewport.Scroll==0,"Ctrl+rueda no aleja más allá de ajustar vista");
  viewport.ZoomAt(1,500,1000000,fit,3000,2,984);
  Check(viewport.Zoom<=3000&&viewport.Scroll<=viewport.MaximumScroll(2,984),"Ctrl+rueda no amplía indefinidamente");
  Check(InteractionMath.RecordWithinSelection(.8,.5,1.2)&&!InteractionMath.RecordWithinSelection(1.2,.5,1.2)&&!InteractionMath.RecordWithinSelection(.2,.5,1.2),"grabar dentro de selección se limita al tramo restante");
  Check(Math.Abs(InteractionMath.RecordedReplacementEnd(.8,1.2,.2)-1.0)<.00001&&Math.Abs(InteractionMath.RecordedReplacementEnd(.8,1.2,.8)-1.2)<.00001,"detener antes conserva el audio restante y llegar al final no lo sobrepasa");
  var asset=AudioMedia.Inspect(args[1],CancellationToken.None);
  var partial=new Editor();partial.Reset(Store.NewAudio());WaveformEditing.Insert(partial,asset,0);
  var replacement=WaveformEditing.CopyRange(partial.Project,0,.2);
  WaveformEditing.Paste(partial,replacement,.8,InteractionMath.RecordedReplacementEnd(.8,1.2,replacement.Length));
  Check(Math.Abs(partial.Project.Active.Length-2)<.001&&partial.Project.Active.clips.Any(c=>Math.Abs(c.timeline_start.Seconds-1.0)<.001),"regrabación parcial conserva el resto del audio original");
  var editor=new Editor();editor.Reset(Store.NewAudio());WaveformEditing.Insert(editor,asset,0);
  using(var form=new Form{Width=1000,Height=300,ShowInTaskbar=false,Opacity=0})using(var timeline=new AudioTimeline{Dock=DockStyle.Fill,Editor=editor,Zoom=200}){
   form.Controls.Add(timeline);form.Show();Application.DoEvents();
   MarkerStore.Add(editor,.7,"Prueba");
   Check(timeline.MarkerAt((int)timeline.X(.7),20)!=null&&timeline.MarkerAt((int)timeline.X(.7),80)==null,"menú propio del marcador solo en su cabecera");
   timeline.BeginRecordingPreview(.8,1.2);timeline.AppendRecordingPeaks(new float[20],.2);
   Check(Math.Abs(timeline.Playhead-1.0)<.001,"la vista de regrabación sigue el material capturado sin saltar al final");
   timeline.AppendRecordingPeaks(new float[30],.5);
   Check(Math.Abs(timeline.Playhead-1.2)<.001,"la vista de regrabación no avanza más allá de la selección");
   timeline.EndRecordingPreview();
   int from=(int)timeline.X(.4),to=(int)timeline.X(1.1),y=100;
   Mouse(timeline,"OnMouseDown",from,y);Mouse(timeline,"OnMouseMove",to,y);Mouse(timeline,"OnMouseUp",to,y);
   Check(timeline.HasSelection&&Math.Abs(timeline.SelectionStart-.4)<.01&&Math.Abs(timeline.SelectionEnd-1.1)<.01,"arrastre selecciona un intervalo en la onda");
   Check(WaveformEditing.DeleteRange(editor,timeline.SelectionStart,timeline.SelectionEnd),"Supr elimina el intervalo seleccionado");
   timeline.RefreshProject();
   Check(Math.Abs(editor.Project.Active.Length-1.3)<.01,"el audio posterior se junta sin hueco");
   editor.Undo();timeline.RefreshProject();
   Check(Math.Abs(editor.Project.Active.Length-2)<.01,"deshacer recupera el intervalo eliminado");
   Mouse(timeline,"OnMouseDown",(int)timeline.X(.6),20);Mouse(timeline,"OnMouseMove",(int)timeline.X(.8),20);Mouse(timeline,"OnMouseUp",(int)timeline.X(.8),20);
   Check(Math.Abs(timeline.Playhead-.8)<.01,"lector arrastrable en regla de tiempo");
   timeline.SetSelection(.4,1.1);
   Mouse(timeline,"OnMouseDown",(int)timeline.X(1.1),y);Mouse(timeline,"OnMouseMove",(int)timeline.X(1.3),y);Mouse(timeline,"OnMouseUp",(int)timeline.X(1.3),y);
   Check(Math.Abs(timeline.SelectionEnd-1.3)<.01,"borde de selección ajusta el intervalo");
   form.Close();
  }
  var voice=new TranscriptData{engine="prueba",language="es",complete=true};
  voice.words.Add(new TranscriptWord{id=Store.Id(),text="hola",start=4800,end=14400});
  voice.words.Add(new TranscriptWord{id=Store.Id(),text="mundo",start=33600,end=43200});
  TranscriptStore.ApplyAnalysis(editor,voice,0,2,true);
  using(var form=new Form{Width=1000,Height=300,ShowInTaskbar=false,Opacity=0})using(var timeline=new AudioTimeline{Dock=DockStyle.Fill,Editor=editor,Zoom=200})using(var text=new TextTimeline{Dock=DockStyle.Top,Height=75,Editor=editor,Audio=timeline,CanEdit=()=>true}){
   text.SelectRange=(a,b)=>{timeline.SetSelection(a,b);timeline.SetPlayhead(a);};
   form.Controls.Add(timeline);form.Controls.Add(text);form.Show();Application.DoEvents();
   int gap=(int)timeline.X(.5);Mouse(text,"OnMouseDown",gap,45);Mouse(text,"OnMouseUp",gap,45);
   Check(Math.Abs(timeline.SelectionStart-.3)<.01&&Math.Abs(timeline.SelectionEnd-.7)<.01,"clic en hueco selecciona el audio entre assets");
   int middle=(int)timeline.X(.2);Mouse(text,"OnMouseDown",middle,45);Mouse(text,"OnMouseUp",middle,45);
   Check(text.SelectedWordId==TranscriptStore.Read(editor.Project).words[0].id&&!timeline.HasSelection,"clic en asset selecciona solo texto");
   Mouse(text,"OnDoubleClick",middle,45);
   Check(Math.Abs(timeline.SelectionStart-.1)<.01&&Math.Abs(timeline.SelectionEnd-.3)<.01,"doble clic en asset selecciona el tramo de audio");
   int edge=(int)timeline.X(.3),extended=(int)timeline.X(.4);Mouse(text,"OnMouseDown",edge,45);Mouse(text,"OnMouseMove",extended,45);
   Check(Math.Abs(timeline.SelectionStart-.1)<.01&&Math.Abs(timeline.SelectionEnd-.4)<.01,"selección de audio sigue borde del asset en tiempo real");
   Mouse(text,"OnMouseUp",extended,45);
   Check(Math.Abs(TranscriptStore.Read(editor.Project).words[0].end/48000.0-.4)<.01&&!TranscriptStore.Read(editor.Project).words[0].timing_uncertain,"ajuste manual se guarda sin aviso naranja");
   form.Close();
  }
  Console.WriteLine("PASS TOTAL "+passed);
 }
}
