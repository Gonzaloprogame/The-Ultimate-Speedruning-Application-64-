# TUSA64 para Windows 8.1

La versión normal de TUSA64 usa **.NET 8**, que no es compatible con Windows 8.1 (su lista de sistemas compatibles empieza en Windows 10). Por eso existe la edición **Windows 8.1**: es la misma aplicación compilada sobre **.NET 6**, la última versión de .NET que incluía Windows 8.1 como sistema compatible.

Archivo: `TUSA64-<versión>-win81-portable-x64.zip`

## Cómo usarla

1. Descomprime el zip en una carpeta tuya (por ejemplo `C:\TUSA64`). No hace falta instalar .NET: va incluido.
2. Ejecuta `TUSA64.exe`. Como trae `portable.txt`, guarda perfiles, copias de seguridad y registros en `UserData\`, dentro de esa carpeta.
3. Haz la primera prueba con el **modo simulación** de AutoStop.

## Requisitos y avisos

* Windows 8.1 de **64 bits**.
* Si no arranca, instala las actualizaciones pendientes de Windows Update y el *Visual C++ Redistributable* x64 oficial de Microsoft. Después vuelve a intentarlo.
* Windows 8.1 y .NET 6 ya no reciben actualizaciones de seguridad de Microsoft (desde enero de 2023 y noviembre de 2024). Esta edición existe para que puedas usar TUSA64 en un PC antiguo, pero la versión normal en Windows 10/11 es la recomendada.
* Las funciones son las mismas. La única diferencia es que el selector de carpetas usa directamente el diálogo de Windows, porque .NET 6 no trae el suyo.
* En cada build se compila y se prueba (las 82 pruebas y la prueba de humo de la interfaz) con .NET 6 en Windows de GitHub Actions. **No se ha probado en un equipo con Windows 8.1 real.** Si encuentras un problema, abre un *issue* y adjunta el diagnóstico (*Perfiles y registros → Exportar diagnóstico*).
