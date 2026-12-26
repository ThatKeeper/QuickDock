# LICENCIAS · Dependencias

Todas trabajan en el equipo y ninguna usa la red.

| Paquete | Versión | Licencia | Para qué |
|---|---|---|---|
| Microsoft.Data.Sqlite | 11.0.1 | MIT | Base de datos |
| Markdig | 1.8.0 | BSD-2-Clause | Leer Markdown |
| YamlDotNet | 18.1.2 | MIT | YAML |
| PDFsharp-MigraDoc | **6.2.4, fijada** | MIT | Crear PDF |
| PdfPig | 0.1.16 | Apache-2.0 | Leer texto de PDF |
| ZXing.Net | 0.16.11 | Apache-2.0 | Crear y leer QR |
| System.Security.Cryptography.Pkcs | 11.0.1 | MIT | Sustituye a la 8.0.1 que arrastra PDFsharp (GHSA-846f-f764-76mx) |
| System.Security.Cryptography.ProtectedData | 11.0.1 | MIT | Cifrado con la cuenta de Windows |
| SkiaSharp | 4.159.0 | MIT | Imágenes |
| FlashCap | 1.14.0 | Apache-2.0 | Cámara |
| AvalonEdit | 6.3.1.120 | MIT | Editor de código |

**No subas PDFsharp a 6.5 o posterior**: cambia a AGPL, que obligaría a publicar todo QuickDock con esa licencia.
