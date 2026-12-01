# Compilar Wordline en Windows x64

## Avalonia 0.37.0 Preview 1

1. Instala el SDK de .NET 8. Ejecuta `Build.ps1` desde `Wordline-Avalonia-0.37.0-preview.1`. Restaura Avalonia 11.2.5 mediante NuGet y compila en `work/publish/Wordline-Pro-0.37.0-Preview-1-win-x64/`.
2. Instala .NET 8 para ejecutar esa compilación. Coloca tus binarios x64 de FFmpeg y FFprobe en `runtime/`, junto a `Wordline.exe`. Wordline usa FFmpeg como proceso separado. La compilación de referencia local fue Gyan FFmpeg 9.0.1 Essentials. Para montajes densos, FFmpeg debe admitir `-/filter_complex`.
3. Abre `Wordline.exe` o `Wordline-Software.cmd` si quieres forzar el dibujo por software.

### Habilitar transcripción por CPU

En las rutas de esta tabla, `<app>` es la carpeta que contiene el ejecutable.

| Ruta de ejecución | Contenido que debes preparar |
| --- | --- |
| `<app>/runtime/python/python.exe` | Python 3.11 x64 con faster-whisper instalado. En la instalación de Python para Windows, puedes elegir `<app>/runtime/python` como destino. Instala dependencias con `runtime/python/python.exe -m pip install faster-whisper==1.2.1` desde `<app>`. |
| `<app>/runtime/asr/wordline_asr.pyc` | Ejecuta `Build.ps1 -PythonPath <ruta-a-python.exe>` desde la carpeta de fuentes. Usa Python 3.11 para generar el módulo con la misma versión con la que se ejecutará. |
| `<app>/runtime/models/asr/` | Coloca `model.bin`, `config.json`, `tokenizer.json` y `vocabulary.txt` del [modelo SYSTRAN faster-whisper-small](https://huggingface.co/Systran/faster-whisper-small/tree/main). |

En la instalación de referencia, Python era 3.11.14 y las versiones de CTranslate2, PyAV, NumPy y ONNX Runtime eran 4.8.2, 18.1.0, 2.4.6 y 1.30.0, respectivamente. Estas versiones documentan el entorno probado. Los modelos se leen de archivos locales y el reconocimiento selecciona CPU con `int8`.

## WinForms 0.35.0

1. Prepara FFmpeg, FFprobe y Python 3.11 bajo `Wordline-WinForms-0.35.0/runtime/` siguiendo las rutas de arriba. Para voz, instala también el modelo y las dependencias de Python.
2. Ejecuta `Build.ps1` desde `Wordline-WinForms-0.35.0`. Usa el compilador de .NET Framework de Windows y genera el ejecutable, las bibliotecas de Wordline y el módulo ASR.

Las pruebas de voz requieren una muestra externa `tests/fixtures/speech-es.wav`. Para ejecutar las pruebas visuales de Avalonia se necesita una sesión de escritorio de Windows. Consulta el [README de Avalonia](Wordline-Avalonia-0.37.0-preview.1/README.md) para el comando y los datos de prueba.

