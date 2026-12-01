# Avisos y dependencias de terceros

La licencia [GPL v3 de Wordline](LICENSE) cubre el código y los iconos originales de esta edición. Se conserva el [aviso MIT histórico](notices/Wordline-MIT-earlier.txt) para el material procedente de la edición anterior. Los permisos otorgados para esa edición siguen sujetos a sus términos originales.

| Componente obtenido por separado | Licencia o referencia |
| --- | --- |
| Avalonia Desktop y Fluent 11.2.5 | MIT. [Aviso de Avalonia](https://github.com/AvaloniaUI/Avalonia/blob/11.2.5/licence.md) |
| .NET 8 | Consulta las [licencias y avisos de .NET](https://github.com/dotnet/core/blob/main/license-information.md) para los componentes concretos. El script de Avalonia usa .NET instalado por defecto y ofrece una salida autocontenida. |
| Python 3.11 | Licencia de la Python Software Foundation y avisos de componentes incorporados. [Avisos de Python](https://docs.python.org/3.11/license.html) |
| faster-whisper y CTranslate2 | MIT. [faster-whisper](https://github.com/SYSTRAN/faster-whisper/blob/master/LICENSE) · [CTranslate2](https://github.com/OpenNMT/CTranslate2/blob/master/LICENSE) |
| Whisper Small convertido por SYSTRAN | MIT, según su [ficha de modelo](https://huggingface.co/Systran/faster-whisper-small). El `model.bin` usado como referencia coincidió con SHA-256 `3e305921506d8872816023e4c273e75d2419fb89b24da97b4fe7bce14170d671`. |
| PyAV, NumPy y ONNX Runtime | PyAV: BSD-3-Clause. NumPy: BSD-3-Clause y licencias adicionales por componente. ONNX Runtime: MIT. Revisa también los avisos de las bibliotecas nativas de los paquetes que instales. [PyAV](https://github.com/PyAV-Org/PyAV) · [NumPy](https://github.com/numpy/numpy/blob/main/LICENSE.txt) · [ONNX Runtime](https://github.com/microsoft/onnxruntime/blob/main/LICENSE) |
| FFmpeg y FFprobe | La licencia depende de la compilación. Los binarios Gyan 9.0.1 Essentials de la instalación de referencia declaran GPL-3.0-or-later al ejecutar `-L`. [Licencia de FFmpeg](https://ffmpeg.org/legal.html) |

Este inventario describe las dependencias principales de la publicación de fuentes. Una distribución binaria necesitaría inventariar los archivos y versiones exactos, incluir sus avisos de terceros y cumplir las condiciones aplicables, como proporcionar acceso al código fuente correspondiente de FFmpeg si se redistribuye esa compilación GPL. Aquí se distribuyen únicamente nuestras fuentes, iconos y documentación.

