# Arquitectura

```
                         ┌──────────────────────────── Tusa64.App (WPF, MVVM) ─────────────────────────────┐
                         │ Panel · Configurar todo · Juegos · Project64 · LiveSplit · Controles · AutoStop · │
                         │ Perfiles y registros                                                             │
                         └───────────────────────────────────────┬──────────────────────────────────────────┘
                                                                 │
                         ┌───────────────────────── Tusa64.Services (composición) ──────────────────────────┐
                         │ AppHost · ConfigureEverythingService (plan → backup → aplicar → verificar)       │
                         │ QuickProfileBuilder · SessionService · LiveSplitTimerAdapter                     │
                         └──┬──────────┬───────────┬────────────┬────────────┬───────────┬──────────────────┘
                            │          │           │            │            │           │
                   Tusa64.AutoStop  Tusa64.   Tusa64.      Tusa64.Input  Tusa64.    Tusa64.Installer
                   (motor, módulos, LiveSplit Project64    (modelo N64,  Profiles   (GitHub releases,
                    declarativos,   (pipe/TCP, (cfg INI,    SDL DB,      (juegos,   SHA-256, zip seguro)
                    simulación)     splits,    plugins,     DirectInput) perfiles)
                        │           layouts)   ROM header)
                   Tusa64.Memory (ReadProcessMemory, localizador de RDRAM)
                        │
                   Tusa64.Sdk  ◄── módulos de la comunidad (DLL) · Tusa64.Games.SuperMario64
                        │
                   Tusa64.Core (logging, INI sin pérdidas, JSON, copias de seguridad, rutas, hashes)
```

## Proyectos

| Proyecto | Responsabilidad | Depende de |
|---|---|---|
| `Tusa64.Sdk` | Contratos públicos para módulos: `IDetectorModule`, `IFinishDetector`, `IRdram`, firmas de versión. Sin dependencias, para que un módulo de la comunidad solo referencie este ensamblado. | — |
| `Tusa64.Core` | Registro (memoria + archivo diario), `IniDocument` que conserva comentarios/orden/saltos de línea, JSON con comentarios, `BackupService` con manifiesto y SHA-256, `AppPaths` (AppData o portátil). | — |
| `Tusa64.Memory` | Lectura de procesos (`OpenProcess`/`ReadProcessMemory`/`VirtualQueryEx`), conversión de direcciones N64 (KSEG0 → física, *swizzle* `^3`/`^2`), localizador de RDRAM por `osMemSize`. | Sdk |
| `Tusa64.AutoStop` | `AutoStopEngine` (bucle con `PeriodicTimer`, confirmación, *latch*, rearme, reconexión), `EmulatorRdramSource`, `DetectorRegistry` (JSON y DLL en `AssemblyLoadContext` aislado que comparte `Tusa64.Sdk`), condiciones declarativas, simulador determinista. | Core, Memory, Sdk |
| `Tusa64.Games.SuperMario64` | Módulo integrado de SM64 (US/JP). | Sdk |
| `Tusa64.LiveSplit` | Transportes pipe/TCP, cliente con consultas serializadas, *timeouts*, supresión de órdenes duplicadas y `FinishRunAsync` verificado; splits `.lss`; biblioteca de layouts; detección/arranque de LiveSplit. | Core |
| `Tusa64.Input` | Modelo de controles N64 y asignaciones (mismos tipos que Project64-Input), base de datos SDL, plantillas, matemática del plugin, escáner *pulsa para asignar*, DirectInput. | Core |
| `Tusa64.Project64` | Detección por versión de archivo, `Project64.cfg`, plugins, lectura/escritura del formato de controles 3.0.x, cabecera de ROM (solo lectura). | Core, Input |
| `Tusa64.Profiles` | Biblioteca de juegos (`*.game.json`), perfiles, almacén con importación/exportación segura. | Core, Sdk, Input |
| `Tusa64.Installer` | Resolución de releases de GitHub, descarga HTTPS con verificación SHA-256, extracción segura. | Core |
| `Tusa64.Services` | Raíz de composición compartida por la app y las pruebas. | todos |
| `Tusa64.App` | Interfaz WPF (CommunityToolkit.Mvvm). | Services |
| `tests/Tusa64.Tests` | Pruebas xUnit de todo lo anterior (sin Windows ni emulador). | Services |

## Motor AutoStop

Cada *tick* (16 ms por defecto):

1. Si no hay RAM: intenta engancharse (cada 1 s) → `WaitingForEmulator`.
2. Consulta la fase de LiveSplit (cada 250 ms). Si pasa a `NotRunning` tras un final, **rearma** el detector (nuevo intento).
3. `detector.Poll(rdram)`:
   * `Invalid` (versión/juego incorrecto o valores imposibles) → `InvalidGame`, contador a cero.
   * `Finished` → incrementa el contador; al llegar a `ConfirmSamples` y con el timer `Running`, **se bloquea (*latch*) antes de actuar** y llama a `FinishRunAsync` (o solo lo registra en modo simulación).
4. Una excepción de lectura (emulador cerrado) desconecta la fuente; nunca se considera final.

El *latch* garantiza **una única orden por intento** aunque la condición siga siendo cierta durante toda la cinemática final.

## "Configurar todo"

`Plan` es de solo lectura: calcula comprobaciones (`CheckResult`) y una lista de `PlannedFileChange` con vista previa línea a línea. `Apply` se niega si hay errores, crea **una copia de seguridad de todos los archivos afectados**, aplica, y si algo falla **restaura**. Después `Verify` relee `Project64.cfg` y compara los 18 controles, valida los splits y ejecuta las simulaciones incluidas del juego/categoría/versión.

## Datos de usuario

`%AppData%\TUSA64\` (o `UserData\` junto al exe en modo portátil):
`settings.json`, `profiles\`, `backups\<id>\manifest.json`, `logs\tusa64-AAAAMMDD.log`, `splits\`, `layouts\`, `modules\` (detectores de la comunidad), `games\` (definiciones de juego), `simulations\`, `gamecontrollerdb.txt` (opcional, amplía la base de mandos).
