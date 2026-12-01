# Wordline Pro 0.35.0 — fuentes

Esta carpeta contiene fuentes, iconos y documentación. La publicación pública no incluye ejecutables, DLL compiladas, runtimes, modelos ni grabaciones. El código y los iconos originales están cubiertos por la [licencia GPL v3](../LICENSE) de esta publicación; las dependencias conservan sus licencias propias.

## Compilación y uso local

Compila con `Build.ps1` después de preparar las dependencias externas descritas en [COMPILACION.md](../COMPILACION.md). El ejecutable y las DLL se generan localmente; no están incluidos en el repositorio. Mantén los archivos compilados y la carpeta `runtime` en la misma ubicación al ejecutar una compilación local.

Wordline importa audio WAV/MP3/M4A y otros formatos admitidos por FFmpeg. La edición se hace sobre una sola forma de onda continua: arrastra para seleccionar y pulsa Supr para eliminar y juntar el audio posterior. Ctrl+C/X/V copia, corta y pega; Ctrl+rueda amplía el tiempo y Mayús+rueda los picos. Espacio reproduce o pausa. Grabar crea una toma conservada como WAV en `Recordings`. Los originales no se modifican.

Los proyectos nuevos se guardan como `.wordline`, con copias automáticas tras guardar por primera vez. Se abren los antiguos `.wordline-edit.json`. Las rutas a los medios son relativas cuando es posible; si un original se mueve, Wordline pide reubicarlo y comprueba su huella.

La zona inferior muestra palabras y tramos pendientes de revisión sincronizados con la onda. «Analizar audio» propone palabras con tiempos estimados. En la franja de texto, un clic selecciona el segmento; F2 o Ctrl+clic permite corregir **solo el texto** y Supr elimina solo ese segmento. Doble clic selecciona el tramo de audio. «Eliminar audio» corta el sonido y cierra el hueco. Un tramo sin palabras puede quedar marcado como «Posible voz» o «Sonido sin identificar» y se puede reanalizar. «Voz ininteligible» se puede marcar tras escuchar.

El espacio central se divide en tres franjas ajustables: segmentos de texto, onda de audio y texto continuo. Entre la onda y el texto hay una barra fija de reproducción, grabación, análisis, eliminación y navegación entre marcadores. En la franja superior arrastra el centro para mover un segmento o sus bordes para cambiar su duración; la selección del audio sigue el gesto en tiempo real. Un clic en un hueco selecciona el intervalo completo entre segmentos. Por defecto los segmentos no atraviesan otros; Alt al soltar reemplaza el texto cubierto. Ajustar un segmento manualmente confirma su tiempo; el borde naranja se reserva para posibles desajustes causados por operaciones de audio. Los cortes parciales conservan el fragmento restante y lo marcan para revisar. Ctrl+rueda no aleja más allá de la vista completa ni acerca indefinidamente.

Debajo de Revisiones, «Exportar subtítulos» abre primero un selector visible de SRT, WebVTT, ASS, SSA, TTML, SBV, LRC y TXT; después se elige dónde guardarlo, con la extensión ya fijada. Los formatos de subtítulos agrupan palabras en frases legibles; el TXT enumera cada palabra con inicio y fin en segundos de precisión milisegundo, e incluye huecos. Un hueco sin texto se rotula «SIN TEXTO», no silencio; «PAUSA» solo aparece si se marcó como verificada. También distingue voz ininteligible y avisos de revisión.

Desde 0.34.4, WAV, MP4 solo audio y MKA pueden transportar el TXT Wordline por palabra dentro del audio. La 0.34.5 recupera ese texto al importar; si falta, admite pistas legibles de MP4/MKA y formatos de texto previamente incrustados en WAV como segmentos por bloque. No estima tiempos individuales de palabras a partir de una frase. Al reexportar, una transcripción por bloques conserva sus cues sin declararse como dato canónico por palabra. El contrato exacto está en `docs/CONTRATO-WORDLINE-MGT-v1.md`.

«Buscar voz» o Ctrl+F abre WordFinder sin cambiar la edición actual. Busca palabras y frases en el montaje y en los medios originales transcritos, sin distinguir mayúsculas, acentos ni puntuación; opcionalmente admite coincidencias parciales. Cada resultado muestra archivo, tiempo, contexto y precisión del texto. «Ir al montaje» selecciona el tramo cuando sigue presente allí; «Escuchar» reproduce el fragmento, también si la toma original ya no está en el montaje. No modifica audio ni transcripciones. Los medios sin transcribir no producen resultados.

Durante la grabación la onda avanza en tiempo real y el texto provisional llega por bloques según la velocidad del equipo. Al detener se vuelve a analizar la toma. El motor usa Whisper local con tiempos estimados por palabra, no alineamiento forzado de WhisperX; escucha los límites antes de hacer cortes precisos desde el texto.

## Desarrollo local

- `Build.ps1`: compila Wordline directamente en esta carpeta principal.
- `Test.ps1` y `Test-Asr.ps1`: prueban edición, persistencia, interfaz y reconocimiento local.
- `Test-Stability.ps1`: compara sesiones de cinco minutos y montajes densos. El argumento `-Playback` prueba también reproducción prolongada a volumen bajo en la salida actual de Windows.
- Los scripts de empaquetado incremental y portable son herramientas locales y se excluyen de la publicación fuente. No uses esta copia para distribuir binarios de terceros.
- `src\Core`: edición y persistencia; código heredado e integrado en este proyecto.
- `src\Media`: inspección, waveform y render de audio.
- `src\UI`: ventana, línea de tiempo, texto y revisión.
- `src\ASR`: código fuente del motor local de reconocimiento.
- `runtime`: ubicación local para FFmpeg, FFprobe, Python y el modelo; ninguno se incluye ni se publica aquí.
- `work`: archivos temporales de pruebas y preparación de entregas.
- `outputs`: entregas locales, excluidas de la publicación fuente.

Las referencias a los portables 0.22.0 y 0.27.0 describen entregas históricas locales. No se incluyen ni se publican con este repositorio.

El icono de `.wordline` en el Explorador se activa opcionalmente con `Registrar-Icono-Proyecto.ps1` desde la ubicación definitiva del portable. No se modifica Windows automáticamente; si luego mueves la carpeta, ejecuta de nuevo el script.

No hay remoto ni pasos de Git en el flujo de trabajo. La interfaz conserva la disposición del checkpoint con el icono y la gama azul de Wordline Pro.

La 0.13.0 conserva como propuesta visible una palabra que Whisper sugirió pero el detector de voz no confirmó. Se muestra como tramo dudoso para escuchar y reanalizar, sin convertirla automáticamente en texto definitivo. La 0.14.0 importa SRT o WebVTT junto a Exportar, con vista previa y sin alterar audio. La 0.15.0 propone silencios medidos, muletillas y repeticiones en «Limpieza…»; no corta nada automáticamente. Los cortes elegidos dejan marcadores y un Ctrl+Z revierte el lote. La 0.16.0 añade un gadget flotante en tres tamaños, con onda en vivo, grabar/detener, pausa, silencio del micrófono y ajustes. La 0.17.0 activa T para dictar por bloques sin grabar una toma permanente, o simultáneamente con la grabación. Si el campo activo de otra aplicación es editable y verificable, Wordline escribe allí; si no, conserva el texto en el panel ampliado del gadget. No inserta texto en contraseñas ni en controles no verificables. El audio temporal del dictado sin grabación se elimina al terminar normalmente; un cierre inesperado puede dejarlo en la carpeta temporal de Windows. Detener una toma grabada conserva el WAV y desencadena el análisis final habitual. Efectos, multipista, vídeo y composición siguen fuera.

La 0.18.0 añade cierre visible y Copiar/Limpiar al gadget, estados de botones y ventana ampliada que no queda siempre encima al usar Alt+Tab. La 0.19.0 ordena barra y menús, con marcadores en su propio contexto, Pegar desactivado sin audio copiado y «Conservar solo la selección». La 0.20.0 hace que una selección se reproduzca una sola vez y añade velocidad de escucha visible hasta 3× con ajuste fino. La 0.21.0 graba desde el lector hasta el final de una selección y concentra micrófono y entrada previa en la tuerca; fuera de la selección graba libremente. La 0.22.0 es la cota de prueba manual integral de este flujo, no una promesa de estabilidad final. El contrato con Prometheus/MGT sigue aplazado. Consulta `PRUEBAS-MANUALES.txt`.

La 0.27.0 reunió las cotas 0.23–0.27: control flotante de ganancia de selección, atajo Ctrl+Mayús+Z para rehacer, gadget con botón de apertura/cierre, panel lateral de efectos con buscador, preescucha y bypass, y 17 efectos locales organizados por categorías. El proyecto conserva una cadena de efectos por clip y el original permanece intacto. La 0.35.0 corrige problemas de historial, guardado y renderizado detectados en las pruebas. Los resultados y pendientes de verificación se registran en `docs/REFERENCIA-ESTABILIDAD-0.35.0.md`.

Para medir reconocimiento con tus audios, prepara una referencia TXT revisada a mano con una línea `inicio fin palabra` por palabra, en segundos. `Measure-Asr.ps1 -Audio ruta.wav -Reference referencia.txt` informa WER, palabras cubiertas, palabras señaladas para revisar, omisiones y error mediano de bordes. Sin una referencia humana, ninguna cifra de precisión sería fiable.
