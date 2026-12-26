# HERRAMIENTAS · Inventario

Doce módulos en cuatro categorías. Todos funcionan sin Internet, se abren con `>` en el lanzador y admiten un atajo global propio (Configuración → Atajos). La estrella del título los pasa a Favoritos.

## Texto y documentos
| Módulo | Orden | Qué hace |
|---|---|---|
| Markdown | `> markdown` | Editor con colores y vista previa, modos editor / dividido / vista previa, sin distracciones, pestañas, guardado automático, recientes, búsqueda y contadores. Importa `.md`; exporta MD, HTML, PDF y TXT |
| Comparador | `> compare` | Dos paneles sincronizados, cambios por palabras o caracteres, ignorar espacios, mayúsculas o líneas vacías, saltar entre diferencias, copiarlas y exportar |
| Plantillas | `> templates` | Biblioteca con categorías, etiquetas, campos y vista previa. Usa el motor de los snippets: con disparador, se expanden igual |

## Desarrollo
| Módulo | Orden | Qué hace |
|---|---|---|
| JSON | `> json` | Formatear, minificar, validar con línea y columna, árbol editable, búsqueda, JSONPath, claves duplicadas, comparar, YAML / CSV / XML y datos de ejemplo |
| Color | `> color` | Selector, HEX / RGB / HSL / HSV con alfa, **cuentagotas global con lupa**, paletas (también desde una imagen) y contraste WCAG |
| Identificadores | `> uuid` | UUID, GUID, tokens y texto aleatorio con generador criptográfico. Las huellas (SHA-256, SHA-512, MD5) van en otra pestaña |

## Archivos y multimedia
| Módulo | Orden | Qué hace |
|---|---|---|
| Convertidor | `> convert` | TXT, MD, HTML, DOCX y PDF · JSON, YAML, CSV y XML · ZIP, TAR y TAR.GZ. Por lotes, con progreso y cancelación |
| Imágenes | `> image` | PNG, JPG, WEBP, BMP, GIF, TIFF e ICO. Recortar, girar, redimensionar, comprimir, varios anchos y comparación antes / después |
| Códigos QR | `> qr` | Crea nueve tipos, con colores y logo, en PNG o SVG. Lee de archivo, portapapeles o cámara. Un enlace leído se enseña y solo se abre si lo confirmas |

## Productividad
| Módulo | Orden | Qué hace |
|---|---|---|
| Enfoque | `> focus` · `> focus 40` | 25 / 5 / 15 ajustables, descanso largo cada 4, tiempo libre, ventana flotante, registro y semana |
| Calculadora | `> calc 25*4` | Básica, científica, unidades e historial |
| Recordatorios | `> remind 30m Revisar correo` | Fecha, repetición, prioridad, posponer y búsqueda. Avisan con la ventana cerrada |

`> remind` entiende `30m`, `mañana 9:00`, `tomorrow 09:00`, `viernes 10:00`, `cada día 18:00` o `every day 18:00`. Si algo es ambiguo (`3/4`, `a las 5`), enseña cada lectura para que elijas.

## Límites
- **PDF → texto** saca solo el texto, sin formato. Un PDF escaneado no contiene texto y no se reconoce.
- **DOCX** conserva títulos, listas, tablas, enlaces y estilos básicos, no el diseño de la página.
- **Office antiguo, RAR, 7Z, audio y vídeo** necesitan programas externos. QuickDock dice cuál y no los usa.
- **Imágenes en Markdown**: solo se muestran las locales; las de Internet no se descargan.
- **Los recordatorios** necesitan que QuickDock esté abierto en la bandeja. Lo que venza con la app cerrada avisa al arrancar.
- **El cuentagotas** no puede leer contenido protegido (DRM), que Windows entrega en negro.
