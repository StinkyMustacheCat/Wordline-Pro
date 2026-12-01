# Wordline Pro Avalonia 0.40.0

Cliente de Wordline para Windows x64. Consulta [compilación y dependencias](../COMPILACION.md) y [licencias](../THIRD_PARTY_NOTICES.md).

- `src/Wordline.Core` contiene el modelo de proyecto, el historial, la edición y las funciones de transcripción y alineación.
- `src/Wordline.Media` contiene la lectura y el renderizado de audio, la forma de onda y la reproducción en Windows.
- `src/Wordline.Engine` expone las operaciones de una sesión sin depender de Avalonia.
- `src/Wordline.Avalonia` contiene las ventanas, el transporte y las herramientas de edición.
- `src/ASR` contiene el procesamiento de voz con faster-whisper.

## Ejecutar las pruebas

Compila el cliente y copia FFmpeg y FFprobe a su `runtime/`. Desde la carpeta de fuentes, guarda en `$app` la ruta al directorio del ejecutable. Los comandos siguientes usan PowerShell.

```powershell
dotnet run --project tests/Wordline.Checks -- $app --join work/checks/smart-join software
dotnet run --project tests/Wordline.Checks -- $app --parallel work/checks/parallel-word software
dotnet run --project tests/Wordline.Checks -- $app --takes work/checks/takes software
```

Las pruebas usan señales generadas y transcripciones de ejemplo. Para las pruebas del motor sin abrir ventanas, omite `software`.

La prueba de regresión con WinForms requiere un proyecto de referencia 0.35.0 con un medio accesible de más de 290 segundos, una palabra, un marcador y un ajuste de ganancia. Para probar también el reconocimiento, prepara el runtime de voz y proporciona una muestra WAV con más de cinco palabras en español.

```powershell
dotnet run --project tests/Wordline.Checks -- $app $proyecto work/checks/referencia software $muestra
```
