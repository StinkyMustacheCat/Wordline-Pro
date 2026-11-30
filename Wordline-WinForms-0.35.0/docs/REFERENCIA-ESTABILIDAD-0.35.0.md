# Wordline Pro 0.35.0 · Referencia de estabilidad

La referencia se obtuvo en Windows x64 con un Ryzen 9 3900 y el runtime local de Wordline. Sirve para comparar el flujo actual con el futuro cliente Avalonia.

| Prueba | Resultado en este equipo |
| --- | --- |
| Onda de un MP3 de cinco minutos, 90.000 puntos solicitados | Aproximadamente 0,30 s |
| Edición de ese proyecto | Deshacer y rehacer recuperaron clips, texto y marcadores. Guardar y reabrir conservó el montaje, la ganancia y la copia anterior. El hash del original se mantuvo. |
| Exportación FLAC del montaje de cinco minutos | Aproximadamente 0,8 s. Se verificó la duración. |
| Exportación WAV de 128 recortes MP3 de 50 ms | Aproximadamente 0,5 s. Se verificaron los 6,4 s y la señal en cada fragmento. |
| Reproducción de Windows | 120 s de material a 2×, con pausa y reanudación. El cursor quedó quieto durante la pausa y alcanzó el final. |
| Transcripción local por CPU | La muestra de voz en español produjo palabras temporizadas. El análisis provisional produjo palabras y un tono de control quedó como sonido sin identificar. |

Los tiempos son mediciones locales sobre una señal sintética. El resultado de voz corresponde a la muestra breve incluida en las pruebas. Para evaluar palabras omitidas y error de límites en narraciones reales hace falta un corpus con referencias humanas. `Measure-Asr.ps1` acepta ese corpus archivo por archivo.

Se corrigió la reutilización de números de revisión tras deshacer y editar en otra rama. La apertura de otro proyecto avisa si hay cambios pendientes, y el guardado automático omite escrituras repetidas de la misma revisión. La ventana espera a que termine una exportación activa antes de cerrar.

Los grafos extensos de FFmpeg se pasan por archivo temporal para evitar el límite de longitud de comandos de Windows. Aún existe un límite cuando los argumentos de entrada por sí solos lo superan. El decodificador usa un breve tramo previo para que los recortes MP3 con inicio desplazado conserven su señal.

Para repetir las pruebas desde la carpeta de código local, ejecuta `Build.ps1`, `Test.ps1`, `Test-Asr.ps1` y `Test-Stability.ps1 -Playback`. La última prueba emite un tono muy bajo por la salida actual de Windows.

## Comprobaciones manuales pendientes

1. En un proyecto de prueba, graba cinco minutos con un micrófono físico. Cierra y vuelve a abrir el gadget durante la toma. Pausa, reanuda y detén. Escucha el final y confirma que se conservó el WAV.
2. Regraba dentro de una selección y detén antes del final. Comprueba que se conserva el tramo que quedó por grabar. Revisa una toma interrumpida y comprueba su recuperación.
3. Usa una narración real de producción con varias tomas, cortes y efectos. Compara la escucha con el archivo exportado y revisa los subtítulos al principio, en los empalmes y al final. Usa ese mismo proyecto como referencia para Avalonia.
