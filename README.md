# Wordline Pro

Wordline es un editor local de audio y transcripción para Windows x64. La publicación reúne los dos clientes, sus motores y las pruebas.

| Carpeta | Contenido |
| --- | --- |
| [Avalonia 0.40.0](Wordline-Avalonia-0.40.0/) | Cliente actual, motor independiente `Wordline.Engine`, bibliotecas de edición y audio, reconocimiento por CPU y pruebas. |
| [WinForms 0.35.0](Wordline-WinForms-0.35.0/) | Cliente de referencia, con grabación, gadget de dictado, efectos y exportaciones de audio y subtítulos. |

## Cambios en Avalonia

- **0.38.0** incorpora Smart Join para escuchar y ajustar fundidos en empalmes de audio, y exportar el resultado en WAV.
- **0.39.0** incorpora Parallel Word para comparar el guion con la transcripción, escuchar tomas alternativas y saltar a cada tramo.
- **0.40.0** amplía la limpieza asistida con revisión de tomas y arranques, voz sin texto, escucha de empalmes, ajuste de límites y aplicación por lote. Los cortes dejan marcas visibles y se deshacen en un paso.

La grabación, el gadget, los efectos y la exportación avanzada siguen disponibles en WinForms mientras continúa la migración a Avalonia.

## Compilación y licencia

[Compilar en Windows](COMPILACION.md) · [GPL v3](LICENSE) · [Avisos de terceros](THIRD_PARTY_NOTICES.md)

Copyright © 2026 StinkyMustacheCat. El código y los iconos originales de esta publicación se ofrecen bajo la GNU General Public License, versión 3 exclusivamente (`GPL-3.0-only`). Los [avisos históricos](notices/) acompañan al material procedente de versiones anteriores.

La publicación contiene fuentes, iconos y documentación. Las dependencias de ejecución se obtienen por separado. `SHA256-FUENTES.csv` permite comprobar los archivos de esta copia local.
