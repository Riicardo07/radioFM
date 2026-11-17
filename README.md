# 📻 RadioFreeDAM

Plataforma de radio online multiplataforma — Proyecto 01 · .NET MAUI + ASP.NET Core · Curso 2026–2027.

[![CI](https://github.com/Riicardo07/radiofm/actions/workflows/ci.yml/badge.svg)](https://github.com/Riicardo07/radiofm/actions/workflows/ci.yml)

> 📘 **[Guía de defensa del proyecto](docs/GUIA_DEFENSA.md)**: arquitectura, recorridos de las peticiones, preguntas probables y guion del vídeo.

Permite escuchar emisoras reales, buscarlas por nombre o por género (incluye **Rap / Hip-Hop** y **Trap / Urbano**), registrarse, iniciar sesión y guardar emisoras favoritas que se conservan en una base de datos aunque se cierre la app o se reinicie la API. Desde el reproductor se puede saltar a **Spotify** para seguir escuchando.

---

## 1. Arquitectura

```mermaid
flowchart LR
    subgraph Cliente[".NET MAUI · App"]
        V[Views] --> VM[ViewModels] --> S[Services]
        S --> AU[IAudioPlayer<br/>Android / Windows]
    end
    subgraph Servidor["ASP.NET Core · API"]
        C[Controllers] --> SV[Services] --> R[Repositories / Data]
    end
    S -- HTTP/JSON + JWT --> C
    SV -- HTTP/JSON --> RB[(Radio Browser)]
    R -- EF Core --> DB[(Base de datos)]
    AU -- streaming de audio --> ST((Emisora))
```

| Parte | Responsabilidad |
|---|---|
| **App .NET MAUI** | Interfaz, navegación, reproducción de audio y estado de las pantallas. Habla **solo** con nuestra API mediante `Services/ApiClient`. |
| **API ASP.NET Core** | Usuarios (registro, login, JWT), favoritas, validaciones, reglas de negocio, acceso a la base de datos y consulta de emisoras a Radio Browser. |
| **Base de datos** | Usuarios y favoritas. SQLite por defecto (archivo junto a la API) o PostgreSQL remoto (Neon, Supabase…) cambiando una línea. |
| **Radio Browser** | Catálogo externo. Lo consulta la API, nunca la app. |

Recorridos:
- **Emisoras:** App → `GET /api/stations` → API → Radio Browser → la API adapta los datos (`StationDto`) → App.
- **Usuarios y favoritas:** App → `/api/auth/*`, `/api/favorites` → API → base de datos.
- **Audio:** la app reproduce directamente la `streamUrl` que le entrega la API.

### Organización interna

**App (`src/RadioFreeDAM.App`)**
- `Views/` — pantallas XAML (Login, Registro, Inicio, Reproductor, Favoritos, Perfil, Ajustes) y el `MiniPlayerView`.
- `ViewModels/` — estado y lógica de cada pantalla (MVVM con CommunityToolkit.Mvvm). `PlayerViewModel` es único y compartido.
- `Services/` — `ApiClient` (HTTP), `AuthService`, `SessionService`, `StationService`, `FavoritesService`, `SpotifyService`, `SettingsService`.
- `Platforms/Android/AndroidAudioPlayer.cs` y `Platforms/Windows/WindowsAudioPlayer.cs` — reproductor nativo de cada plataforma detrás de `IAudioPlayer`.

**API (`src/RadioFreeDAM.Api`)**
- `Controllers/` — reciben la petición HTTP y devuelven el código de estado. No tienen lógica.
- `Services/` — reglas de negocio (validaciones, duplicados, JWT, adaptación del catálogo).
- `Repositories/` + `Data/` — único acceso a la base de datos (EF Core).

**Tests (`tests/RadioFreeDAM.Api.Tests`)** — pruebas automáticas de los servicios de la API.

---

## 2. Requisitos

- **Visual Studio 2022 17.14+ o Visual Studio 2026** con la carga de trabajo **«Desarrollo de interfaz de usuario de aplicaciones multiplataforma de .NET»** (.NET MAUI).
- **SDK de .NET 10**.
- Para Android: emulador (Android Device Manager) o móvil con depuración USB.

> Si usas .NET 9, cambia `net10.0` → `net9.0` en los dos `.csproj` y las versiones `10.0.*` → `9.0.*` de los paquetes.

---

## 3. Puesta en marcha

### 3.1 API

```bash
cd src/RadioFreeDAM.Api
dotnet run
```

Escucha en `http://0.0.0.0:5080` (todas las interfaces de red). Comprueba en el navegador: <http://localhost:5080/api/health>.
La primera vez crea `radiofreedam.db` con las tablas `users` y `favorites`.

En Visual Studio: clic derecho en la solución → **Configurar proyectos de inicio** → *Varios proyectos de inicio* → API y App en «Iniciar».

### 3.2 App: en cualquier dispositivo

La forma más fácil es `scripts\compilar-y-ejecutar.bat` (doble clic). Compila en **Release** (mucho más fluido que Debug), arranca la API y deja en `dist\`:

| Dispositivo | Qué usar |
|---|---|
| **PC con Windows 10/11** (cualquiera, sin instalar nada) | `dist\windows\RadioFreeDAM.App.exe` |
| **Móvil Android físico** | `dist\android\RadioFreeDAM.apk` (cópialo al móvil y ábrelo, o conéctalo por USB y el script lo instala) |
| **Emulador Android** | El script lo instala solo si el emulador está abierto (`adb`) |
| **iPhone, iPad y Mac** | Desde un Mac: `dotnet build -f net10.0-ios` / `-f net10.0-maccatalyst` (Apple solo permite compilar en Mac) |

**La app encuentra el servidor sola**: prueba la dirección guardada, después `localhost` (PC/Mac) o `10.0.2.2` (emulador) y, en un móvil real, pregunta a la red Wi-Fi (la API contesta por UDP 5081). También se puede pulsar **Ajustes → Buscar automáticamente** o escribir la dirección a mano.

### 3.3 Probar con un móvil real

1. Móvil y PC en la **misma Wi-Fi**.
2. Ejecuta el script **como administrador** una vez: abre los puertos 5080 (API) y 5081 (descubrimiento) del cortafuegos, **solo para redes privadas**.
3. Abre la app: encuentra el PC sola. Si no, **⚙ Ajustes → Buscar automáticamente**.

### 3.4 Sin conexión: la app no depende de las APIs

| Si se cae… | La app sigue funcionando con… |
|---|---|
| **Radio Browser** | La API sirve la última copia buena del catálogo (guardada en disco) y, si no hay, 25 emisoras de reserva incluidas. Un *cortacircuitos* deja de insistir 30 s para responder al momento. |
| **Nuestra API** | La app usa su copia local cifrada (catálogo, favoritas, historial, playlists), consulta Radio Browser directamente y, como último recurso, las emisoras de reserva incluidas en la app. |
| **Todo internet salvo la emisora** | Las favoritas y las escuchas se guardan en el móvil y se envían solas cuando vuelve el servidor. |
| **No tengo cuenta / el servidor no está** | **Escuchar sin cuenta** (modo invitado): todo se guarda solo en el dispositivo. |

Un aviso en Inicio indica de dónde salen los datos y permite reintentar.

### 3.5 Base de datos remota y Docker (opcional)

La API se puede desplegar en cualquier servidor con Docker (se ejecuta sin root):
```bash
docker build -t radiofreedam-api -f src/RadioFreeDAM.Api/Dockerfile .
docker run -p 5080:5080 -e Jwt__Key="<clave aleatoria de 64 caracteres>" -v radiofreedam:/data radiofreedam-api
```


Por defecto se usa SQLite (persiste en disco tras reiniciar la API). Para usar un PostgreSQL en la nube, crea `src/RadioFreeDAM.Api/appsettings.Local.json` (está en `.gitignore`, no se sube):

```json
{
  "Database": { "Provider": "Postgres" },
  "ConnectionStrings": { "Default": "Host=xxx.neon.tech;Database=radiofreedam;Username=xxx;Password=xxx;SSL Mode=Require" },
  "Jwt": { "Key": "una-clave-larga-y-secreta-solo-tuya-de-32-o-mas-caracteres" }
}
```

---

## 4. Endpoints de la API

| Método | Ruta | Auth | Respuestas |
|---|---|---|---|
| GET | `/api/health` | — | 200 |
| GET | `/api/stations?search=&genre=&country=&limit=` | — | 200, 400, 502 |
| GET | `/api/stations/genres` | — | 200 |
| POST | `/api/auth/register` | — | 201, 400, 409 (correo repetido) |
| POST | `/api/auth/login` | — | 200, 400, 401 |
| GET | `/api/auth/me` | JWT | 200, 401 |
| GET | `/api/favorites` | JWT | 200, 401 |
| POST | `/api/favorites` | JWT | 201, 400, 401, 409 (duplicada) |
| DELETE | `/api/favorites/{stationId}` | JWT | 204, 401, 404 |
| GET | `/api/spotify-stations` | JWT | 200, 401 |
| POST | `/api/spotify-stations` `{ "url": "…" }` | JWT | 201, 400, 404 (privada/no existe), 409, 502 |
| DELETE | `/api/spotify-stations/{id}` | JWT | 204, 401, 404 |
| GET | `/api/stations/nearby?lat=&lon=` | — | 200, 400, 502 (sin lat/lon: ubicación aproximada por IP) |
| GET | `/api/stations/nowplaying?url=` | — | 200, 400 |
| GET · POST · DELETE | `/api/youtube-stations` | JWT | igual que las emisoras Spotify |
| GET | `/api/history?limit=30` | JWT | 200, 401 |
| POST | `/api/history` | JWT | 200, 400, 401 |
| DELETE | `/api/history/{id}` · `/api/history` | JWT | 204, 401, 404 |

Hay ejemplos listos en `src/RadioFreeDAM.Api/RadioFreeDAM.Api.http`.

Reglas de negocio implementadas:
- El correo es **único** (validación + índice único en la BD).
- Contraseña de 6+ caracteres, guardada con **hash** (`PasswordHasher`), nunca en texto plano.
- Un favorito pertenece a un usuario existente (clave foránea) y **no se puede duplicar** (índice único `UserId + StationId`).
- El usuario se obtiene del **token**, no de la URL: nadie puede ver favoritas ajenas.

---

## 5. Cumplimiento por fases

| Fase | Qué incluye el proyecto |
|---|---|
| 1 · Arranque e interfaz | Shell con pestañas Inicio / Reproductor / Favoritos / Perfil, MVVM, `/api/health` y botón *Probar conexión*. |
| 2 · Emisoras y reproducción | Catálogo real de Radio Browser a través de la API, búsqueda por nombre, géneros, reproducción en streaming, emisora seleccionada resaltada, estados *Conectando / Cargando / En directo / Detenido* y mensajes de error de catálogo, conexión y audio. |
| 3 · Usuarios y favoritas | Registro, login con JWT, añadir / consultar / reproducir / quitar favoritas, persistencia en BD, correo único y sin duplicados. |
| 4 · Consolidación | Estados coherentes entre pantallas, reintentos, *pull to refresh*, mensaje «sin resultados», sesión caducada → vuelta al login. |

**Mejoras incluidas** (el enunciado pide al menos una):
1. ✅ **Recordar la sesión** al reabrir la app (token cifrado en `SecureStorage` y validado con `/api/auth/me`).
2. ✅ **Mini reproductor** visible en Inicio y Favoritos.
3. ✅ **Búsqueda mejorada** con mensaje «sin resultados» y búsqueda mientras escribes.
4. ✅ **Estadísticas** en el Perfil: favoritas, emisoras Spotify y escuchas totales.
5. ✅ **Historial de escucha** con la última vez que oíste cada emisora.

**Diseño:** tema oscuro con un único color de acento, iconos vectoriales propios (`Controls/Icons.cs`, sin fuentes externas) y componentes reutilizables (`IconView`, `IconButton`, `MiniPlayerView`).

**Extras:** géneros Rap / Hip-Hop y Trap / Urbano, botón **Spotify** (abre la app de Spotify o su web con la búsqueda), control de volumen y ajustes de servidor.

---

## 6. Rap y Spotify

- En Inicio, el chip **🎤 Rap / Hip-Hop** pide a la API las emisoras con etiquetas `hip hop`, `rap` y `hiphop` de Radio Browser, las une, elimina duplicados y las ordena por popularidad.
- Con Rap o Trap seleccionado aparece **«🎧 Escuchar más rap en Spotify»**, y en el Reproductor **«Buscar en Spotify»** busca la emisora actual.
- La conexión con Spotify se hace por **enlaces** (`spotify:search:…` o `open.spotify.com`). Reproducir canciones de Spotify *dentro* de la app exigiría su SDK oficial, una app registrada en Spotify for Developers y cuenta Premium del usuario; queda como posible ampliación.

---

### Emisoras Spotify (crear emisoras con links de playlists)

En la pestaña **Spotify** pegas el link de una playlist o álbum (`https://open.spotify.com/playlist/…`, `spotify:playlist:…` o un link corto `spotify.link/…`) y se crea una emisora guardada en tu cuenta:

1. La app envía el link a la API (`POST /api/spotify-stations`).
2. La API extrae tipo e id, consulta el endpoint público **oEmbed** de Spotify (sin claves) para obtener título y portada y lo guarda en la BD (tabla `spotify_stations`, sin duplicados por usuario).
3. Al tocar la emisora, la app va a la pestaña **Reproductor** y carga allí el **reproductor oficial de Spotify** con el contenido de la playlist. Sin sesión suenan fragmentos de 30 s; con **Iniciar sesión** se escuchan las canciones completas y tienes tus playlists.

### Un solo reproductor

`PlayerViewModel` es el único dueño de la reproducción y controla las dos fuentes: la radio (audio nativo) y Spotify (reproductor incrustado en la pestaña Reproductor). Al empezar una se para la otra, así que **nunca suenan dos a la vez**. El mini reproductor de Inicio, Favoritos y Spotify muestra lo que suene, sea radio o Spotify.

### Historial de escucha

Cada vez que suena una emisora (radio o Spotify) la app lo registra en la API (`POST /api/history`). Hay una fila por emisora y usuario con el **número de escuchas** y la **última vez** que se escuchó. En Inicio aparece «Escuchado recientemente» («Hace 5 min», «Ayer, 21:40»…) y desde el Perfil se abre el historial completo, donde se puede volver a reproducir, quitar una entrada o borrarlo todo.

> La API añade sola las tablas nuevas a una base de datos ya existente (`Data/DbInitializer.cs`), sin perder usuarios ni favoritas.

La app no descarga ni extrae el audio de Spotify (lo prohíben sus condiciones de uso); usa su reproductor oficial.

### Novedades de la versión 2

- **Lo más escuchado en tu ciudad.** La app pregunta antes de usar la ubicación (y recuerda la respuesta). Con permiso usa el GPS; si no, la ubicación aproximada por la conexión. La API convierte las coordenadas en ciudad (OpenStreetMap), busca en Radio Browser las emisoras cercanas (≤ 80 km y de la misma región) y las ordena por escuchas de las últimas 24 h y tendencia. Si hay pocas en la zona, completa con lo más escuchado del país.
- **Canción que suena ahora.** La API lee los metadatos ICY del stream («Artista - Canción») y la app la muestra en el reproductor y en el mini reproductor, con botones para buscarla en Spotify o YouTube.
- **Playlists de YouTube.** La pestaña Playlists acepta links de Spotify y de YouTube (listas o vídeos); se reproducen en la pestaña Reproductor y nunca a la vez que la radio.
- **Temporizador de apagado** (15 min a 2 h), **compartir** lo que suena, **continuar escuchando** en Inicio y **controles multimedia de Windows** (título y canción en el panel de volumen y teclas multimedia).
- **Registro de errores:** si la app se cierra inesperadamente, el motivo queda en `crash.log` junto al ejecutable.

## Calidad y seguridad

- **Tests automáticos** (`tests/RadioFreeDAM.Api.Tests`, xUnit + SQLite en memoria): registro y login, favoritas, historial, catálogo, «cerca de ti» y reconocimiento de links. `dotnet test` o el script `scripts/compilar-y-ejecutar.bat` (resultado en `logs/06-tests.log`). Se ejecutan en GitHub Actions en cada push.
- **Sin secretos en el repositorio:** la clave JWT de `appsettings.json` está vacía. En desarrollo la API genera una aleatoria la primera vez y la guarda en `appsettings.Local.json` (ignorado por git). En producción se define con la variable de entorno `Jwt__Key`.
- **Cuentas seguras:** contraseñas con hash PBKDF2 y política (8+ caracteres, letras y números, no comunes), bloqueo de 15 min tras 5 fallos, límite de 10 intentos por minuto y por IP, y pantalla **Cuenta y seguridad** (cambiar contraseña, cerrar sesión en todos los dispositivos, borrar cuenta).
- **Tokens revocables:** cada token lleva una versión; al cambiar la contraseña, cerrar sesión en todos o borrar la cuenta, los anteriores dejan de valer al instante. Solo se acepta HS256 firmado y con caducidad.
- **Protección SSRF:** las conexiones a streams y links solo pueden ir a IPs públicas (se comprueba al conectar, también tras redirecciones).
- **Defensa en profundidad:** límites de peticiones globales y por usuario, cuerpo máximo de 32 KB, caché acotada, cabeceras de seguridad, HTTPS + HSTS en producción, errores sin detalles internos y correos enmascarados en los logs.
- **App:** el navegador interno solo carga Spotify/YouTube, solo se admite `https://` para servidores fuera de la red local, sin copias de seguridad del token en Android y borrado de cookies al cerrar sesión.
- **Dependencias vigiladas:** versiones fijadas, auditoría NuGet, CI que falla con paquetes vulnerables y Dependabot.
- Detalle completo en **[SECURITY.md](SECURITY.md)**.
- **Documentación OpenAPI** en desarrollo: `http://localhost:5080/openapi/v1.json`.
- **Registro de errores** de la app en `crash.log`.

## 7. ¿Y la Play Store?

El proyecto está preparado (identificador `com.riicardo07.radiofreedam`, icono, splash, versión y AAB en Release), pero **tal como pide el enunciado la API corre en tu PC**, así que una app publicada no funcionaría para otras personas. Para publicarla de verdad faltaría:

1. **Desplegar la API** en un servidor con HTTPS (Azure App Service, Railway, Render…) y la BD en PostgreSQL remoto.
2. Cambiar la URL por defecto en `SettingsService` a la de ese servidor y quitar `usesCleartextTraffic` si ya todo va por HTTPS (las emisoras `http://` necesitarían entonces un `network_security_config`).
3. Reproducción en segundo plano con pantalla apagada (servicio en primer plano + notificación multimedia).
4. Firmar el AAB con tu keystore (`dotnet publish -f net10.0-android -c Release` con las propiedades `AndroidSigningKeyStore…`).
5. Cuenta de Google Play Console, **política de privacidad** (guardas correos), ficha de la tienda, capturas y formulario de seguridad de datos.

---

## 8. Guion sugerido para el vídeo (≥ 5 min)

1. Qué es RadioFreeDAM y el diagrama de arquitectura (app, API, Radio Browser, BD).
2. Arrancar la API (`/api/health`) y la app.
3. Registro → login → listado → búsqueda → género Rap → reproducir y parar → añadir, ver, reproducir y quitar favoritas → mejoras (mini reproductor, recordar sesión).
4. **Persistencia:** cerrar la app, parar y arrancar la API, volver a entrar: las favoritas siguen ahí.
5. Recorrido por carpetas: Views / ViewModels / Services en la app; Controllers / Services / Repositories / Data en la API.
6. Principal dificultad y qué mejorarías.

---

Catálogo de emisoras: [Radio Browser](https://www.radio-browser.info/) (datos libres de la comunidad).
