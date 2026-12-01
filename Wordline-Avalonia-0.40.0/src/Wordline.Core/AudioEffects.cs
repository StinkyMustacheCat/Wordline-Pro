using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Wordline.Editing {
 public sealed class AudioEffect {
  public string id;
  public string kind;
  public bool enabled=true;
  public Dictionary<string,double> values=new Dictionary<string,double>();
 }
 public sealed class EffectSetting {
  public readonly string Key,Label,Unit;
  public readonly double Minimum,Maximum,Default;
  public EffectSetting(string key,string label,string unit,double minimum,double maximum,double initial){Key=key;Label=label;Unit=unit;Minimum=minimum;Maximum=maximum;Default=initial;}
 }
 public sealed class EffectDefinition {
  public readonly string Kind,Category,Title,Description;
  public readonly EffectSetting[] Settings;
  public EffectDefinition(string kind,string category,string title,string description,params EffectSetting[] settings){Kind=kind;Category=category;Title=title;Description=description;Settings=settings;}
 }
 public static class AudioEffects {
  static EffectSetting P(string key,string label,string unit,double min,double max,double initial){return new EffectSetting(key,label,unit,min,max,initial);}
  public static readonly EffectDefinition[] Catalog={
   new EffectDefinition("fade-in","Amplitud y dinámica","Fundido de entrada","Sube gradualmente el nivel del tramo.",P("duration","Duración","s",.01,10,.5)),
   new EffectDefinition("fade-out","Amplitud y dinámica","Fundido de salida","Baja gradualmente el nivel del tramo.",P("duration","Duración","s",.01,10,.5)),
   new EffectDefinition("compressor","Amplitud y dinámica","Compresor","Controla las diferencias entre partes fuertes y suaves.",P("threshold","Umbral","dB",-60,0,-18),P("ratio","Relación","×",1,20,3),P("attack","Ataque","ms",.1,200,20),P("release","Liberación","ms",10,2000,250)),
   new EffectDefinition("multiband","Amplitud y dinámica","Compresor multibanda","Cuatro bandas con cruces, compresión y ganancia independientes.",
    P("cross1","Cruce graves","Hz",60,350,160),P("cross2","Cruce medios","Hz",500,3500,1200),P("cross3","Cruce agudos","Hz",4000,12000,6000),
    P("threshold0","Umbral graves","dB",-60,-1,-24),P("ratio0","Relación graves","×",1,10,2),P("gain0","Ganancia graves","dB",-12,12,0),P("attack0","Ataque graves","ms",1,100,15),P("release0","Liberación graves","ms",20,1000,200),P("bypass0","Activo graves","sí/no",0,1,1),
    P("threshold1","Umbral bajos medios","dB",-60,-1,-20),P("ratio1","Relación bajos medios","×",1,10,2),P("gain1","Ganancia bajos medios","dB",-12,12,0),P("attack1","Ataque bajos medios","ms",1,100,12),P("release1","Liberación bajos medios","ms",20,1000,180),P("bypass1","Activo bajos medios","sí/no",0,1,1),
    P("threshold2","Umbral medios altos","dB",-60,-1,-18),P("ratio2","Relación medios altos","×",1,10,2),P("gain2","Ganancia medios altos","dB",-12,12,0),P("attack2","Ataque medios altos","ms",1,100,8),P("release2","Liberación medios altos","ms",20,1000,140),P("bypass2","Activo medios altos","sí/no",0,1,1),
    P("threshold3","Umbral agudos","dB",-60,-1,-18),P("ratio3","Relación agudos","×",1,10,1.5),P("gain3","Ganancia agudos","dB",-12,12,0),P("attack3","Ataque agudos","ms",1,100,5),P("release3","Liberación agudos","ms",20,1000,100),P("bypass3","Activo agudos","sí/no",0,1,1),
    P("output","Salida","dB",-12,6,0)),
   new EffectDefinition("limiter","Amplitud y dinámica","Limitador","Evita que los picos superen el techo configurado.",P("limit","Techo","dB",-18,0,-1)),
   new EffectDefinition("normalize","Amplitud y dinámica","Normalización de sonoridad","Ajusta la sonoridad hacia un objetivo.",P("target","Objetivo","LUFS",-30,-12,-20)),
   new EffectDefinition("voice-level","Amplitud y dinámica","Nivelador de voz","Equilibra frases suaves y fuertes.",P("peak","Pico objetivo","×",.3,.99,.85),P("expansion","Expansión máxima","×",1,8,2)),
   new EffectDefinition("highpass","Filtro y EQ","Filtro paso alto","Reduce graves y retumbes.",P("frequency","Frecuencia","Hz",20,2000,80)),
   new EffectDefinition("lowpass","Filtro y EQ","Filtro paso bajo","Reduce agudos por encima del corte.",P("frequency","Frecuencia","Hz",1000,20000,12000)),
   new EffectDefinition("equalizer","Filtro y EQ","Ecualizador paramétrico","Realza o atenúa una banda.",P("frequency","Frecuencia","Hz",20,18000,3000),P("width","Ancho","Hz",20,8000,1000),P("gain","Ganancia","dB",-18,18,0)),
   new EffectDefinition("bass","Filtro y EQ","Graves","Refuerza o atenúa los graves.",P("frequency","Frecuencia","Hz",40,400,120),P("gain","Ganancia","dB",-18,18,0)),
   new EffectDefinition("treble","Filtro y EQ","Agudos","Refuerza o atenúa los agudos.",P("frequency","Frecuencia","Hz",1000,12000,4000),P("gain","Ganancia","dB",-18,18,0)),
   new EffectDefinition("denoise","Ruido y restauración","Reducción de ruido FFT","Reduce ruido de fondo constante.",P("reduction","Reducción","dB",1,35,12)),
   new EffectDefinition("denoise-profile","Ruido y restauración","Reducción con huella","Mide un tramo de ruido y aplica su perfil espectral al audio seleccionado.",P("reduction","Reducción","dB",1,35,12)),
   new EffectDefinition("declick","Ruido y restauración","Eliminar chasquidos","Atenúa impulsos breves sin usar transcripción."),
   new EffectDefinition("declip","Ruido y restauración","Restaurar picos recortados","Reconstruye picos saturados cuando es posible."),
   new EffectDefinition("deesser","Ruido y restauración","De-esser","Atenúa sibilancias en la voz.",P("intensity","Intensidad","×",.05,1,.5)),
   new EffectDefinition("gate","Ruido y restauración","Puerta de ruido","Atenúa pasajes por debajo de un umbral.",P("threshold","Umbral","dB",-80,-10,-45)),
   new EffectDefinition("echo","Retardo y eco","Eco","Añade repeticiones cortas.",P("delay","Retardo","ms",20,900,250),P("decay","Caída","×",.05,.85,.35)),
   new EffectDefinition("reverb","Reverberación","Ambiente breve","Aproxima una reverberación corta con retardos; no es idéntica a Audition.",P("size","Tamaño","ms",25,160,75),P("wet","Intensidad","×",.05,.6,.25)),
   new EffectDefinition("phaser","Modulación","Phaser","Movimiento de fase.",P("speed","Velocidad","Hz",.1,2,.5)),
   new EffectDefinition("flanger","Modulación","Flanger","Modulación de retardo corto.",P("speed","Velocidad","Hz",.1,2,.5)),
   new EffectDefinition("stereo-width","Imagen estéreo","Anchura estéreo","Ajusta la amplitud del campo estéreo.",P("width","Anchura","×",.02,2,1))
   ,new EffectDefinition("pitch-shift","Tiempo y tono","Cambiar tono","Semitonos y centésimas se suman en un único cambio sin alterar la duración.",P("semitones","Tono","semitonos",-12,12,0),P("cents","Centésimas","cents",-99,99,0))
  };
  public static EffectDefinition Find(string kind){return Catalog.FirstOrDefault(x=>x.Kind==kind);}
  public static AudioEffect Create(string kind){var definition=Find(kind);if(definition==null)throw new Exception("Efecto desconocido.");var effect=new AudioEffect{id=Store.Id(),kind=kind};foreach(var parameter in definition.Settings)effect.values[parameter.Key]=parameter.Default;if(kind=="denoise-profile")for(int i=0;i<15;i++)effect.values["band"+i]=-60;return effect;}
  public static void Validate(AudioEffect effect){
   if(effect==null||String.IsNullOrEmpty(effect.id)||effect.values==null)throw new Exception("Efecto inválido.");var definition=Find(effect.kind);if(definition==null)throw new Exception("Efecto no compatible: "+effect.kind);
   if(effect.values.Count!=definition.Settings.Length+(effect.kind=="denoise-profile"?15:0))throw new Exception("Parámetros incompletos del efecto.");
   foreach(var parameter in definition.Settings){double value;if(!effect.values.TryGetValue(parameter.Key,out value)||Double.IsNaN(value)||Double.IsInfinity(value)||value<parameter.Minimum||value>parameter.Maximum)throw new Exception("Parámetro inválido: "+parameter.Label);}
   if(effect.kind=="denoise-profile")for(int i=0;i<15;i++){double band;if(!effect.values.TryGetValue("band"+i,out band)||Double.IsNaN(band)||Double.IsInfinity(band)||band< -80||band> -20)throw new Exception("La huella de ruido es inválida.");}
  }
  static string N(double n){return n.ToString("0.########",CultureInfo.InvariantCulture);}
  static string Multiband(AudioEffect effect){
   Func<string,double> v=key=>effect.values[key];var bands=new List<string>();
   for(int i=0;i<4;i++){
    string suffix=i.ToString(CultureInfo.InvariantCulture);bool active=v("bypass"+suffix)>=.5;
    double threshold=active?v("threshold"+suffix):-80,ratio=active?v("ratio"+suffix):1,gain=active?v("gain"+suffix):0;
    double attack=v("attack"+suffix)/1000,release=v("release"+suffix)/1000;
    string points=active?"-80/"+N(-80+gain)+","+N(threshold)+"/"+N(threshold+gain)+",0/"+N(threshold-threshold/ratio+gain):"-80/-80,0/0";
    double crossover=i==0?v("cross1"):i==1?v("cross2"):i==2?v("cross3"):22000;
    bands.Add(N(attack)+","+N(release)+" 6 "+points+" "+N(crossover));
   }
   return "mcompand=args='"+String.Join(" | ",bands)+"',volume="+N(Math.Pow(10,v("output")/20))+",alimiter=limit=0.98";
  }
  public static string Filter(AudioEffect effect,double duration){
   Validate(effect);if(!effect.enabled)return null;
   Func<string,double> v=key=>effect.values[key];
   switch(effect.kind){
    case "fade-in":return "afade=t=in:d="+N(Math.Min(duration,v("duration")));
    case "fade-out":return "afade=t=out:st="+N(Math.Max(0,duration-v("duration")))+":d="+N(Math.Min(duration,v("duration")));
    case "compressor":return "acompressor=threshold="+N(Math.Pow(10,v("threshold")/20))+":ratio="+N(v("ratio"))+":attack="+N(v("attack"))+":release="+N(v("release"));
    case "multiband":return Multiband(effect);
    case "limiter":return "alimiter=limit="+N(Math.Pow(10,v("limit")/20));
    case "normalize":return "loudnorm=I="+N(v("target"))+":LRA=7:TP=-1.5";
    case "voice-level":return "speechnorm=p="+N(v("peak"))+":e="+N(v("expansion"))+":c=2";
    case "highpass":return "highpass=f="+N(v("frequency"));
    case "lowpass":return "lowpass=f="+N(v("frequency"));
    case "equalizer":return "equalizer=f="+N(v("frequency"))+":width_type=h:width="+N(v("width"))+":gain="+N(v("gain"));
    case "bass":return "bass=f="+N(v("frequency"))+":g="+N(v("gain"));
    case "treble":return "treble=f="+N(v("frequency"))+":g="+N(v("gain"));
    case "denoise":return "afftdn=nr="+N(v("reduction"));
    case "denoise-profile":return "afftdn=nr="+N(v("reduction"))+":nt=custom:bn="+String.Join("|",Enumerable.Range(0,15).Select(i=>N(v("band"+i))));
    case "declick":return "adeclick";
    case "declip":return "adeclip";
    case "deesser":return "deesser=i="+N(v("intensity"));
    case "gate":return "agate=threshold="+N(Math.Pow(10,v("threshold")/20));
    case "echo":return "aecho=0.8:0.9:"+N(v("delay"))+":"+N(v("decay"));
    case "reverb":return "aecho=0.8:0.9:"+N(v("size"))+"|"+N(v("size")*1.8)+":"+N(v("wet"))+"|"+N(v("wet")*.55);
    case "phaser":return "aphaser=speed="+N(v("speed"));
    case "flanger":return "flanger=speed="+N(v("speed"));
    case "stereo-width":return "stereotools=slev="+N(v("width"));
    case "pitch-shift":return "rubberband=pitch="+N(Math.Pow(2,(v("semitones")+v("cents")/100)/12))+":tempo=1:formant=preserved:pitchq=quality";
    default:throw new Exception("Efecto no compatible.");
   }
  }
 }
}
