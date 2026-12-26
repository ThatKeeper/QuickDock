# UI/UX · Dirección visual

## Idea
Un muelle: superficie oscura y tranquila donde las cosas atracan un momento y salen. El teclado es el protagonista, así que **la tecla dibujada** es el motivo de la marca: aparece en cada acción y enseña el atajo mientras se usa.

## Color
| Token | Oscuro | Claro |
|---|---|---|
| Fondo | `#10161A` | `#F1F4F4` |
| Superficie | `#172026` | `#FFFFFF` |
| Elevada | `#1F2A31` | `#E6EBEC` |
| Línea | `#2A373F` | `#D3DADC` |
| Texto | `#E6ECEE` | `#152025` |
| Texto secundario | `#93A3AB` | `#55666E` |
| Acento (Baliza) | `#FF8552` | `#C4481A` |

El acento marca una sola cosa por pantalla: lo seleccionado o la acción principal. Hay cinco acentos y color libre.

## Tipografía
Segoe UI Variable (Segoe UI en Windows 10) para la interfaz; Cascadia Mono o Consolas para disparadores, código y teclas. Iconos: Segoe Fluent Icons con reserva MDL2.

## Forma
Ventanas flotantes de una columna: búsqueda, lista, pie con teclas. La página principal usa listas y divisores; no hay rejillas de tarjetas iguales. Radio 8 por defecto.

## Movimiento
Los paneles aparecen en 110 ms (opacidad y 6 px) y se ocultan al instante: se abren decenas de veces al día. Moverse con las flechas no se anima. «Reducidas» deja solo la opacidad; «Ninguna» quita todo. Se respeta la preferencia de Windows.

## Accesibilidad
Todo control tiene nombre para lectores, foco visible y contraste mínimo 4,5:1 en texto. El estado nunca depende solo del color.
