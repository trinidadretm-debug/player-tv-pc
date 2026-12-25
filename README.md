# Player TV PC

Reproductor para Windows que reúne TV en vivo con guía de programación, radio, música y video en una sola ventana. Se maneja con el ratón, el teclado o un mando a distancia USB.

![Guía de TV](docs/capturas/tv.png)

## Qué hace

- **TV:** unos 9.700 canales incluidos, agrupados por país, con guía de programación (EPG), vista previa, buscador y favoritos.
- **Radio:** más de 450 emisoras, sobre todo dominicanas, con estado de la señal, ecualizador y visualizador.
- **Música:** tu carpeta de MP3 ordenada por artistas, álbumes y géneros, con cola de reproducción, mezclas automáticas, listas propias, favoritos, repetición y modo aleatorio.
- **Video:** carpetas del equipo y enlaces web, con «Continuar viendo», subtítulos y audio a elegir, historial y ficha de la película (opcional, con tu clave de TMDB).
- **Listas propias:** añade listas M3U o M3U8 desde un archivo o una dirección, cada una con su guía XMLTV.
- **Mando a distancia:** compatible con mandos USB y Air Mouse.

![Radio](docs/capturas/radio.png)

## Instalar

1. Descarga `PlayerTvPC_Setup_vX.Y.Z.exe` desde [Releases](../../releases/latest).
2. Ábrelo y pulsa **Instalar Ahora**. Si ya tienes una versión anterior, la actualiza y conserva tus listas y favoritos.

Necesita Windows 10 u 11 de 64 bits. No hay que instalar .NET ni VLC: van incluidos.

El instalador no tiene un certificado reconocido por Windows, así que puede aparecer el aviso de «editor desconocido». Pulsa **Más información → Ejecutar de todas formas**.

## Teclas de la TV

| Tecla | Acción |
| --- | --- |
| ↑ ↓ | Cambiar de canal |
| ← | Lista rápida de canales |
| Enter / G / Esc | Abrir la guía |
| F | Añadir o quitar de favoritos |
| M | Silenciar |
| + − | Volumen |

## Ficha de las películas (opcional)

Consigue una clave gratuita en [TMDB](https://www.themoviedb.org/settings/api) y guárdala en `%LOCALAPPDATA%\PlayerTvPC\tmdb_api_key.txt`. Se queda en tu equipo. Este producto usa la API de TMDB, pero no está avalado ni certificado por TMDB.

## Compilar

Necesitas el SDK de .NET 10. Desde PowerShell, en la carpeta del proyecto:

```powershell
dotnet run --project PlayerTvPC.csproj
```

Para crear el instalador (sube la versión de `version.txt` y lo deja en `Output_Installer`):

```powershell
powershell -ExecutionPolicy Bypass -File Installer\build_installer.ps1
```

Para pasar las pruebas:

```powershell
dotnet build -c Release PlayerTvPC.csproj
.\bin\Release\net10.0-windows\PlayerTvPC.exe --run-tests
```

El resultado queda en `test_results.txt`, junto al ejecutable.

## Organización del código

```text
MainWindow*.cs     ventana principal: TV, radio, música, video y mando
Services/          listas M3U, guía XMLTV, bibliotecas y favoritos
Models/            canales, programas, emisoras, canciones y videos
Tests/             pruebas
Installer/         instalador, desinstalador y script de compilación
```

## Sobre los canales

La app no aloja contenido. Las listas enlazan a direcciones de terceros, muchas recogidas por [iptv-org](https://github.com/iptv-org/iptv), que pueden cambiar o dejar de funcionar en cualquier momento. Los derechos de cada señal pertenecen a sus titulares.

## Licencia

Código bajo licencia [MIT](LICENSE). La reproducción usa [LibVLC y LibVLCSharp](https://www.videolan.org), con licencia LGPL.
