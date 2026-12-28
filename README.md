<img src="marca/quickdock-512.png" width="96" alt="">

# QuickDock

Portapapeles con historial, expansión de texto, automatizaciones, lanzador y doce herramientas para Windows 10 (1809 o posterior) y 11, de 64 bits. Se maneja con el teclado, funciona sin Internet y guarda todo en tu equipo.

## Instalar
Ejecuta `artifacts\QuickDock-Setup-1.2.0.exe`. No pide permisos de administrador ni necesita .NET. El instalador no está firmado, así que SmartScreen puede avisar: «Más información» → «Ejecutar de todas formas».

Para actualizar, ejecuta el instalador nuevo encima. Al desinstalar te pregunta si quieres borrar también tus datos.

## Primeros pasos
1. Copia varias cosas y pulsa `Ctrl+Shift+V`. Flechas para elegir, Enter para pegar.
2. Escribe `fecha:` en cualquier app.
3. Escribe `mail:`. La primera vez te pide el correo y lo recuerda. También puedes rellenarlo en Configuración → Perfil.
4. Abre el lanzador y escribe `25*4`, el nombre de una app o `google algo`.
5. En el lanzador, `>` enseña las herramientas: `> calc sqrt(144)`, `> remind 30m Revisar correo`, `> json`.

| Atajo | Hace |
|---|---|
| `Ctrl+Shift+V` | Portapapeles |
| `Alt+Espacio`, o `Ctrl+Alt+Espacio` si está ocupado | Lanzador |
| `Ctrl+Alt+I` | Insertar una plantilla o snippet |
| `Ctrl+Alt+T` | Transformar la selección |
| `Ctrl+Alt+N` | Crear un snippet con la selección |
| `Ctrl+Alt+V` | Pegar el siguiente de la cola |
| `Ctrl+Alt+Z`, o Retroceso justo después | Deshacer la última expansión |

En el panel del portapapeles: `Ctrl+Enter` pega sin formato, `Ctrl+Espacio` marca varios, `Supr` elimina, `Ctrl+K` muestra el resto de acciones. Todos los atajos globales se cambian en Configuración → Atajos.

## Herramientas
Markdown · Comparador · Plantillas · JSON · Color, con cuentagotas en toda la pantalla · Identificadores · Convertidor de archivos · Imágenes · Códigos QR · Enfoque · Calculadora · Recordatorios.

Lo que copias en ellas entra en el historial de QuickDock. Ninguna modifica el archivo original. Detalle y límites en [`docs/HERRAMIENTAS.md`](docs/HERRAMIENTAS.md).

## Privacidad
- QuickDock no se conecta a Internet.
- No guarda lo que copian los gestores de contraseñas ni lo que parece una clave. Puedes excluir apps y ventanas.
- El teclado solo se escucha para reconocer disparadores. Lo tecleado no se guarda. Si desactivas la expansión, deja de escucharse.
- No expande en campos de contraseña que la app identifique como tales.
- El historial normal se guarda **sin cifrar** en `%LOCALAPPDATA%\QuickDock`. Solo se cifra lo sensible, si eliges guardarlo.

## Configuración de ejemplo
`ejemplos\quickdock-ejemplo.json` trae todos los snippets y automatizaciones iniciales y los de programación. Se carga en Configuración → Datos → Importar. Si algo ya existe, eliges si omitirlo, reemplazarlo, combinarlo o conservar ambos.

## Compilar
Necesitas el SDK de .NET 10 y, para el instalador, Inno Setup 6.

```powershell
dotnet build
dotnet test tests\QuickDock.Tests
dotnet test tests\QuickDock.Windows.Tests
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

`./e2e.sh` (Git Bash) prueba la app real con datos temporales. **Teclea de verdad y usa el portapapeles**: solo empieza si el equipo lleva 15 segundos inactivo y se detiene si mueves el ratón. `tests\QuickDock.Shots` genera capturas de todas las pantallas sin mostrarlas; con `--comprobar` prueba las herramientas dentro de la app.

Documentación técnica en [`docs`](docs) y licencias de terceros en [`docs/LICENCIAS.md`](docs/LICENCIAS.md). Lo comprobado y lo que falta, en [`docs/ESTADO.md`](docs/ESTADO.md).
