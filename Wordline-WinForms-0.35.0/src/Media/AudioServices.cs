using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace Wordline.Editing {
 public static class AudioMedia {
  static double Number(object value,double fallback){double result;return value!=null&&double.TryParse(Convert.ToString(value),NumberStyles.Float,CultureInfo.InvariantCulture,out result)?result:fallback;}
  static object Value(Dictionary<string,object> source,string key){object value;return source.TryGetValue(key,out value)?value:null;}
  static Rational Rate(object value,Rational fallback){var parts=Convert.ToString(value).Split('/');long numerator,denominator;return parts.Length==2&&long.TryParse(parts[0],out numerator)&&long.TryParse(parts[1],out denominator)&&denominator>0&&numerator>0?new Rational(numerator,denominator):fallback;}
  public static string Hash(string file,CancellationToken token){
   using(var sha=System.Security.Cryptography.SHA256.Create())using(var input=File.OpenRead(file)){
    byte[] block=new byte[1024*1024];int read;
    while((read=input.Read(block,0,block.Length))>0){token.ThrowIfCancellationRequested();sha.TransformBlock(block,0,read,block,0);}
    sha.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
   }
  }
  public static Asset Inspect(string file,CancellationToken token){
   if(!File.Exists(file))throw new FileNotFoundException("No se encuentra el audio",file);
   string json=Tools.Run(Tools.FFprobe,"-v error -show_streams -show_format -of json "+Tools.Q(file),token);
   var data=Store.Json().Deserialize<Dictionary<string,object>>(json);
   var streams=((System.Collections.IEnumerable)data["streams"]).Cast<Dictionary<string,object>>().ToList();
   if(streams.Count(s=>Convert.ToString(Value(s,"codec_type"))=="audio")!=1||streams.Any(s=>Convert.ToString(Value(s,"codec_type"))=="video"))throw new Exception("El archivo debe contener una sola pista de audio y ningún vídeo.");
   var stream=streams.First(s=>Convert.ToString(Value(s,"codec_type"))=="audio");
   var format=(Dictionary<string,object>)data["format"];
   double seconds=Number(Value(stream,"duration"),Number(Value(format,"duration"),0));
   if(seconds<=0)throw new Exception("No se pudo determinar la duración del audio.");
   int channels=(int)Number(Value(stream,"channels"),0),rate=(int)Number(Value(stream,"sample_rate"),0);
   if(channels<1||channels>2||rate<8000)throw new Exception("Este checkpoint admite audio mono o estéreo.");
   string full=Path.GetFullPath(file);
   double presentationStart=Number(Value(format,"start_time"),0),streamStart=Number(Value(stream,"start_time"),presentationStart);
   var asset=new Asset{id=Store.Id(),name=Path.GetFileName(full),locator=new Locator{path=full,relative=false},sha256=Hash(full,token),presentation_origin=Rational.Time(presentationStart)};
   asset.streams.Add(new StreamInfo{id=Store.Id(),ordinal=(int)Number(Value(stream,"index"),0),kind="audio",codec=Convert.ToString(Value(stream,"codec_name")),pts_origin=Rational.Time(streamStart),time_base=Rate(Value(stream,"time_base"),new Rational(1,rate)),duration=Rational.Time(seconds),sample_rate=rate,channels=channels});
   return asset;
  }
  public static string Insert(Project project,Asset asset,string trackId,double at){
   var track=project.Active.tracks.Find(t=>t.id==trackId);
   if(track==null||track.kind!="audio"||track.locked)throw new Exception("Elige una pista de audio disponible.");
   var stream=asset.streams.Single(s=>s.kind=="audio");
   if(asset.streams.Count!=1)throw new Exception("Medio no compatible con la pista de audio.");
   if(!project.assets.Any(a=>a.id==asset.id))project.assets.Add(asset);
   var clip=new Clip{id=Store.Id(),name=asset.name,asset_id=asset.id,stream_id=stream.id,track_id=trackId,timeline_start=Rational.Time(Math.Max(0,TimeGrid.Snap(at,track))),source_in=new Rational(0,1),duration=Rational.Time(stream.duration.Seconds)};
   project.Active.clips.Add(clip);Editor.Overwrite(project,new[]{clip.id});return clip.id;
  }
  public static void Verify(Project project,CancellationToken token){
   foreach(var asset in project.assets.Where(a=>project.Active.clips.Any(c=>c.asset_id==a.id))){
    if(!File.Exists(asset.locator.path))throw new Exception("Audio no encontrado: "+asset.name);
    if(Hash(asset.locator.path,token)!=asset.sha256)throw new Exception("El archivo original cambió: "+asset.name);
   }
  }
 }

 public static class AudioNoiseProfile {
  const int Size=2048;
  public static double[] Measure(Project project,double start,double end,CancellationToken token){
   if(project==null||project.Active==null||end-start<.2)throw new Exception("Selecciona al menos 0,2 segundos de ruido sin voz.");
   end=Math.Min(end,start+3);AudioMedia.Verify(project,token);
   var pcm=new MemoryStream();var errors=new StringBuilder();
   using(var process=AudioRender.StartStream(project,start,end))using(token.Register(()=>{try{process.Kill();}catch{}})){
    process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(errors)errors.AppendLine(e.Data);};process.BeginErrorReadLine();
    var block=new byte[32768];int count;
    while((count=process.StandardOutput.BaseStream.Read(block,0,block.Length))>0){token.ThrowIfCancellationRequested();pcm.Write(block,0,count);}
    process.WaitForExit();token.ThrowIfCancellationRequested();if(process.ExitCode!=0)throw new Exception("No se pudo medir la huella: "+errors.ToString().Trim());
   }
   byte[] bytes=pcm.ToArray();int samples=bytes.Length/4;
   if(samples<Size)throw new Exception("La muestra de ruido es demasiado breve.");
   double[] powers=new double[15];int[] counts=new int[15];double[] real=new double[Size],imag=new double[Size];
   int frames=0,step=Math.Max(Size/2,(samples-Size)/32);
   for(int offset=0;offset+Size<=samples;offset+=step){
    token.ThrowIfCancellationRequested();
    for(int i=0;i<Size;i++){
     int at=(offset+i)*4;double left=(short)(bytes[at]|bytes[at+1]<<8),right=(short)(bytes[at+2]|bytes[at+3]<<8);
     real[i]=(left+right)/65536.0*(.5-.5*Math.Cos(2*Math.PI*i/(Size-1)));imag[i]=0;
    }
    Transform(real,imag);frames++;
    for(int bin=2;bin<Size/2;bin++){
     double frequency=bin*48000.0/Size;if(frequency<30||frequency>16000)continue;
     int band=Math.Min(14,(int)(Math.Log(frequency/30)/Math.Log(16000.0/30)*15));
     double amplitude=4*Math.Sqrt(real[bin]*real[bin]+imag[bin]*imag[bin])/Size;
     powers[band]+=amplitude*amplitude;counts[band]++;
    }
   }
   if(frames==0)throw new Exception("No se pudo medir la muestra.");
   double[] result=new double[15];
   for(int i=0;i<15;i++)result[i]=Math.Max(-80,Math.Min(-20,20*Math.Log10(Math.Max(1e-8,Math.Sqrt(powers[i]/Math.Max(1,counts[i]))))));
   return result;
  }
  static void Transform(double[] real,double[] imag){
   int n=real.Length,j=0;
   for(int i=1;i<n;i++){int bit=n>>1;for(; (j&bit)!=0;bit>>=1)j^=bit;j^=bit;if(i<j){double t=real[i];real[i]=real[j];real[j]=t;}}
   for(int length=2;length<=n;length<<=1){double angle=-2*Math.PI/length,cos=Math.Cos(angle),sin=Math.Sin(angle);
    for(int start=0;start<n;start+=length){double wr=1,wi=0;for(int k=0;k<length/2;k++){
     int a=start+k,b=a+length/2;double tr=real[b]*wr-imag[b]*wi,ti=real[b]*wi+imag[b]*wr;
     real[b]=real[a]-tr;imag[b]=imag[a]-ti;real[a]+=tr;imag[a]+=ti;
     double next=wr*cos-wi*sin;wi=wr*sin+wi*cos;wr=next;
    }}
   }
  }
 }

 public static class AudioWaveform {
  public sealed class Shape {
   public float[] Peak,Rms;
   public int Length {get{return Peak==null?0:Peak.Length;}}
  }
  public static Shape Detail(Asset asset,int count,CancellationToken token){
   if(count<1)throw new ArgumentOutOfRangeException("count");
   var shape=new Shape{Peak=new float[count],Rms=new float[count]};var sums=new double[count];var seen=new int[count];
   double duration=asset.streams.Single().duration.Seconds;
   string args="-hide_banner -loglevel error -nostdin -i "+Tools.Q(asset.locator.path)+" -vn -ac 1 -ar 8000 -f s16le pipe:1";
   using(var process=Tools.Start(Tools.FFmpeg,args))using(token.Register(()=>{try{process.Kill();}catch{}})){
    string error="";process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)error+=e.Data+"\n";};process.BeginErrorReadLine();
    byte[] buffer=new byte[8192];long sample=0;int read,odd=-1;
    while((read=process.StandardOutput.BaseStream.Read(buffer,0,buffer.Length))>0){
     token.ThrowIfCancellationRequested();int i=0;
     if(odd>=0){AddSample((short)(odd|(buffer[0]<<8)),sample++,duration,shape,sums,seen);i=1;odd=-1;}
     for(;i+1<read;i+=2)AddSample((short)(buffer[i]|(buffer[i+1]<<8)),sample++,duration,shape,sums,seen);
     if(i<read)odd=buffer[i];
    }
    process.WaitForExit();token.ThrowIfCancellationRequested();if(process.ExitCode!=0)throw new Exception(error);
   }
   for(int i=0;i<count;i++)if(seen[i]>0)shape.Rms[i]=(float)Math.Sqrt(sums[i]/seen[i]);
   return shape;
  }
  static void AddSample(short value,long sample,double duration,Shape shape,double[] sums,int[] seen){
   int bucket=(int)Math.Min(shape.Length-1,sample*shape.Length/(duration*8000));
   float amplitude=Math.Abs((int)value)/32768f;shape.Peak[bucket]=Math.Max(shape.Peak[bucket],amplitude);sums[bucket]+=amplitude*amplitude;seen[bucket]++;
  }
  public static float[] Peaks(Asset asset,int count,CancellationToken token){
   if(count<1)throw new ArgumentOutOfRangeException("count");
   var peaks=new float[count];double duration=asset.streams.Single().duration.Seconds;
   string args="-hide_banner -loglevel error -nostdin -i "+Tools.Q(asset.locator.path)+" -vn -ac 1 -ar 8000 -f s16le pipe:1";
   using(var process=Tools.Start(Tools.FFmpeg,args))using(token.Register(()=>{try{process.Kill();}catch{}})){
    string error="";process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)error+=e.Data+"\n";};process.BeginErrorReadLine();
    byte[] buffer=new byte[8192];long sample=0;int read;int odd=-1;
    while((read=process.StandardOutput.BaseStream.Read(buffer,0,buffer.Length))>0){
     token.ThrowIfCancellationRequested();int i=0;
     if(odd>=0){short value=(short)(odd|(buffer[0]<<8));int bucket=(int)Math.Min(count-1,sample*count/(duration*8000));peaks[bucket]=Math.Max(peaks[bucket],Math.Abs((int)value)/32768f);sample++;i=1;odd=-1;}
     for(;i+1<read;i+=2){short value=(short)(buffer[i]|(buffer[i+1]<<8));int bucket=(int)Math.Min(count-1,sample*count/(duration*8000));peaks[bucket]=Math.Max(peaks[bucket],Math.Abs((int)value)/32768f);sample++;}
     if(i<read)odd=buffer[i];
    }
    process.WaitForExit();token.ThrowIfCancellationRequested();if(process.ExitCode!=0)throw new Exception(error);
   }
   return peaks;
  }
 }

 public sealed class AudioExportPreset {
  public readonly string Id,Title,Extension,Codec,Options,Muxer;
  public readonly bool EmbeddedSubtitles;
  public AudioExportPreset(string id,string title,string extension,string codec,string options,string muxer,bool subtitles=false){Id=id;Title=title;Extension=extension;Codec=codec;Options=options;Muxer=muxer;EmbeddedSubtitles=subtitles;}
  public override string ToString(){return Title;}
 }
 public static class AudioRender {
  public static readonly AudioExportPreset[] Formats={
   new AudioExportPreset("wav16","WAV · PCM 16 bits","wav","pcm_s16le","","wav",true),
   new AudioExportPreset("wav24","WAV · PCM 24 bits","wav","pcm_s24le","","wav",true),
   new AudioExportPreset("wavfloat","WAV · PCM flotante 32 bits","wav","pcm_f32le","","wav",true),
   new AudioExportPreset("flac","FLAC · sin pérdida","flac","flac","","flac"),
   new AudioExportPreset("mp3","MP3 · 192 kb/s","mp3","libmp3lame","-b:a 192k","mp3"),
   new AudioExportPreset("m4a-aac","M4A · AAC 192 kb/s","m4a","aac","-b:a 192k","ipod"),
   new AudioExportPreset("m4a-alac","M4A · ALAC sin pérdida","m4a","alac","","ipod"),
   new AudioExportPreset("mp4-aac","MP4 · solo audio AAC 192 kb/s","mp4","aac","-b:a 192k -movflags +faststart+use_metadata_tags","mp4",true),
   new AudioExportPreset("mp4-alac","MP4 · solo audio ALAC","mp4","alac","-movflags +faststart+use_metadata_tags","mp4",true),
   new AudioExportPreset("mka-flac","MKA · audio FLAC","mka","flac","","matroska",true),
   new AudioExportPreset("mka-opus","MKA · audio Opus 160 kb/s","mka","libopus","-b:a 160k","matroska",true),
   new AudioExportPreset("ogg","OGG · Vorbis","ogg","libvorbis","-q:a 5","ogg"),
   new AudioExportPreset("opus","Opus · 160 kb/s","opus","libopus","-b:a 160k","opus"),
   new AudioExportPreset("aac","AAC · ADTS 192 kb/s","aac","aac","-b:a 192k","adts"),
   new AudioExportPreset("wma","WMA · 192 kb/s","wma","wmav2","-b:a 192k","asf")
  };
  static string N(double value){return value.ToString("0.#########",CultureInfo.InvariantCulture);}
  public static string Arguments(Project project,string output,double seek,double? stop=null,bool raw=false,double playbackSpeed=1,AudioExportPreset format=null,string subtitleInput=null,string subtitleCodec=null,string canonicalInput=null){
   return BuildArguments(project,output,seek,stop,raw,playbackSpeed,format,subtitleInput,subtitleCodec,canonicalInput,null);
  }
  static string BuildArguments(Project project,string output,double seek,double? stop,bool raw,double playbackSpeed,AudioExportPreset format,string subtitleInput,string subtitleCodec,string canonicalInput,string graphFile){
   if(playbackSpeed<.5||playbackSpeed>3)throw new Exception("Velocidad de escucha inválida.");
   if(raw&&(format!=null||subtitleInput!=null))throw new Exception("La preescucha PCM no admite otro formato.");
   bool waveMetadata=subtitleInput!=null&&format!=null&&format.Muxer=="wav"&&subtitleCodec=="riff-info";
   if(subtitleInput!=null&&(format==null||!format.EmbeddedSubtitles||String.IsNullOrEmpty(subtitleCodec)||!(waveMetadata||format.Muxer=="mp4"&&subtitleCodec=="mov_text"||format.Muxer=="matroska"&&new[]{"subrip","ass","webvtt"}.Contains(subtitleCodec))))throw new Exception("El formato elegido no admite esos subtítulos incorporados.");
   if(canonicalInput!=null&&(subtitleInput==null||format==null||format.Muxer!="mp4"&&format.Muxer!="matroska"))throw new Exception("El dato por palabra requiere un contenedor compatible y una pista legible.");
   Store.Validate(project);double length=project.Active.Length;
   double end=Math.Min(stop??length,length);
   if(length<=0||seek>=end)throw new Exception("No hay audio que exportar.");
   var clips=project.Active.clips.Where(c=>c.enabled&&c.End>seek&&c.timeline_start.Seconds<end&&project.Active.tracks.Find(t=>t.id==c.track_id).enabled).OrderBy(c=>c.timeline_start.Seconds).ToList();
   var args=new StringBuilder("-hide_banner -loglevel error -nostdin -y ");
   var graph=new List<string>{"anullsrc=r=48000:cl=stereo,atrim=duration="+N(end-seek)+"[silence]"};
   var channels=new List<string>{"[silence]"};int index=0;
   foreach(var clip in clips){
    var asset=project.assets.Find(a=>a.id==clip.asset_id);var stream=asset.streams.Find(s=>s.id==clip.stream_id);var track=project.Active.tracks.Find(t=>t.id==clip.track_id);
    if(stream.kind!="audio")throw new Exception("AudioRender solo acepta pistas de audio.");
    double audibleStart=Math.Max(seek,clip.timeline_start.Seconds),audibleEnd=Math.Min(end,clip.End);
    double audibleDuration=audibleEnd-audibleStart,sourceStart=clip.source_in.Seconds+(audibleStart-clip.timeline_start.Seconds)*clip.speed.Seconds;
    // MP3 decoding can begin with silent frames after a random seek. Decode the
    // preceding frames for the bit reservoir, then discard that audio in the graph.
    double lead=stream.codec=="mp3"?Math.Min(sourceStart,.35):0;
    double sourceDuration=audibleDuration*clip.speed.Seconds;
    args.Append("-ss "+N(sourceStart-lead)+" -t "+N(lead+sourceDuration)+" -i "+Tools.Q(asset.locator.path)+" ");
    double speed=clip.speed.Seconds;var tempo=new List<string>();while(speed>2){tempo.Add("atempo=2");speed/=2;}while(speed<0.5){tempo.Add("atempo=0.5");speed/=0.5;}if(speed!=1)tempo.Add("atempo="+N(speed));
    string label="a"+index;
    var effectFilters=clip.effects.Where(effect=>effect.enabled).Select(effect=>AudioEffects.Filter(effect,audibleDuration)).Where(filter=>!String.IsNullOrEmpty(filter)).ToList();
    string trim=lead>0?"start="+N(lead)+":end="+N(lead+sourceDuration):"duration="+N(sourceDuration);
    graph.Add("["+index+":"+stream.ordinal+"]atrim="+trim+",asetpts=PTS-STARTPTS,"+(tempo.Count==0?"":String.Join(",",tempo)+",")+"aresample=48000,aformat=channel_layouts=stereo,atrim=duration="+N(audibleDuration)+(effectFilters.Count==0?"":","+String.Join(",",effectFilters))+",atrim=duration="+N(audibleDuration)+",volume="+N(clip.gain_db+track.gain_db)+"dB,adelay="+((long)Math.Round((audibleStart-seek)*48000))+"S:all=1["+label+"]");
    channels.Add("["+label+"]");index++;
   }
   int subtitleIndex=-1,metadataIndex=-1;
   if(subtitleInput!=null&&!waveMetadata){subtitleIndex=index;args.Append("-i "+Tools.Q(subtitleInput)+" ");index++;}
   if(canonicalInput!=null&&format.Muxer=="mp4"){metadataIndex=index;args.Append("-f ffmetadata -i "+Tools.Q(canonicalInput)+" ");}
   graph.Add(String.Join("",channels)+"amix=inputs="+channels.Count+":duration=longest:normalize=0,atrim=duration="+N(end-seek)+",asetpts=PTS-STARTPTS"+(playbackSpeed==1?"":",atempo="+N(playbackSpeed))+"[out]");
   string filters=String.Join(";",graph);
   bool useGraphFile=graphFile!=null&&args.Length+filters.Length>20000;
   args.Append("-filter_complex_threads 1 "+(useGraphFile?"-/filter_complex "+Tools.Q(graphFile):"-filter_complex "+Tools.Q(filters))+" -map \"[out]\" -t "+N((end-seek)/playbackSpeed)+" -c:a "+(format==null?"pcm_s16le":format.Codec)+" -ar 48000 -ac 2 ");
   if(format!=null&&!String.IsNullOrWhiteSpace(format.Options))args.Append(format.Options+" ");
   if(subtitleIndex>=0)args.Append("-map "+subtitleIndex+":s:0 -c:s "+subtitleCodec+" -metadata:s:s:0 language=spa ");
   if(metadataIndex>=0)args.Append("-map_metadata "+metadataIndex+" ");
   if(canonicalInput!=null&&format.Muxer=="matroska")args.Append("-attach "+Tools.Q(canonicalInput)+" -metadata:s:t:0 filename=wordline-timed-text-v1.txt -metadata:s:t:0 mimetype=text/plain ");
   args.Append(raw?"-f s16le pipe:1":"-f "+(format==null?"wav":format.Muxer)+" "+Tools.Q(output));
   if(graphFile!=null&&args.Length+Tools.FFmpeg.Length+4>=32767)throw new Exception("El tramo tiene demasiados clips o rutas demasiado largas. Selecciona un tramo más corto.");
   if(useGraphFile)File.WriteAllText(graphFile,filters,new UTF8Encoding(false));
   return args.ToString();
  }
  public static string StreamArguments(Project project,double seek,double end,double playbackSpeed=1){return Arguments(project,null,seek,end,true,playbackSpeed);}
  internal static Process StartStream(Project project,double seek,double end,double playbackSpeed=1){
   string graph=NewGraphPath();
   try{
    var process=Tools.Start(Tools.FFmpeg,BuildArguments(project,null,seek,end,true,playbackSpeed,null,null,null,null,graph));
    // FFmpeg reads this option file during startup. Keep it until the process exits.
    if(File.Exists(graph)){process.Exited+=(s,e)=>RemoveGraph(graph);process.EnableRaisingEvents=true;}
    return process;
   }catch{RemoveGraph(graph);throw;}
  }
  static string NewGraphPath(){return Path.Combine(Path.GetTempPath(),"wordline-filtros-"+Store.Id()+".txt");}
  static void RemoveGraph(string file){try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}
  public static void RenderRange(Project project,string output,double start,double end,CancellationToken token){
   string graph=NewGraphPath();
   try{Tools.Run(Tools.FFmpeg,BuildArguments(project,output,start,end,false,1,null,null,null,null,graph),token);}
   finally{RemoveGraph(graph);}
  }
  public static void Export(Project project,string output,double seek,CancellationToken token){
   Export(project,output,seek,token,null,null,null,null);
  }
  public static void Export(Project project,string output,double seek,CancellationToken token,AudioExportPreset format,string subtitleInput,string subtitleCodec,string canonicalText){
   bool withText=canonicalText!=null;
   if(withText&&(format==null||!format.EmbeddedSubtitles||format.Muxer!="wav"&&subtitleInput==null))throw new Exception("Falta la pista legible o el contenedor no admite el contrato Wordline.");
   if(!withText&&subtitleInput==null&&subtitleCodec!=null)throw new Exception("Falta el texto de la pista de subtítulos.");
   if(withText&&format.Muxer=="wav"&&(subtitleInput!=null||subtitleCodec!="riff-info"))throw new Exception("WAV incorpora el TXT Wordline por palabra.");
   AudioMedia.Verify(project,token);string full=Path.GetFullPath(output),temp=Path.Combine(Path.GetDirectoryName(full),Path.GetFileNameWithoutExtension(full)+".partial-"+Store.Id()+".wav");
   if(format!=null)temp=Path.ChangeExtension(temp,format.Extension);
   string canonicalInput=null,graph=NewGraphPath();
   try{
    if(withText&&format.Muxer!="wav"){
     canonicalInput=Path.Combine(Path.GetTempPath(),"wordline-canonical-"+Store.Id()+(format.Muxer=="mp4"?".ffmeta":".txt"));
     string content=format.Muxer=="mp4"?";FFMETADATA1\nwordline_timed_text_v1="+Convert.ToBase64String(new UTF8Encoding(false).GetBytes(canonicalText))+"\n":canonicalText;
     File.WriteAllText(canonicalInput,content,new UTF8Encoding(false));
    }
    Tools.Run(Tools.FFmpeg,BuildArguments(project,temp,seek,null,false,1,format,subtitleInput,subtitleCodec,canonicalInput,graph),token);
    token.ThrowIfCancellationRequested();
    if(withText&&format.Muxer=="wav")WaveSubtitleMetadata.Append(temp,canonicalText);
    else if(subtitleInput!=null&&format.Muxer=="wav")WaveSubtitleMetadata.AppendGrouped(temp,Path.GetExtension(subtitleInput).TrimStart('.').ToLowerInvariant(),File.ReadAllText(subtitleInput,Encoding.UTF8));
    if(withText)WordlineTimedText.Verify(temp,format.Muxer,canonicalText,token);
    else if(subtitleInput!=null)WordlineTimedText.VerifyGrouped(temp,format.Muxer,subtitleInput,token);
    token.ThrowIfCancellationRequested();
    if(File.Exists(full))File.Replace(temp,full,null);else File.Move(temp,full);
   }finally{RemoveGraph(graph);if(File.Exists(temp))File.Delete(temp);if(canonicalInput!=null&&File.Exists(canonicalInput))File.Delete(canonicalInput);}
  }
 }

 public static class WaveSubtitleMetadata {
  const string Prefix="WORDLINE_TIMED_TEXT_VERSION=1\n";
  const string GroupedPrefix="WORDLINE_SUBTITLES_FORMAT=";
  static void FourCC(BinaryWriter writer,string value){writer.Write(Encoding.ASCII.GetBytes(value));}
  public static void Append(string wav,string content){AppendRaw(wav,Prefix+content);}
  public static void AppendGrouped(string wav,string format,string content){
   if(!TranscriptExport.Extensions.Contains(format))throw new Exception("Formato de subtítulos WAV no admitido.");
   AppendRaw(wav,GroupedPrefix+format+"\n"+content);
  }
  static void AppendRaw(string wav,string value){
   byte[] note=new UTF8Encoding(false).GetBytes(value);long commentLength=note.LongLength+1;
   long listLength=4+8+commentLength+(commentLength%2);
   using(var stream=new FileStream(wav,FileMode.Open,FileAccess.ReadWrite,FileShare.None))using(var reader=new BinaryReader(stream,Encoding.ASCII,true))using(var writer=new BinaryWriter(stream,Encoding.ASCII,true)){
    if(stream.Length<12||reader.ReadUInt32()!=0x46464952)throw new Exception("Solo se pueden añadir subtítulos a un WAV RIFF válido.");
    stream.Seek(8,SeekOrigin.Begin);if(reader.ReadUInt32()!=0x45564157)throw new Exception("Solo se pueden añadir subtítulos a un WAV RIFF válido.");
    long pad=stream.Length%2,total=stream.Length+pad+8+listLength;
    if(commentLength>UInt32.MaxValue||listLength>UInt32.MaxValue||total-8>UInt32.MaxValue)throw new Exception("El WAV supera el tamaño permitido por RIFF.");
    stream.Seek(0,SeekOrigin.End);if(pad!=0)writer.Write((byte)0);
    FourCC(writer,"LIST");writer.Write((uint)listLength);FourCC(writer,"INFO");FourCC(writer,"ICMT");writer.Write((uint)commentLength);writer.Write(note);writer.Write((byte)0);if(commentLength%2!=0)writer.Write((byte)0);
    stream.Seek(4,SeekOrigin.Begin);writer.Write((uint)(total-8));
   }
  }
  public static string Read(string wav){string raw=ReadRaw(wav);return raw!=null&&raw.StartsWith(Prefix,StringComparison.Ordinal)?raw.Substring(Prefix.Length):null;}
  public static string ReadGrouped(string wav,out string format){
   format=null;string raw=ReadRaw(wav);
   if(raw==null||!raw.StartsWith(GroupedPrefix,StringComparison.Ordinal))return null;
   int newline=raw.IndexOf('\n');if(newline<=GroupedPrefix.Length)return null;
   format=raw.Substring(GroupedPrefix.Length,newline-GroupedPrefix.Length).Trim().ToLowerInvariant();
   return TranscriptExport.Extensions.Contains(format)?raw.Substring(newline+1):null;
  }
  static string ReadRaw(string wav){
   using(var stream=new FileStream(wav,FileMode.Open,FileAccess.Read,FileShare.Read))using(var reader=new BinaryReader(stream,Encoding.ASCII)){
    if(stream.Length<12||reader.ReadUInt32()!=0x46464952){return null;}stream.Seek(8,SeekOrigin.Begin);if(reader.ReadUInt32()!=0x45564157)return null;
    while(stream.Position+8<=stream.Length){uint kind=reader.ReadUInt32(),length=reader.ReadUInt32();long next=stream.Position+length+(length%2);if(next>stream.Length)return null;
     if(kind==0x5453494c&&length>=12){long listEnd=stream.Position+length;if(reader.ReadUInt32()==0x4f464e49){while(stream.Position+8<=listEnd){uint tag=reader.ReadUInt32(),size=reader.ReadUInt32();long end=stream.Position+size+(size%2);if(end>listEnd)return null;
       if(tag==0x544d4349&&size<=Int32.MaxValue){byte[] bytes=reader.ReadBytes((int)size);return new UTF8Encoding(false,true).GetString(bytes).TrimEnd('\0');}
       stream.Position=end;
      }}
     }
     stream.Position=next;
    }
   }return null;
  }
 }

 public static class WordlineTimedText {
  public const string Version="1";
  public const string Mp4Tag="wordline_timed_text_v1";
  public const string MkaAttachment="wordline-timed-text-v1.txt";
  public static string Read(string file,string muxer,CancellationToken token){
   if(muxer=="wav")return WaveSubtitleMetadata.Read(file);
   if(muxer=="mp4"){
    string encoded=Tools.Run(Tools.FFprobe,"-v error -show_entries format_tags="+Mp4Tag+" -of default=noprint_wrappers=1:nokey=1 "+Tools.Q(file),token).Trim();
    return encoded.Length==0?null:new UTF8Encoding(false,true).GetString(Convert.FromBase64String(encoded));
   }
   if(muxer=="matroska"){
    string metadata=Tools.Run(Tools.FFprobe,"-v error -select_streams t -show_entries stream=index:stream_tags=filename,mimetype -of json "+Tools.Q(file),token);
    var info=Store.Json().Deserialize<Dictionary<string,object>>(metadata);
    int attachment=-1;
    foreach(var item in ((System.Collections.IEnumerable)info["streams"]).Cast<Dictionary<string,object>>()){
     var tags=item.ContainsKey("tags")?item["tags"] as Dictionary<string,object>:null;
     if(tags!=null&&tags.ContainsKey("filename")&&tags.ContainsKey("mimetype")&&Convert.ToString(tags["filename"])==MkaAttachment&&Convert.ToString(tags["mimetype"])=="text/plain"){
      attachment=Convert.ToInt32(item["index"]);break;
     }
    }
    if(attachment<0)return null;
    string extracted=Path.Combine(Path.GetTempPath(),"wordline-extracted-"+Store.Id()+".txt");
    try{
     Tools.Run(Tools.FFmpeg,"-hide_banner -loglevel error -dump_attachment:"+attachment+" "+Tools.Q(extracted)+" -i "+Tools.Q(file)+" -f null NUL",token);
     return new UTF8Encoding(false,true).GetString(File.ReadAllBytes(extracted));
    }finally{if(File.Exists(extracted))File.Delete(extracted);}
   }
   throw new Exception("Contenedor sin contrato Wordline.");
  }
  public static void Verify(string file,string muxer,string expected,CancellationToken token){
   string recovered=Read(file,muxer,token);
   if(!String.Equals(recovered,expected,StringComparison.Ordinal))throw new Exception("La exportación perdió los tiempos por palabra; no se guardó el archivo.");
   string streams=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=codec_type -of csv=p=0 "+Tools.Q(file),token);
   var types=streams.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).ToArray();
   if(types.Count(x=>x=="audio")!=1||types.Any(x=>x=="video")||types.Count(x=>x=="subtitle")!=(muxer=="wav"?0:1)||types.Count(x=>x=="attachment")!=(muxer=="matroska"?1:0))
    throw new Exception("El archivo exportado no tiene las pistas esperadas.");
  }
  public static void VerifyGrouped(string file,string muxer,string subtitleInput,CancellationToken token){
   if(muxer=="wav"){
    string kind;string recovered=WaveSubtitleMetadata.ReadGrouped(file,out kind);
    if(kind!=Path.GetExtension(subtitleInput).TrimStart('.').ToLowerInvariant()||recovered!=File.ReadAllText(subtitleInput,Encoding.UTF8))throw new Exception("No se pudieron recuperar los subtítulos agrupados del WAV.");
   }else{
    string streams=Tools.Run(Tools.FFprobe,"-v error -show_entries stream=codec_type -of csv=p=0 "+Tools.Q(file),token);
    var types=streams.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).ToArray();
    if(types.Count(x=>x=="audio")!=1||types.Count(x=>x=="subtitle")!=1||types.Any(x=>x=="video"))throw new Exception("La pista de subtítulos no quedó en el archivo exportado.");
   }
  }
 }

 public static class AudioPrecision {
  public static double NearestZeroCrossing(Project project,double at){
   if(project==null||project.Active==null||project.Active.Length<=0)return at;
   double start=Math.Max(0,at-.02),end=Math.Min(project.Active.Length,at+.02);
   if(end-start<1.0/48000)return at;
   using(var process=AudioRender.StartStream(project,start,end)){
    var error=new StringBuilder();process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(error)error.AppendLine(e.Data);};process.BeginErrorReadLine();
    using(var data=new MemoryStream()){
     process.StandardOutput.BaseStream.CopyTo(data);process.WaitForExit();
     if(process.ExitCode!=0)throw new Exception("No se pudo buscar el cruce por cero: "+error.ToString());
     byte[] pcm=data.ToArray();double best=Double.MaxValue,chosen=at;bool foundCrossing=false;int previous=0;
     for(int i=0;i+3<pcm.Length;i+=4){
      int left=(short)(pcm[i]|(pcm[i+1]<<8)),right=(short)(pcm[i+2]|(pcm[i+3]<<8));int sum=left+right;
      bool crossing=i>0&&(sum==0||previous==0||(sum<0)!=(previous<0));
      double time=start+i/4.0/48000,score=Math.Max(Math.Abs(left),Math.Abs(right))/32768.0+Math.Abs(time-at)/.02*.05;
      if((crossing&&!foundCrossing)||(crossing==foundCrossing&&score<best)){foundCrossing=crossing;best=score;chosen=time;}
      previous=sum;
     }
     return TimeGrid.Snap(chosen,project.Active.tracks.FirstOrDefault(t=>t.kind=="audio"));
    }
   }
  }
 }
}
