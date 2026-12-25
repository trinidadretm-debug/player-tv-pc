# Cambios

## 1.1.5

**Música**
- Nuevo: cola de reproducción. Con clic derecho en una canción, álbum, artista, carpeta o mezcla puedes ponerla a continuación o añadirla a la cola. Suena antes de seguir con lo que tenías puesto.
- Nuevo: vista de la cola (botón junto al volumen) para ver lo que viene, cambiar el orden, quitar canciones o vaciarla.
- Nuevo: «Mezclas para ti» en Inicio, listas que se rellenan solas: «Más escuchadas», «Añadidas hace poco» y «Hace tiempo que no escuchas».
- La cola también se maneja con el mando.

## 1.1.4

**Video**
- Nuevo: «Continuar viendo». Cada película guarda el minuto en que la dejas y se retoma desde ahí. Las que tienes a medias salen en una fila al principio, con lo que les falta.
- Nuevo: barra roja en las miniaturas con la parte ya vista, y botón «Desde el principio» en el reproductor.
- Nuevo: carga sola los subtítulos que estén junto al video o en su carpeta «Subs», con el español primero.
- Nuevo: menú de subtítulos y audio (botón CC o tecla C) para elegir idioma, quitarlos o cargar un archivo.
- La fila «Continuar viendo» también se maneja con el mando.

**TV**
- Si una guía llega cortada del servidor, se aprovecha todo lo que sí llegó.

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
