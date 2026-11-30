# Compilar las dos versiones

Este repositorio contiene solo fuentes. Los resultados de compilación son locales y no son una distribución preparada para compartir. No subas ejecutables, DLL, carpetas `runtime`, modelos ni archivos de audio a GitHub.

## Wordline Avalonia 0.36.0

1. En Windows x64, instala el SDK de .NET 8. Los proyectos restauran Avalonia 11.2.5 por NuGet.
2. Ejecuta `Build.ps1` desde esa subcarpeta. El resultado de desarrollo queda bajo `work/publish/`; usa el runtime de .NET 8 instalado en el equipo y no incluye FFmpeg.
3. Para usar funciones de medios, crea `runtime/` junto a `Wordline.exe` y coloca ahí, por tu cuenta, `ffmpeg.exe` y `ffprobe.exe`. La documentación de la copia local menciona Gyan FFmpeg `9.0.1-essentials_build`, pero este repositorio no incluye ni verifica esos binarios, sus hashes ni su fuente correspondiente. Revisa las condiciones exactas de la copia que obtengas.

Para comprobar el motor y la ventana con un proyecto de referencia, consulta `Wordline-Avalonia-0.36.0/README.md`.

## Wordline WinForms 0.35.0

1. En Windows x64, usa el compilador incluido en .NET Framework que indica `Build.ps1`.
2. Ejecuta `Build.ps1` desde esa subcarpeta. Compila en el árbol local y exige herramientas y runtimes locales; estos no se incluyen en el repositorio.
3. Para reconocimiento, prepara por separado Python y sus dependencias, y coloca el modelo CTranslate2 en `runtime/models/asr/`. Las versiones documentadas de referencia son Python 3.11.14, faster-whisper 1.2.1, CTranslate2 4.8.2, PyAV 18.1.0, NumPy 2.4.6 y ONNX Runtime 1.30.0; no hay lockfile ni se redistribuyen aquí. El script selecciona CPU con `int8`.
4. FFmpeg/FFprobe, Python, paquetes y modelo son entradas externas: no los copies a una publicación, zip o portable sin comprobar las licencias, avisos y obligaciones de fuente de cada archivo exacto.

`Test.ps1` y `Test-Stability.ps1` generan sus muestras acústicas de prueba. `Test-Asr.ps1` requiere además una muestra de voz en español en `tests/fixtures/speech-es.wav`; no se incluye aquí. Usa solo audios cuya redistribución esté autorizada.

Los scripts locales de empaquetado de WinForms se excluyen deliberadamente de esta publicación fuente. No se publica ningún portable ni ejecutable.
