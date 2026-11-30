using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed class AudioTimeline:Control {
  public Editor Editor;
  public Action<double> Seek;
  public Action Changed;
  public Action ViewChanged;
  public Action<string[],double> ImportDroppedFiles;
  public Action<string,double> PlaceProjectAsset;
  public Action<double,double,double> ApplySelectionGain;
  public readonly Dictionary<string,AudioWaveform.Shape> Waveforms=new Dictionary<string,AudioWaveform.Shape>();
  readonly List<float> recordingPeaks=new List<float>();
  int reviewRevision=-1;string reviewProject;List<ReviewSpan> reviewCache=new List<ReviewSpan>();
  bool recordingActive,recordingFollow;double recordingStart,recordingReplaceEnd,recordingDuration;
  public bool RecordingActive{get{return recordingActive;}}
  public void BeginRecordingPreview(double start,double replaceEnd){recordingPeaks.Clear();recordingStart=start;recordingReplaceEnd=replaceEnd;recordingDuration=0;recordingActive=true;recordingFollow=true;Invalidate();}
  public void AppendRecordingPeaks(float[] peaks,double duration){if(!recordingActive)return;if(peaks!=null)recordingPeaks.AddRange(peaks);recordingDuration=Math.Max(0,duration);Playhead=recordingStart+EffectiveRecordingDuration;if(recordingFollow)EnsurePlayhead();else Invalidate();}
  public void EndRecordingPreview(){recordingActive=false;recordingPeaks.Clear();recordingDuration=0;Invalidate();}
  public readonly TimelineViewport View=new TimelineViewport{Zoom=95};
  public double Playhead{get{return View.Playhead;}set{View.Playhead=value;}}
  public double Zoom{get{return View.Zoom;}set{View.Zoom=value;}}
  public double Scroll{get{return View.Scroll;}set{View.Scroll=value;View.Clamp(ContentLength,Math.Max(1,Width-LeftInset));Invalidate();}}
  public double SelectionStart{get;private set;}
  public double SelectionEnd{get;private set;}
  public bool HasSelection{get{return SelectionEnd-SelectionStart>=1.0/48000;}}
  double amplitudeZoom=1;
  public double AmplitudeZoom{get{return amplitudeZoom;}set{amplitudeZoom=Math.Max(.5,Math.Min(32,value));Invalidate();}}

  const int LeftInset=16,Ruler=38;
  int gesture;
  double anchor;
  int gainDragX;double previewGain;
  readonly Color background=Color.FromArgb(14,22,29),panel=Color.FromArgb(29,45,58),grid=Color.FromArgb(54,76,96),accent=Color.FromArgb(132,196,239),ink=Color.FromArgb(232,239,247);

  public AudioTimeline(){DoubleBuffered=true;BackColor=background;ForeColor=ink;Font=new Font("Segoe UI",9);AllowDrop=true;TabStop=true;SetStyle(ControlStyles.Selectable,true);}
  public Project Project{get{return Editor==null?null:Editor.Project;}}
  Track Track{get{return Project==null?null:Project.Active.tracks.FirstOrDefault(t=>t.kind=="audio");}}
  double EffectiveRecordingDuration{get{return recordingReplaceEnd>recordingStart?Math.Min(recordingDuration,recordingReplaceEnd-recordingStart):recordingDuration;}}
  double RecordingReplacedUntil{get{return recordingReplaceEnd>recordingStart?recordingStart+EffectiveRecordingDuration:recordingStart;}}
  double ContentLength{get{double length=Project==null?0:Project.Active.Length;return recordingActive?Math.Max(0,length+EffectiveRecordingDuration-(RecordingReplacedUntil-recordingStart)):length;}}
  public int HeaderWidth{get{return LeftInset;}}
  public double TimeAt(int x){return Math.Min(ContentLength,InteractionMath.TimeAt(x,LeftInset,Zoom,Scroll,Track));}
  public float X(double time){return (float)(LeftInset+(time-Scroll)*Zoom);}
  Rectangle GainHudBounds{
   get{
    if(!HasSelection||Width<155)return Rectangle.Empty;
    int left=(int)Math.Max(LeftInset,Math.Min(Width,X(SelectionStart)));
    int right=(int)Math.Max(LeftInset,Math.Min(Width,X(SelectionEnd)));
    int x=Math.Max(LeftInset+4,Math.Min(Width-130,(left+right)/2-62));
    return new Rectangle(x,Ruler+8,124,26);
   }
  }
  public AudioMarker MarkerAt(int x,int y){
   if(Project==null||y<0||y>Ruler||x<LeftInset)return null;
   return MarkerStore.List(Project).Where(marker=>Math.Abs(X(marker.Time)-x)<=8).OrderBy(marker=>Math.Abs(X(marker.Time)-x)).FirstOrDefault();
  }
  public void Fit(){if(Project==null)return;View.Fit(ContentLength,Width,LeftInset,24,2,.001,300);View.Clamp(ContentLength,Math.Max(1,Width-LeftInset));Invalidate();if(ViewChanged!=null)ViewChanged();}
  public void EnsurePlayhead(){View.EnsureVisible(Playhead,Math.Max(1,Width-LeftInset),ContentLength);Invalidate();if(ViewChanged!=null)ViewChanged();}
  public void SetPlayhead(double time){Playhead=Math.Max(0,Math.Min(Project==null?0:Project.Active.Length,TimeGrid.Snap(time,Track)));EnsurePlayhead();if(Seek!=null)Seek(Playhead);}
  public void SetSelection(double start,double end){
   double length=Project==null?0:Project.Active.Length;
   SelectionStart=Math.Max(0,Math.Min(length,TimeGrid.Snap(Math.Min(start,end),Track)));
   SelectionEnd=Math.Max(0,Math.Min(length,TimeGrid.Snap(Math.Max(start,end),Track)));
   Invalidate();if(Changed!=null)Changed();
  }
  public void ClearSelection(){SetSelection(Playhead,Playhead);}
  public void RefreshProject(){
   double length=Project==null?0:Project.Active.Length;
   Playhead=Math.Min(Playhead,length);
   SelectionStart=Math.Min(SelectionStart,length);
   SelectionEnd=Math.Min(SelectionEnd,length);
   View.Clamp(ContentLength,Math.Max(1,Width-LeftInset));
   Invalidate();if(Changed!=null)Changed();
  }
  protected override void OnResize(EventArgs e){base.OnResize(e);View.Clamp(ContentLength,Math.Max(1,Width-LeftInset));if(ViewChanged!=null)ViewChanged();}
  static string Stamp(double seconds,double step){var t=TimeSpan.FromSeconds(Math.Max(0,seconds));return step<1?(t.TotalHours>=1?t.ToString(@"hh\:mm\:ss\.fff"):t.ToString(@"mm\:ss\.fff")):t.TotalHours>=1?t.ToString(@"hh\:mm\:ss"):t.ToString(@"mm\:ss");}
  void DrawClipSection(Graphics g,Clip clip,Asset asset,AudioWaveform.Shape shape,double from,double until,double shift,float center,float amplitude){
   if(until<=from||shape==null||shape.Length==0)return;
   float left=X(from+shift),right=X(until+shift);if(right<LeftInset||left>Width)return;
   int first=Math.Max(LeftInset,(int)Math.Floor(left)),last=Math.Min(Width,(int)Math.Ceiling(right));double sourceLength=asset.streams[0].duration.Seconds;
   using(var peakPen=new Pen(Color.FromArgb(75,141,181),1))using(var bodyPen=new Pen(accent,1))for(int x=first;x<last;x++){
    double original=Scroll+(x-LeftInset)/Zoom-shift;
    double source=clip.source_in.Seconds+(original-clip.timeline_start.Seconds)*clip.speed.Seconds;
    double nextSource=source+clip.speed.Seconds/Zoom;
    int begin=Math.Max(0,(int)Math.Floor(source/sourceLength*shape.Length));
    int end=Math.Min(shape.Length,(int)Math.Ceiling(nextSource/sourceLength*shape.Length));
    if(begin>=shape.Length||end<=0)continue;
    end=Math.Max(begin+1,end);float peak=0,rms=0;
    for(int i=begin;i<end;i++){peak=Math.Max(peak,shape.Peak[i]);rms=Math.Max(rms,shape.Rms[i]);}
    double gain=clip.gain_db+(HasSelection&&original>=SelectionStart&&original<SelectionEnd?previewGain:0);
    float level=(float)Math.Pow(10,Math.Max(-96,Math.Min(36,gain))/20);
    float outside=Math.Max(1,Math.Min((Height-Ruler)/2f,peak*amplitude*level));
    float inside=Math.Max(1,Math.Min((Height-Ruler)/2f,rms*amplitude*level));
    g.DrawLine(peakPen,x,center-outside,x,center+outside);
    g.DrawLine(bodyPen,x,center-inside,x,center+inside);
   }
  }

  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(background);
   using(var b=new SolidBrush(panel))g.FillRectangle(b,0,0,Width,Ruler);
   using(var line=new Pen(grid)){g.DrawLine(line,0,Ruler,Width,Ruler);g.DrawLine(line,0,Ruler+(Height-Ruler)/2,Width,Ruler+(Height-Ruler)/2);}
   if(Project==null)return;
   float endX=X(ContentLength);
   using(var fill=new SolidBrush(Color.FromArgb(17,31,41)))g.FillRectangle(fill,Math.Max(LeftInset,Math.Min(Width,endX)),Ruler,Math.Max(0,Width-Math.Max(LeftInset,Math.Min(Width,endX))),Math.Max(0,Height-Ruler));
   if(endX>=LeftInset&&endX<=Width)using(var edge=new Pen(Color.FromArgb(105,140,161),1))g.DrawLine(edge,endX,Ruler,endX,Height);
   double step=Zoom>=1000?.1:Zoom>=200?.5:Zoom>=90?1:Zoom>=28?5:Zoom>=10?10:30;
   for(double t=Math.Floor(Scroll/step)*step;t<Scroll+(Width-LeftInset)/Zoom+step;t+=step){
    float x=X(t);if(x<LeftInset||x>Width)continue;
    using(var pen=new Pen(grid))g.DrawLine(pen,x,Ruler-8,x,Height);
    TextRenderer.DrawText(g,Stamp(t,step),Font,new Point((int)x+4,6),Color.FromArgb(151,177,187));
   }
   foreach(var marker in MarkerStore.List(Project)){
    float x=X(marker.Time);if(x<LeftInset||x>Width)continue;
    using(var pen=new Pen(Color.FromArgb(112,215,175),1))g.DrawLine(pen,x,Ruler,x,Height);
    using(var brush=new SolidBrush(Color.FromArgb(112,215,175)))g.FillPolygon(brush,new[]{new PointF(x-4,Ruler-8),new PointF(x+4,Ruler-8),new PointF(x,Ruler)});
    TextRenderer.DrawText(g,marker.Name,Font,new Point((int)x+5,Ruler-25),Color.FromArgb(112,215,175));
   }
   var saved=g.Save();g.SetClip(new Rectangle(LeftInset,Ruler,Math.Max(1,Width-LeftInset),Math.Max(1,Height-Ruler)));
   if(reviewRevision!=Project.revision||reviewProject!=Project.id){var transcript=TranscriptStore.Read(Project);reviewCache=transcript.reviews.Where(x=>!x.resolved).ToList();reviewRevision=Project.revision;reviewProject=Project.id;}
   foreach(var review in reviewCache){
    float left=X(review.start/48000.0),right=X(review.end/48000.0);
    if(right<LeftInset||left>Width)continue;
    float begin=Math.Max(LeftInset,left),finish=Math.Min(Width,right);
    var shade=review.label=="Posible voz"?Color.FromArgb(40,255,166,83):Color.FromArgb(36,240,196,86);
    using(var fill=new SolidBrush(shade))g.FillRectangle(fill,begin,Ruler,Math.Max(1,finish-begin),Height-Ruler);
    using(var bar=new SolidBrush(Color.FromArgb(229,169,69)))g.FillRectangle(bar,begin,Height-5,Math.Max(2,finish-begin),4);
   }
   if(HasSelection){float left=X(SelectionStart),right=X(SelectionEnd);using(var fill=new SolidBrush(Color.FromArgb(78,76,142,190)))g.FillRectangle(fill,Math.Min(left,right),Ruler,Math.Abs(right-left),Height-Ruler);}
   float center=Ruler+(Height-Ruler)/2f,amplitude=(float)(Math.Max(10,(Height-Ruler)*.42f)*AmplitudeZoom);
   foreach(var clip in Project.Active.clips.OrderBy(c=>c.timeline_start.Seconds)){
    var asset=Project.assets.Find(a=>a.id==clip.asset_id);AudioWaveform.Shape shape=null;
    if(asset==null||!Waveforms.TryGetValue(asset.id,out shape)||shape==null||shape.Length==0)continue;
    if(!recordingActive)DrawClipSection(g,clip,asset,shape,clip.timeline_start.Seconds,clip.End,0,center,amplitude);
    else{
     DrawClipSection(g,clip,asset,shape,clip.timeline_start.Seconds,Math.Min(clip.End,recordingStart),0,center,amplitude);
     DrawClipSection(g,clip,asset,shape,Math.Max(clip.timeline_start.Seconds,RecordingReplacedUntil),clip.End,EffectiveRecordingDuration-(RecordingReplacedUntil-recordingStart),center,amplitude);
    }
    if(clip.effects!=null&&clip.effects.Any(effect=>effect.enabled)){
     float left=Math.Max(LeftInset,X(clip.timeline_start.Seconds)),right=Math.Min(Width,X(clip.End));
     if(right>left){using(var mark=new SolidBrush(Color.FromArgb(112,215,175)))g.FillRectangle(mark,left,Ruler+1,right-left,4);if(right-left>25)TextRenderer.DrawText(g,"FX",Font,new Point((int)left+3,Ruler+5),Color.FromArgb(112,215,175));}
    }
   }
   if(recordingActive){
    float left=X(recordingStart),right=X(recordingStart+EffectiveRecordingDuration);
    using(var fill=new SolidBrush(Color.FromArgb(35,238,77,83)))g.FillRectangle(fill,Math.Max(LeftInset,left),Ruler,Math.Max(0,Math.Min(Width,right)-Math.Max(LeftInset,left)),Height-Ruler);
    using(var pen=new Pen(Color.FromArgb(255,95,101),1))for(int x=Math.Max(LeftInset,(int)Math.Floor(left));x<Math.Min(Width,(int)Math.Ceiling(right));x+=2){
     int index=(int)((Scroll+(x-LeftInset)/Zoom-recordingStart)*100);if(index<0||index>=recordingPeaks.Count)continue;
     float height=Math.Max(1,Math.Min((Height-Ruler)/2f,recordingPeaks[index]*amplitude));g.DrawLine(pen,x,center-height,x,center+height);
    }
   }
   g.Restore(saved);
   if(HasSelection&&!recordingActive){
    var hud=GainHudBounds;
    if(!hud.IsEmpty){
     using(var fill=new SolidBrush(Color.FromArgb(37,59,76)))g.FillRectangle(fill,hud);
     using(var border=new Pen(accent))g.DrawRectangle(border,hud);
     string value=gesture==3?previewGain.ToString("+0.0;-0.0;0.0"):"0.0";
     TextRenderer.DrawText(g,"◀  "+value+" dB  ▶",Font,hud,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
    }
   }
   float playX=X(Playhead);
   if(playX>=LeftInset&&playX<=Width){using(var pen=new Pen(Color.FromArgb(255,217,127),2))g.DrawLine(pen,playX,0,playX,Height);using(var brush=new SolidBrush(Color.FromArgb(255,217,127)))g.FillPolygon(brush,new[]{new PointF(playX-6,0),new PointF(playX+6,0),new PointF(playX,8)});}
  }

  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);Focus();if(e.Button!=MouseButtons.Left||e.X<LeftInset)return;
   if(!recordingActive&&HasSelection&&GainHudBounds.Contains(e.Location)){gesture=3;gainDragX=e.X;previewGain=0;Capture=true;Invalidate();return;}
   double at=TimeAt(e.X);Capture=true;
   if(e.Y<Ruler){gesture=1;SetPlayhead(at);return;}
   float left=X(SelectionStart),right=X(SelectionEnd);
   if(HasSelection&&Math.Abs(e.X-left)<=7){gesture=2;anchor=SelectionEnd;}
   else if(HasSelection&&Math.Abs(e.X-right)<=7){gesture=2;anchor=SelectionStart;}
   else{gesture=2;anchor=at;SetPlayhead(at);SetSelection(at,at);}
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(gesture==1){SetPlayhead(TimeAt(e.X));return;}
   if(gesture==2){SetSelection(anchor,TimeAt(e.X));return;}
   if(gesture==3){previewGain=Math.Max(-60,Math.Min(24,(e.X-gainDragX)/12.0));previewGain=Math.Round(previewGain,1);Invalidate();return;}
   if(HasSelection&&GainHudBounds.Contains(e.Location)){Cursor=Cursors.SizeWE;return;}
   Cursor=HasSelection&&(Math.Abs(e.X-X(SelectionStart))<=7||Math.Abs(e.X-X(SelectionEnd))<=7)?Cursors.SizeWE:Cursors.IBeam;
  }
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(gesture==2)SetSelection(anchor,TimeAt(e.X));if(gesture==3){double gain=previewGain;previewGain=0;if(Math.Abs(gain)>=.1&&ApplySelectionGain!=null)ApplySelectionGain(SelectionStart,SelectionEnd,gain);Invalidate();}gesture=0;Capture=false;}
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(recordingActive)recordingFollow=false;if((ModifierKeys&Keys.Shift)!=0){AmplitudeZoom*=e.Delta>0?1.25:.8;}else if((ModifierKeys&Keys.Control)!=0){if(ContentLength<=0)return;double minimum=TimelineViewport.FitScale(ContentLength,Width,LeftInset,24,2,.001,300);double at=TimeAt(e.X);View.ZoomAt(at,e.X-LeftInset,e.Delta>0?1.2:1/1.2,minimum,Math.Max(minimum,3000),ContentLength,Math.Max(1,Width-LeftInset));}else View.Pan((e.Delta>0?-1:1)*Math.Max(Zoom*.3,160),ContentLength,Math.Max(1,Width-LeftInset));Invalidate();if(ViewChanged!=null)ViewChanged();}
  protected override void OnDragEnter(DragEventArgs e){base.OnDragEnter(e);e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)||e.Data.GetDataPresent(DataFormats.Text)?DragDropEffects.Copy:DragDropEffects.None;}
  protected override void OnDragDrop(DragEventArgs e){base.OnDragDrop(e);var point=PointToClient(new Point(e.X,e.Y));double at=TimeAt(Math.Max(LeftInset,point.X));if(e.Data.GetDataPresent(DataFormats.FileDrop)&&ImportDroppedFiles!=null){var files=(string[])e.Data.GetData(DataFormats.FileDrop);ImportDroppedFiles(files,at);}else if(e.Data.GetDataPresent(DataFormats.Text)&&PlaceProjectAsset!=null){string id=Convert.ToString(e.Data.GetData(DataFormats.Text));PlaceProjectAsset(id,at);}}
 }
}
