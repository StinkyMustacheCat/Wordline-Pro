using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordline.Editing {
 public sealed class TimelineViewport {
  public double Playhead,Zoom=55,Scroll;public bool Snap=true;
  public static double FitScale(double contentLength,int width,int header,int margin,double minimumLength,double minimumZoom,double maximumZoom){return Math.Max(minimumZoom,Math.Min(maximumZoom,(width-header-margin)/Math.Max(minimumLength,contentLength)));}
  public void Fit(double contentLength,int width,int header,int margin,double minimumLength,double minimumZoom,double maximumZoom){Zoom=FitScale(contentLength,width,header,margin,minimumLength,minimumZoom,maximumZoom);Scroll=0;}
  public double MaximumScroll(double contentLength,int drawableWidth){double span=Math.Max(.001,drawableWidth/Math.Max(.001,Zoom));return Math.Max(0,contentLength-span);}
  public void Clamp(double contentLength,int drawableWidth){Scroll=Math.Max(0,Math.Min(Scroll,MaximumScroll(contentLength,drawableWidth)));}
  public void EnsureVisible(double time,int drawableWidth,double contentLength){double span=Math.Max(.001,drawableWidth/Zoom);if(time<Scroll)Scroll=time-span*.1;else if(time>=Scroll+span*.95)Scroll=time-span*.7;Clamp(contentLength,drawableWidth);}
  public void Pan(double pixels,double contentLength,int drawableWidth){Scroll+=pixels/Zoom;Clamp(contentLength,drawableWidth);}
  public void ZoomAt(double time,int pixelFromHeader,double factor,double minimum,double maximum,double contentLength,int drawableWidth){Zoom=Math.Max(minimum,Math.Min(maximum,Zoom*factor));Scroll=Zoom<=minimum+0.0000001?0:time-pixelFromHeader/Zoom;Clamp(contentLength,drawableWidth);}
 }
 public static class InteractionMath {
  public static int EdgeAt(float x,float left,float right,float handle){return x<left+handle?1:x>=right-handle?2:0;}
  public static double TimeAt(int x,int header,double pixelsPerSecond,double scroll,Track track){return Math.Max(0,TimeGrid.Snap((x-header)/pixelsPerSecond+scroll,track));}
  public static double SnapNearest(double time,IEnumerable<double> points,double pixelsPerSecond,double thresholdPixels){
   if(points==null)return time;
   double nearest=time,distance=thresholdPixels/pixelsPerSecond;
   foreach(double point in points){double delta=Math.Abs(point-time);if(delta<distance){distance=delta;nearest=point;}}
   return nearest;
  }
  public static bool RecordWithinSelection(double playhead,double selectionStart,double selectionEnd){
   return selectionEnd-selectionStart>=1.0/48000&&playhead>=selectionStart&&playhead<selectionEnd;
  }
  public static double RecordedReplacementEnd(double start,double selectionEnd,double recordedDuration){
   return Math.Min(selectionEnd,start+Math.Max(0,recordedDuration));
  }
 }
}
