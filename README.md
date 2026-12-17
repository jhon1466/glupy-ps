<div align="center">

<img src="tools/glupy-gm-tools/src-tauri/icons/icon.png" alt="GlupyPS" width="160" />

# GlupyPS

**Servidor privado de BrownDust II para PC con GlupyPS GM Tools**

[![Release](https://img.shields.io/github/v/release/jhon1466/glupy-ps?style=for-the-badge&label=release&color=d99b26)](https://github.com/jhon1466/glupy-ps/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/glupy-ps/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/glupy-ps/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/glupy-ps?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/glupy-ps/commits)

![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)

<a href="https://discord.com/invite/sfPVdxpv98"><img src="https://img.shields.io/badge/%C3%9Anete%20a%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Únete a Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Ap%C3%B3yame%20en%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Apóyame en Ko-fi" /></a>

**Español** · [English](README.en.md) · [中文](README.zh.md) · [日本語](README.ja.md)

</div>

> **GlupyPS es gratuito y no comercial.** Si alguien te lo vendió, te estafaron. La única descarga oficial es este repositorio. Proyecto sin ánimo de lucro, hecho con fines educativos y de preservación. No está afiliado a Neowiz ni a Gamfs y **no incluye archivos del juego**: necesitas tu propio cliente oficial de BrownDust II.

Servidor privado de **BrownDust II** para el cliente de PC **2.40.16**, escrito en C# (.NET 8) con SQLite, junto con **GlupyPS GM Tools**, una aplicación de escritorio (Tauri + Rust + SolidJS) que compila, instala, actualiza y administra el servidor. Está pensado para uso local y para una sola persona; las funciones multijugador se simulan en local con las cuentas y los datos del servidor.

---

## Forma recomendada: GlupyPS GM Tools

**No hace falta instalar .NET ni compiladores.** Si falta el SDK de .NET 8, GM Tools descarga una copia privada, compila el servidor desde el código fuente y lo instala en `%LOCALAPPDATA%\GlupyPS\server`. También consulta GitHub en busca de commits nuevos y ofrece actualizar y recompilar.

1. Descarga `glupy-gm-tools.exe` desde [Releases](https://github.com/jhon1466/glupy-ps/releases) y ábrelo **como administrador**.
2. En **Activador y Servidor**, pulsa **Compilar servidor** la primera vez (puede tardar unos minutos).
3. Pulsa **Activar (hosts + certificado)**.
4. Inicia el servidor manualmente con **Iniciar GlupyPS.Server**. No arranca solo al abrir GM Tools.
5. Pulsa **Jugar** para abrir el cliente. Si lo abres tú, entra en el juego con **Sign in with E-mail**; la primera vez puedes usar cualquier correo y un PIN de 6 dígitos.

La primera compilación también migra a AppData los datos de una instalación antigua que esté en `server/` (`game.db`, `design_dbs`, `cache`, `site.pfx`, `keys`, etc.), así que no pierdes la partida.

GM Tools comprueba el repositorio `https://github.com/jhon1466/glupy-ps` al abrirse y cada 10 minutos. Si el repositorio todavía no tiene commits, la interfaz lo indica sin dar error; cuando haya alguno, aparecerá la opción **Actualizar y compilar**.

### Cuenta de administrador

La cuenta inicial de GM Tools es:

- **Usuario:** `admin`
- **Contraseña:** `admin1234`

Con ella se entra en **Sesión GM**. La contraseña se puede cambiar y se pueden crear más cuentas de administrador desde **Cuentas y Monedas → Cuentas GM**. Esa cuenta es independiente de las cuentas de jugador del juego.

Si la base de datos es nueva y no tiene ningún administrador, el servidor crea automáticamente la cuenta `admin` / `admin1234` al iniciarse.

---

## GlupyPS GM Tools

| Sección | Para qué sirve |
|---|---|
| **Activador y Servidor** | Activa o desactiva hosts y certificado, compila y actualiza el servidor, lo inicia o detiene, muestra la consola y abre BrownDust II con **Jugar** |
| **Resumen** | Estado del servidor, jugadores, actividad, versiones de datos y respaldo de `game.db` |
| **Cuentas y Monedas** | Jugadores de `game.db`, monedas, recursos, inventario y cuentas de administrador GM |
| **Personajes** | Añadir, quitar y editar nivel, HP y talento de los personajes |
| **Trajes y Skins** | Añadir o quitar trajes y activar skins prestige o especiales |
| **Operaciones y Correo** | Acciones rápidas, MaxAccount, envío de recompensas y buscador de objetos |
| **Eventos y Gacha** | Programar eventos, banners de gacha y temporadas de caza de monstruos |
| **Misiones** | Consultar y modificar el progreso de la historia por pack |

Disponible en **español, inglés, japonés y chino**.

---

## Servidor

- Inicio de sesión local con emulación de la API de cuentas de Neon (correo y PIN).
- Protocolo y datos de diseño del cliente **2.40.16**.
- Progreso del jugador en SQLite (`game.db`); tablas de diseño en protobuf.
- Personajes, trajes, equipo, inventario, gacha, tienda, correo, misiones, eventos y caza de monstruos.
- Gremios, PvP, coliseo, Total War, cafetería, Life, pesca y minijuegos, con las funciones multijugador simuladas en local.
- API GM `/api/glupy`.
- Servidor **self-contained**: una vez compilado no necesita .NET instalado para ejecutarse.
- Compilación y detección de actualizaciones desde GitHub mediante GM Tools.

### Datos y guardado

- El servidor activo vive en `%LOCALAPPDATA%\GlupyPS\server`.
- La partida está en `%LOCALAPPDATA%\GlupyPS\server\game.db`.
- GM Tools puede copiar `game.db` en `%LOCALAPPDATA%\GlupyPS\server\backups`.
- El repositorio no incluye `game.db`, `design_dbs`, `cache`, certificados ni claves: son datos locales que se migran o se generan en tu equipo.
- Para reconstruir las bases de diseño desde el paquete `common-dbdata.bin` del cliente:

  ```powershell
  python tools/rebuild_design_dbs.py "ruta\a\common-dbdata.bin" "%LOCALAPPDATA%\GlupyPS\server\design_dbs"
  ```

  El script necesita Python y el paquete `cryptography`.

---

## Estado

### Funciona

- [x] Login, cuentas locales y emulación de la autenticación de Neon.
- [x] Protocolo y carga de datos del cliente 2.40.16.
- [x] Progreso del jugador en SQLite con migración automática de tablas.
- [x] Personajes, trajes, equipo, inventario, gacha, tienda, correo, misiones y eventos.
- [x] Caza de monstruos, gremios, PvP, coliseo, Total War, cafetería, Life, pesca y minijuegos.
- [x] GM Tools con compilación, actualización desde GitHub, consola y herramientas de gestión de jugadores.
- [x] Instalación en AppData y migración de datos de una instalación anterior.
- [x] Interfaz de GM Tools en español, inglés, japonés y chino.

### En desarrollo

- [ ] Pruebas exhaustivas de todos los modos y eventos del cliente 2.40.16.

---

## Compilar a mano

Solo es necesario si quieres desarrollar.

| Requisito | Detalle |
|---|---|
| Sistema | Windows 10/11 x64 |
| [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | servidor |
| [Node.js](https://nodejs.org) 20+ y [Rust](https://rustup.rs) | GM Tools |
| Datos del juego | `game.db`, `design_dbs` y el resto de datos locales del servidor |

```powershell
# Servidor
dotnet publish src/GlupyPS.Server/GlupyPS.Server.csproj -c Release -r win-x64 --self-contained true

# GM Tools
cd tools/glupy-gm-tools
npm install
npm run tauri:build
```

### Estructura

| Ruta | Contenido |
|---|---|
| `src/GlupyPS.Server` | Servidor ASP.NET Core, protocolo, datos de diseño y API GM |
| `tools/glupy-gm-tools` | GlupyPS GM Tools (Tauri v2 + Astro + SolidJS) |
| `tools/rebuild_design_dbs.py` | Descifra y reconstruye `design_dbs` a partir de `common-dbdata.bin` |
| `tools/endpoint-tests` | Pruebas y utilidades de endpoints |
| `server` | Configuración base; los datos de ejecución se instalan en AppData |

---

## Aviso

GlupyPS es un proyecto personal para uso local, pruebas e investigación. No está afiliado a Neowiz ni a Gamfs, y no distribuye el cliente ni archivos del juego. BrownDust II y sus recursos pertenecen a sus respectivos propietarios.

---

## Licencia

GlupyPS se publica bajo la **PolyForm Noncommercial License 1.0.0** (ver [`LICENSE`](LICENSE)).

Se permite el uso personal, la investigación, los proyectos de hobby y cualquier otro fin no comercial. **Cualquier uso comercial** (vender el software, incluirlo en un producto de pago o usarlo como parte de un servicio de pago) requiere una licencia escrita del autor.
