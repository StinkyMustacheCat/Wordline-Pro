using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Wordline.Editing {
 public sealed class WordFinderHit {
  public string asset_id, location, context, matched_text, timing_detail;
  public bool montage;
  public double start, end;
 }

 public sealed class WordFinderIndex {
  sealed class Token {
   public string key, original;
   public int word;
  }
  sealed class Document {
   public string asset_id, location, timing_detail;
   public bool montage;
   public List<TranscriptWord> words;
   public List<Token> tokens=new List<Token>();
  }
  readonly List<Document> documents=new List<Document>();
  public int SkippedMedia {get;private set;}
  public int DocumentCount {get{return documents.Count;}}

  public static WordFinderIndex Build(Project project){
   var index=new WordFinderIndex();
   if(project==null)return index;
   if(project.Active!=null)index.Add(null,"Montaje actual",true,TranscriptStore.Read(project));
   foreach(var asset in project.assets){
    try{index.Add(asset.id,asset.name,false,AssetTranscripts.Read(asset));}
    catch{index.SkippedMedia++;}
   }
   return index;
  }
  public static List<string> Terms(string value){
   var result=new List<string>();var token=new StringBuilder();
   foreach(char ch in (value??"").Normalize(NormalizationForm.FormD)){
    if(CharUnicodeInfo.GetUnicodeCategory(ch)==UnicodeCategory.NonSpacingMark)continue;
    if(Char.IsLetterOrDigit(ch))token.Append(Char.ToLowerInvariant(ch));
    else if(token.Length>0){result.Add(token.ToString());token.Clear();}
   }
   if(token.Length>0)result.Add(token.ToString());
   return result;
  }
  void Add(string id,string location,bool montage,TranscriptData data){
   if(data==null||data.words==null||data.words.Count==0)return;
   var doc=new Document{asset_id=id,location=location,montage=montage,timing_detail=data.timing_detail=="cue"?"cue":"word",words=data.words.Where(w=>w!=null&&w.end>w.start).OrderBy(w=>w.start).ToList()};
   for(int i=0;i<doc.words.Count;i++){
    var word=doc.words[i];var pieces=Terms(word.text);
    if(pieces.Count!=1)doc.timing_detail="cue";
    foreach(var piece in pieces)doc.tokens.Add(new Token{key=piece,original=word.text,word=i});
   }
   if(doc.tokens.Count>0)documents.Add(doc);
  }
  public List<WordFinderHit> Search(string query,bool partial=false,int limit=200){
   var terms=Terms(query);var found=new List<WordFinderHit>();
   if(terms.Count==0||limit<=0)return found;
   foreach(var doc in documents){
    var seen=new HashSet<string>();
    for(int i=0;i<=doc.tokens.Count-terms.Count;i++){
     bool match=true;
     for(int j=0;j<terms.Count;j++){
      string key=doc.tokens[i+j].key;
      if(partial?!key.Contains(terms[j]):key!=terms[j]){match=false;break;}
     }
     if(!match)continue;
     int first=doc.tokens[i].word,last=doc.tokens[i+terms.Count-1].word;
     TranscriptWord left=doc.words[first],right=doc.words[last];
     string unique=left.start+":"+right.end;
     if(!seen.Add(unique))continue;
     var context=doc.words.Skip(Math.Max(0,first-5)).Take(Math.Min(doc.words.Count,last+6)-Math.Max(0,first-5)).Select(w=>w.text);
     found.Add(new WordFinderHit{asset_id=doc.asset_id,location=doc.location,montage=doc.montage,start=left.start/48000.0,end=right.end/48000.0,matched_text=String.Join(" ",doc.words.Skip(first).Take(last-first+1).Select(w=>w.text)),context=(first>5?"… ":"")+String.Join(" ",context)+(last+6<doc.words.Count?" …":""),timing_detail=doc.timing_detail});
     if(found.Count>=limit)return found;
    }
   }
   return found;
  }
  public static bool TryMapToMontage(Project project,WordFinderHit hit,out double start,out double end){
   start=0;end=0;
   if(project==null||project.Active==null||hit==null)return false;
   if(hit.montage){start=hit.start;end=hit.end;return end>start&&end<=project.Active.Length+.001;}
   foreach(var clip in project.Active.clips.Where(c=>c.asset_id==hit.asset_id).OrderBy(c=>c.timeline_start.Seconds)){
    double speed=clip.speed.Seconds,sourceStart=clip.source_in.Seconds,sourceEnd=sourceStart+clip.duration.Seconds*speed;
    if(speed<=0||hit.start<sourceStart-.0001||hit.end>sourceEnd+.0001)continue;
    start=clip.timeline_start.Seconds+(hit.start-sourceStart)/speed;
    end=clip.timeline_start.Seconds+(hit.end-sourceStart)/speed;
    return end>start;
   }
   return false;
  }
 }
}
