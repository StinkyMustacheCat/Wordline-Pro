# Continuidad local de Wordline Pro

Base preparada: **0.1.1**, editor de audio no destructivo con icono y paleta Wordline Pro.

Estado al 0.2.0: las cuatro entregas están compiladas; la 0.2.0 queda como punto de pausa para que el usuario pruebe la edición y la grabación con su equipo y sus archivos. No se han hecho cambios en Prometheus ni se ha publicado ningún repositorio.

## Versiones hacia la prueba manual

1. **0.1.2 — onda continua:** selección temporal, eliminación que cierra el hueco, inserción, undo/redo y exportación sin modificar originales. Proyectos `.wordline-edit.json` existentes compatibles.
2. **0.1.3 — fluidez de edición:** cortar/copiar/pegar, ajustes de selección, atajos, zoom temporal y vertical de picos, reproducción rápida desde el lector y de la selección.
3. **0.1.4 — grabación:** seleccionar micrófono, niveles de entrada y grabar en el lector con inserción o sobrescritura. Cada toma se conserva como WAV original recuperable.
4. **0.2.0 — prueba manual:** corregir fallos de integración, comprobar archivos largos y sesiones interrumpidas, congelar funciones y entregar portable completo para ensayo.

El diseño mantiene una sola forma de onda visible. Los fragmentos de origen permanecen como referencias internas para que las operaciones sean no destructivas. Efectos, transcripción, IA, vistas Texto/Revisión, vídeo y composición se posponen.

Las entregas 0.1.2–0.1.4 fueron incrementales con solo los archivos necesarios para ejecutar la nueva versión. La 0.2.0 se planteó como ZIP portable para prueba manual. Esas entregas históricas no forman parte de esta publicación fuente.
