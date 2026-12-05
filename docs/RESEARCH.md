# Investigación y fuentes verificadas

Regla del proyecto: **ninguna API, dirección de memoria ni compatibilidad se da por buena sin una fuente comprobable.**
Cada dato de esta tabla se leyó en el código fuente o en documentación oficial (fecha de consulta: diciembre de 2026). Si algo no se pudo verificar, está marcado como limitación y TUSA64 no lo usa.

## LiveSplit

| Dato | Fuente |
|---|---|
| Servidor de comandos integrado en el núcleo desde **1.8.29** (antes era el componente *LiveSplit Server*). | Notas de la versión 1.8.29 (`newreleases.io/project/github/LiveSplit/LiveSplit/release/1.8.29`), `livesplit.org/downloads` |
| Named pipe `\\.\pipe\LiveSplit` iniciada siempre al abrir LiveSplit; TCP (puerto por defecto **16834**) y WebSocket según el ajuste `ServerStartup` (`Off=0, TCP=1, Websocket=2, PreviousState=3`) y `ServerPort`. | `src/LiveSplit.View/View/TimerForm.cs` (`Server.StartNamedPipe()`), `src/LiveSplit.Core/Server/CommandServer.cs` |
| Protocolo de líneas de texto. Órdenes usadas: `starttimer`, `split`, `unsplit`, `skipsplit`, `pause`, `resume`, `reset`, `getcurrenttimerphase` (`NotRunning`/`Running`/`Ended`/`Paused`), `getsplitindex`, `getsplitcount`, `getlivesplitversion`, `switchlayout`, `switchsplits`. | `src/LiveSplit.Core/Server/CommandServer.cs` (rama principal, commit `51f8ff1`) |
| La release oficial **1.8.37** (la última publicada) responde `ping`→`pong`, `getcurrenttimerphase` y `getsplitindex`, pero **no** conoce `getsplitcount`, `getlivesplitversion`, `switchlayout` ni `switchsplits` (añadidos después en la rama principal). Las órdenes desconocidas se ignoran **sin respuesta**. TUSA64 marca como no soportada cualquier consulta que no responda (resincroniza con `ping`), y para terminar la run sin `getsplitcount` hace `skipsplit` hasta que `getsplitindex` deja de avanzar y después `split`. | Prueba con LiveSplit 1.8.37 real en GitHub Actions (Windows); código de la etiqueta `1.8.37` de `CommandServer.cs` |
| Línea de comandos `LiveSplit.exe -s <splits> -l <layout>`. | `src/LiveSplit.View/Program.cs` / `TimerForm` |
| `settings.cfg` (XML `<Settings>`) se reescribe al cerrar → TUSA64 solo lo modifica con LiveSplit cerrado. | `src/LiveSplit.View/View/TimerForm.cs` |
| Splits `.lss` = XML `<Run version="1.7.0">`; layouts `.lsl` contienen fuentes serializadas con `BinaryFormatter` → TUSA64 no genera layouts. | `src/LiveSplit.Core/Model/RunSavers/XMLRunSaver.cs`, `src/LiveSplit.Core/UI/LayoutSavers/XMLLayoutSaver.cs` |
| Releases oficiales en GitHub con archivo `LiveSplit_<versión>.zip`; la API de releases publica `digest: sha256:…` por archivo. | `github.com/LiveSplit/LiveSplit/releases`, documentación de la API REST de GitHub |

**Cómo termina TUSA64 una run:** si el timer está `Running`, avanza con `skipsplit` hasta el último segmento y envía `split`; después lee la fase hasta confirmar `Ended`. Nunca envía `split` si el timer no está en marcha.

## Project64

| Dato | Fuente |
|---|---|
| Configuración en `Config\Project64.cfg` (INI). Claves de plugins en `[Plugin]`: `Graphics Dll`, `Audio Dll`, `Controller Dll`, `RSP Dll`; valores por defecto `GFX\Project64-Video.dll`, `Audio\Project64-Audio.dll`, `Input\Project64-Input.dll`, `RSP\Project64-RSP.dll`. | `Source/Project64-core/Settings.cpp` (etiqueta `3.0.1-5664-2df3434`) |
| Ajustes de los plugins guardados en el mismo archivo; el plugin de entrada usa la sección `[Input\Controller N]`. | `Source/Settings/Settings.cpp`, `Source/Project64-input/InputSettings.cpp` |
| Formato de cada botón en 3.0.1: `"{GUID} %02X %u %u"` = GUID del dispositivo DirectInput, *offset*, eje/dirección y tipo (`0` sin asignar, `1` botón, `2` eje, `3` POV, `4` slider, `5` tecla, `6` botón de ratón, `7` eje de ratón). Teclado = `GUID_SysKeyboard` con códigos DIK. Claves `Present`, `Plugin` (pak: 1 ninguno, 2 Memory Pak, 3 Rumble, 4 Transfer, 5 Raw), `Range`, `Deadzone` (25 por defecto), `RealN64Range`, `Remove Duplicate`. **No existe ajuste de sensibilidad** en 3.0.1. | `Source/Project64-input/InputSettings.cpp`, `Button.h`, `DirectInput.cpp` |
| Matemática del stick (zona muerta radial con `0x8000`, escala de diagonales "rango real N64", recorte a ±32767, división por 258) y umbrales de botones analógicos (16383 / 49150, ventana POV ±5675). Replicada en `Pj64InputMath` para la prueba en tiempo real. | `Source/Project64-input/DirectInput.cpp` |
| Project64 4.x (desarrollo) cambia a SDL con otro GUID y *scancodes*: **no soportado para escritura**. | Rama `develop`, `Source/Project64-input/` |
| La ROM se pasa como argumento posicional. | `Source/Project64/UserInterface/…/AppInit.cpp` (`ParseCommand`) |
| RDRAM reservada con `AllocateAddressSpace` y accedida por palabras de 32 bits en orden del host (`m_RDRAM[addr ^ 3]` para bytes). | `Source/Project64-core/N64System/Mips/MemoryVirtualMem.cpp` |
| Project64 1.6 guarda la configuración en el registro de Windows → TUSA64 no la modifica. | Comportamiento documentado de 1.x; código 1.6 no publicado en el repositorio actual |
| El leaderboard de SM64 ha exigido históricamente Project64 1.6 para runs en emulador. | Foros de speedrun.com (`speedrun.com/posts/m3eam`, `speedrun.com/posts/1a5x5`) — **revisa siempre las reglas vigentes** |
| El instalador oficial de Project64 ha incluido ofertas de terceros → TUSA64 recomienda el zip. | Wikipedia (Project64), `sourceforge.net/projects/project64/files/` |

## Super Mario 64

| Dato | US | JP | Shindou (SH) | PAL (EU) | Fuente |
|---|---|---|---|---|---|
| CRC de ROM (`Project64.rdb`) | `635A2BFF-8B022326` | `4EAA3D0E-74757C24` | `D6FBA4A8-6326AA2C` | `A03CF036-BCC1C5D2` | `Config/Project64.rdb` del repositorio de Project64; coinciden con `data/mupen64plus.ini` de mupen64plus-core |
| MD5 del volcado limpio | `20b854b239203baf6c961b850a4a51a2` (guía) | `85d61f5525af708c9f1e84dce6dc10e9` (guía) | `2d727c3278aa232d94f2fb45aec4d303` | `45676429ef6b90e65b517129b700308e` | US/JP: guía de wermi; SH/EU: `mupen64plus.ini` (cuyos MD5 de US/JP coinciden con la guía) |
| Firma de versión en RAM (`0x802F0000`) | `0xC58400A4` | `0x27BD0020` | `0x8F250004` | `0x0C0BD4AC` | STROOP `STROOP/Structs/Configurations/RomVersionConfig.cs` |
| Estructura de Mario (`gMarioStates`) | `0x8033B170` | `0x80339E00` | `0x8031D9C0` | `0x80309430` | STROOP `STROOP/Structs/Configurations/MarioConfig.cs`; autosplitter `LiveSplit.SM64.asl` (`animation` = Mario + `0x0C`, `starNumber` = Mario + `0xAA`) |
| `action` = Mario + `0x0C`; `numStars` = Mario + `0xAA` | `0x8033B17C` / `0x8033B21A` | `0x80339E0C` / `0x80339EAA` | `0x8031D9CC` / `0x8031DA6A` | `0x8030943C` / `0x803094DA` | `include/types.h` (`struct MarioState`); PAL: *James S' Kingdom*, mapa de memoria de SM64 (estrellas `803094DA`) |
| Nivel actual (`gCurrLevelNum`) | `0x8032DDF8` | `0x8032CE98` | `0x8030D528` | `0x802F9FC8` | US/JP: STROOP `Config/MiscData.xml` ("Stage Index"). Las 4: `LiveSplit.SM64.asl` (`mapID`). SH: STROOP "Current File" + 4 y "Swimming Strength" + `0xC4` (véase abajo). EU: *James S' Kingdom* ("Level number, PAL 802F9FC8") y "Swimming Strength" + `0xC4` |
| `LEVEL_BOWSER_3` = 34 | | | | | `levels/level_defines.h` (34.º nivel de la lista, `KUPPA3`) |
| `ACT_JUMBO_STAR_CUTSCENE` = `0x1909`, asignada al tocar la Grand Star | | | | | `include/sm64.h`, `src/game/interaction.c` |
| `osMemSize` en `0x80000318` (4 MB / 8 MB) | | | | | `lib/asm/parameters.s` (libultra) |

**Condición de fin (todas las categorías y versiones):** nivel 34 **y** acción `0x1909` (flanco de subida) **y** estrellas ≥ mínimo de la categoría (0/1/16/70/120), con la firma de versión correcta y valores plausibles. Las constantes (34, `0x1909`, desplazamientos dentro de `MarioState`) son iguales en las cuatro versiones: la decompilación no tiene condicionales de versión para ellas y el autosplitter usa los mismos valores (6409 = `0x1909`, 34) para todas.

### Cómo se verificaron Shindou y PAL

Cada dirección tiene **al menos dos fuentes independientes**; no se ha deducido ninguna de una sola:

* **Autosplitter `LiveSplit.SM64.asl`** (el que lista LiveSplit para SM64, Project64 1.6). Da desplazamientos dentro de la RDRAM de Project64, que guarda la memoria en palabras de 32 bits en orden del host: un byte en N se lee en N ^ 3 y un halfword en N ^ 2. Para US y JP sus valores coinciden exactamente con STROOP (p. ej. US `mapID` `0x32DDFA` = `0x32DDF9 ^ 3` → `0x8032DDF8`), lo que valida la conversión. Para SH da `mapID` `0x30D52A` → `0x8030D528` y animación `0x31D9CC` → Mario `0x8031D9C0`; para EU, `0x2F9FCA` → `0x802F9FC8` y `0x30943C` → `0x80309430`.
* **STROOP**: estructura de Mario y firma de versión para las cuatro versiones. El nivel no está para SH/EU, pero sí dos campos vecinos:
  * "Current File" (`gCurrSaveFileNum`): en `src/game/area.c` va justo antes de `gCurrLevelNum` (`s16 gCurrSaveFileNum = 1; s16 gCurrLevelNum = LEVEL_MIN;`), así que el nivel es "Current File" + 4. Se cumple en US y JP; en SH da `0x8030D524 + 4 = 0x8030D528`.
  * "Swimming Strength": el nivel está `0xC4` bytes después en US y JP; en SH da `0x8030D464 + 0xC4 = 0x8030D528` y en EU `0x802F9F04 + 0xC4 = 0x802F9FC8`.
* **James S' Kingdom**, [mapa de memoria de SM64 (N64)](https://sites.google.com/site/jamesskingdom/Home/video-game-secrets-by-james-s/super-mario-64-exposed/sm64-n64-memory-map): "Level number (16-bit) PAL 802F9FC8" y las estrellas PAL en `803094DA` (= Mario EU + `0xAA`).
* **speedrun.com** (API v1): las regiones de SM64 son *USA / NTSC*, *EUR / PAL* y *JPN / NTSC*. Shindou se envía como *JPN / NTSC*.

Si una firma de versión estuviera mal, el fallo es seguro: AutoStop no reconocería el juego y no actuaría, nunca pararía el timer en otra versión. Un test comprueba además que cada versión rechaza la memoria de las otras tres.

### Nombres de niveles y acciones (lectura en vivo)

*Comprobar con mi partida* muestra los valores con nombre. `tools/gen_sm64_names.py` genera las tablas (`Sm64Names.Generated.cs`) a partir de la decompilación (github.com/n64decomp/sm64, commit `9921382a68bb0c865e5e45eb594d9c64db59b1af`, consultada el 2026-12-05):

| Dato | Archivo | Detalle |
|---|---|---|
| Número de nivel | `include/level_table.h` + `levels/level_defines.h` | `enum LevelNum { LEVEL_NONE, <una entrada por línea de level_defines.h>, LEVEL_COUNT }`: 0–38. Coincide con lo que ya usaba AutoStop (`LEVEL_BOWSER_3` = 34) y con el autosplitter (BitDW 17, BitFS 19, BitS 21, DDD 23). |
| Nombre del nivel | `text/us/courses.h` | El nombre del juego para cursos y estrellas secretas. Interior/exterior/patio del castillo, peleas con Bowser y final no tienen texto de curso: se nombran por su constante. `LEVEL_NONE` y los `STUB_LEVEL` se marcan como «ningún nivel» / «sin usar»: son valores legítimos del enum (menús, intro). |
| Acciones de Mario | `include/sm64.h` | Los 233 `#define ACT_*` que son acciones (sin `ACT_FLAG_*`, `ACT_GROUP_*` ni `ACT_ID_MASK`). Sin valores repetidos y sin `#ifdef` de versión: la misma tabla vale para US/JP/EU/Shindou. `ACT_IDLE` = `0x0C400201` y `ACT_JUMBO_STAR_CUTSCENE` = `0x00001909`, como en AutoStop. |

**Criterio de «las direcciones cuadran».**
- Cada lectura debe ser posible: nivel 0–38, 0–120 estrellas, una acción de la tabla. Leer una dirección equivocada da valores al azar, y casi nunca cumplen las tres cosas a la vez.
- La memoria a cero (nivel 0, 0 estrellas, `ACT_UNINITIALIZED`) también es «posible». Por eso el ✔ exige además movimiento: al menos 100 lecturas, 5 acciones distintas y 2 niveles.
- Lo que solo el jugador puede confirmar (que el contador de estrellas es el suyo) va en casillas.

La CI lo comprueba con la ROM de prueba PAL con guion en Project64 1.6 real: 0 lecturas imposibles, niveles y estrellas correctos. Al ver solo dos acciones, el veredicto sigue pidiendo moverse, como debe.

## Localización de la RAM de la N64 en el proceso del emulador

En lugar de depender de direcciones internas de una versión concreta de Project64, TUSA64:
1. Enumera la memoria *committed* y legible del proceso con `VirtualQueryEx` y une las regiones contiguas de una misma reserva (≥ 4 MB, alguna de escritura).
2. Acepta como candidata la que tiene `osMemSize` (0x318) = 0x400000 u 0x800000 respetando el orden de palabras de Project64.
3. Confirma el juego y la versión con la firma en RAM del módulo antes de evaluar ninguna condición.

Por qué se unen regiones, según el código de Project64 1.x ([pj64team/Project64-Legacy](https://github.com/pj64team/Project64-Legacy), la rama 1.6.x publicada por el equipo de Project64; es posterior a la 1.6, así que lo que importa se comprueba además con la 1.6 real en la CI, abajo):

| Hecho | Fuente |
|---|---|
| La RDRAM está al principio de un bloque reservado de 512 MB: `N64MEM = VirtualAlloc(NULL, 0x20000000, MEM_RESERVE \| MEM_TOP_DOWN, …)` y se *commitean* 4 MB (otros 4 MB si la ROM usa 8 MB). | `Memory.c` (`Allocate_Memory`), `Cpu.c` |
| `osMemSize` lo escribe el propio emulador en la primera DMA del cartucho: `*(DWORD *)&N64MEM[0x318] = RdramSize` (0x3F0 con CIC 6105). | `Dma.c` (`FirstDMA`) |
| Sin PIF ROM, copia la ROM 0x40–0xFFF a la SP DMEM y empieza en `0xA4000040`; reconoce el CIC por la suma de esas palabras (6102 = `0xD057C85244`). | `Registers.c` (`InitalizeR4300iRegisters`), `Pif.c` (`GetCicChipID`) |
| Con el método de código automodificable *Protected Memory*, cada página de RDRAM con código compilado pasa a `PAGE_READONLY`: `VirtualQueryEx` la ve como varias regiones y la primera suele ser de solo lectura. | `Recompiler CPU.c` (`VirtualProtect(N64MEM + Addr, 4, PAGE_READONLY, …)`), `Main.h` (`ModCode_ProtectedMemory`) |
| `Project64.rdb` de la 1.6 usa ese método en 129 juegos (SM64 usa *Cache*). | `Project64.rdb` del paquete 1.6 |

### Comprobación con Project64 1.6 real (CI)

Cada build de la CI descarga Project64 1.6 (item `project-64-1.6` de archive.org, SHA-256 comprobado; su `Project64.exe` es idéntico byte a byte al del paquete de wermi, `8D7D373D…`). Después la arranca con **una ROM de prueba propia** (`Sm64TestRom`: unas 30 instrucciones MIPS escritas por TUSA64, sin código de Nintendo), que hace lo mismo que un juego en lo que importa a AutoStop:
- la DMA de arranque, con la que Project64 escribe `osMemSize`;
- la firma de versión;
- el nivel, las estrellas y la acción de Mario, guardados con `sh`/`sw` en las direcciones de SM64 de cada versión.

El arnés (`tools/Pj64AutoStopCheck`) ejecuta el motor real de AutoStop con el LiveSplit real en cuatro escenarios (US/JP/Shindou/PAL; 4 y 8 MB; *Cache*, *Check Memory Advance* y *Protected Memory*):
- con 15 estrellas en una run de 16 Star, AutoStop **no** debe parar;
- con 16, debe parar LiveSplit **una sola vez**.

Esto demuestra que TUSA64 lee bien la memoria de Project64 1.6. No sustituye a una partida real: las direcciones de SM64 se verifican con sus fuentes (tabla de arriba).

### «Probar AutoStop con mi Project64» (en la app)

La misma ROM tiene un modo con guion (`Sm64TestRomMode.Scripted`) que no necesita a nadie escribiendo en la RAM: recorre sola los 5 pasos (castillo → Bowser in the Sky con 15 → Grand Star con 15 → 16 → Grand Star con 16, en bucle). Las esperas se miden con el registro `Count` del COP0 (`mfc0 $t, $9`; 46 875 000 ciclos por segundo, la mitad del reloj de la CPU). La ROM publica el número de paso en su bloque (`0x80001018`) y las vueltas completas en `0x8000101C`.
- **Orden de escritura**: primero el número de paso, después la acción de Mario y, por último, el nivel y las estrellas. Así la memoria nunca muestra «estrellas nuevas + Grand Star anterior», que sería un final de 16 Star falso (lo encontró la prueba unitaria con el intérprete MIPS mínimo).
- **Tiempo**: el detector necesita 2 lecturas seguidas (16 ms cada una) para parar, y cada paso dura al menos 1,5 s.

El servicio `AutoStopSelfTest`:
1. guarda una copia de seguridad normal de TUSA64 con los árboles del registro `HKCU\Software\N64 Emulation` (Project64 1.x guarda ahí sus ajustes, la lista de ROM recientes, las columnas del navegador y los trucos) y `HKCU\Software\JaboSoft` (los plugins de Jabo escriben en `Software\JaboSoft\Project64 DLL\%s`; cadenas comprobadas en los DLL de la 1.6), más los archivos de configuración;
2. lanza Project64 con la ROM (sin entrada en el RDB: Project64 usa sus valores por defecto con una ROM desconocida);
3. espera a ver el paso 1 con el motor ya conectado, rearma el motor en ese momento y juzga una vuelta completa;
4. mata ese Project64 (así no guarda nada al salir) y restaura: los valores cambiados vuelven con su tipo y datos exactos, y se borran los valores, claves y archivos nuevos.

La CI ejecuta este mismo servicio contra Project64 1.6 real. Después compara el registro y el SHA-256 de todos los archivos de la carpeta de Project64 con su estado anterior.

Si el emulador se cierra o la región deja de ser válida, el motor se desconecta y vuelve a buscar; nunca lo interpreta como fin de la run.

## Mandos

| Dato | Fuente |
|---|---|
| Mapeos de botones/ejes de DS4 (`054C:05C4/09CC/0BA0`), DualSense (`054C:0CE6/0DF2`), Xbox 360 (`045E:028E/0291/0719`), Xbox One/Series (`045E:02D1/02DD/02E3/02EA/02FD/0B00/0B05/0B12/0B13/0B20/0B22`), Switch Pro (`057E:2009`), Joy-Con (`057E:2006/2007`) para Windows. | [SDL_GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) (zlib) |
| GUID de producto DirectInput: `Data1 = (PID << 16) | VID`. Los ejes `aN` de SDL son el N-ésimo eje DirectInput presente ordenado por *offset*. | SDL `src/joystick/windows/SDL_dinputjoystick.c` |
| Lectura de mandos con DirectInput 8 (`Vortice.DirectInput` 3.8.2), modo *background + non-exclusive* para no quitarle el mando a Project64. | API comprobada por reflexión sobre el paquete |

Los mandos de Nintendo cambian de distribución según el driver (Bluetooth, USB, Steam Input): TUSA64 avisa y pide comprobar cada botón en la prueba en tiempo real.

## Project64 1.6 — archivos .jsf de Jabo's DirectInput7

| Dato | Fuente |
|---|---|
| El plugin de entrada por defecto de Project64 1.6 es Jabo's DirectInput7 1.6 y guarda perfiles `*.jsf` ("Joystick Save File"). | Cadenas del `Jabo_DInput.dll` 1.6.1 original (`"Joystick Save File (*.jsf)"`, `"*.jsf"`, `"rb"`, `"w+b"`); kruckenberg1.wordpress.com (2008) |
| Un `.jsf` mide **72 bytes**, sin cabecera: 18 enteros de 32 bits little-endian en el orden de la tabla de nombres del plugin: DigitalUp, DigitalDown, DigitalLeft, DigitalRight, AnalogUp, AnalogDown, AnalogLeft, AnalogRight, A, B, Start, Z, L, R, C_Up, C_Down, C_Left, C_Right. | `a.jsf`, `b.jsf`, `z.jsf` reales de la distribución de Project64 1.6 en archive.org (item `project-64-1.6`); tabla de nombres del DLL 1.6.1 |
| Para teclado, cada valor es el código DirectInput `DIK_*`: los archivos reales dan exactamente las teclas por defecto documentadas del plugin, y coinciden con una exportación del registro de DirectInput7 1.5 (`"DigitalUp Key"=dword:00000048` …). | archive.org; exportación .reg publicada en mgalaxy.com/forum (2015) |
| Entradas de mando: bit 16 activado (`0x10000 \| código`). Botón *n* = `0x10000 + n`. Ejes y cruceta en el orden de la tabla de etiquetas del plugin (Joy Left/Right/Up/Down, S−/+, Pov Left/Right/Up/Down, Rx−/+, Ry−/+, Rz−/+, Z−/+) en pasos de `0x10`: X− `0x100`, X+ `0x110`, Y− `0x120`, Y+ `0x130`, POV0 ←/→/↑/↓ `0x160`–`0x190`, Rx `0x1A0/0x1B0`, Ry `0x1C0/0x1D0`, Rz `0x1E0/0x1F0`, Z `0x200/0x210`. | Tres `.jsf` reales con mando guardados con el plugin 1.6 ("AJUSTES JOYSTICK.jsf" y dos perfiles "Erika's PS3 CONTROLLER" en archive.org): sus 12 valores de eje/POV corresponden a la dirección de cada casilla (p. ej. C-Arriba = Rz−, Analógico-Arriba = Pov Arriba). Orden de la tabla: código de captura y etiquetas del DLL 1.6.2 de BruceIV (desensamblado) y cadenas del DLL 1.6/1.6.1 |
| **Interpolado, no visto en archivos reales:** Rx y Ry (entre entradas verificadas de la tabla). **Por comprobar en 1.6.1:** el eje Z aparece en archivos reales de 1.6, pero ni el DLL 1.6 ni el 1.6.1 contienen las etiquetas "Z -"/"Z +". **No soportado:** POV 1–3 y sliders (no se sabe cómo guarda su número el plugin 1.6). TUSA64 rechaza esas entradas. Rango, zona muerta y dispositivo no van en el `.jsf` (registro: `Range(%i)`, `di.DeadZone(%i)`, `di.DeviceGUID(%i)`). | Cadenas del DLL 1.6.1 |
| Los perfiles del plugin 1.6.2 de BruceIV son otro formato (cabecera `CP_1.7.1`, 81 bytes, otro orden): TUSA64 los rechaza. | Desensamblado del `Jabo_DInput.dll` de github.com/BruceShankleIV/Project64-1.6.2 |

## SM64 en Project64 1.6 — reglas de speedrun.com (consultadas el 2026-12-05)

Fuente principal: reglas EMU de cada categoría (API v1 `games/o1y9wo6q/categories?embed=variables`) y la guía oficial enlazada desde ellas (wermi.neocities.org/emuguide).

| Obligatorio | Texto de las reglas |
|---|---|
| Emulador | "The only allowed emulators are … Project64 v1.6.x (Windows), Rosalie's Mupen GUI v0.5.x+ (Windows/Linux), OpenEmu v2.x+ (Mac)". Cualquier otro está prohibido, igual que ROMs o ajustes que cambien el comportamiento original (p. ej. panorámico). |
| Counter Factor 1 | "The Counter Factor setting should be set to 1 (Edit Game Settings > Rom Settings), by default this is set to 2" (regla desde el 22-03-2022). |
| Limit FPS activado | "The Limit FPS setting must be toggled (System > Limit FPS)… you can accidentally toggle it off with F4" (prohibido desactivarlo desde el 21-10-2022). |
| Save type | "The Default Save type setting should be left as 'Use First Used Save Type'". |
| Reinicio | No se puede reiniciar con un savestate; el tiempo empieza al cargar la ROM o al pulsar F1. |
| Vídeo | Run completa con audio, en un solo segmento, incrustable y permanente; HUD visible. |

No obligatorio: plugin de gráficos/audio/RSP concreto (Jabo 1.6.1 permitido), rango o zona muerta del mando, teclado. Ya no hace falta mostrar los ajustes del emulador en el vídeo. Recomendado por la guía: memoria de 8 MB, GLideN64 sin *framebuffer emulation*, Azimer's HLE Audio, RSP "PJ64 Fixups", zona muerta ~0 %, rango con el que el stick llegue a ~80, *Real N64 Range* desactivado. Sumas de las ROM publicadas por la guía: US `.z64` MD5 `20b854b239203baf6c961b850a4a51a2`, JP `.z64` MD5 `85d61f5525af708c9f1e84dce6dc10e9`.

## Guía de emulador de wermi (wermi.neocities.org/emuguide, revisada completa el 2026-12-05)

Guía enlazada desde las reglas de SM64 en speedrun.com (18 páginas; fuente en github.com/wermipls/sm64-emuguide). Resumen de lo que dice, con los valores de sus capturas:

| Tema | Contenido |
|---|---|
| Emulador | Solo Project64 1.6 en la tabla (Mupen64Plus/OpenEmu para Linux/Mac). Paquete recomendado "Project64 1.6 (wermi's build v7)" (2022-10-16, Dropbox/Google Drive, sin hash publicado) con los mejores plugins ya incluidos. Instalación manual: Project64 1.6 + parche 1.6.1 de Jabosoft. Instalar fuera de Program Files (p. ej. `C:\Project64 1.6`) para evitar VirtualStore. Si fallan plugins: runtimes de Visual C++. |
| ROM | US `.z64` MD5 `20b854b239203baf6c961b850a4a51a2` / SHA1 `9bef1128717f958171a4afac3ed78ee2bb4e86ce`; JP `.z64` MD5 `85d61f5525af708c9f1e84dce6dc10e9` / SHA1 `8a20a5c83d6ceb0f0506cfc9fa20d8f438cafe51`. `.n64`/`.v64` tienen otro checksum (endianness). Usamune ROM recomendada para practicar y medir el rango del stick (HUD ▸ INPUT ▸ ONVAL). |
| Options | Desmarcar *Hide Advanced Settings*; sugerido desmarcar *Pause emulation when window is not active* y marcar *Remember selected cheats*. |
| Advanced (todas las ROM) | Recompiler, Self-mod *Check Memory Advance*, **Default Memory Size 8 MB**, Advanced Block Linking *On*, *Start Emulation when rom is opened* ✓, *Always overwrite default settings with ones from ini* ✓, *Automatically compress instant saves* ✓. |
| Rom Settings (por ROM) | CPU core *Default* (Interpreter para Usamune estándar; o Usamune VC con Recompiler), SMC *Cache*, **Memory 8 MB**, ABL *Default*, **Save type *Use First Used Save Type***, **Counter Factor 1**, *Use TLB* ✓, *Register caching* ✓, Larger Compile Buffer / SP Hack / Delay SI Interrupt / RSP Audio Signal ✗. |
| Gráficos | Recomendado LINK's GLideN64 (ANGLE, github.com/Luna-Project64/GLideN64): **frame buffer emulation desactivado** (latencia), 720p; capturas: per-game settings ✓, N64 mip-mapping ✓, noise ✓, store compiled shaders ✓, black lines *Never*, backgrounds *Stripped*. Alternativas: GLideN64 rev.8004dc2, glN64 0.4.1 (*Enabled Dithered Alpha Testing* ✓). Los Jabo "are ridden by many problems" (sombras en GPU Intel, audio). En OBS usar *Game Capture*. |
| Audio | Azimer's HLE v0.70 WIP 10 (versión parcheada): XAudio2, Buffer FPS 22 ms, Backend FPS 11 ms, 3 buffers, *Emulate Audio Interface* ✓. shunyuan HLE 1.8.2u1 **no recomendado**: con el limitador desactivado acelera las cargas e **invalida la run**. |
| RSP | PJ64 Fixups (aglab2): resets rápidos, cargas instantáneas, **CF1 por defecto**, atajos configurables (por defecto F1 soft reset, F4 Limit FPS…), sin error CIC; título de la ventana "LINK's Project64". |
| Mando | raphnet v3 → raphnetraw; **Xbox / DualShock 4 / DualSense / Switch Pro → Octomino's SDL Input** (plug and play con SDL_GameControllerDB; fork de wermi con reasignación, `Config\Octomino's SDL Input.ini`, captura: deadzone 0.05, outer edge 1.00, range 80, activation threshold 0.50); teclado → Luna's DirectInput8 (recomendado) o LINK's DirectInput7 1.6.1 (modificadores en `KeyboardInputConfig.txt`); otros DirectInput → N-Rage 1.83 (*Plugged* ✓, deadzone mínima ≈0 %, **rango hasta leer ~80 en Usamune ONVAL**, *Real N64 Range* siempre ✗); adaptador GC Wii U → pj64-wiiu-gcn (WinUSB con Zadig, ID 057E 0337) o drivers de Massive + N-Rage con el perfil `gc.cpf`. |

## Project64 1.6 — dónde guarda cada ajuste de la guía (verificado el 2026-12-05)

Fuente: el propio `Project64.exe` 1.6 incluido en la build v7 de wermi (193 536 bytes, comprimido con ASPack). Se desempaquetó emulando el stub de ASPack y se desensamblaron las rutinas que leen/escriben los ajustes. El código fuente de Project64-Legacy (github.com/pj64team/Project64-Legacy) **no** sirve como referencia: su primer commit ya cambia el registro por archivos (`Project64.apps`).

| Qué | Dónde y cómo |
|---|---|
| Ajustes globales | `HKEY_CURRENT_USER\Software\N64 Emulation\Project64 Version 1.6` (`RegOpenKeyExA(0x80000001, …)`), todos `REG_DWORD` (la lectura comprueba tipo 4; si falta o el tipo es otro, usa su valor por defecto). |
| Valores y por defecto | `Basic Mode` (Hide Advanced Settings, def. 1), `Pause emulation when window is not active` (def. 1), `On open rom go full screen` (def. 0), `Remember Cheats` (def. 0), `Limit FPS` (def. 1), `CPU Type` (0 Interpreter, **1 Recompiler** def., 2 SyncCores), `Self modifying code method` (1 None, 2 Cache, 4 Change Memory, 6 Check Memory & cache, **7 Check Memory Advance** def.), `Default RDRAM Size` (bytes: 0x400000 def. / **0x800000 = 8 MB**), `Advanced Block Linking` (0 Off, **1 On** def.), `Start Emulation when rom is opened` (def. 1), `Always overwrite default settings with ones from ini?` (def. 1), `Automatically compress instant saves` (def. 1). |
| Detalle importante | Si `Basic Mode` ≠ 0 (*Hide Advanced Settings* marcado), Project64 **no lee** Limit FPS ni los valores de Advanced y usa los de fábrica (4 MB). Por eso la guía pide desmarcarlo primero. |
| Plugins | `…\Project64 Version 1.6\Dll`: `Graphics Dll`, `Audio Dll`, `Controller Dll` (`REG_SZ`, nombre de archivo dentro de `Plugin\`; por defecto `Jabo_Direct3D8.dll`, `Jabo_Dsound.dll`, `Jabo_DInput.dll`). No hay valor para el RSP: 1.6 carga siempre `Plugin\RSP.dll`, por eso PJ64 Fixups se instala sustituyendo `RSP.dll` y `RSP.dat` (README de aglab2/PJ64Fixups). |
| Ajustes por ROM | `Project64.rdb`, sección `[%08X-%08X-C:%X]` (CRC1, CRC2, país). La pestaña *Rom Settings* escribe: `RDRAM Size` 4/8/Default, `Counter Factor` 1–6/Default, `CPU Type` Interpreter/Recompiler/SyncCores/Default, `Self-modifying code Method`, `Save Type` (First Save Type, 4kbit Eeprom, 16kbit Eeprom, Sram, FlashRam), `Linking` Global(=Default)/On/Off, `Reg Cache`, `Use TLB`, `Delay SI`, `Audio Signal`, `SP Hack`, `Use Large Buffer` Yes/No. Con *Always overwrite…* marcado se aplica el `RDRAM Size` de la RDB al abrir la ROM. |
| RDB de la build v7 | SM64 (U) y (J) siguen con `RDRAM Size=4`, `Counter Factor=2`, `CPU Type=Recompiler`: hay que cambiarlos por ROM, como dice la guía. Aplicar la guía a la RDB real cambia exactamente esas 3 líneas (comprobado; el resto del archivo queda idéntico byte a byte). |
| Paquete | `Project64 1.6 (wermi's build v7).exe`: autoextraíble de 7-Zip, 10 038 377 bytes, SHA-256 `0ed8184fd9c43766463c3ef974f778e23fb0253898b7f8b02dec4afb65d4f058` (descargado del mirror de Dropbox de la guía). Incluye `GLideN64_LINK_4.2.dll` ("LINK's %s v4.2"), `AziAudio.dll` ("LINK Azimer's Audio v0.70 WIP 10"), `octomino-sdl-input.dll` (v0.1.1) y `octomino-sdl-input-wermi.dll`, `KeyboardInput.dll` (LINK's DirectInput7), `NRage_DInput8_V2.dll` (1.83), `NRage_Input_V2.dll` (2.3c), raphnetraw, pj64-wiiu-gcn. No incluye PJ64 Fixups ni Luna's DirectInput8. |

## LINK's GLideN64 4.2 — dónde y cómo guarda su configuración (verificado el 2026-12-05)

Fuentes: el `GLideN64_LINK_4.2.dll` de la build v7 de wermi (cadenas y desensamblado) y el código de [Luna-Project64/GLideN64](https://github.com/Luna-Project64/GLideN64) (`src/GLideNUI/Settings.cpp`, `src/ConfigDecl.h`, `src/Config.cpp`). Las indicaciones de ajuste vienen de la [página de GLideN64 de la guía](https://wermi.neocities.org/emuguide/gliden64_link/).

| Qué | Resultado |
|---|---|
| Carpeta del `.ini` | La carpeta del propio DLL (`Plugin\`). El DLL llama a `GetModuleFileNameW(<base del módulo>)` y corta la última parte de la ruta. **No** usa `%APPDATA%`: la versión actual del repositorio sí lo hace (`SHGetFolderPathA(CSIDL_APPDATA)` + `GLideN64\`), pero el DLL 4.2 ni siquiera importa esa función. |
| Formato | Qt `QSettings` en `IniFormat`; el DLL lleva Qt enlazado de forma estática. Las claves de nivel superior van en `[General]`. |
| Versiones | `CONFIG_WITH_PROFILES = 23`. Si la `version` de `[General]` es menor que 23, el plugin lee los grupos de nivel superior (`[video]`, `[frameBufferEmulation]`…), borra el archivo y lo reescribe con `profile=User` y un grupo `[User]` cuyas claves son `grupo\clave` (p. ej. `frameBufferEmulation\enable`). Si es 23 o más, lee el grupo que indica `profile`; si ese grupo no existe, lo descarta y escribe los valores por defecto. |
| `.ini` de la build v7 | Formato antiguo (`version=16`, el del `GLideN64.dll` que también trae la build): `windowedWidth=640`, `windowedHeight=480`, `[frameBufferEmulation] enable=0`. `correctTexrectCoords` está en `[generalEmulation]`, pero la 4.2 lo lee de `[graphics2D]`. `GLideN64.custom.ini` no tiene ninguna entrada para SM64. |
| Captura de la guía | `enableCustomSettings=1`, `enableLOD=1`, `enableNoise=1`, `enableHWLighting=0`, `enableShadersStorage=1`, `gammaCorrection\force=0`, `graphics2D\enableNativeResTexrects=0`, `correctTexrectCoords=0` (*Never*, `tcDisable`), `bgMode=1` (*Stripped*), `frameBufferEmulation\enable=0`. Las demás opciones de *Frame buffer* salen en gris: el plugin las ignora con la emulación desactivada. |
| Qué hace TUSA64 | Escribe esos valores y además `video\windowedWidth=1280` y `windowedHeight=720`, en el sitio que el plugin va a leer según el formato del archivo. Cambia solo esas líneas y no toca la resolución a pantalla completa. |
| Azimer / Octomino | La guía dice que el Azimer parcheado "trae valores por defecto más sensatos" y guarda su configuración en AppData, y que Octomino original es "plug and play, sin configuración". TUSA64 no los toca. |

## LiveSplit 1.8.37 — layouts generados (verificado el 2026-12-05)

- **Formato `.lsl`.** Lo escribe `XMLLayoutSaver` (versión "1.6.1"). Los colores van en ARGB hexadecimal y los decimales en cultura invariante. Las fuentes son blobs de `BinaryFormatter` de `System.Drawing.Font` (Name, Size, Style, Unit = Pixel) en base64. `LiveSplitFont` reproduce byte a byte las tres fuentes del `DefaultLayout.lsl` de LiveSplit; hay un test que lo comprueba.
- **Versiones de componentes** que trae la 1.8.37: Title 1.7.3, Splits 1.6 (con `Columns` 1.5), Timer 1.5, PreviousSegment 1.6, SumOfBest 1.4, RunPrediction 1.4.
- **Huecos vacíos.** Salen de `VisualSplitCount` > número de segmentos con `ShowBlankSplits = True`. TUSA64 pone una fila por segmento y `ShowBlankSplits = False`. LiveSplit escala todo el layout con un único factor (alto de la ventana / suma de alturas de componentes), así que el alto de la ventana se calcula con esa suma:
  - título ≈ 1,7 × línea;
  - fila de split = 25 + SplitHeight + 1 px de separador;
  - timer = TimerHeight;
  - fila de información = 31.
- **Comprobación en CI con LiveSplit real.** `tools/LiveSplitRender` carga cada layout con `XMLLayoutFactory` de LiveSplit.Core 1.8.37 y de la última release. Simula una run en marcha y dibuja con `ComponentRenderer`, repintando hasta que las alturas se estabilizan, como la ventana real. Primero dibuja el `DefaultLayout.lsl` oficial como referencia. Los layouts generados salen a escala ≈ 1 (sin estirar ni dejar huecos).

## Autosplitter de SM64 y metadatos de los splits (verificado el 2026-12-05)

- **Autosplitter.** El `AutoSplitters.xml` de LiveSplit asocia el juego "Super Mario 64" a `LiveSplit.SM64.asl` de SporyTike ("Only for Project 64 v1.6"). Sus ajustes (bloque `startup`):
  - inicio: `launchStart`, `menuStart`;
  - splits: `courseSplit`, `starSplit`, `tenthSplit`, `toadMipsSplit`, `secretSplit`, `keySplit` (sube el contador de llaves en los mapas 30/33, las arenas de Bowser), `switchSplit`, `enterCastleSplit`, `enterBitdwSplit`, `enterBitfsSplit` (mapa 19 **o 23 = DDD**), `enterBitsSplit` (mapa 21);
  - reinicio: `gameResetReset`, `fileChangeReset`;
  - versión: `gameVerJP` (activo por defecto), `gameVerShindou`, `gameVerUS`, `gameVerEU`. En `init` se mira primero JP, así que hay que poner a False las demás.
  - Siempre parte en la Grand Star (animación 6409 en el mapa 34).
- **Splits por categoría.**
  - 0/1/16 Star: llave, llave, Grand Star.
  - 70 Star: llave, *Basement* manual, llave, entrar a BitS, Grand Star.
  - 120 Star: como 70 Star, pero *Upstairs* también es manual.
  - `enterBitfsSplit` no se usa porque salta al entrar a DDD a por su estrella, en mitad de *Basement*.
- **Dónde guarda LiveSplit los ajustes.**
  - En el `.lss`, `<AutoSplitterSettings>` contiene lo que escribe `ComponentSettings.GetSettings`: `Version` 1.5, `ScriptPath`, `Start`/`Reset`/`Split` y `<CustomSettings><Setting id=".." type="bool">`.
  - Al cargar, livesplit-core añade el atributo `gameName`. `TimerForm` solo aplica estos ajustes si el autosplitter del juego está activado: `settings.cfg` → `<ActiveAutoSplitters><AutoSplitter>Super Mario 64</AutoSplitter>`, que es lo que hace el botón *Activate* de *Edit Splits*.
  - `XMLRunSaver` solo vuelve a escribir esos ajustes si el autosplitter está activo.
- **Metadatos de speedrun.com para SM64.**
  - Regiones "USA / NTSC" y "JPN / NTSC"; plataforma "Nintendo 64".
  - Variable de subcategoría *Platform* (N64 / VC / EMU); con Project64 es EMU.
  - 16 Star tiene la variable *Route* (No LBLJ / LBLJ).
  - Según el reglamento, el tiempo empieza al encender la consola, que es `launchStart`.
- **AutoStop y autosplitter a la vez.** AutoStop solo manda el split final si LiveSplit está en *Running*. Si el autosplitter ya terminó la run, LiveSplit está en *Ended* y AutoStop no manda nada. Además, en LiveSplit (`TimerModel`) `split` solo actúa en *Running*, y `skipsplit` solo en *Running*/*Paused* y nunca en el último segmento.

## Imágenes en LiveSplit (iconos y fondo) y el layout Pixel (verificado el 2026-12-05)

- **Formato.** LiveSplit guarda cada imagen como un `System.Drawing.Bitmap` serializado con `BinaryFormatter`, en base64 dentro de CDATA:
  - en el `.lss`: `GameIcon` y el `Icon` de cada segmento;
  - en el `.lsl`: `BackgroundImage`.

  Un `Bitmap` serializa un solo miembro, `Data`, con los bytes PNG. Por eso el flujo es un prefijo fijo de 161 bytes, el PNG y el byte final `0x0B`. El prefijo tiene la cabecera, la biblioteca `System.Drawing, Version=4.0.0.0…`, la clase `System.Drawing.Bitmap` con el miembro `Data` (array de Byte), una referencia y la cabecera del array con su longitud.
  - `LiveSplitImage` lo escribe.
  - Un test compara los 156 primeros bytes con un icono real guardado por LiveSplit (`tests/run_files/Celeste - Any% (1.2.1.5).lss` de livesplit-core).
- **Quién lo lee.**
  - LiveSplit (.NET) lee el fondo del layout con `BinaryFormatter` (`SettingsHelper.GetImageFromElement`).
  - Los `.lss` los abre livesplit-core. No ejecuta `BinaryFormatter`: salta 212 caracteres base64 (159 bytes), descarta 2 bytes más y el último (`helper.rs`, `image()`). Por eso el PNG tiene que empezar en el byte 161, y así es.
- **Cómo se dibujan.**
  - El fondo (`BackgroundType = Image`) se recorta al aspecto de la ventana, se escala con bicúbica una vez y se copia 1:1 (`TimerForm.CreateBakedBackground`). TUSA64 lo genera al tamaño exacto del layout, así a 100 % de escala los píxeles se ven nítidos.
  - Los iconos se dibujan a `IconSize`. Se generan a 32 × 32 (arte de 16 × 16, cada píxel = 2 × 2) con `IconSize = 32` y filas de 25 + 9 px.
- **Fuentes pixel.**
  - *Press Start 2P* tiene una rejilla de 1/8 de em: a 16 px cada píxel de la fuente son 2 px de pantalla. Su ascent + descent = 1 em (1000 + 0).
  - *VT323* tiene 800 + 200 = 1 em y es estrecha (avance 0,4 em), así que caben los nombres largos.
  - Para los nombres que aun así no caben, se activan las abreviaturas automáticas de LiveSplit (`AbbreviationExtensions`).
  - Origen: repositorio oficial de Google Fonts (OFL 1.1). Hashes en `data/fonts/README.md`.
- **CI.**
  - Instala las dos fuentes en el runner: carpeta Fonts, registro y `AddFontResource`.
  - Carga el layout Pixel con `XMLLayoutFactory`. Falla si GDI+ sustituye las fuentes o si el fondo no carga.
  - Abre el `.lss` de muestra con `StandardFormatsRunFactory` (livesplit-core, cargado como hace `TimerForm`: `x64\livesplit_core.dll`) y falla si algún icono no carga.
  - Dibuja el fondo como `TimerForm`.

