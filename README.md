# TUSA64 — The Ultimate Speedrunning Application 64

Aplicación de escritorio para Windows (C# / .NET 8 / WPF) que centraliza la preparación de **Project64**, el **mando**, **LiveSplit** y un **AutoStop** que detiene el cronómetro en el instante en que termina la run, leyendo la memoria del juego.

> Estado: versión 0.1.0. El núcleo (AutoStop, Project64, LiveSplit, controles, perfiles, instalador, copias de seguridad) está cubierto por pruebas automáticas. La interfaz WPF se compila en CI, pero solo se puede ejecutar en Windows: **pruébala primero con el modo simulación de AutoStop** antes de usarla en una run real.

## Qué hace

| Sección | Funciones |
|---|---|
| **Panel** | Estado en vivo: Project64, LiveSplit, juego, categoría, mando conectado, fase del timer y AutoStop. Comprobaciones del perfil activo y botón *Jugar*. |
| **Configurar todo** | Eliges juego → categoría/versión → mando. TUSA64 genera un plan (controles, plugins, splits, detector), te enseña **cada cambio línea a línea**, hace copia de seguridad, aplica, **vuelve a leer y verifica**, ejecuta las simulaciones del detector y solo entonces habilita *Jugar*. |
| **Juegos y categorías** | Biblioteca extensible (`*.game.json`), condición de fin de cada categoría, CRC de ROM y firma en RAM por versión, comprobación de ROM de solo lectura, módulos de detección cargados y sus errores. |
| **Project64** | Detección de instalaciones, versión y tipo, plugins (vídeo/audio/entrada/RSP), instalación desde el zip oficial con SHA-256 y extracción solo en carpeta vacía. |
| **LiveSplit** | Conexión al servidor integrado (named pipe `\\.\pipe\LiveSplit`, TCP 16834 opcional), fase/segmento, órdenes (iniciar, split, deshacer, saltar, pausa, reanudar, terminar, reiniciar) con supresión de duplicados, splits generados o propios, biblioteca de layouts, descarga de la última versión oficial desde GitHub con verificación del hash publicado. |
| **Controles** | DualShock 4, DualSense, Xbox 360/One/Series, Switch Pro/Joy-Con, mandos genéricos y teclado. Plantillas N64, *pulsa para asignar*, rango y zona muerta, rango real N64, prueba en tiempo real con la misma matemática que el plugin de Project64, escritura directa en `Project64.cfg` (sin abrir el emulador), importación desde Project64, perfiles exportables. |
| **AutoStop** | Vigilancia en vivo, modo simulación (no envía nada), ajustes de confirmación, registro de eventos, simulador de escenarios contra el detector real. |
| **Perfiles y registros** | Perfiles (crear, duplicar, renombrar, importar/exportar sin rutas personales), copias de seguridad restaurables con verificación SHA-256, registro filtrable y exportación de diagnóstico. |

## Garantías de seguridad

* **Nada se modifica sin enseñártelo y sin copia de seguridad** (`%AppData%\TUSA64\backups`, con manifiesto y SHA-256). Restaurar elimina también los archivos que TUSA64 creó.
* **Nunca se escribe en la ROM** ni en la memoria del emulador: la ROM solo se lee (cabecera/CRC) y la RAM se lee con `ReadProcessMemory`.
* **No se escribe la configuración de Project64 mientras está abierto** (la reescribe al salir) ni la de LiveSplit mientras está abierto.
* **Descargas solo por HTTPS** con SHA-256 comparado con el *digest* publicado por GitHub o con un hash que tú aportes; si no coincide, el archivo se borra. Las instalaciones se extraen solo en carpetas vacías y con protección *zip-slip*.
* **AutoStop anti falsos positivos**: comprobación de versión del juego por firma en RAM, plausibilidad de los valores, flanco de subida, N lecturas consecutivas, timer en *Running*, un solo disparo (*latch*) hasta que el timer se reinicie, y cerrar el emulador **nunca** cuenta como final.

## Juegos incluidos

**Super Mario 64** (NTSC-U y NTSC-J): 0, 1, 16, 70 y 120 estrellas. Fin = tocar la Grand Star en *Bowser in the Sky* (acción `ACT_JUMBO_STAR_CUTSCENE`, nivel 34) con el número mínimo de estrellas de la categoría. Direcciones y firmas verificadas en la decompilación de SM64 y en STROOP; ver [docs/RESEARCH.md](docs/RESEARCH.md).

Se pueden añadir juegos sin tocar el núcleo: definición de juego en JSON + módulo de detección en JSON (sin código) o DLL. Ver [docs/MODULES.md](docs/MODULES.md).

## Limitaciones conocidas (honestas)

* **Controles**: TUSA64 solo escribe controles para el plugin **Project64-Input de Project64 3.0.x**, cuyo formato se verificó en su código fuente. Project64 1.6 (que el leaderboard de SM64 ha exigido históricamente) guarda su configuración en el registro y usa otros plugins de entrada: ahí TUSA64 **no toca** la configuración y te avisa; LiveSplit y AutoStop siguen funcionando. Project64 4.x (desarrollo) cambió a SDL y no se escribe.
* **Sensibilidad**: el plugin de Project64 3.0.1 no tiene ajuste de sensibilidad; se exponen los parámetros reales (rango, zona muerta, rango N64).
* **Layouts de LiveSplit**: los `.lsl` contienen datos binarios de .NET (fuentes serializadas), así que TUSA64 no los fabrica: importa, clona, asigna y cambia layouts existentes.
* **Project64 no se descarga automáticamente**: no hay un canal oficial con hashes publicados; TUSA64 te lleva a la web oficial, calcula el SHA-256 del zip y lo instala de forma segura.
* **SM64 PAL (EU) y Shindou** no están soportadas por AutoStop: no se ha podido verificar la dirección del nivel actual en esas versiones.
* **AutoStop** busca la RAM de la N64 en el proceso del emulador por estructura (`osMemSize` + firma del juego), no por direcciones fijas del emulador; se ha validado con la disposición de memoria de Project64 3.x (código fuente) y con simulaciones, no con todas las versiones de Project64. Usa el **modo simulación** la primera vez.

## Compilar

Requisitos: .NET 8 SDK. La app WPF se compila en Windows (y en Linux/macOS con `EnableWindowsTargeting`, ya activado).

```powershell
dotnet build TUSA64.sln -c Release
dotnet test  tests/Tusa64.Tests -c Release
# Ejecutable autocontenido de un solo archivo:
dotnet publish src/Tusa64.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
# Instalador (requiere Inno Setup 6):
iscc installer/TUSA64.iss
```

GitHub Actions (`.github/workflows/build.yml`) compila, ejecuta las pruebas, publica el `.exe` y genera el instalador en cada push.

Modo portátil: crea un archivo `portable.txt` junto a `TUSA64.exe` y los datos se guardarán en `UserData\` en lugar de `%AppData%\TUSA64`.

## Documentación

* [Guía de usuario](docs/USER_GUIDE.md)
* [Arquitectura](docs/ARCHITECTURE.md)
* [Investigación y fuentes verificadas](docs/RESEARCH.md)
* [Crear módulos de detección y juegos](docs/MODULES.md)
* [Avisos de terceros](THIRD-PARTY-NOTICES.md)
