# TRD · Arquitectura y decisiones

## Tecnología: C# + WPF sobre .NET 10
| Opción | Por qué sí / por qué no |
|---|---|
| **WPF (elegida)** | Ventanas sin borde con acrílico, DPI por monitor, interop Win32 directo, un solo proceso, instalador sencillo |
| WinUI 3 | Aspecto nativo, pero bandeja, ventanas emergentes sin activar y distribución sin MSIX siguen pidiendo rodeos |
| Tauri + Rust | Backend ligero, pero la interfaz vive en WebView2: varios procesos y aspecto de página |
| Electron | Descartado por consumo |

## Capas
```
QuickDock.App      WPF: ventanas, controles, temas, bandeja
      │
QuickDock.Windows  Win32: portapapeles, gancho de teclado, atajos, SendInput, DPAPI, apps
      │
QuickDock.Core     Sin UI ni Win32: modelos, SQLite, expansión, plantillas, automatizaciones,
                   herramientas, lanzador, detección de secretos
```
Core no conoce a las demás capas y se prueba sin Windows de por medio.

## Hilos
| Hilo | Trabajo |
|---|---|
| UI | Ventanas, atajos (`WM_HOTKEY`) |
| Portapapeles | Ventana de mensajes + `WM_CLIPBOARDUPDATE`; lee, clasifica y guarda |
| Teclado | Gancho `WH_KEYBOARD_LL`; solo traduce la tecla y compara el búfer |
| Entrada | Cola única que borra, escribe y pega. Serializar evita que dos inserciones se mezclen |

## Decisiones
1. **Gancho LL y no Raw Input.** Raw Input no puede retener Enter o Tab; en un chat, el mensaje se enviaría antes de expandir.
2. **Tragar la última tecla del disparador.** Así solo se borran N-1 caracteres y no hay carrera con la app de destino. Si la expansión se cancela, la tecla se devuelve.
3. **Firma en `dwExtraInfo`.** El gancho ignora lo que escribe QuickDock: una expansión no puede disparar otra.
4. **Campos de contraseña comprobados al coincidir**, no en cada foco. Consultar accesibilidad de continuo encarece el navegador. El búfer vive solo en memoria.
5. **Texto corto con pulsaciones reales, el resto con pegado** y restauración del portapapeles anterior. Se pega lo largo, lo que tiene saltos de línea y lo que el teclado activo no escribe directamente. El texto se ofrece con entrega diferida (`WM_RENDERFORMAT`): el portapapeles anterior vuelve cuando la app ya leyó, no tras un plazo fijo. Si no llega a leer, no se restaura, para no pegar lo que no toca. No se usan ráfagas de `KEYEVENTF_UNICODE`: en la prueba de estrés, una app con retraso recibió un carácter posterior en lugar del suyo.
6. **Formato propio `QuickDock.Internal`** para que el monitor no registre lo que QuickDock coloca.
7. **AES-GCM con clave protegida por DPAPI** para los elementos sensibles. La base copiada a otra cuenta no los revela.
8. **Índice de archivos propio y perezoso**, porque Windows Search puede estar desactivado.
9. **Sin AllowsTransparency.** Obliga a componer por software; el acrílico lo pone DWM en Windows 11 y en Windows 10 se usa un fondo sólido.

10. **Conversión en un temporal que se renombra al terminar.** Cancelar o fallar no deja archivos a medias y el original nunca es el destino.
11. **Temporizadores de un solo disparo** en Enfoque y Recordatorios: se programa el próximo aviso, sin sondeo.
12. **Las páginas se crean al abrirlas.** Si una falla, se anota y el resto del menú sigue funcionando.
13. **Dependencias mínimas y locales**, con su licencia en [`LICENCIAS.md`](LICENCIAS.md). DOCX se lee y escribe sin biblioteca.

## Límites de Windows
- Una app normal no puede escribir en ventanas elevadas (UIPI). QuickDock lo detecta, deja el contenido copiado y avisa.
- Juegos y escritorios remotos pueden ignorar la entrada sintética.
- Algunas apps propias no exponen si un campo es de contraseña. Para ellas existe la exclusión por app.
- Las esquinas de ventana las dibuja Windows 11 (cuadrada, pequeña, redonda). El radio libre se aplica a los controles.

## Actualizaciones
El instalador actualiza sobre la versión anterior, cierra la app y conserva los datos. Antes de migrar se copia la base. No hay comprobación automática en línea: aún no existe un sitio de publicación.
