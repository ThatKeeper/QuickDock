# BACKEND · Servicios y persistencia

## Datos
`%LOCALAPPDATA%\QuickDock\quickdock.db` (SQLite, WAL). `QUICKDOCK_DATA_DIR` cambia la carpeta.

| Tabla | Contenido |
|---|---|
| `clips` | Elemento, tipo, origen, huella exacta y huella de similitud |
| `clip_data` | Imagen, miniatura, HTML, RTF |
| `clip_pastes` | En qué app se pega cada elemento (sugerencias por contexto) |
| `folders`, `clip_tags` | Organización |
| `sequences`, `sequence_items` | Secuencias guardadas |
| `snippets`, `automations`, `automation_log` | Expansión y automatización |
| `favorites` | Favoritos universales `(kind, ref)` |
| `usage_daily`, `launcher_usage`, `launcher_history` | Estadísticas y orden del lanzador |
| `settings` | Configuración en JSON |
| `documents`, `templates`, `reminders`, `focus_log` | Datos de las herramientas (versión 3 de la base) |
| `tool_history` | Resultados recientes y favoritos de cada herramienta |
| `tool_state` | Opciones y estado de cada herramienta en JSON |

Las migraciones se numeran con `PRAGMA user_version`, van en transacción y copian antes la base.

## Módulos de Core
`TemplateEngine` (variables y campos) · `TriggerMatcher` (búfer y reglas) · `ConflictDetector` · `ContentClassifier` · `SensitiveDetector` · `TextTools` · `AutomationEngine` · `Calculator` · `LauncherEngine` · repositorios.

Herramientas (`Core/Tools`): `JsonToolkit` · `JsonEdit` · `DataConvert` · `TextDiff` · `MdModel` · `HtmlReader` · `DocxFile` · `PdfFile` · `FileConvert` · `ColorMath` · `IdGenerator` · `Units` · `QrPayload` · `QrCode` · `ReminderParser`. En `QuickDock.Windows`: `Images` · `ScreenPicker` · `CameraReader`.

## Sintaxis de plantillas
`{date}` `{date:DD/MM/YYYY}` `{date+7}` `{time:HH:mm}` `{datetime}` `{day}` `{month}` `{year}` `{weekday}` `{clipboard}` `{cursor}` `{newline}` `{username}` `{app}` `{random}` `{random:1-100}` `{random:a|b}` `{uuid}`

Perfil: `{firma}` `{mi_nombre}` `{mi_correo}` `{mi_telefono}` `{mi_direccion}` `{mi_github}`

Campos: `{asunto}` obligatorio · `{asunto?}` opcional · `{tono=cordial}` con valor · `{tono=cordial|formal}` lista. `{{` y `}}` escriben llaves.

## Puntos de extensión
`ITextTool`, `ILauncherProvider` e `IAutomationAction` se registran en listas. Una función nueva es una clase más. Las herramientas y sus acciones se declaran en `App/Tools/Toolbox.cs`: de ahí salen el menú, las órdenes `>`, los favoritos y los atajos. Un proveedor que implemente `ICommandLine` recibe lo escrito tras `>`. No se cargan DLL externas: antes haría falta un modelo de permisos.
