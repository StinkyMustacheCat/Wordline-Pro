using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Wordline.Editing {
 public sealed class AudioMarker {
  public string Id,Name;public long Sample;
  public double Time{get{return Sample/48000.0;}}
 }
 public static class MarkerStore {
  const string Namespace="wordline.audio.markers";
  static Extension Find(Project project){return project.Active.extensions.FirstOrDefault(x=>x.@namespace==Namespace);}
  static Extension Ensure(Project project){var extension=Find(project);if(extension==null){extension=new Extension{@namespace=Namespace,version="1",payload=new Dictionary<string,object>()};project.Active.extensions.Add(extension);}if(extension.payload==null)extension.payload=new Dictionary<string,object>();return extension;}
  static string Encode(long sample,string name){return sample.ToString(CultureInfo.InvariantCulture)+"|"+(name??"").Replace("\r"," ").Replace("\n"," ");}
  static bool Decode(string id,object value,out AudioMarker marker){marker=null;string raw=value as string;if(raw==null)return false;int separator=raw.IndexOf('|');if(separator<0)return false;long sample;if(!Int64.TryParse(raw.Substring(0,separator),NumberStyles.None,CultureInfo.InvariantCulture,out sample)||sample<0)return false;marker=new AudioMarker{Id=id,Sample=sample,Name=raw.Substring(separator+1)};return true;}
  public static List<AudioMarker> List(Project project){var extension=Find(project);var markers=new List<AudioMarker>();if(extension==null||extension.payload==null)return markers;foreach(var item in extension.payload){AudioMarker marker;if(Decode(item.Key,item.Value,out marker))markers.Add(marker);}return markers.OrderBy(x=>x.Sample).ThenBy(x=>x.Id).ToList();}
  public static string Add(Editor editor,double time,string name){long sample=(long)Math.Round(Math.Max(0,Math.Min(editor.Project.Active.Length,time))*48000);string id=Store.Id();editor.Commit(project=>Ensure(project).payload.Add(id,Encode(sample,name)));return id;}
  internal static void AddInProject(Project project,long sample,string name){Ensure(project).payload.Add(Store.Id(),Encode(sample,name));}
  public static void Remove(Editor editor,string id){editor.Commit(project=>{var extension=Find(project);if(extension!=null&&extension.payload!=null)extension.payload.Remove(id);});}
  internal static void DeleteRange(Project project,long from,long until){var extension=Find(project);if(extension==null||extension.payload==null)return;foreach(var item in List(project)){if(item.Sample>=from&&item.Sample<until)extension.payload.Remove(item.Id);else if(item.Sample>=until)extension.payload[item.Id]=Encode(item.Sample-(until-from),item.Name);}}
  internal static void InsertSpace(Project project,long at,long length){var extension=Find(project);if(extension==null||extension.payload==null)return;foreach(var item in List(project))if(item.Sample>=at)extension.payload[item.Id]=Encode(item.Sample+length,item.Name);}
 }
}
