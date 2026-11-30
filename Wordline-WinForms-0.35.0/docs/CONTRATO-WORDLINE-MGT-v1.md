# Contrato de texto temporizado Wordline → MGT, versión 1

Wordline entrega texto y tiempos. MGT decide la plantilla, la animación y el aspecto. MOV queda fuera de esta versión.

## Dato canónico

El dato canónico es **exactamente** el contenido UTF-8 sin BOM que Wordline exporta como TXT. Se mantienen sus saltos CRLF y el formato existente:

```text
UNIDAD: segundos (precisión de milisegundos)
FORMATO: inicio fin contenido

0.130 0.420 Hola,
0.421 0.620 canción
0.620 0.750 [SIN TEXTO 0.130]
```

Cada inicio y fin se expresa en segundos con tres decimales. Las marcas entre corchetes distinguen huecos sin texto, pausas verificadas y otras revisiones; un hueco no equivale necesariamente a silencio. Este contrato no transporta parámetros de animación. La precisión intercambiada es de **milisegundos**, igual a la del TXT actual.

## Ubicación dentro de cada archivo

| Salida | Dato canónico v1 | Subtítulos legibles |
| --- | --- | --- |
| TXT | Archivo completo | El propio TXT |
| WAV | Comentario RIFF `LIST/INFO/ICMT`: bytes UTF-8 de `WORDLINE_TIMED_TEXT_VERSION=1\n` seguidos del TXT exacto; terminador NUL de RIFF | No hay pista reproducible de subtítulos |
| MP4 solo audio | Etiqueta de formato `wordline_timed_text_v1`: Base64 de los bytes UTF-8 exactos del TXT | Una pista `MOV_TEXT` agrupada |
| MKA | Adjunto Matroska `wordline-timed-text-v1.txt`, MIME `text/plain`, con los bytes UTF-8 exactos del TXT | Una pista seleccionable SRT, ASS o WebVTT agrupada |

La pista legible puede agrupar palabras y **no** sustituye el dato canónico para animación palabra por palabra. SRT y VTT independientes siguen exportándose desde el panel de texto. Al desmarcar «Incluir subtítulos dentro del archivo», WAV, MP4 y MKA se exportan sin dato canónico ni pista legible.

Desde Wordline 0.34.5, la importación prefiere este dato canónico. Si no existe, puede recuperar una pista de texto de MP4/MKA o subtítulos guardados anteriormente en WAV. Cada cue se conserva como un segmento con tiempo de bloque; no se divide artificialmente en palabras. Si se vuelve a exportar ese material, MP4/MKA llevan solo la pista legible y WAV guarda el SRT agrupado en `LIST/INFO/ICMT` con cabecera `WORDLINE_SUBTITLES_FORMAT=srt\n`. Ninguno de esos archivos se etiqueta como dato canónico v1 por palabra. LRC solo tiene marcas de inicio: Wordline estima los finales y los marca para revisión.

## Lectura y validación

1. Leer el dato canónico según el contenedor. En WAV, reconocer la primera línea de versión y retirar solo esa línea; en MP4, decodificar Base64; en MKA, extraer el adjunto con el nombre y MIME indicados.
2. Decodificar UTF-8 y analizar el TXT con la precisión de tres decimales. Usar las marcas de hueco como intervalos de revisión, no como palabras pronunciadas.
3. Si falta la identificación v1, no atribuir tiempos originales por palabra a la pista agrupada. Podrá tratarse como subtítulos por bloque o como otro formato de importación.

Wordline relee cada archivo exportado antes de confirmarlo y compara el TXT recuperado con el original, además de comprobar las pistas esperadas. Los ejemplos adjuntos usan audio de prueba sintético: sirven para probar el contrato y sus tiempos, no para evaluar reconocimiento de voz.
