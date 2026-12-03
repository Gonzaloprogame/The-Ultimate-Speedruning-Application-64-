# Añadir juegos y módulos de detección

TUSA64 separa **qué es un juego** (biblioteca: regiones, categorías, splits, recomendaciones de emulador) de **cómo se detecta el final** (módulo AutoStop). Ninguno de los dos requiere modificar el núcleo.

Ubicación (usuario): `%AppData%\TUSA64\` (o `UserData\` en modo portátil)

| Carpeta | Contenido |
|---|---|
| `games\*.game.json` | Definiciones de juego (también importables desde *Juegos → Importar juego*). |
| `modules\*.detector.json` | Módulos declarativos (sin código). |
| `modules\**\*.dll` | Módulos compilados que implementan `Tusa64.Sdk.IDetectorModule`. |
| `simulations\*.json` | Escenarios de simulación propios (aparecen en *AutoStop → Simulación*). |

Reinicia TUSA64 tras añadir archivos. Los errores de carga aparecen en *Juegos y categorías → Módulos detectores cargados*.

## Reglas para direcciones de memoria

1. **Cita la fuente** de cada dirección (decompilación, mapa de símbolos, herramienta como STROOP) en el campo `source` / comentarios.
2. Usa direcciones virtuales KSEG0 de la N64 (`0x80xxxxxx`). TUSA64 se encarga del orden de bytes del emulador.
3. Declara una **firma en RAM** (`ramTellAddress`/`ramTellValue`): un valor de 32 bits que solo tiene esa versión del juego. Sin firma, el detector no puede distinguir versiones y aumenta el riesgo de falsos positivos.
4. Prefiere una condición que pase a ser cierta **en el instante** del final (una acción, un *flag* de cinemática) y usa `edge: "rising"`.
5. Añade **escenarios de simulación** que cubran el final correcto y los casi-finales (mismo nivel pero sin estrellas suficientes, versión equivocada, etc.).

## 1. Definición de juego (`*.game.json`)

```jsonc
{
  "id": "mi-juego",                 // debe coincidir con el gameId del módulo (o usa "detectorModule")
  "name": "Mi Juego 64",
  "detectorModule": "mi-juego",
  "regions": [
    { "versionId": "US", "name": "NTSC-U", "romCrc1": "0x12345678", "romCrc2": "0x9ABCDEF0" }
  ],
  "categories": [
    { "id": "any", "name": "Any%", "splits": [ "Mundo 1", "Mundo 2", "Jefe final" ], "notes": "" }
  ],
  "emulator": {
    "project64Versions": [ "3.0" ],
    "notes": "Lo que diga el reglamento del leaderboard.",
    "rulesUrl": "https://www.speedrun.com/…",
    "project64Settings": [
      // Solo ajustes justificados con una fuente; se muestran y se respaldan antes de aplicarse.
      // { "section": "…", "key": "…", "value": "…", "reason": "…" }
    ]
  }
}
```

Los CRC son los de la cabecera de la ROM (los mismos que usa `Project64.rdb`); TUSA64 los usa para avisar si la ROM no es la versión esperada.

## 2. Módulo declarativo (`*.detector.json`)

Ejemplo completo y probado automáticamente: [`docs/examples/sm64-declarative.detector.json`](examples/sm64-declarative.detector.json).

```jsonc
{
  "gameId": "mi-juego",
  "gameName": "Mi Juego 64",
  "moduleVersion": "1.0.0",
  "author": "tu-nombre",
  "versions": [
    { "versionId": "US", "displayName": "Mi Juego (U)",
      "romCrc1": "0x12345678", "romCrc2": "0x9ABCDEF0",
      "ramTellAddress": "0x80300000", "ramTellValue": "0x27BDFFE8",
      "source": "mapa de símbolos de …" }
  ],
  "categories": [
    {
      "id": "any", "name": "Any%",
      "finishCondition": "Descripción legible del final",
      "defaultSplits": [ "Mundo 1", "Jefe final" ],
      "perVersion": {
        "US": {
          "validate": [ /* condiciones que SIEMPRE deben cumplirse; si fallan → Invalid (nunca para el timer) */ ],
          "armed":    [ /* informativo: "cerca del final" */ ],
          "finish":   [
            { "address": "0x80331234", "type": "u8",  "op": "eq", "value": 12, "label": "nivel == jefe final" },
            { "address": "0x80335678", "type": "u16", "op": "maskAny", "value": "0x0040", "label": "flag de victoria" }
          ],
          "edge": "rising"
        }
      }
    }
  ]
}
```

* `type`: `u8`, `s8`, `u16`, `s16`, `u32`, `s32`, `f32`.
* `op`: `eq`, `ne`, `gt`, `ge`, `lt`, `le`, `maskAny` (algún bit), `maskAll` (todos los bits), `maskNone` (ningún bit).
* `value`: número decimal, `"0x…"` hexadecimal o decimal con signo/flotante como texto.
* Todas las condiciones de cada lista se combinan con **Y**.
* `edge: "rising"` (recomendado): solo dispara si la condición de fin fue falsa en algún momento desde el último reinicio; evita parar el timer si empiezas a vigilar en mitad de la cinemática final.

## 3. Módulo compilado (DLL)

Para lógica que no cabe en condiciones simples (máquinas de estados, punteros, varios pasos):

```xml
<!-- MiJuego.Detector.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <!-- Referencia SOLO al SDK y sin copiarlo: TUSA64 comparte su propia copia. -->
    <Reference Include="Tusa64.Sdk" HintPath="ruta\a\Tusa64.Sdk.dll" Private="false" />
  </ItemGroup>
</Project>
```

```csharp
using Tusa64.Sdk;

public sealed class MiJuegoModule : IDetectorModule
{
    public string GameId => "mi-juego";
    public string GameName => "Mi Juego 64";
    public Version ModuleVersion => new(1, 0, 0);

    public IReadOnlyList<GameVersionSignature> Versions { get; } = new[]
    {
        new GameVersionSignature { VersionId = "US", RamTellAddress = 0x80300000, RamTellValue = 0x27BDFFE8, Source = "…" },
    };

    public IReadOnlyList<CategoryDescriptor> Categories { get; } = new[]
    {
        new CategoryDescriptor { Id = "any", Name = "Any%", FinishCondition = "Jefe final derrotado" },
    };

    public IFinishDetector CreateDetector(string categoryId, string versionId) => new Detector();

    private sealed class Detector : IFinishDetector
    {
        private bool _seenNotFinished;
        public void Reset() => _seenNotFinished = false;

        public DetectorSample Poll(IRdram ram)
        {
            if (ram.ReadU32(0x80300000) != 0x27BDFFE8) return DetectorSample.Invalid("otra versión");
            var bossHp = ram.ReadS16(0x80331000);
            var level = ram.ReadU8(0x80331234);
            if (level != 12 || bossHp > 0) { _seenNotFinished = true; return level == 12 ? DetectorSample.Armed("jefe final") : DetectorSample.Waiting(); }
            return _seenNotFinished ? DetectorSample.Finished("jefe derrotado") : DetectorSample.Waiting("ya terminado al empezar");
        }
    }
}
```

Requisitos de un detector:

* **Solo lectura** (la interfaz `IRdram` no permite escribir) y rápido: se llama hasta 60 veces por segundo.
* Devolver `Invalid` cuando la memoria no parece el juego/versión esperado: el motor nunca para el timer en ese estado.
* No hace falta confirmar varias lecturas ni comprobar el timer: el motor ya lo hace (`ConfirmSamples`, `RequireRunningTimer`, *latch* de un disparo por intento).

El DLL se carga en un `AssemblyLoadContext` aislado; sus dependencias se resuelven desde su propia carpeta (usa `modules\MiJuego\`).

## 4. Escenarios de simulación

```jsonc
{
  "name": "Mi Juego Any%: el jefe derrotado para el timer una vez",
  "gameId": "mi-juego", "categoryId": "any", "versionId": "US",
  "expectedFinishCommands": 1,
  "steps": [
    { "description": "Juego cargado, timer en marcha", "setTimer": "running", "ticks": 5,
      "writes": [ { "address": "0x80300000", "type": "u32", "value": "0x27BDFFE8" },
                  { "address": "0x80331234", "type": "u8", "value": 12 },
                  { "address": "0x80331000", "type": "s16", "value": 100 } ] },
    { "description": "Jefe derrotado", "ticks": 10, "writes": [ { "address": "0x80331000", "type": "s16", "value": 0 } ] },
    { "description": "Cinemática: no debe repetirse", "ticks": 30, "writes": [] }
  ]
}
```

Cada paso puede además cambiar el timer (`"setTimer": "notRunning" | "running" | "ended" | "paused"`) o simular el cierre del emulador (`"emulatorAvailable": false`). La simulación pasa si el número de órdenes de fin enviadas es exactamente `expectedFinishCommands`.
