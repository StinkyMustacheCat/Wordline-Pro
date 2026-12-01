using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordline.Editing {
 public sealed class TranscriptWord {
  public string id, text;
  public long start, end;
  public bool corrected;
  public bool timing_uncertain;
 }
 public sealed class ReviewSpan {
  public string id, label, suggestion;
  public long start, end;
  public bool resolved;
 }
 public sealed class TranscriptData {
  public string engine="", language="";
  public string timing_detail="word";
  public bool complete;
  public List<TranscriptWord> words=new List<TranscriptWord>();
  public List<ReviewSpan> reviews=new List<ReviewSpan>();
 }
 public sealed class TranscriptSlice {
  public string timing_detail="word";
  public List<TranscriptWord> words=new List<TranscriptWord>();
  public List<ReviewSpan> reviews=new List<ReviewSpan>();
 }
 public static class TranscriptStore {
  const string Namespace="wordline.voice.transcript";
  const long Rate=48000;
  static Extension Find(Project project){return project.Active.extensions.FirstOrDefault(x=>x.@namespace==Namespace);}
  static Extension Ensure(Project project){var ext=Find(project);if(ext==null){ext=new Extension{@namespace=Namespace,version="1",payload=new Dictionary<string,object>()};project.Active.extensions.Add(ext);}if(ext.payload==null)ext.payload=new Dictionary<string,object>();return ext;}
  static long Sample(double time){return Math.Max(0,(long)Math.Round(time*Rate));}
  public static TranscriptData Read(Project project){
   if(project==null||project.Active==null)return new TranscriptData();
   var ext=Find(project);object value;
   if(ext==null||ext.payload==null||!ext.payload.TryGetValue("document",out value)||!(value is string))return new TranscriptData();
   var data=Store.Json().Deserialize<TranscriptData>((string)value);
   if(data==null||data.words==null||data.reviews==null)throw new Exception("La transcripción del proyecto está dañada.");
   return data;
  }
  static void Write(Project project,TranscriptData data){Ensure(project).payload["document"]=Store.Json().Serialize(Store.Fields(data));}
  public static bool Exists(Project project){return Find(project)!=null;}
  public static bool HasWordTiming(TranscriptData data){return data!=null&&data.timing_detail!="cue"&&data.words.All(w=>w.text.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Length==1);}
  public static void Replace(Editor editor,TranscriptData data){editor.Commit(p=>Write(p,data));}
  public static void Correct(Editor editor,string id,string text){
   if(String.IsNullOrWhiteSpace(text))throw new Exception("Escribe la palabra corregida.");
   editor.Commit(p=>{var d=Read(p);var word=d.words.FirstOrDefault(x=>x.id==id);if(word==null)throw new Exception("La palabra ya no está en este proyecto.");word.text=text.Trim();word.corrected=true;if(word.text.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Length!=1)d.timing_detail="cue";Write(p,d);});
  }
  public static void RemoveWord(Editor editor,string id){
   editor.Commit(p=>{var data=Read(p);if(data.words.RemoveAll(w=>w.id==id)!=1)throw new Exception("El segmento de texto ya no existe.");Write(p,data);});
  }
  static long Limit(Project p){return Sample(p.Active.Length);}
  static void CheckBounds(Project p,long start,long end){
   if(start<0||end<=start||end>Limit(p))throw new Exception("El segmento debe estar dentro del audio y tener duración positiva.");
  }
  static void ClearOverlap(TranscriptData data,long start,long end,string except){
   var kept=new List<TranscriptWord>();
   foreach(var word in data.words){
    if(word.id==except||word.end<=start||word.start>=end){kept.Add(word);continue;}
    long left=Math.Max(0,start-word.start),right=Math.Max(0,word.end-end);
    if(left>=right&&left>0){word.end=start;word.timing_uncertain=false;kept.Add(word);}
    else if(right>0){word.start=end;word.timing_uncertain=false;kept.Add(word);}
   }
   data.words=kept;
  }
  public static void CreateWord(Editor editor,double start,double end,string text){
   if(String.IsNullOrWhiteSpace(text))throw new Exception("Escribe el texto del segmento.");
   long a=Sample(start),b=Sample(end);
   editor.Commit(p=>{CheckBounds(p,a,b);var data=Read(p);
    if(data.words.Any(w=>w.start<b&&w.end>a))throw new Exception("El intervalo ya contiene texto. Selecciona un hueco.");
    data.words.Add(new TranscriptWord{id=Store.Id(),text=text.Trim(),start=a,end=b,corrected=true});
    if(text.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Length!=1)data.timing_detail="cue";
    data.words=data.words.OrderBy(w=>w.start).ToList();Write(p,data);
   });
  }
  public static void PlaceWord(Editor editor,string id,double start,double end,bool overwrite){
   long a=Sample(start),b=Sample(end);
   editor.Commit(p=>{CheckBounds(p,a,b);var data=Read(p);var word=data.words.FirstOrDefault(w=>w.id==id);
    if(word==null)throw new Exception("El segmento ya no existe.");
    if(overwrite)ClearOverlap(data,a,b,id);
    else if(data.words.Any(w=>w.id!=id&&w.start<b&&w.end>a))throw new Exception("El segmento choca con otro. Usa Alt para reemplazar el texto cubierto.");
    word.start=a;word.end=b;word.corrected=true;word.timing_uncertain=false;
    data.words=data.words.OrderBy(w=>w.start).ToList();Write(p,data);
   });
  }
  public static void SplitWord(Editor editor,string id,double at){
   long cut=Sample(at);
   editor.Commit(p=>{var data=Read(p);var word=data.words.FirstOrDefault(w=>w.id==id);
    if(word==null||cut<=word.start||cut>=word.end)throw new Exception("Coloca el corte dentro de un segmento.");
    var tokens=word.text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
    if(tokens.Length<2)throw new Exception("Una sola palabra no se divide automáticamente: ajusta su borde o reanaliza el tramo.");
    double fraction=(cut-word.start)/(double)(word.end-word.start);
    int count=Math.Max(1,Math.Min(tokens.Length-1,(int)Math.Round(tokens.Length*fraction)));
    var right=new TranscriptWord{id=Store.Id(),text=String.Join(" ",tokens.Skip(count)),start=cut,end=word.end,corrected=true,timing_uncertain=false};
    word.text=String.Join(" ",tokens.Take(count));word.end=cut;word.corrected=true;word.timing_uncertain=false;
    data.words.Add(right);data.words=data.words.OrderBy(w=>w.start).ToList();Write(p,data);
   });
  }
  public static void SetReview(Editor editor,string id,string label,bool resolved){
   var allowed=new[]{"Pendiente", "Voz ininteligible", "Posible voz", "Sonido sin identificar", "Revisado", "Pausa"};
   if(!allowed.Contains(label))throw new Exception("Etiqueta no admitida.");
   editor.Commit(p=>{var d=Read(p);var item=d.reviews.FirstOrDefault(x=>x.id==id);if(item==null)throw new Exception("El tramo ya no está en este proyecto.");item.label=label;item.resolved=resolved;Write(p,d);});
  }
  public static void AddReview(Editor editor,double start,double end,string label,bool resolved=false){
   long a=Sample(start),b=Sample(end);if(b<=a)throw new Exception("Selecciona un tramo para revisar.");
   editor.Commit(p=>{var d=Read(p);d.reviews.Add(new ReviewSpan{id=Store.Id(),start=a,end=b,label=label,resolved=resolved});Write(p,d);});
  }
  public static void ApplyAnalysis(Editor editor,TranscriptData incoming,double start,double end,bool whole,string replaceWordId=null){
   long a=Sample(start),b=Sample(end);
   editor.Commit(p=>{
    var d=Read(p);
    if(whole){d=new TranscriptData{engine=incoming.engine,language=incoming.language,complete=true,timing_detail=incoming.timing_detail};}
    else{
     if(replaceWordId!=null)d.words.RemoveAll(w=>w.id==replaceWordId);
     // Human corrections survive a local reanalysis; every other overlapping proposal is replaced.
     d.words.RemoveAll(w=>w.start<b&&w.end>a&&!w.corrected);
     d.reviews.RemoveAll(r=>r.start<b&&r.end>a&&!r.resolved);
     d.engine=incoming.engine;d.language=incoming.language;
    }
    foreach(var w in incoming.words){
     var copy=new TranscriptWord{id=Store.Id(),text=w.text,start=w.start+a,end=w.end+a,corrected=false};
     if(copy.end<=copy.start||copy.start<a||copy.end>b||d.words.Any(x=>x.corrected&&x.start<copy.end&&x.end>copy.start))continue;
     d.words.Add(copy);
    }
    foreach(var r in incoming.reviews){
     var copy=new ReviewSpan{id=Store.Id(),label=r.label,suggestion=r.suggestion,start=r.start+a,end=r.end+a,resolved=false};
     if(copy.end>copy.start&&copy.start<b)d.reviews.Add(copy);
    }
    d.words=d.words.OrderBy(x=>x.start).ThenBy(x=>x.end).ToList();
    d.reviews=d.reviews.OrderBy(x=>x.start).ToList();
    Write(p,d);
   });
  }
  internal static void MarkJoinTiming(Project project,long from,long until){
   if(!Exists(project))return;
   var data=Read(project);bool changed=false;
   foreach(var word in data.words.Where(word=>word.start<until&&word.end>from&&!word.timing_uncertain)){
    word.timing_uncertain=true;changed=true;
   }
   if(changed)Write(project,data);
  }
  internal static void DeleteRange(Project project,long from,long until){
   if(!Exists(project))return;var d=Read(project);long removed=until-from;
   var keptWords=new List<TranscriptWord>();
   foreach(var w in d.words){
    if(w.end<=from){keptWords.Add(w);continue;}
    if(w.start>=until){w.start-=removed;w.end-=removed;keptWords.Add(w);continue;}
    long left=Math.Max(0,from-w.start),right=Math.Max(0,w.end-until);
    if(left+right<=0)continue;
    if(left>0){w.end=from+right;}
    else{w.start=from;w.end=from+right;}
    w.timing_uncertain=true;keptWords.Add(w);
   }
   d.words=keptWords;
   var spans=new List<ReviewSpan>();
   foreach(var r in d.reviews){
    if(r.end<=from){spans.Add(r);continue;}
    if(r.start>=until){r.start-=removed;r.end-=removed;spans.Add(r);continue;}
    long left=Math.Max(0,Math.Min(from,r.end)-r.start),right=Math.Max(0,r.end-Math.Max(until,r.start));
    if(left+right>0){r.start=Math.Min(r.start,from);r.end=r.start+left+right;spans.Add(r);}
   }
   d.reviews=spans;Write(project,d);
  }
  internal static void InsertSpace(Project project,long at,long length){
   if(!Exists(project)||length<=0)return;var d=Read(project);
   foreach(var w in d.words){
    if(w.start>=at){w.start+=length;w.end+=length;}
    else if(w.end>at){
     long left=at-w.start,right=w.end-at;
     if(left>=right)w.end=at;
     else{w.start=at+length;w.end+=length;}
     w.timing_uncertain=true;
    }
   }
   foreach(var r in d.reviews){if(r.start>=at){r.start+=length;r.end+=length;}else if(r.end>at)r.end+=length;}
   d.reviews.Add(new ReviewSpan{id=Store.Id(),start=at,end=at+length,label="Pendiente",resolved=false});
   d.reviews=d.reviews.OrderBy(r=>r.start).ToList();Write(project,d);
  }
  public static TranscriptSlice CopyRange(Project project,long from,long until){
   var slice=new TranscriptSlice();if(!Exists(project))return slice;var d=Read(project);
   slice.timing_detail=d.timing_detail;
   foreach(var w in d.words.Where(x=>x.start>=from&&x.end<=until)){slice.words.Add(new TranscriptWord{id=Store.Id(),text=w.text,start=w.start-from,end=w.end-from,corrected=w.corrected,timing_uncertain=w.timing_uncertain});}
   foreach(var r in d.reviews.Where(x=>x.start>=from&&x.end<=until)){slice.reviews.Add(new ReviewSpan{id=Store.Id(),label=r.label,suggestion=r.suggestion,start=r.start-from,end=r.end-from,resolved=r.resolved});}
   return slice;
  }
  internal static void InsertSlice(Project project,long at,long length,TranscriptSlice slice){
   if(slice==null)return;var d=Read(project);
   if(slice.words.Count==0&&slice.reviews.Count==0)return;
   if(slice.timing_detail=="cue")d.timing_detail="cue";
   d.reviews.RemoveAll(r=>r.start==at&&r.end==at+length&&r.label=="Pendiente");
   foreach(var w in slice.words)d.words.Add(new TranscriptWord{id=Store.Id(),text=w.text,start=at+w.start,end=at+w.end,corrected=w.corrected,timing_uncertain=w.timing_uncertain});
   foreach(var r in slice.reviews)d.reviews.Add(new ReviewSpan{id=Store.Id(),label=r.label,suggestion=r.suggestion,start=at+r.start,end=at+r.end,resolved=r.resolved});
   d.words=d.words.OrderBy(w=>w.start).ToList();d.reviews=d.reviews.OrderBy(r=>r.start).ToList();Write(project,d);
  }
 }
 public static class AssetTranscripts {
  const string Namespace="wordline.voice.asset-transcript";
  public static TranscriptData Read(Asset asset){
   if(asset==null||asset.extensions==null)return null;
   var ext=asset.extensions.FirstOrDefault(x=>x.@namespace==Namespace);object raw;
   if(ext==null||ext.payload==null||!ext.payload.TryGetValue("document",out raw)||!(raw is string))return null;
   var data=Store.Json().Deserialize<TranscriptData>((string)raw);
   if(data==null||data.words==null||data.reviews==null)throw new Exception("La transcripción del medio está dañada.");
   return data;
  }
  public static void Write(Asset asset,TranscriptData data){
   if(asset==null||data==null)throw new ArgumentNullException("asset");
   if(asset.extensions==null)asset.extensions=new List<Extension>();
   var ext=asset.extensions.FirstOrDefault(x=>x.@namespace==Namespace);
   if(ext==null){ext=new Extension{@namespace=Namespace,version="1",payload=new Dictionary<string,object>()};asset.extensions.Add(ext);}
   ext.payload["document"]=Store.Json().Serialize(Store.Fields(data));
  }
  public static void Remove(Asset asset){if(asset!=null&&asset.extensions!=null)asset.extensions.RemoveAll(x=>x.@namespace==Namespace);}
  public static TranscriptData FromTimeline(Project project,Asset asset){
   if(project==null||asset==null)return null;
   var stream=asset.streams.Single();
   var clip=project.Active.clips.FirstOrDefault(c=>c.asset_id==asset.id&&c.source_in.Seconds==0&&Math.Abs(c.duration.Seconds-stream.duration.Seconds)<.001&&Math.Abs(c.speed.Seconds-1)<.00001);
   if(clip==null)return null;
   long start=(long)Math.Round(clip.timeline_start.Seconds*48000),end=(long)Math.Round(clip.End*48000);
   var slice=TranscriptStore.CopyRange(project,start,end);if(slice.words.Count==0)return null;
   var source=TranscriptStore.Read(project);
   return new TranscriptData{engine=source.engine,language=source.language,complete=source.complete,timing_detail=source.timing_detail,words=slice.words,reviews=slice.reviews};
  }
  internal static TranscriptSlice Slice(Asset asset){
   var data=Read(asset);if(data==null||data.words.Count==0)return null;
   return new TranscriptSlice{timing_detail=data.timing_detail,words=data.words,reviews=data.reviews};
  }
 }
}
