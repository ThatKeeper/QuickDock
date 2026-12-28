# Descartar cambios y resolver repetidos al importar

Aprobado el 28-12-2026.

**Para qué:** poder salir de un editor sin guardar y decidir qué pasa cuando lo importado ya existe.

## Descartar
- El aviso de cambios sin guardar ofrece «Guardar y seguir», «Descartar» y «Cancelar» (snippets, plantillas, automatizaciones y recordatorios).
- «Descartar», junto a «Guardar» y visible solo con cambios, vuelve a lo último guardado. En un elemento nuevo, lo quita.

## Importar
- Repetido = mismo tipo y mismo nombre o disparador, sin distinguir mayúsculas. Prioridad: nombre y disparador, nombre, disparador. Cada elemento propio casa con uno solo del archivo.
- Lo idéntico se omite sin preguntar. Lo demás se decide uno a uno o para todos, antes de escribir nada:
  - **Omitir** (inicial): se queda el propio.
  - **Reemplazar**: entra el del archivo; se conservan favorito y usos.
  - **Combinar**: se queda el propio, se rellenan sus campos vacíos y se añade debajo el contenido que falte. Plantillas: se unen las etiquetas. Automatizaciones: se suman las acciones. No se ofrece si hay una imagen: no se puede unir con texto. Repetirlo no duplica.
  - **Conservar ambos**: entra como «Nombre (2)».
- Un disparador o atajo ocupado nunca se duplica: se conserva el propio o el importado llega sin él.
- Las automatizaciones importadas, reemplazadas o combinadas quedan desactivadas.
- Todo va en una transacción: si algo falla, no se aplica nada.

## Enfoques
- **Plan y aplicación separados en `ImportExport`** (elegido): la lógica se prueba sin ventanas.
- Preguntar uno a uno durante la importación: más simple, pero molesto con muchos y a medias si se cancela.
- Combinar solo rellenando vacíos: descartado por el usuario; casi nunca haría nada.
