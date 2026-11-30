# Wordline Pro

Este repositorio publica únicamente el código fuente y la documentación de dos versiones de Wordline Pro. No incluye ejecutables, bibliotecas compiladas, runtimes, modelos de voz, grabaciones ni paquetes portables.

| Carpeta | Contenido |
| --- | --- |
| `Wordline-WinForms-0.35.0` | Cliente WinForms, núcleo, motor de audio, código Python de reconocimiento, pruebas, iconos y documentación. |
| `Wordline-Avalonia-0.36.0` | Cliente Avalonia y bibliotecas `Wordline.Engine`, `Wordline.Core` y `Wordline.Media`. Incluye pruebas del motor y de la ventana. |

WinForms y Avalonia son dos puntos de la migración. WinForms usa .NET Framework y su copia del núcleo. Avalonia usa .NET 8 y llama a `Wordline.Engine`. Se conservan las dos implementaciones para poder reconstruir cada versión. El reconocimiento de voz de WinForms está en `src/ASR/wordline_asr.py`. Avalonia 0.36.0 cubre edición básica y reproducción.

Consulta [COMPILACION.md](COMPILACION.md) para compilar localmente. FFmpeg, Python y los modelos se obtienen y configuran por separado; no se incluyen en el repositorio ni se copian a sus compilaciones. Avalonia se restaura desde NuGet y sus ensamblados de terceros solo aparecen en resultados locales de compilación.

El código y los iconos originales de Wordline están bajo MIT; consulta [LICENSE](LICENSE). Las dependencias externas conservan sus propias licencias y condiciones, resumidas en [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Esa licencia no cubre paquetes, runtimes, modelos ni otros materiales de terceros.

`SHA256-FUENTES.csv` registra las huellas SHA-256 de los archivos del repositorio, excepto el propio manifiesto.
