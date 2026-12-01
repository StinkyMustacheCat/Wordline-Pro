# Wordline Pro · Avalonia 0.37.0 Preview 1

Consulta la [guía de compilación](../COMPILACION.md) y la [licencia](../LICENSE).

- `src/Wordline.Core` contiene reglas de edición, historial y texto.
- `src/Wordline.Media` se encarga de audio, FFmpeg y reconocimiento.
- `src/Wordline.Engine` ofrece operaciones de edición que también pueden usarse sin interfaz.
- `src/Wordline.Avalonia` contiene el cliente de escritorio.
- `src/ASR` contiene el motor de reconocimiento por CPU en Python.

La preview incluye la forma de onda, edición básica, transcripción, reanálisis por selección, revisión de texto, WordFinder y limpieza asistida.

Para repetir la prueba del motor, ejecuta `dotnet run --project tests/Wordline.Checks -- <app> <proyecto-0.35.wordline> work/checks`. Usa un proyecto de prueba con un medio de unos cinco minutos, una palabra, un marcador y un ajuste de ganancia. Añade `software` o `auto` para la prueba de ventana y, opcionalmente, la ruta de una muestra de voz en español como quinto argumento para probar ASR.

