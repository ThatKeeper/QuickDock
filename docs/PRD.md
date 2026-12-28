# PRD · QuickDock

## Qué es
Un proceso residente para Windows 10 (1809+) y 11 que reúne portapapeles persistente, expansión de texto, automatizaciones, herramientas de texto y lanzador. Todo se maneja con el teclado y funciona sin Internet ni cuenta.

## Principios
Velocidad, teclado primero, personalización, ligereza, diseño. Si chocan, gana el que va antes.

## Requisitos funcionales
| Id | Requisito | Criterio de aceptación |
|---|---|---|
| C1 | Historial persistente de texto, código, URL, correo, número, imagen, archivos y contenido enriquecido | Lo copiado aparece en el panel y sobrevive a un reinicio |
| C2 | Panel flotante (`Ctrl+Shift+V`) | Flechas, Enter, Ctrl+Enter, Supr, Ctrl+F y Esc funcionan sin ratón |
| C3 | Favoritos, fijados, carpetas, etiquetas, filtros, búsqueda | La búsqueda ignora mayúsculas y tildes |
| C4 | Duplicados y similares | Copiar lo mismo sube el elemento y suma al contador; los similares se pliegan |
| C5 | Selección múltiple, combinar, cola de pegado, secuencias | Los elementos salen en el orden en que se marcaron |
| C6 | Protección | Se respetan los formatos de exclusión de Windows, las apps y ventanas excluidas, y se detectan secretos |
| E1 | Expansión global | Un disparador se sustituye en cualquier app no elevada |
| E2 | Variables, campos y formulario flotante | `{nombre}` abre formulario; `{cursor}` coloca el cursor |
| E3 | Reglas por snippet | Tecla de activación, mayúsculas, límite de palabra, apps, retraso, método de inserción |
| E4 | Deshacer y conflictos | Retroceso inmediato devuelve el disparador; el editor avisa de choques |
| A1 | Automatizaciones por bloques | Disparador, atajo o ejecución manual; queda registro |
| T1 | Herramientas de texto | Sobre la selección o el portapapeles, con vista previa |
| L1 | Lanzador | Apps, archivos, web, snippets, clips, herramientas, cálculo, automatizaciones y ajustes |
| H1 | Doce herramientas integradas ([`HERRAMIENTAS.md`](HERRAMIENTAS.md)) | Cada una se abre desde el menú y con `>`, manda sus resultados al portapapeles de QuickDock y recuerda su estado |
| H2 | Archivos | Ninguna conversión modifica el original |
| H3 | Avisos | Recordatorios y enfoque funcionan con la ventana cerrada |
| S1 | Estadísticas locales | Día, semana y mes; la fórmula del tiempo ahorrado está a la vista |
| X1 | Importar y exportar JSON | Ida y vuelta sin pérdidas; lo que ya existe se omite, reemplaza, combina o conserva doble, a elección; las automatizaciones importadas o cambiadas quedan desactivadas |
| X2 | Descartar cambios | Todo editor con «Guardar» permite volver a lo guardado o salir sin guardar |

## Requisitos no funcionales
- Paneles visibles en menos de 100 ms tras el atajo.
- CPU en reposo cercana a 0 %. Sin sondeo: todo llega por eventos de Windows.
- Ninguna conexión de red iniciada por QuickDock. Abrir una web es siempre una acción del usuario en su navegador.
- El teclado solo se escucha si la expansión está activa y hay algún disparador activo.

## Fuera de alcance
Sincronización, cuentas, IA, tienda de extensiones, telemetría.

## Datos personales
Correo, teléfono, dirección, firma, nombre y GitHub empiezan vacíos. La primera vez que un snippet los necesita, QuickDock los pide y los guarda en el perfil. Nunca inserta un valor inventado.
