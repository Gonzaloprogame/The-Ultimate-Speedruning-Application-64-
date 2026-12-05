<p align="center">
  <img src="docs/images/banner.png" alt="TUSA64 — The Ultimate Speedrunning Application 64" width="100%">
</p>

<p align="center">
  <a href="https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/releases"><img alt="Última versión" src="https://img.shields.io/github/v/release/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-?include_prereleases&label=versi%C3%B3n&color=7c5cff"></a>
  <a href="https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/actions/workflows/build.yml"><img alt="Build" src="https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10/11 x64 (y 8.1)" src="https://img.shields.io/badge/Windows-8.1%20%7C%2010%20%7C%2011%20x64-0f1117">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512bd4">
</p>

<p align="center">
  <b>Project64 · mando · LiveSplit · AutoStop</b> — todo tu setup de speedrun de N64 en una sola aplicación.<br>
  <a href="https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/releases/latest"><b>⬇ Descargar</b></a> ·
  <a href="docs/USER_GUIDE.md">Guía de usuario</a> ·
  <a href="docs/RESEARCH.md">Fuentes verificadas</a> ·
  <a href="docs/MODULES.md">Crear módulos</a>
</p>

---

TUSA64 es una aplicación de escritorio para Windows (C# / .NET 8 / WPF, tema oscuro) que prepara **Project64**, configura tu **mando** sin abrir el emulador, conecta con **LiveSplit** y trae **AutoStop**: detiene el cronómetro en el instante exacto en que termina la run leyendo la memoria del juego, con varias capas contra falsos positivos.

<p align="center">
  <img src="docs/images/screenshots/01-panel.png" alt="Panel principal de TUSA64" width="100%">
  <br><sub><b>Panel</b> — estado en vivo de Project64, LiveSplit, juego, categoría, mando, timer y AutoStop, comprobaciones del perfil y botón <i>Jugar</i>.</sub>
</p>

## ⚡ Configurar todo en 4 pasos

Eliges juego, categoría y mando. TUSA64 genera un plan, **te enseña cada cambio antes de hacerlo**, hace copia de seguridad, aplica, vuelve a leer y verifica. Solo entonces habilita *Jugar*.

<table>
  <tr>
    <td width="33%"><img src="docs/images/screenshots/02-configurar-categoria.png" alt="Elegir categoría"></td>
    <td width="33%"><img src="docs/images/screenshots/03-configurar-mando.png" alt="Elegir mando y rutas"></td>
    <td width="33%"><img src="docs/images/screenshots/04-configurar-plan.png" alt="Revisar el plan"></td>
  </tr>
  <tr>
    <td align="center"><sub><b>2 · Categoría, ROM y región</b> (detectada por el CRC), ruta y splits automáticos</sub></td>
    <td align="center"><sub><b>3 · Mando y rutas</b></sub></td>
    <td align="center"><sub><b>4 · Revisar, aplicar y verificar</b></sub></td>
  </tr>
</table>

## 🎨 Layouts de LiveSplit generados

El **diseñador de layouts** (página LiveSplit) crea layouts con fondos de color, buen contraste y **una fila por split**, sin huecos vacíos. Los colores pueden ser automáticos, partir de uno que elijas o salir de una imagen (tu overlay o fondo de stream). Se calcula en tu PC: prueba miles de combinaciones de colores y fuentes, puntúa la legibilidad y afina las mejores.

<img src="docs/images/screenshots/07b-disenador-layouts.png" alt="Diseñador de layouts">

<img src="docs/images/screenshots/layouts-livesplit.png" alt="Layouts generados dibujados por LiveSplit">

<sub>Arriba, el diseñador. Abajo, cuatro layouts generados, cargados y dibujados por <b>LiveSplit 1.8.37 real</b> en CI (con una run en marcha). A la derecha, el layout por defecto de LiveSplit, para comparar: deja filas vacías porque reserva más filas que splits tiene la run.</sub>

## 👾 Layout Pixel

El layout propio de TUSA64, en la página LiveSplit:

- **fuentes pixel**: *Press Start 2P* y *VT323*, con licencia libre (incluidas);
- **cielo nocturno pixelado** de fondo, generado al tamaño exacto de la ventana;
- **un icono pixel en cada split**: llaves de Bowser, flechas de *Basement*/*Upstairs*, reloj de *Tippy* y estrella final. Todo el arte es original.

Un botón crea el layout, lo asigna al perfil y pone los iconos en tus splits (con copia de seguridad, sin tocar tus tiempos ni tus propios iconos). TUSA64 no instala las fuentes por su cuenta: te abre el visor de fuentes de Windows y tú pulsas *Instalar*.

<img src="docs/images/screenshots/layout-pixel-livesplit.png" alt="Layout Pixel dibujado por LiveSplit">

<sub>El layout Pixel con 3 y 6 splits, cargado y dibujado por <b>LiveSplit 1.8.37 real</b> en CI, con las fuentes instaladas y los iconos leídos del <code>.lss</code> por el propio LiveSplit.</sub>

<img src="docs/images/screenshots/07c-layout-pixel.png" alt="Tarjeta Layout Pixel en TUSA64">

## 🖥️ La aplicación

<table>
  <tr>
    <td width="50%"><img src="docs/images/screenshots/09-autostop.png" alt="AutoStop"></td>
    <td width="50%"><img src="docs/images/screenshots/08-controles.png" alt="Controles"></td>
  </tr>
  <tr>
    <td><b>AutoStop</b> — vigilancia en vivo, modo simulación, <i>Probar AutoStop con mi Project64</i>, <i>Comprobar con mi partida</i> (lectura en vivo de nivel, estrellas y acción) y simulador de escenarios contra el detector real (finales válidos, casi-finales, versión equivocada, emulador cerrado…).</td>
    <td><b>Controles</b> — plantillas N64, <i>pulsa para asignar</i>, rango y zona muerta, prueba en tiempo real con la misma matemática que el plugin de Project64.</td>
  </tr>
  <tr>
    <td><img src="docs/images/screenshots/07-livesplit.png" alt="LiveSplit"></td>
    <td><img src="docs/images/screenshots/05-juegos.png" alt="Juegos y categorías"></td>
  </tr>
  <tr>
    <td><b>LiveSplit</b> — conexión por la <i>named pipe</i> integrada, órdenes del timer, splits con región, categoría y autosplitter de SM64 configurados, <b>diseñador de layouts</b> (colores, sin huecos vacíos) y descarga oficial verificada.</td>
    <td><b>Juegos y categorías</b> — biblioteca extensible, condición de fin de cada categoría, firmas por versión y módulos de detección cargados.</td>
  </tr>
  <tr>
    <td><img src="docs/images/screenshots/06-project64.png" alt="Project64"></td>
    <td><img src="docs/images/screenshots/10-perfiles.png" alt="Perfiles y registros"></td>
  </tr>
  <tr>
    <td><b>Project64</b> — detección de instalaciones, versión, plugins e instalación segura desde el zip oficial.</td>
    <td><b>Perfiles y registros</b> — perfiles exportables, copias de seguridad restaurables con SHA-256 y registro filtrable.</td>
  </tr>
</table>

<sub>Capturas reales generadas automáticamente en GitHub Actions con <code>TUSA64.exe --screenshots</code> y el LiveSplit oficial (1.8.37) abierto y conectado. En esa máquina no hay Project64 ni mando, por eso aparecen en rojo.</sub>

## ⬇️ Descargar e instalar

Ve a **[Releases](https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/releases)** y elige:

| Archivo | Para qué |
|---|---|
| `TUSA64-Setup-<versión>.exe` | Instalador por usuario (no pide administrador). Accesos directos y desinstalador. |
| `TUSA64-<versión>-portable-win-x64.zip` | Versión portátil: descomprime y ejecuta `TUSA64.exe`. Guarda los datos en `UserData\` junto al exe. |
| `TUSA64-<versión>-win81-portable-x64.zip` | Edición portátil para **Windows 8.1** (compilada con .NET 6). Ver [docs/WINDOWS_8.1.md](docs/WINDOWS_8.1.md). |
| `SHA256SUMS.txt` | Hashes para verificar las descargas (`Get-FileHash <archivo>` en PowerShell). |

**Actualizaciones automáticas** (desde la 0.2.0): TUSA64 avisa cuando hay una versión nueva y la instala con un clic (*Actualizar ahora*), verificando su SHA-256 y sin tocar tus perfiles ni copias.

No necesitas instalar .NET: el ejecutable es autocontenido. Como el ejecutable no está firmado, Windows SmartScreen puede avisar la primera vez (*Más información → Ejecutar de todas formas*).

**Primer uso recomendado**

1. Abre **Configurar todo**, elige *Super Mario 64*, tu categoría y tu mando.
2. Revisa el plan y pulsa *Aplicar*: todo lo que se modifica queda en una copia de seguridad.
3. En **AutoStop**, pulsa *Ejecutar todas* en el simulador y luego **Probar AutoStop con mi Project64**: abre tu Project64 con una ROM de prueba de TUSA64 (sin código de Nintendo), comprueba que AutoStop no para con 15 estrellas y para con 16, y deja los ajustes de Project64 como estaban.
4. Prueba una run con **Modo simulación** activado.
5. Cuando veas "Run terminada" en los eventos en el momento correcto, desactiva la simulación y a correr.

## 🛡️ Garantías de seguridad

* **Nada se modifica sin enseñártelo y sin copia de seguridad** (`%AppData%\TUSA64\backups`, con manifiesto y SHA-256). Restaurar elimina también los archivos que TUSA64 creó.
* **Nunca se escribe en la ROM** ni en la memoria del emulador: la ROM solo se lee (cabecera/CRC) y la RAM se lee con `ReadProcessMemory`.
* **No se escribe la configuración de Project64 ni la de LiveSplit mientras están abiertos** (ambos la reescriben al salir).
* **Descargas solo por HTTPS** con SHA-256 comparado con el *digest* publicado por GitHub o con un hash que tú aportes; si no coincide, el archivo se borra. Las instalaciones se extraen solo en carpetas vacías y con protección *zip-slip*.
* **AutoStop anti falsos positivos**: versión del juego comprobada por firma en RAM, valores plausibles, flanco de subida, N lecturas consecutivas, timer en *Running*, un solo disparo hasta que el timer se reinicie, y cerrar el emulador **nunca** cuenta como final.

## 🎮 Juegos y compatibilidad

**Super Mario 64** (NTSC-U, NTSC-J, Shindou y PAL): 0, 1, 16, 70 y 120 estrellas. Fin = tocar la Grand Star en *Bowser in the Sky* (acción `ACT_JUMBO_STAR_CUTSCENE`, nivel 34) con el mínimo de estrellas de la categoría. Direcciones y firmas verificadas con al menos dos fuentes independientes cada una: decompilación de SM64, STROOP, el autosplitter de LiveSplit y mapas de memoria públicos ([docs/RESEARCH.md](docs/RESEARCH.md)). Se pueden añadir juegos sin tocar el núcleo con JSON o una DLL ([docs/MODULES.md](docs/MODULES.md)).

| Componente | Soporte |
|---|---|
| Project64 3.0.x | Detección, plugins, AutoStop y **escritura de controles** (plugin Project64-Input). |
| Project64 1.6 (la única que admite el leaderboard de SM64) | Detección, AutoStop e **instalación y configuración al 100 % según la [guía oficial de wermi](https://wermi.neocities.org/emuguide/)**: ajustes de Options/Advanced y Limit FPS (registro), 8 MB y Counter Factor 1 de tu ROM (`Project64.rdb`), plugins recomendados y LINK's GLideN64 (frame buffer desactivado, 720p). Todo con vista previa y copia de seguridad restaurable. El perfil de controles también se exporta a `.jsf` para Jabo's DirectInput7. |
| Project64 4.x (desarrollo) | Detección. Los controles no se escriben (usa SDL). |
| LiveSplit ≥ 1.8.29 | Servidor de comandos integrado: iniciar, split, deshacer, saltar, pausa, reinicio y final automático. |
| LiveSplit 1.8.37 (última release) | Todo lo anterior. *Cambiar layout/splits por comando* necesita una versión posterior; usa *Abrir con el perfil*. |
| Mandos | DualShock 4, DualSense, Xbox 360/One/Series, Switch Pro/Joy-Con, genéricos DirectInput y teclado. |

## ⚠️ Limitaciones conocidas

* **SM64 Shindou y PAL**: sus direcciones están verificadas con varias fuentes y con simulaciones, pero aún no se han probado en una partida real con esas ROMs. Usa *Comprobar con mi partida* (página AutoStop) y el modo simulación, y confirma el primer final. Si juegas una de esas versiones, el informe de *Comprobar con mi partida* ayuda a confirmarlas.
* **AutoStop** localiza la RAM de la N64 por estructura (`osMemSize` + firma del juego), no por direcciones fijas del emulador. Cada build de la CI lo prueba con **Project64 1.6 real** y LiveSplit real, usando una ROM de prueba propia (sin código de Nintendo), en las cuatro versiones de SM64. En tu PC, *Probar AutoStop con mi Project64* hace la misma comprobación con tu Project64. Aun así, usa el **modo simulación** la primera vez.
* **Sensibilidad**: el plugin de Project64 3.0.1 no tiene ajuste de sensibilidad; se exponen sus parámetros reales (rango, zona muerta, rango N64).
* **Layouts generados**: usan los componentes estándar de LiveSplit (título, splits, timer y filas de información). Para componentes de terceros, importa tu propio layout.
* **Autosplitter de SM64**: los splits *Basement* (70/120 Star) y *Upstairs* (120 Star) son manuales, porque el script no tiene un aviso fiable para ellos.
* **Project64 no se descarga solo**: no hay un canal oficial con hashes publicados; TUSA64 te lleva a la web oficial, calcula el SHA-256 del zip y lo instala de forma segura.
* Es una **pre-versión 0.x**: el núcleo está cubierto por pruebas automáticas y la interfaz pasa una prueba de humo en Windows en cada build, pero aún no se ha probado en muchas máquinas. Los informes de errores son bienvenidos.

## 🔧 Compilar

Requisitos: .NET 8 SDK. La app WPF se compila en Windows (y en Linux/macOS con `EnableWindowsTargeting`, ya activado).

```powershell
dotnet build TUSA64.sln -c Release
dotnet test  tests/Tusa64.Tests -c Release
# Ejecutable autocontenido de un solo archivo:
dotnet publish src/Tusa64.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
# Instalador (requiere Inno Setup 6):
iscc installer/TUSA64.iss
```

GitHub Actions (`.github/workflows/build.yml`) compila, ejecuta las pruebas, lanza la prueba de humo de la interfaz, genera las capturas, el `.exe` y el instalador en cada push, y adjunta los archivos a cada release publicada.

Opciones útiles de `TUSA64.exe`: `--smoke-test` (recorre todas las secciones y falla ante cualquier error de enlace) y `--screenshots <carpeta>` (genera estas capturas). Con `portable.txt` junto al exe, los datos van a `UserData\`.

## 📚 Documentación

* [Guía de usuario](docs/USER_GUIDE.md)
* [Arquitectura](docs/ARCHITECTURE.md)
* [Investigación y fuentes verificadas](docs/RESEARCH.md)
* [Crear módulos de detección y juegos](docs/MODULES.md)
* [Edición para Windows 8.1](docs/WINDOWS_8.1.md)
* [Avisos de terceros](THIRD-PARTY-NOTICES.md)

<sub>TUSA64 no está afiliado a Project64, LiveSplit, Nintendo ni speedrun.com. No incluye ROMs ni las modifica.</sub>
