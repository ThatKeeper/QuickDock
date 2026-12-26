# UI/UX · Dirección visual

## Idea
Un muelle: superficie oscura y tranquila donde las cosas atracan un momento y salen. El teclado es el protagonista, así que **la tecla dibujada** es el motivo de la marca: aparece en cada acción y enseña el atajo mientras se usa.

## Color
| Token | Oscuro | Claro |
|---|---|---|
| Fondo | `#0D0D1C` | `#F6F4FD` |
| Barra lateral (degradado) | `#1E1D42` → `#0F0F21` | `#FFFFFF` → `#EDE8FB` |
| Superficie | `#15152B` | `#FFFFFF` |
| Elevada | `#221F42` | `#EAE5F9` |
| Línea | `#312D57` | `#D8D1EE` |
| Texto | `#F1EEFA` | `#1B1838` |
| Texto secundario | `#A7A2C6` | `#5C567F` |
| Acento (QuickDock) | `#A67CFF` | `#6D35E8` |

El acento marca una sola cosa por pantalla: lo seleccionado o la acción principal. Hay seis acentos y color libre. La paleta sale del logo; los botones principales y los interruptores llevan un degradado del acento, como el trazo de la Q.

## Tipografía
Segoe UI Variable (Segoe UI en Windows 10) para la interfaz; Cascadia Mono o Consolas para disparadores, código y teclas. Iconos: Segoe Fluent Icons con reserva MDL2.

## Forma
Ventanas flotantes de una columna: búsqueda, lista, pie con teclas. La página principal usa listas y divisores; no hay rejillas de tarjetas iguales. Radio 8 por defecto.

## Movimiento
Todo se mueve con muelles (`Controls/Motion.cs`): «Soft» se asienta casi sin rebote (páginas, listas, paneles) y «Lively» rebota (interruptores, botones, avisos, logo).

- **Nada bloquea.** El foco y el teclado responden desde el primer instante; se puede escribir y pegar mientras algo se mueve. Todo se interrumpe desde donde esté.
- **Con dirección.** La página nueva llega desde abajo o desde arriba según su sitio en el menú; las pestañas, de lado. El contenido entra como una ola.
- **La selección viaja.** En listas, filtros y menú, el fondo se desliza al elemento nuevo. La marca del menú se estira al salir y se recoge al llegar.
- **Ventanas.** Los paneles suben 26 px y los avisos salen del borde inferior. Se mueve la ventana entera, porque el acrílico lo pinta Windows. Los paneles se cierran al instante: detrás viene un pegado.
- **Tema y acento.** Los colores nuevos se abren en círculo desde el ratón.
- **Rueda del ratón** con inercia (`Controls/SmoothScroll.cs`).
- Mientras algo se desplaza se dibuja como textura: el texto ajustado al píxel avanzaría a saltos.

«Reducidas» deja solo la opacidad; «Ninguna» quita todo. Se respeta la preferencia de Windows.

## Accesibilidad
Todo control tiene nombre para lectores, foco visible y contraste mínimo 4,5:1 en texto. El estado nunca depende solo del color.
