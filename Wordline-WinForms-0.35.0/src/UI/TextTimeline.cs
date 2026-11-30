using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed class TextTimeline:Control {
  public Editor Editor;
  public AudioTimeline Audio;
  public Action<double,double> SelectRange;
  public Action Changed;
  public Action<string> EditWord;
  public Action<string> RemoveWord;
  public Action<string> ReanalyzeWord;
  public Action CreateAtSelection,ReanalyzeSelection;
  public Func<bool> CanEdit;
  int renderedRevision=-1;string renderedProject;List<TranscriptWord> words=new List<TranscriptWord>();
  readonly Color background=Color.FromArgb(21,32,42),box=Color.FromArgb(34,55,70),ink=Color.FromArgb(232,239,247),muted=Color.FromArgb(145,181,220);
  readonly ContextMenuStrip menu=new ContextMenuStrip();
  TranscriptWord target;int gesture;double anchor,dragStart,dragEnd;Point down;bool moved;
  public string SelectedWordId{get{RefreshWords();return target!=null&&words.Any(w=>w.id==target.id)?target.id:null;}}
  public TextTimeline(){DoubleBuffered=true;BackColor=background;ForeColor=ink;Font=new Font("Segoe UI",9);Cursor=Cursors.Hand;
   SetStyle(ControlStyles.Selectable,true);TabStop=true;
   menu.Items.Add("Corregir texto…",null,(s,e)=>{if(target!=null&&EditWord!=null)EditWord(target.id);});
   menu.Items.Add("Eliminar solo texto",null,(s,e)=>{if(target!=null&&RemoveWord!=null)RemoveWord(target.id);});
   menu.Items.Add("Reanalizar este segmento",null,(s,e)=>{if(target!=null&&ReanalyzeWord!=null)ReanalyzeWord(target.id);});
   menu.Items.Add("Dividir aquí",null,(s,e)=>Apply(()=>TranscriptStore.SplitWord(Editor,target.id,anchor)));
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("Crear texto en el hueco seleccionado…",null,(s,e)=>{if(CreateAtSelection!=null)CreateAtSelection();});
   menu.Items.Add("Reanalizar hueco seleccionado",null,(s,e)=>{if(ReanalyzeSelection!=null)ReanalyzeSelection();});
   ContextMenuStrip=menu;
  }
  void Apply(Action action){if(CanEdit!=null&&!CanEdit())return;try{action();if(Changed!=null)Changed();Invalidate();}catch(Exception ex){MessageBox.Show(FindForm(),ex.Message,"Texto en tiempo",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  void RefreshWords(){if(Editor==null||Editor.Project==null)return;if(renderedRevision==Editor.Project.revision&&renderedProject==Editor.Project.id)return;words=TranscriptStore.Read(Editor.Project).words;renderedRevision=Editor.Project.revision;renderedProject=Editor.Project.id;}
  TranscriptWord Hit(int x){if(Audio==null)return null;double at=Audio.TimeAt(x);return words.FirstOrDefault(w=>w.start/48000.0<=at&&w.end/48000.0>=at);}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.Clear(background);
   TextRenderer.DrawText(g,"TEXTO EN TIEMPO · clic: seleccionar · doble clic: audio · Ctrl+clic/F2: corregir · Supr: quitar texto",Font,new Rectangle(16,5,Width-24,19),muted,TextFormatFlags.EndEllipsis);
   if(Editor==null||Audio==null||Editor.Project==null)return;RefreshWords();
   foreach(var word in words){
    double begin=gesture>0&&moved&&target!=null&&word.id==target.id?dragStart:word.start/48000.0;
    double end=gesture>0&&moved&&target!=null&&word.id==target.id?dragEnd:word.end/48000.0;
    float x=Audio.X(begin),right=Audio.X(end);if(right<16||x>Width)continue;
    x=Math.Max(16,x);right=Math.Min(Width,right);if(right<=x)continue;
    var rect=new RectangleF(x,29,Math.Max(1,right-x-2),Math.Max(22,Height-36));
    bool selected=Audio.HasSelection&&begin<Audio.SelectionEnd&&end>Audio.SelectionStart;
    bool active=Audio.Playhead>=word.start/48000.0&&Audio.Playhead<word.end/48000.0;
    bool textSelected=Focused&&target!=null&&target.id==word.id;
    Color stroke=word.timing_uncertain?Color.FromArgb(255,184,99):textSelected||active?Color.White:selected?Color.FromArgb(180,215,239):Color.FromArgb(77,110,133);
    using(var fill=new SolidBrush(textSelected?Color.FromArgb(90,124,148):active?Color.FromArgb(75,111,137):selected?Color.FromArgb(60,88,109):box))g.FillRectangle(fill,rect);
    using(var border=new Pen(stroke,textSelected||active||selected||word.timing_uncertain?2:1))g.DrawRectangle(border,rect.X,rect.Y,rect.Width,rect.Height);
    if(rect.Width>=24)TextRenderer.DrawText(g,word.text,Font,Rectangle.Round(rect),ink,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
   }
   float play=Audio.X(Audio.Playhead);if(play>=16&&play<=Width)using(var line=new Pen(Color.FromArgb(255,217,127),1))g.DrawLine(line,play,26,play,Height);
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);if(Audio==null||Editor==null)return;RefreshWords();
   Focus();anchor=Audio.TimeAt(e.X);target=Hit(e.X);down=e.Location;moved=false;dragStart=target==null?anchor:target.start/48000.0;dragEnd=target==null?anchor:target.end/48000.0;Invalidate();
   if(e.Button==MouseButtons.Right)return;
   if(e.Button!=MouseButtons.Left)return;
   if(target!=null&&(ModifierKeys&Keys.Control)!=0){gesture=0;if(EditWord!=null)EditWord(target.id);return;}
   if(target==null){
    double length=Editor.Project.Active.Length;
    double previous=words.Where(w=>w.end/48000.0<=anchor).Select(w=>w.end/48000.0).DefaultIfEmpty(0).Max();
    double next=words.Where(w=>w.start/48000.0>=anchor).Select(w=>w.start/48000.0).DefaultIfEmpty(length).Min();
    if(SelectRange!=null&&next>previous)SelectRange(previous,next);
    gesture=4;Capture=true;return;
   }
   float left=Audio.X(dragStart),right=Audio.X(dragEnd);
   gesture=Math.Abs(e.X-left)<=6?2:Math.Abs(e.X-right)<=6?3:1;Capture=true;
   Audio.ClearSelection();
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);if(Audio==null)return;
   if(gesture==0){RefreshWords();var word=Hit(e.X);if(word==null){Cursor=Cursors.IBeam;return;}Cursor=Math.Abs(e.X-Audio.X(word.start/48000.0))<=6||Math.Abs(e.X-Audio.X(word.end/48000.0))<=6?Cursors.SizeWE:Cursors.SizeAll;return;}
   if(Math.Abs(e.X-down.X)>3)moved=true;if(!moved)return;
   if(gesture>=1&&gesture<=3&&target!=null&&SelectRange!=null&&Audio.HasSelection==false)SelectRange(dragStart,dragEnd);
   double at=Audio.TimeAt(e.X),length=Editor.Project.Active.Length;
   if(gesture==4){
    double previous=words.Where(w=>w.end/48000.0<=anchor).Select(w=>w.end/48000.0).DefaultIfEmpty(0).Max();
    double next=words.Where(w=>w.start/48000.0>=anchor).Select(w=>w.start/48000.0).DefaultIfEmpty(length).Min();
    if(SelectRange!=null)SelectRange(anchor,Math.Max(previous,Math.Min(next,at)));return;
   }
   if(target==null)return;
   double originalStart=target.start/48000.0,originalEnd=target.end/48000.0;
   if(gesture==1){double duration=originalEnd-originalStart;dragStart=Math.Max(0,Math.Min(length-duration,originalStart+at-anchor));dragEnd=dragStart+duration;}
   else if(gesture==2)dragStart=Math.Max(0,Math.Min(dragEnd-1.0/48000,at));
   else dragEnd=Math.Min(length,Math.Max(dragStart+1.0/48000,at));
   if((ModifierKeys&Keys.Alt)==0){
    double previous=words.Where(w=>w.id!=target.id&&w.end/48000.0<=originalStart).Select(w=>w.end/48000.0).DefaultIfEmpty(0).Max();
    double next=words.Where(w=>w.id!=target.id&&w.start/48000.0>=originalEnd).Select(w=>w.start/48000.0).DefaultIfEmpty(length).Min();
    if(gesture==1){double duration=dragEnd-dragStart;dragStart=Math.Max(previous,Math.Min(next-duration,dragStart));dragEnd=dragStart+duration;}
    else if(gesture==2)dragStart=Math.Max(previous,dragStart);
    else dragEnd=Math.Min(next,dragEnd);
   }
   if(SelectRange!=null)SelectRange(dragStart,dragEnd);
   Invalidate();
  }
  protected override void OnMouseUp(MouseEventArgs e){
   base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;
   int finished=gesture;gesture=0;Capture=false;
   if(finished>=1&&finished<=3&&moved&&target!=null){string id=target.id;double a=dragStart,b=dragEnd;bool overwrite=(ModifierKeys&Keys.Alt)!=0;Apply(()=>TranscriptStore.PlaceWord(Editor,id,a,b,overwrite));if(SelectRange!=null)SelectRange(a,b);}
   // The gap selection was already clamped to its neighboring segments while dragging.
   Invalidate();
  }
  protected override void OnDoubleClick(EventArgs e){base.OnDoubleClick(e);if(target!=null&&SelectRange!=null)SelectRange(target.start/48000.0,target.end/48000.0);Invalidate();}
 }
}
