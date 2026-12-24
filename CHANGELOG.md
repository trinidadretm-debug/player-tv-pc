# Cambios

## 1.1.3

Primera versión publicada en GitHub. Revisión completa del código, con estas correcciones:

**TV y guía**
- Las flechas ↑ ↓ ya no se atascan ni vuelven atrás en canales que comparten identificador, y la lista rápida marca solo el canal que se está viendo.
- Marcar o quitar un favorito desde la vista Favoritos ya no cambia de canal.
- «Ahora» solo muestra un programa si de verdad está en emisión.
- Al llegar la guía, la ficha muestra el programa en emisión y no uno que ya terminó.
- Los programas sin hora válida se descartan en lugar de aparecer a la hora actual.
- Una descarga cortada de la guía ya no borra la última guía buena.
- Si una lista de internet no responde, se usa su última copia en vez de cargar otra lista.
- Al cambiar de lista rápidamente ya no se mezclan canales ni guías.
- Cabo Verde, Jordania y Ucrania ya no salen con la bandera de otro país.
- Al volver rápido desde Radio, Música o Video, el canal ya no se queda parado.

**Música**
- Al terminar la cola, el botón de reproducir vuelve a funcionar a la primera.
- «Siguiente» en la última canción ya no descoloca la cola.
- Si una canción falla y eliges otra, ya no se salta tu elección.

**Video**
- Se puede volver a reproducir un video terminado.
- Cerrar un enlace mientras carga ya no deja sonando el video de fondo.
- El botón de subtítulos recorre las pistas reales.
- Las duraciones de más de 24 horas se muestran bien.

**Datos e instalador**
- Listas, favoritos, historial y biblioteca se guardan de forma segura: un corte no los deja a medias, y si un archivo está dañado se conserva una copia antes de escribir.
- El registro de errores ya no crece sin límite.
- El instalador incluye .NET y retira los archivos que ya no usa la versión nueva.
