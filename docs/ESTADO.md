# ESTADO · Versión 1.2.0 (26-12-2026)

Todo se probó en un solo equipo: Windows 11 Pro 26200, 4 núcleos, 6 GB de RAM, un monitor de 1280 × 1024 al 100 %.

## Comprobado
| Qué | Cómo |
|---|---|
| Lógica: plantillas, disparadores, historial, migraciones, detección de secretos, cálculo, herramientas, conversiones, recordatorios, importación | 275 pruebas (`tests/QuickDock.Tests`) |
| Imágenes: formatos, GIF, ICO, giros, QR de ida y vuelta | 24 pruebas (`tests/QuickDock.Windows.Tests`) |
| Las doce herramientas dentro de la app: órdenes `>`, guardado, lotes, avisos, enfoque, originales intactos | 33 comprobaciones; las 2 añadidas después (descartar e importar) compilan pero no se han ejecutado (`QuickDock.Shots <carpeta> --comprobar`) |
| Actualizar los datos de la 1.1.0 con el ejecutable publicado | Conserva los snippets y deja copia `quickdock.db.v2.bak` |
| Expansión, deshacer, formularios, contraseñas, historial, lanzador, herramientas, apps que se bloquean | **Última ejecución: versión 1.1.0.** 29 pruebas con teclado real, más 60 expansiones seguidas (`e2e.sh`) |
| Aspecto en oscuro y claro | Capturas de todas las secciones, herramientas y ventanas flotantes (`tests/QuickDock.Shots`) |
| Animaciones: avanzan, se interrumpen sin saltos y respetan «Reducidas» y «Ninguna» | Muestreo por fotograma y tiras de imágenes (`QuickDock.Shots <carpeta> --movimiento`); recorrido de paneles y avisos en `e2e.sh` |
| Instalar, inicio automático, actualizar con la app abierta, desinstalar conservando los datos | Instalador en modo silencioso, en una carpeta temporal. **Hecho con la 1.1.0**, no con la 1.2.0 |

## Medido
| Requisito | Resultado |
|---|---|
| Panel visible en menos de 100 ms | 15–40 ms. La primera apertura tras arrancar tarda 40–150 ms, y hasta 582 ms con el ejecutable recién compilado o poca memoria libre |
| CPU en reposo cercana a 0 % | 0 %. Al abrir el lanzador se indexan tus carpetas durante unos 20 s con prioridad mínima (1–4 % de un núcleo) |
| Memoria | 42–88 MB privados; 100–187 MB de conjunto de trabajo. Al arrancar en segundo plano, 46–61 MB privados; la 1.1.0, 59–61 |
| Comparar 20 000 líneas sin congelar la ventana | Pausa más larga de 67–95 ms |

## Sin comprobar
- **`e2e.sh` con la 1.2.0.** Incluye cuatro casos nuevos (plantilla con disparador, `> calc`, `> remind`, atajo de herramienta) que compilan pero no se han ejecutado: el equipo estaba en uso.
- **Descartar cambios y la ventana de repetidos al importar.** La lógica tiene pruebas; las ventanas compilan pero no se han abierto en Windows.
- **El cuentagotas en uso real**: se vio la lupa y se probó la conversión de color, no la captura con el ratón ni con varios monitores.
- **Leer QR con la cámara**: el equipo no tiene.
- **Los avisos nativos** de recordatorios y enfoque: se comprobó que saltan a su hora, no cómo los enseña Windows.
- **Windows 10.** El código evita allí lo exclusivo de Windows 11, pero no se ha ejecutado.
- **Varios monitores y escalas distintas del 100 %.** Está implementado por monitor, sin prueba real.
- **La expansión en apps concretas** (Word, Chrome, Discord, terminales, VS Code). Las pruebas teclean en una ventana WPF propia.
- **Pegar en ventanas de administrador**: el aviso está hecho, sin prueba real.
- **Teclas muertas y AltGr** al escribir un disparador, el **asistente visible** del instalador y borrar los datos al desinstalar.
- **La cola de pegado, los snippets con imagen y las secuencias**: hechos, sin prueba automática de extremo a extremo.
- **El cambio del icono de la bandeja** al pasar la barra de tareas de oscura a clara.
- **La fluidez percibida** de las animaciones y la rueda con inercia: sin prueba automática.
- **Lectores de pantalla.** Los controles tienen nombre accesible, pero no se probó con Narrador.

## Visto una vez y no reproducido
Con el equipo muy escaso de memoria, una de 60 expansiones seguidas no había aparecido a los 1,5 s y la app tardó más de 4 s en cerrarse. En las 240 expansiones siguientes no se repitió. La causa no está confirmada; `e2e.sh` distingue ahora entre expansión lenta y perdida.

## Límites conocidos
- Mientras se pega un snippet, lo que tecleas se retiene y se entrega después en orden. Esas teclas no activan otro disparador.
- Si una app tarda más de 2,5 s en leer un pegado, el snippet se queda en el portapapeles en lugar de volver lo que había. Es a propósito: restaurarlo haría que se pegara el texto equivocado.
- Si el equipo tarda más de 3 s en preparar una expansión, QuickDock la anula y deja lo que escribiste.
- El historial normal no está cifrado. La detección de contraseñas es una estimación y puede fallar en ambos sentidos.
- El instalador no está firmado y SmartScreen puede avisar.
- No hay extensiones externas ni actualización automática.
- El resto de límites que impone Windows está en [`TRD.md`](TRD.md).
