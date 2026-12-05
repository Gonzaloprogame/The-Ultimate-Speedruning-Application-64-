# Guía de usuario

## 1. Instalación

* **Instalador**: ejecuta `TUSA64-Setup-<versión>.exe` (no necesita permisos de administrador; se instala en tu perfil).
* **Portátil**: descomprime `TUSA64.exe` y la carpeta `Data` donde quieras y crea un archivo vacío `portable.txt` al lado para guardar todo en `UserData\`.

No hace falta instalar .NET: el ejecutable es autocontenido.

## 2. Primer uso: "Configurar todo"

1. **Juego**: elige el juego (incluido: Super Mario 64).
2. **Categoría y versión**: p. ej. *16 Star* y *NTSC-U*. Se muestra la versión de Project64 que recomienda el reglamento.
3. **Mando y rutas**: elige tu mando conectado (o un perfil genérico, o teclado), tu ROM (solo se lee) y, si no se detectan solos, las carpetas de Project64 y LiveSplit.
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

## 5. AutoStop: modo simulación

Antes de tu primera run real:
1. En **AutoStop**, ejecuta *Ejecutar todas* en Simulación: deben salir todas en verde.
2. Marca **Modo simulación** e *Iniciar vigilancia*, juega hasta el final: verás "Run terminada" en los eventos pero LiveSplit no recibirá nada.
3. Si todo es correcto, desmarca el modo simulación.

Si aparece **"Juego/versión no válido"**, la ROM no es la versión elegida en el perfil (la firma en RAM no coincide): AutoStop no actuará.

## 6. LiveSplit

* TUSA64 se conecta por la *named pipe* que LiveSplit (≥ 1.8.29) abre siempre; no hace falta activar nada. El servidor TCP es opcional.
* Con LiveSplit 1.8.37 (última release oficial) funcionan iniciar, split, deshacer, saltar, pausa, reinicio y el final automático de AutoStop. *Cambiar layout* y *Abrir splits en LiveSplit* por comando necesitan una versión posterior; con 1.8.37 usa *Abrir con el perfil*, que pasa los splits y el layout por línea de comandos.
* *Usar mis splits* hace que el perfil use tu `.lss` sin modificarlo. Si no eliges uno, TUSA64 genera uno nuevo con los segmentos de la categoría.
* Importa tu layout a la biblioteca y pulsa *Usar en el perfil*.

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
| LiveSplit "Abierto, sin servidor" | Actualiza LiveSplit a 1.8.29 o superior. |
| "Esperando emulador" con el juego abierto | Comprueba que el proceso se llame `Project64`/`Project64d` (ajustable en `settings.json` → `emulatorProcessNames`) y que TUSA64 y Project64 se ejecutan con el mismo nivel de permisos. |
| Mando "no conectado" | Pulsa ↻ en Controles. Si cambiaste de puerto USB, el GUID de DirectInput cambia: vuelve a *Aplicar a Project64*. |
| Botones de mando Nintendo cruzados | Depende del driver; corrige con *Asignar*. |
| Algo salió mal | **Exportar diagnóstico** (Perfiles y registros) genera un zip con registro y perfil sin rutas personales. |
