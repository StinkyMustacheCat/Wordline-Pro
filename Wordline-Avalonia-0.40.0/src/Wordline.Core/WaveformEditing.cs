using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordline.Editing {
 public sealed class WaveformFragment {
  public long LengthSamples;
  public readonly List<Clip> Clips=new List<Clip>();
  public readonly List<Asset> Assets=new List<Asset>();
  public TranscriptSlice Transcript;
  public double Length {get{return LengthSamples/48000.0;}}
 }
 public static class WaveformEditing {
  const int SampleRate=48000;

  static void SplitAt(Project project,long position){
   foreach(var clip in project.Active.clips.ToList()){
    long begin=Sample(clip.timeline_start.Seconds),end=Sample(clip.End);
    if(position<=begin||position>=end)continue;
    var right=Copy(clip);right.id=Store.Id();right.timeline_start=Time(position);
    right.source_in=Rational.Time(clip.source_in.Seconds+(position-begin)/(double)SampleRate*clip.speed.Seconds);
    right.duration=Time(end-position);clip.duration=Time(position-begin);project.Active.clips.Add(right);
   }
  }

  public static bool ApplyGain(Editor editor,double start,double end,double decibels){
   if(editor==null||editor.Project==null||Double.IsNaN(decibels)||Double.IsInfinity(decibels)||decibels< -60||decibels>24)throw new Exception("Ganancia fuera de rango (-60 a +24 dB).");
   long length=Sample(editor.Project.Active.Length),a=Math.Min(length,Sample(Math.Min(start,end))),b=Math.Min(length,Sample(Math.Max(start,end)));
   if(b<=a||Math.Abs(decibels)<.001)return false;
   if(!editor.Project.Active.clips.Any(c=>Sample(c.timeline_start.Seconds)<b&&Sample(c.End)>a))return false;
   editor.Commit(project=>{
    Editable(project);SplitAt(project,a);SplitAt(project,b);
    foreach(var clip in project.Active.clips.Where(c=>Sample(c.timeline_start.Seconds)>=a&&Sample(c.End)<=b)){
     if(clip.gain_db+decibels< -96||clip.gain_db+decibels>36)throw new Exception("La ganancia acumulada supera el rango permitido.");
     clip.gain_db+=decibels;
    }
   });
   return true;
  }

  public static bool ApplyEffect(Editor editor,double start,double end,AudioEffect effect){
   AudioEffects.Validate(effect);
   if(editor==null||editor.Project==null)throw new Exception("No hay proyecto para aplicar el efecto.");
   long length=Sample(editor.Project.Active.Length),a=Math.Min(length,Sample(Math.Min(start,end))),b=Math.Min(length,Sample(Math.Max(start,end)));
   if(b<=a)throw new Exception("Selecciona un intervalo de audio.");
   if(!editor.Project.Active.clips.Any(c=>Sample(c.timeline_start.Seconds)<b&&Sample(c.End)>a))throw new Exception("La selección no contiene audio.");
   editor.Commit(project=>{
    Editable(project);SplitAt(project,a);SplitAt(project,b);
    foreach(var clip in project.Active.clips.Where(c=>Sample(c.timeline_start.Seconds)>=a&&Sample(c.End)<=b)){
     var copy=new AudioEffect{id=effect.id,kind=effect.kind,enabled=effect.enabled,values=new Dictionary<string,double>(effect.values)};
     clip.effects.Add(copy);
    }
   });
   return true;
  }

  public static bool SetEffectEnabled(Editor editor,string effectId,bool enabled){
   if(editor==null||editor.Project==null||String.IsNullOrEmpty(effectId))return false;
   if(!editor.Project.Active.clips.Any(c=>c.effects.Any(e=>e.id==effectId&&e.enabled!=enabled)))return false;
   editor.Commit(project=>{Editable(project);foreach(var clip in project.Active.clips)foreach(var effect in clip.effects.Where(e=>e.id==effectId))effect.enabled=enabled;});
   return true;
  }
  public static bool RemoveEffect(Editor editor,string effectId){
   if(editor==null||editor.Project==null||String.IsNullOrEmpty(effectId))return false;
   if(!editor.Project.Active.clips.Any(c=>c.effects.Any(e=>e.id==effectId)))return false;
   editor.Commit(project=>{Editable(project);foreach(var clip in project.Active.clips)clip.effects.RemoveAll(e=>e.id==effectId);});
   return true;
  }

  static long Sample(double seconds){return Math.Max(0,(long)Math.Round(seconds*SampleRate));}
  static Rational Time(long samples){return new Rational(samples,SampleRate);}
  static Clip Copy(Clip clip){return Store.Json().Deserialize<Clip>(Store.Json().Serialize(Store.Fields(clip)));}
  static Asset Copy(Asset asset){return Store.Json().Deserialize<Asset>(Store.Json().Serialize(Store.Fields(asset)));}

  static void Editable(Project project){
   var track=project.Active.tracks.Single(t=>t.kind=="audio");
   if(track.locked)throw new Exception("La pista de audio está bloqueada.");
  }

  static void DeleteInProject(Project project,long a,long b){
   long removed=b-a;var sequence=project.Active;var pieces=new List<Clip>();
   MarkerStore.DeleteRange(project,a,b);
   TranscriptStore.DeleteRange(project,a,b);
   foreach(var clip in sequence.clips){
    long begin=Sample(clip.timeline_start.Seconds),finish=Sample(clip.End);
    if(finish<=a){pieces.Add(clip);continue;}
    if(begin>=b){clip.timeline_start=Time(begin-removed);pieces.Add(clip);continue;}
    long leftEnd=Math.Min(finish,a),rightBegin=Math.Max(begin,b);
    bool keepLeft=leftEnd>begin,keepRight=rightBegin<finish;
    if(keepLeft&&keepRight){
     var right=Copy(clip);right.id=Store.Id();right.timeline_start=Time(rightBegin-removed);
     right.source_in=Rational.Time(clip.source_in.Seconds+(rightBegin-begin)/(double)SampleRate*clip.speed.Seconds);
     right.duration=Time(finish-rightBegin);clip.duration=Time(leftEnd-begin);pieces.Add(clip);pieces.Add(right);
    }else if(keepLeft){clip.duration=Time(leftEnd-begin);pieces.Add(clip);}
    else if(keepRight){
     clip.timeline_start=Time(rightBegin-removed);
     clip.source_in=Rational.Time(clip.source_in.Seconds+(rightBegin-begin)/(double)SampleRate*clip.speed.Seconds);
     clip.duration=Time(finish-rightBegin);pieces.Add(clip);
    }
   }
   sequence.clips=pieces;
   var valid=new HashSet<string>(pieces.Select(c=>c.id));
   foreach(var group in sequence.link_groups)group.clip_ids.RemoveAll(id=>!valid.Contains(id));
   sequence.link_groups.RemoveAll(group=>group.clip_ids.Count<2);
  }

  static void OpenSpace(Project project,long position,long duration){
   var sequence=project.Active;
   MarkerStore.InsertSpace(project,position,duration);
   TranscriptStore.InsertSpace(project,position,duration);
   foreach(var clip in sequence.clips.ToList()){
    long begin=Sample(clip.timeline_start.Seconds),finish=Sample(clip.End);
    if(begin>=position){clip.timeline_start=Time(begin+duration);continue;}
    if(finish<=position)continue;
    var right=Copy(clip);right.id=Store.Id();right.timeline_start=Time(position+duration);
    right.source_in=Rational.Time(clip.source_in.Seconds+(position-begin)/(double)SampleRate*clip.speed.Seconds);
    right.duration=Time(finish-position);clip.duration=Time(position-begin);sequence.clips.Add(right);
   }
  }

  public static WaveformFragment CopyRange(Project project,double start,double end){
   if(project==null||project.Active==null)throw new ArgumentNullException("project");
   long length=Sample(project.Active.Length),a=Math.Min(length,Sample(Math.Min(start,end))),b=Math.Min(length,Sample(Math.Max(start,end)));
   if(b<=a)throw new Exception("Selecciona un intervalo de audio.");
   var fragment=new WaveformFragment{LengthSamples=b-a};
   fragment.Transcript=TranscriptStore.CopyRange(project,a,b);
   foreach(var clip in project.Active.clips){
    long begin=Sample(clip.timeline_start.Seconds),finish=Sample(clip.End),from=Math.Max(begin,a),to=Math.Min(finish,b);
    if(to<=from)continue;
    var piece=Copy(clip);piece.id=Store.Id();piece.timeline_start=Time(from-a);
    piece.source_in=Rational.Time(clip.source_in.Seconds+(from-begin)/(double)SampleRate*clip.speed.Seconds);
    piece.duration=Time(to-from);fragment.Clips.Add(piece);
    if(!fragment.Assets.Any(x=>x.id==clip.asset_id))fragment.Assets.Add(Copy(project.assets.Single(x=>x.id==clip.asset_id)));
   }
   return fragment;
  }

  public static void ApplyJoin(Editor editor,long cutFrom,long cutUntil,int samples,JoinSide side,JoinCurve curve){
   if(cutFrom<=0||cutUntil<cutFrom||cutUntil>=Sample(editor.Project.Active.Length))throw new ArgumentOutOfRangeException(nameof(cutFrom));
   editor.Commit(project=>{
    Editable(project);
    if(cutUntil>cutFrom){DeleteInProject(project,cutFrom,cutUntil);JoinTransitions.Prune(project);}
    JoinTransitions.Set(project,cutFrom,samples,side,curve);
    if(samples>0){long start=side==JoinSide.Before?cutFrom-samples:cutFrom;TranscriptStore.MarkJoinTiming(project,start,start+samples);}
   });
  }

  public static bool DeleteRange(Editor editor,double start,double end){
   if(editor==null||editor.Project==null||editor.Project.Active==null)return false;
   long length=Sample(editor.Project.Active.Length);
   long a=Math.Min(length,Sample(Math.Min(start,end))),b=Math.Min(length,Sample(Math.Max(start,end)));
   if(b<=a)return false;
   editor.Commit(project=>{Editable(project);DeleteInProject(project,a,b);});
   return true;
  }
  public static int RemoveAsset(Editor editor,string assetId){
   if(editor==null||editor.Project==null||String.IsNullOrEmpty(assetId)||!editor.Project.assets.Any(a=>a.id==assetId))throw new Exception("El medio ya no está en el proyecto.");
   var intervals=editor.Project.Active.clips.Where(c=>c.asset_id==assetId).OrderByDescending(c=>c.timeline_start.Seconds).Select(c=>new[]{Sample(c.timeline_start.Seconds),Sample(c.End)}).ToList();
   editor.Commit(project=>{
    if(intervals.Count>0)Editable(project);
    foreach(var range in intervals)DeleteInProject(project,range[0],range[1]);
    project.assets.RemoveAll(a=>a.id==assetId);
   });
   return intervals.Count;
  }

  public static int DeleteAssisted(Editor editor,IEnumerable<CleanupSuggestion> selected){
   if(editor==null||editor.Project==null)throw new ArgumentNullException("editor");
   var cuts=CleanupPlanner.SelectNonOverlapping(selected,editor.Project.Active.Length);
   if(cuts.Count==0)return 0;
   editor.Commit(project=>{
    Editable(project);
    foreach(var cut in cuts){
     long a=Sample(cut.Start),b=Sample(cut.End);
     DeleteInProject(project,a,b);
     MarkerStore.AddInProject(project,a,"Revisar corte · "+cut.Kind);
    }
   });
   return cuts.Count;
  }

  public static bool Crop(Editor editor,double start,double end){
   if(editor==null||editor.Project==null||editor.Project.Active==null)return false;
   long length=Sample(editor.Project.Active.Length),a=Math.Min(length,Sample(Math.Min(start,end))),b=Math.Min(length,Sample(Math.Max(start,end)));
   if(b<=a||a==0&&b==length)return false;
   editor.Commit(project=>{Editable(project);if(b<length)DeleteInProject(project,b,length);if(a>0)DeleteInProject(project,0,a);});
   return true;
  }

  public static double Paste(Editor editor,WaveformFragment fragment,double at,double replaceEnd){
   if(editor==null||editor.Project==null||fragment==null||fragment.LengthSamples<=0)throw new Exception("No hay audio copiado.");
   long length=Sample(editor.Project.Active.Length),position=Math.Min(length,Sample(at)),end=Math.Min(length,Sample(replaceEnd));
   if(end<position)end=position;
   editor.Commit(project=>{
    Editable(project);
    if(end>position)DeleteInProject(project,position,end);
    OpenSpace(project,position,fragment.LengthSamples);
    TranscriptStore.InsertSlice(project,position,fragment.LengthSamples,fragment.Transcript);
    var track=project.Active.tracks.Single(t=>t.kind=="audio");
    foreach(var asset in fragment.Assets)if(!project.assets.Any(x=>x.id==asset.id))project.assets.Add(Copy(asset));
    foreach(var source in fragment.Clips){var clip=Copy(source);clip.id=Store.Id();clip.track_id=track.id;clip.timeline_start=Time(position+Sample(source.timeline_start.Seconds));project.Active.clips.Add(clip);}
   });
   return (position+fragment.LengthSamples)/(double)SampleRate;
  }

  public static string Insert(Editor editor,Asset asset,double at){
   if(editor==null||editor.Project==null||asset==null||asset.streams.Count!=1||asset.streams[0].kind!="audio")throw new Exception("Elige un archivo de audio válido.");
   long position=Math.Min(Sample(at),Sample(editor.Project.Active.Length));
   long duration=Sample(asset.streams[0].duration.Seconds);
   if(duration<=0)throw new Exception("El audio no tiene duración válida.");
   string inserted=null;
   editor.Commit(project=>{
    if(!project.assets.Any(a=>a.id==asset.id))project.assets.Add(asset);
    var sequence=project.Active;
    var track=sequence.tracks.Single(t=>t.kind=="audio");
    if(track.locked)throw new Exception("La pista de audio está bloqueada.");
    OpenSpace(project,position,duration);
    var incoming=new Clip{id=Store.Id(),name=asset.name,asset_id=asset.id,stream_id=asset.streams[0].id,track_id=track.id,timeline_start=Time(position),source_in=new Rational(0,1),duration=Time(duration)};
    sequence.clips.Add(incoming);
    TranscriptStore.InsertSlice(project,position,duration,AssetTranscripts.Slice(asset));
    inserted=incoming.id;
   });
   return inserted;
  }
 }
}
