# Wordline Pro Avalonia 0.36.0

Preview local para Windows x64 en una carpeta independiente de Wordline 0.35.0.

- `src/Wordline.Core` contiene las reglas del proyecto, historial, edición y texto, portadas desde 0.35.0.
- `src/Wordline.Media` contiene FFmpeg, waveform y audio de Windows.
- `src/Wordline.Engine` ofrece las operaciones de una sesión para un cliente gráfico, una prueba o una futura integración local.
- `src/Wordline.Avalonia` gestiona ventanas, selección, atajos, visualización y transporte.

Compila localmente con `Build.ps1`. El resultado queda en `work/publish/`, usa
el runtime de .NET 8 instalado y no contiene FFmpeg/FFprobe. Para usar funciones
de medios, obtén esos binarios por separado y colócalos en `runtime/` junto al
ejecutable. No compartas la carpeta de compilación como portable: contiene
dependencias NuGet y no es una distribución de terceros preparada.
Para repetir la verificación, ejecuta `dotnet run --project tests/Wordline.Checks -- . <proyecto-0.35> work/checks`.
El proyecto usado por esta prueba debe tener un medio, alrededor de cinco minutos de audio, una palabra, un marcador y un ajuste de ganancia.
Añade `software` o `auto` para incluir la prueba de una ventana real en ese modo.
