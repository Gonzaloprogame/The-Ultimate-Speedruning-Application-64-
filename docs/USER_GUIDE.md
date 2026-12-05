# Guía de usuario

## 1. Instalación

* **Instalador**: ejecuta `TUSA64-Setup-<versión>.exe` (no necesita permisos de administrador; se instala en tu perfil).
* **Portátil**: descomprime `TUSA64.exe` y la carpeta `Data` donde quieras y crea un archivo vacío `portable.txt` al lado para guardar todo en `UserData\`.

No hace falta instalar .NET: el ejecutable es autocontenido.

## 2. Primer uso: "Configurar todo"

1. **Juego**: elige el juego (incluido: Super Mario 64).
2. **Categoría, ROM y región**: elige la categoría (*0*, *1*, *16*, *70* o *120 Star*) y tu ROM.
   * TUSA64 lee la cabecera de la ROM (nunca la modifica), **detecta la versión** (NTSC-U, NTSC-J, Shindou o PAL) por su CRC y la selecciona sola. Además comprueba con el MD5 que es un volcado limpio.
   * Si la categoría tiene opciones de leaderboard, eliges aquí. Ejemplo: en *16 Star*, la ruta *No LBLJ* / *LBLJ*.
   * Debajo ves los splits de la categoría y cuáles parte solo el autosplitter de LiveSplit.
3. **Mando y rutas**: elige tu mando conectado (o un perfil genérico, o teclado) y, si no se detectan solas, las carpetas de Project64 y LiveSplit.
4. **Revisar**: TUSA64 enseña cada comprobación (verde/amarillo/rojo) y cada cambio que haría en cada archivo.
   * Si hay algo en rojo (p. ej. "Cierra Project64", "LiveSplit no encontrado", "ROM de otra versión") corrígelo y pulsa *Volver a comprobar*.
5. **Aplicar y verificar**: confirma; se crea una copia de seguridad, se aplican los cambios, se releen y se ejecutan las simulaciones de AutoStop. Si todo está en verde aparece **Jugar**.
6. **Jugar**: abre LiveSplit con tus splits/layout, Project64 con la ROM y empieza a vigilar AutoStop.

### Project64 1.6 según la guía oficial

Con Project64 1.6, *Configurar todo* lo deja exactamente como la [guía oficial de wermi](https://wermi.neocities.org/emuguide/) (todo con vista previa, copia de seguridad restaurable y Project64 cerrado):

* **Options**: *Hide Advanced Settings* y *Pause emulation when window is not active* desmarcados, *Remember selected cheats* marcado.
* **Advanced**: Recompiler, *Check Memory Advance*, **8 MB**, Advanced Block Linking *On*, y las tres casillas marcadas. **Limit FPS** activado (obligatorio en speedrun.com).
* **Rom Settings** de tu ROM (en `Project64.rdb`): CPU *Default*, SMC *Cache*, **8 MB**, ABL *Default*, *Use First Used Save Type*, **Counter Factor 1**, *Use TLB* y *Register caching* marcados, el resto desmarcado.
* **Plugins**: LINK's GLideN64 y Azimer's HLE v0.70 WIP 10 si están en `Plugin\` (vienen en el paquete de la guía). Avisa si falta PJ64 Fixups (RSP), que TUSA64 no instala.
* **LINK's GLideN64** (`Plugin\GLideN64.ini`): *Emulate frame buffer* **desactivado** (la guía: añade retraso), ventana a **1280×720** (720p recomendado) y la pestaña *Emulation* como en la captura de la guía (*per-game settings*, mip-mapping y ruido marcados; *per-pixel lighting*, gamma y 2D a resolución N64 desmarcados; líneas negras *Never*; fondos *Stripped*). La resolución a pantalla completa no se toca.
* **Azimer** y **Octomino**: según la guía funcionan con sus valores por defecto, así que TUSA64 no cambia su configuración. El rango/zona muerta del mando y la asignación de botones se ajustan en el plugin de mando.

**Instalarlo**: en la página *Project64*, *Abrir la página de descarga de la guía*, descarga `Project64 1.6 (wermi's build v7).exe`, elígelo y una carpeta vacía fuera de Program Files (p. ej. `C:\Project64 1.6`). TUSA64 comprueba su SHA-256 y solo ejecuta ese paquete verificado.

## 3. Durante la run

* Inicia el timer como siempre (tecla de LiveSplit o autosplitter).
* Al tocar la Grand Star con las estrellas de la categoría, AutoStop salta los segmentos que falten y hace el *split* final; LiveSplit queda en *Ended*. Solo ocurre **una vez** por intento.
* Al reiniciar el timer, AutoStop se rearma solo.
* Si cierras Project64, AutoStop espera a que vuelva; no detiene el timer.

## 4. Controles

* **Generar desde plantilla**: crea la asignación estándar para tu mando a partir de SDL_GameControllerDB (A, B, Z en gatillo izquierdo, R en RB/R1, C en el stick derecho, stick y cruceta).
* **Asignar**: pulsa el botón o mueve el stick (6 s). Encadena automáticamente con el siguiente control para remapear todo rápido. En teclado, `Esc` cancela.
* **Prueba en tiempo real**: el punto del octágono muestra exactamente lo que recibirá el juego (−128…127) con tu rango y zona muerta.
* **Aplicar a Project64**: escribe en `Project64.cfg` (solo Project64 3.0.x, con Project64 cerrado) y lo relee para verificar. **Cambiar de mando sin abrir Project64**: elige el otro dispositivo → *Generar desde plantilla* → *Aplicar a Project64*.
* Con Project64 1.6 *Configurar todo* elige el plugin de mando que dice la guía oficial (Octomino's SDL Input para Xbox/DualShock/DualSense/Switch Pro, Luna's DirectInput8 o LINK's DirectInput7 para teclado, N-Rage 1.83 para otros mandos) si está en la carpeta `Plugin`. Los botones se asignan en ese plugin (o, con Jabo's DirectInput7, exportando el perfil a `.jsf`).

## 5. AutoStop: prueba con tu Project64 y modo simulación

Antes de tu primera run real:
1. En **AutoStop**, ejecuta *Ejecutar todas* en Simulación: deben salir todas en verde.
2. Cierra Project64 y LiveSplit y pulsa **Probar AutoStop con mi Project64** (ver abajo). Debe acabar en ✔.
3. Marca **Modo simulación** e *Iniciar vigilancia*, juega hasta el final: verás "Run terminada" en los eventos pero LiveSplit no recibirá nada.
4. Si todo es correcto, desmarca el modo simulación.

### Probar AutoStop con mi Project64

Comprueba en tu PC, en unos 30 segundos, que AutoStop lee bien la memoria de **tu** Project64 (tu versión, tus plugins, tus ajustes). No necesitas tu ROM de SM64:

1. TUSA64 guarda una copia de los ajustes de Project64: todo lo que guarda en el registro (`HKCU\Software\N64 Emulation` y los ajustes de los plugins de Jabo) y sus archivos de configuración (`Project64.rdb`, `.rdx`, `.rdn`, `.cht`, `.cache`, la carpeta `Config` y los `.ini`/`.cfg` de `Plugin`).
2. Abre tu Project64 con una **ROM de prueba hecha por TUSA64**: no contiene código de Nintendo; solo escribe en la RAM los mismos valores que SM64 (nivel, estrellas y acción de Mario). Recorre sola este guion: castillo → Bowser in the Sky con 15 estrellas → Grand Star con 15 → 16 estrellas → Grand Star con 16. En la 1.6, durante la prueba se marcan *Start Emulation when rom is opened* y se desmarca *Pause emulation when window is not active*.
3. Ejecuta el AutoStop real (mismo detector, mismas lecturas por segundo y confirmaciones que tu perfil) con un cronómetro de mentira. **No usa LiveSplit**, así que no toca tus splits, tu PB ni tus intentos.
4. Resultado correcto: con 15 estrellas **no** se detiene y con 16 se detiene **una vez**.
5. Cierra ese Project64, devuelve el registro y los archivos a como estaban (borra lo que la prueba haya creado) y elimina la ROM de prueba.

Si TUSA64 se cerrara a mitad de la prueba, la copia «Antes de la prueba de AutoStop» queda en *Perfiles y registros → Copias de seguridad*: restáurala desde allí.

La prueba usa la versión NTSC-U y la categoría 16 Star; vale para comprobar que TUSA64 encuentra y lee la RAM de tu emulador. No sustituye a probar una run real con el modo simulación.

Si aparece **"Juego/versión no válido"**, la ROM no es la versión elegida en el perfil (la firma en RAM no coincide): AutoStop no actuará.

AutoStop funciona con las cuatro versiones de SM64: NTSC-U, NTSC-J, Shindou y PAL. En **Shindou y PAL** este paso es especialmente importante: sus direcciones están verificadas con varias fuentes, pero aún no se han probado en una partida real. Usa también *Comprobar con mi partida*.

### Comprobar con mi partida

Con tu SM64 abierto en Project64, pulsa **Empezar a leer** en la página AutoStop. TUSA64 lee la memoria del juego unas 20 veces por segundo, solo lectura y con las mismas direcciones que usa AutoStop. Muestra:
- la **versión** detectada;
- el **nivel**, con su nombre del juego y su número;
- las **estrellas**;
- la **acción de Mario** (por ejemplo `ACT_IDLE` quieto, `ACT_JUMP` al saltar).

Los nombres salen de la decompilación de SM64. Compara con lo que ves:
1. ¿El número de estrellas es el del juego?
2. Entra en un cuadro o sal del castillo: ¿cambia el nivel al correcto?
3. Muévete: ¿cambia la acción?

Marca cada casilla que se cumpla. TUSA64 comprueba además que cada lectura sea un valor posible en SM64 (nivel que existe, 0–120 estrellas, una de las 233 acciones de Mario). Con direcciones equivocadas salen valores imposibles enseguida. El veredicto se pone en ✔ con 100 lecturas válidas, al menos 5 acciones distintas y 2 niveles.

*Copiar informe* copia un texto con la versión, las lecturas y tus casillas, sin rutas ni datos personales. Si juegas **Shindou o PAL**, compártelo (por ejemplo en un *issue* del repositorio): es la forma de confirmar esas versiones en partidas reales.

La lectura se detiene sola al salir de la página AutoStop.

## 6. LiveSplit

* TUSA64 se conecta por la *named pipe* que LiveSplit (≥ 1.8.29) abre siempre; no hace falta activar nada. El servidor TCP es opcional.
* Con LiveSplit 1.8.37 (última release oficial) funcionan iniciar, split, deshacer, saltar, pausa, reinicio y el final automático de AutoStop. *Cambiar layout* y *Abrir splits en LiveSplit* por comando necesitan una versión posterior; con 1.8.37 usa *Abrir con el perfil*, que pasa los splits y el layout por línea de comandos.
* **Splits según la run**: *Configurar todo* crea (o ajusta) el `.lss` de la categoría con:
  * los datos que usa speedrun.com: región (*USA / NTSC*, *JPN / NTSC* —también Shindou— o *EUR / PAL*), plataforma *Nintendo 64* con emulador, variable *Platform = EMU* y la ruta en 16 Star;
  * los ajustes del **autosplitter de SM64** que lista LiveSplit (el de SporyTike, para Project64 1.6).

  Cada ruta tiene su propio archivo (p. ej. `Super Mario 64 - 16 Star (LBLJ).lss`), así cada leaderboard guarda su PB. Si el archivo ya existe, solo se cambian esos datos: los segmentos, tiempos e historial no se tocan, y antes ves cada cambio con copia de seguridad.
* **Autosplitter** (opcional, casilla en *Configurar todo*):
  * Empieza al encender la consola (lo que dice el reglamento) y se reinicia con el reset.
  * Elige la versión del juego (USA o JP) según tu ROM.
  * Parte solo en las **llaves de Bowser** y en la **Grand Star**. En 70 y 120 Star también al entrar en *Bowser in the Sky*.
  * Los splits *Basement* y, en 120 Star, *Upstairs* son **manuales**: el script no tiene un aviso fiable para ellos. Su opción "entrar en DDD/BitFS" salta también al entrar a DDD por su estrella.
  * Para que LiveSplit lo cargue, el juego tiene que estar activado en su `settings.cfg`. TUSA64 lo hace por ti con LiveSplit cerrado (con vista previa y copia de seguridad). También puedes hacerlo a mano: *Edit Splits… ▸ Activate*. La primera vez LiveSplit descarga el script.
  * AutoStop puede seguir activado a la vez: solo envía el split final si LiveSplit sigue en marcha, así que nunca parte dos veces.
* *Usar mis splits* hace que el perfil use tu `.lss`. TUSA64 solo lo cambia si aplicas *Configurar todo*, que antes muestra cada cambio y hace copia.
* Importa tu layout a la biblioteca y pulsa *Usar en el perfil*.
* **Layout Pixel ★** (página LiveSplit): el layout propio de TUSA64.
  * Fuentes pixel: *Press Start 2P* para el título y *VT323* para splits y timer. Las dos tienen licencia libre (OFL) y vienen con TUSA64 en `Data\fonts`.
  * Fondo de cielo nocturno pixelado, del tamaño exacto de la ventana, y paneles translúcidos encima.
  * Un icono pixel de 32 px en cada split: llave morada (*Dark World*), llave con fuego (*Fire Sea*), flechas (*Basement* / *Upstairs*), reloj (*Tippy*) y estrella (*Bowser in the Sky*). Todo el arte es original de TUSA64.
  * **Fuentes**: LiveSplit solo usa fuentes instaladas. La tarjeta dice si lo están. *Instalar fuentes…* abre cada una en el visor de fuentes de Windows, y eres tú quien pulsa *Instalar*: TUSA64 no instala nada por su cuenta. Lo más seguro es clic derecho sobre el `.ttf` ▸ *Instalar para todos los usuarios*. Luego reinicia LiveSplit.
  * *Crear layout Pixel y usarlo*:
    * crea un `.lsl` nuevo (nunca sobrescribe otro) y lo asigna al perfil;
    * si marcas la casilla, pone los iconos en tus splits, con LiveSplit cerrado y con copia de seguridad;
    * no toca tus tiempos ni los iconos que ya tuvieras, salvo que marques *Reemplazar también los iconos que puse yo*.
* **Diseñador de layouts** (abajo en la página LiveSplit): genera layouts con fondos de color y **una fila por split, sin huecos vacíos**.
  * Elige los colores: automáticos, a partir de un color (preajustes o `#RRGGBB`) o sacados de una imagen (tu overlay o fondo de stream).
  * Prueba miles de combinaciones de colores y fuentes de Windows en tu PC, sin internet ni servicios externos. Puntúa el contraste (WCAG) del texto y de los colores de adelanto/retraso, y afina las mejores.
  * *Guardar y usar en el perfil* crea un archivo nuevo en la biblioteca (nunca sobrescribe otro) y lo asigna al perfil.
  * Los layouts generados se comprueban en CI con LiveSplit real (1.8.37 y la última versión), que los carga y los dibuja.

## 7. Actualizaciones

* Abajo a la izquierda verás tu versión y **Buscar actualizaciones**. Con *Comprobar al iniciar* (activado por defecto) TUSA64 mira en las [Releases de GitHub](https://github.com/Gonzaloprogame/The-Ultimate-Speedruning-Application-64-/releases) al abrirse y, si hay algo nuevo, muestra una barra con las novedades.
* **Actualizar ahora**: descarga el archivo que corresponde a tu instalación (instalador, zip portátil o edición Windows 8.1), comprueba su **SHA-256** con el publicado en GitHub y, si coincide, cierra TUSA64, lo actualiza y lo vuelve a abrir. Si no coincide, el archivo se borra y no se instala nada.
* Tus perfiles, copias de seguridad, registros y `portable.txt` no se tocan. En la versión portátil la versión anterior queda en `.tusa64-previous\` junto al exe (y se restaura sola si la copia falla).
* *Incluir versiones de prueba*: TUSA64 se publica como pre-lanzamiento mientras esté en 0.x, así que déjalo marcado para recibirlas.

## 8. Copias de seguridad y restauración

**Perfiles y registros → Copias de seguridad**: cada operación que modifica archivos aparece aquí con su lista de archivos. *Restaurar* comprueba los SHA-256 y borra los archivos que TUSA64 creó. Cierra Project64 y LiveSplit antes de restaurar.

## 9. Problemas frecuentes

| Síntoma | Solución |
|---|---|
| Quiero mis controles en Project64 1.6 | *Controles → Exportar .jsf (PJ64 1.6)…* y en Project64 1.6: *Options ▸ Configure Controller Plugin… ▸ Load Profile*. Admite teclado, botones, ejes X/Y/Z/Rx/Ry/Rz y la cruceta POV 0. Elige tu mando en *Game Device* y ajusta ahí la zona muerta y el *Range* (no van en el .jsf). Comprueba que las etiquetas que muestra la ventana (p. ej. "Rz -", "Pov0 Up") son las esperadas. |
| Project64 1.6 dice "Attempt to open file failed." al pulsar *Jugar* | Corregido en 0.1.1: Project64 1.6 no admite la ruta de la ROM entre comillas y TUSA64 se la pasaba así cuando la ruta tenía espacios. Si sigue pasando, comprueba que la ROM existe y que su ruta no tiene caracteres especiales (Project64 1.6 es una aplicación antigua sin soporte Unicode). |
| La página *Project64* muestra la versión "?" con Project64 1.6 y *Configurar todo* no aplica los ajustes de la guía | Corregido en 0.4.1: el `Project64.exe` 1.6 no trae número de versión y TUSA64 no lo reconocía. Ahora lo identifica por su SHA-256 (el del paquete de wermi). Vuelve a ejecutar *Configurar todo*. Si tu `Project64.exe` es otro, TUSA64 no aplica ajustes de la 1.6 a ciegas. |
| *Probar AutoStop con mi Project64* acaba en "En 60 s no apareció la RAM de la ROM de prueba" | Mira la ventana de Project64: si muestra un aviso (por ejemplo, la elección de idioma la primera vez), respóndelo y repite la prueba. Comprueba que *Start Emulation when rom is opened* está marcado. |
| La prueba dice "La ROM de prueba se quedó en el paso N" | La emulación se pausó (por ejemplo, con *Pause emulation when window is not active* en Project64 2.x/3.x). Deja la ventana de Project64 delante durante la prueba. |
| LiveSplit "Abierto, sin servidor" | Actualiza LiveSplit a 1.8.29 o superior. |
| "Esperando emulador" con el juego abierto | Comprueba que el proceso se llame `Project64`/`Project64d` (ajustable en `settings.json` → `emulatorProcessNames`) y que TUSA64 y Project64 se ejecutan con el mismo nivel de permisos. |
| Mando "no conectado" | Pulsa ↻ en Controles. Si cambiaste de puerto USB, el GUID de DirectInput cambia: vuelve a *Aplicar a Project64*. |
| Botones de mando Nintendo cruzados | Depende del driver; corrige con *Asignar*. |
| Algo salió mal | **Exportar diagnóstico** (Perfiles y registros) genera un zip con registro y perfil sin rutas personales. |
