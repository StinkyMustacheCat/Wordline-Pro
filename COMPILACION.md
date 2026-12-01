# Compilar Wordline en Windows x64

## Avalonia 0.40.0

1. Instala el SDK de .NET 8 x64 y ejecuta `./Build.ps1` desde `Wordline-Avalonia-0.40.0`. El script restaura las dependencias de NuGet y genera el cliente y el motor en `work/publish/Wordline-Pro-0.40.0-win-x64/`.
2. La compilación predeterminada usa .NET 8 instalado. Para incluir el runtime de .NET, ejecuta `./Build.ps1 -SelfContained`. Esa salida lleva el sufijo `-autocontenido`. Obtén FFmpeg y FFprobe x64 y coloca ambos ejecutables en la carpeta `runtime/`, junto a `Wordline.exe`. La compilación de referencia usa FFmpeg 9.0.1 Essentials de Gyan. Para montajes densos, FFmpeg debe admitir `-/filter_complex`.
3. Abre `Wordline.exe`. Para forzar el dibujo por software, usa `Wordline-Software.cmd`. La transcripción de esta versión se ejecuta por CPU.

## Transcripción local

En las rutas de esta sección, `<app>` es la carpeta que contiene el ejecutable. Para WinForms coincide con la carpeta de sus fuentes.

| Ruta | Preparación |
| --- | --- |
| `<app>/runtime/python/python.exe` | Instala Python 3.11 x64 en `<app>/runtime/python`. Desde `<app>`, ejecuta `./runtime/python/python.exe -m pip install faster-whisper==1.2.1`. |
| `<app>/runtime/asr/wordline_asr.pyc` | Para Avalonia, ejecuta `./Build.ps1 -PythonPath <ruta-a-python.exe>` desde su carpeta de fuentes. Añade `-SelfContained` si quieres mantener ese tipo de compilación. Para WinForms, el script compila el módulo al encontrar Python en la ruta anterior. |
| `<app>/runtime/models/asr/` | Descarga `model.bin`, `config.json`, `tokenizer.json` y `vocabulary.txt` del [modelo SYSTRAN faster-whisper-small](https://huggingface.co/Systran/faster-whisper-small/tree/main). |

El modelo se lee desde disco y el reconocimiento usa CPU con `int8`. Para ver las licencias de las dependencias, consulta los [avisos de terceros](THIRD_PARTY_NOTICES.md).

## WinForms 0.35.0

1. Coloca FFmpeg y FFprobe en `Wordline-WinForms-0.35.0/runtime/`. Prepara Python 3.11 en la ruta indicada arriba. Para transcribir, instala también el modelo y las dependencias Python.
2. Ejecuta `./Build.ps1` desde `Wordline-WinForms-0.35.0`. Usa el compilador de .NET Framework de Windows y deja el ejecutable y las bibliotecas junto a las fuentes.

## Pruebas

El [README de Avalonia](Wordline-Avalonia-0.40.0/README.md) documenta las pruebas de Smart Join, Parallel Word y limpieza. Las pruebas visuales requieren una sesión de escritorio de Windows. Las pruebas de voz con modelos reales requieren una muestra externa en español.
