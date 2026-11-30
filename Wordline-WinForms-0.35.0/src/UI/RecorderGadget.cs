using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Wordline.Editing;

namespace Wordline {
 public sealed class RecorderGadget:Form {
  public Func<AudioCapture> CurrentCapture;
  public Action ToggleCapture,TogglePause,ToggleMute,ToggleDictation,OpenSettings,RequestClose,ClearText;
  public Func<bool> IsRecording,DictationActive,PreparingRecording,FinalizingRecording;
  public Func<string> LiveText;
  readonly Button record=new Button(),pause=new Button(),dictate=new Button(),mute=new Button(),settings=new Button(),size=new Button(),close=new Button(),copy=new Button(),clear=new Button();
  readonly Label headline=new Label(),detail=new Label();readonly TextBox drawer=new TextBox();
  readonly Timer timer=new Timer();readonly float[] levels=new float[28];
  readonly ToolTip hints=new ToolTip();int mode;Point dragAt;bool dragging;
  readonly Color pale=Color.FromArgb(196,224,242),light=Color.FromArgb(218,237,249),ink=Color.FromArgb(30,61,82),blue=Color.FromArgb(92,154,201),red=Color.FromArgb(206,62,75);
  public int ViewMode{get{return mode;}}
  public bool AllowClose{get;set;}
  protected override bool ShowWithoutActivation{get{return true;}}
  public RecorderGadget(){
   Text="Wordline · Grabadora";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
   BackColor=pale;DoubleBuffered=true;Font=new Font("Segoe UI",10);MinimumSize=new Size(470,64);
   Configure(record,"Grabar o detener y procesar",(s,e)=>{if(ToggleCapture!=null)ToggleCapture();});
   Configure(pause,"Pausar o continuar la toma",(s,e)=>{if(TogglePause!=null)TogglePause();});
   Configure(dictate,"Dictar texto; funciona con o sin grabación",(s,e)=>{if(ToggleDictation!=null)ToggleDictation();});dictate.Text="T";
   Configure(mute,"Silenciar o activar el micrófono",(s,e)=>{if(ToggleMute!=null)ToggleMute();});
   Configure(settings,"Micrófono y ajustes",(s,e)=>{if(OpenSettings!=null)OpenSettings();});
   Configure(size,"Cambiar tamaño",(s,e)=>SetMode((mode+1)%3));
   Configure(close,"Cerrar gadget",(s,e)=>AskToClose());
   Configure(copy,"Copiar texto del dictado",(s,e)=>{if(String.IsNullOrEmpty(drawer.Text))return;try{Clipboard.SetText(drawer.Text);}catch(Exception error){MessageBox.Show(this,"No se pudo copiar el texto: "+error.Message,"Wordline",MessageBoxButtons.OK,MessageBoxIcon.Warning);}});
   Configure(clear,"Limpiar texto del dictado",(s,e)=>{if(ClearText!=null)ClearText();});
   copy.Font=new Font("Segoe UI",9,FontStyle.Regular);clear.Font=new Font("Segoe UI",9,FontStyle.Regular);
   settings.Text="⚙";close.Text="×";copy.Text="Copiar";clear.Text="Limpiar";
   headline.ForeColor=ink;headline.BackColor=Color.Transparent;headline.Font=new Font("Segoe UI",10,FontStyle.Bold);headline.Text="Wordline · grabación local";headline.MouseDown+=DragStart;headline.MouseMove+=DragMove;headline.MouseUp+=DragStop;
   detail.ForeColor=ink;detail.BackColor=Color.Transparent;detail.Font=new Font("Segoe UI",9);detail.Text="Detener conserva el WAV y lo procesa en Wordline";detail.MouseDown+=DragStart;detail.MouseMove+=DragMove;detail.MouseUp+=DragStop;
   drawer.ReadOnly=true;drawer.Multiline=true;drawer.ScrollBars=ScrollBars.Vertical;drawer.BorderStyle=BorderStyle.None;drawer.BackColor=Color.FromArgb(235,246,252);drawer.ForeColor=ink;drawer.Font=new Font("Segoe UI",10);
   Controls.AddRange(new Control[]{record,pause,dictate,mute,settings,size,close,headline,detail,drawer,copy,clear});
   var menu=new ContextMenuStrip();menu.Items.Add("Cerrar gadget",null,(s,e)=>AskToClose());ContextMenuStrip=menu;headline.ContextMenuStrip=menu;detail.ContextMenuStrip=menu;
   MouseDown+=DragStart;MouseMove+=DragMove;MouseUp+=DragStop;
   Resize+=(s,e)=>{ShapeWindow();LayoutControls();Invalidate();};
   timer.Interval=90;timer.Tick+=(s,e)=>RefreshLive();timer.Start();
   SetMode(0);RefreshLive();var work=Screen.PrimaryScreen.WorkingArea;Location=new Point(work.Right-Width-30,work.Bottom-Height-34);
  }
  void Configure(Button button,string hint,EventHandler click){button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.BackColor=light;button.ForeColor=ink;button.Font=new Font("Segoe UI Symbol",11,FontStyle.Bold);button.Cursor=Cursors.Hand;button.Click+=click;hints.SetToolTip(button,hint);}
  void AskToClose(){if(RequestClose!=null)RequestClose();else Close();}
  public void SetMode(int next){mode=Math.Max(0,Math.Min(2,next));Size=new Size(mode==0?470:mode==1?500:540,mode==0?64:mode==1?104:210);TopMost=mode!=2;LayoutControls();ShapeWindow();Invalidate();}
  void LayoutControls(){
   int y=mode==0?9:mode==1?47:153;
   record.SetBounds(9,y,48,46);pause.SetBounds(63,y,45,46);dictate.SetBounds(114,y,44,46);mute.SetBounds(164,y,48,46);
   settings.SetBounds(Width-137,y,43,46);size.SetBounds(Width-91,y,43,46);close.SetBounds(Width-45,y,36,46);
   headline.Visible=mode>0;detail.Visible=false;drawer.Visible=mode==2;
   copy.Visible=mode==2;clear.Visible=mode==2;
   headline.SetBounds(17,mode==1?8:13,mode==2?Width-213:Width-35,28);drawer.SetBounds(18,43,Width-36,95);
   copy.SetBounds(Width-186,9,82,27);clear.SetBounds(Width-96,9,82,27);
   size.Text=mode==2?"▾":"▴";
  }
  void ShapeWindow(){if(Width<=0||Height<=0)return;int radius=mode==0?31:22;using(var path=new GraphicsPath()){
    int d=radius*2;path.AddArc(0,0,d,d,180,90);path.AddArc(Width-d-1,0,d,d,270,90);path.AddArc(Width-d-1,Height-d-1,d,d,0,90);path.AddArc(0,Height-d-1,d,d,90,90);path.CloseFigure();var previous=Region;Region=new Region(path);if(previous!=null)previous.Dispose();
   }}
  void RefreshLive(){
   var capture=CurrentCapture==null?null:CurrentCapture();
   for(int i=0;i<levels.Length-1;i++)levels[i]=levels[i+1];levels[levels.Length-1]=capture==null||capture.IsPaused?0:capture.Level/1000f;
   bool recording=IsRecording!=null&&IsRecording(),typing=DictationActive!=null&&DictationActive();
   bool preparing=PreparingRecording!=null&&PreparingRecording(),finalizing=FinalizingRecording!=null&&FinalizingRecording();
   record.Text=recording||preparing?"■":"●";record.ForeColor=red;record.BackColor=recording||preparing?Color.FromArgb(255,220,223):light;record.Enabled=!finalizing;
   pause.Text=capture!=null&&capture.IsPaused?"▶":"Ⅱ";pause.Enabled=capture!=null;pause.BackColor=capture!=null&&capture.IsPaused?blue:light;pause.ForeColor=capture!=null&&capture.IsPaused?Color.White:ink;
   mute.Text=capture!=null&&capture.IsMuted?"Mic×":"Mic";mute.Enabled=capture!=null;mute.BackColor=capture!=null&&capture.IsMuted?red:light;mute.ForeColor=capture!=null&&capture.IsMuted?Color.White:ink;
   dictate.BackColor=typing?blue:light;dictate.ForeColor=typing?Color.White:ink;
   headline.Text=finalizing?"Procesando toma…":preparing?"Entrada previa · esperando grabación":capture==null?"Wordline · lista para grabar":capture.IsPaused?"Micrófono en pausa":capture.IsMuted?"Micrófono silenciado":recording?(typing?"Grabando + dictando · ":"Grabando · ")+TimeSpan.FromSeconds(capture.Duration).ToString(@"mm\:ss"):"Dictando · "+TimeSpan.FromSeconds(capture.Duration).ToString(@"mm\:ss");
   detail.Text=capture==null?"El WAV se conservará en Recordings":capture.IsPaused?"Pausa: este tiempo no se añadirá al WAV":"Detener conserva el WAV y procesa la transcripción";
   string history=LiveText==null?"":LiveText();if(drawer.Text!=history&&!drawer.Focused){drawer.Text=history;drawer.SelectionStart=drawer.TextLength;drawer.ScrollToCaret();}
   copy.Enabled=clear.Enabled=!String.IsNullOrWhiteSpace(drawer.Text);
   Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
   using(var wash=new LinearGradientBrush(ClientRectangle,light,pale,LinearGradientMode.Vertical))e.Graphics.FillRectangle(wash,ClientRectangle);
   int left=222,right=Width-148,mid=mode==2?176:mode==1?70:32;
   using(var pen=new Pen(blue,3)){pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
    for(int i=0;i<levels.Length;i++){float x=left+i*(right-left)/(float)(levels.Length-1);float height=3+Math.Min(1,levels[i])*19;e.Graphics.DrawLine(pen,x,mid-height,x,mid+height);}
   }
  }
  void DragStart(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;dragging=true;dragAt=Cursor.Position;}
  void DragMove(object sender,MouseEventArgs e){if(!dragging)return;Point cursor=Cursor.Position;Location=new Point(Left+cursor.X-dragAt.X,Top+cursor.Y-dragAt.Y);dragAt=cursor;}
  void DragStop(object sender,MouseEventArgs e){dragging=false;}
  protected override void OnFormClosing(FormClosingEventArgs e){
   if(!AllowClose&&((IsRecording!=null&&IsRecording())||(DictationActive!=null&&DictationActive())||(PreparingRecording!=null&&PreparingRecording())||(FinalizingRecording!=null&&FinalizingRecording()))){e.Cancel=true;AskToClose();return;}
   base.OnFormClosing(e);
  }
  protected override void OnFormClosed(FormClosedEventArgs e){timer.Stop();timer.Dispose();hints.Dispose();base.OnFormClosed(e);}
 }
}
