# Guía de defensa — RadioFreeDAM

Esta guía es para que **puedas explicar el proyecto con tus palabras** en el vídeo y delante del profesor. Léela con el código abierto al lado: cada apartado dice qué archivo mirar.

---

## 1. El proyecto en 30 segundos

> RadioFreeDAM es una plataforma de radio online con tres partes: una **app .NET MAUI** (Android y Windows), una **API ASP.NET Core** que hace de intermediaria y una **base de datos** con usuarios, favoritas, historial y playlists. La app nunca habla con servicios externos: siempre pregunta a mi API, y la API consulta Radio Browser, guarda datos y aplica las reglas de negocio. El audio de la radio sí se reproduce directamente desde la URL de streaming que la API le entrega.

Si solo te da tiempo a aprender una cosa, que sea esta frase y el diagrama de abajo.

---

## 2. Arquitectura

```
┌──────────── App .NET MAUI ────────────┐        ┌────────── API ASP.NET Core ──────────┐
│ Views (XAML)                           │  HTTP  │ Controllers  → reciben la petición   │
│   ↓ binding                            │  JSON  │   ↓                                  │
│ ViewModels (estado + comandos)         │ ─────▶ │ Services     → reglas de negocio     │
│   ↓                                    │  + JWT │   ↓                                  │
│ Services (ApiClient, Auth, Favoritos…) │        │ Repositories → único acceso a la BD  │
│ IAudioPlayer (Android / Windows)       │        │   ↓  EF Core                         │
└───────────────┬────────────────────────┘        │ Base de datos (SQLite o PostgreSQL)  │
                │ streaming de audio               └──────────┬───────────────────────────┘
                ▼                                             │ HTTP
          Emisora de radio                          Radio Browser · OpenStreetMap · Spotify/YouTube (oEmbed)
```

**¿Por qué una API en medio y no llamar a Radio Browser desde la app?**
- La lógica de negocio y los datos de usuarios tienen que estar en un servidor, no en el móvil.
- Si mañana cambio de proveedor de emisoras, solo cambio la API; la app no se entera.
- La API **adapta** los datos: Radio Browser devuelve decenas de campos con nombres raros (`url_resolved`, `stationuuid`…); la app recibe un `StationDto` limpio.
- Seguridad: las contraseñas, el token y la base de datos nunca están en el dispositivo.

---

## 3. Recorridos de principio a fin

Practica contar estos recorridos señalando cada archivo. Son las preguntas más típicas.

### 3.1 Cargar las emisoras de Rap
1. **`Views/HomePage.xaml`**: el usuario toca el chip «Rap / Hip-Hop» → `SelectGenreCommand`.
2. **`ViewModels/HomeViewModel.cs`**: cambia `SelectedGenre` → `LoadAsync()`.
3. **`Services/StationService.cs` (app)** → **`ApiClient.GetAsync`** → `GET /api/stations?genre=rap`.
4. **`Controllers/StationsController.cs`** recibe la petición y llama al servicio.
5. **`Services/StationService.cs` (API)**: traduce «rap» a las etiquetas `hip hop`, `rap`, `hiphop`, las pide **en paralelo** a Radio Browser (`RadioBrowserClient`), quita duplicados y emisoras sin stream válido, ordena por escuchas y **cachea 5 minutos**.
6. Devuelve `List<StationDto>` → la app la convierte en objetos `Station` y la `ObservableCollection` actualiza la pantalla sola.

### 3.2 Login y token JWT
1. `LoginViewModel.LoginAsync` → `POST /api/auth/login`.
2. `AuthService.LoginAsync` (API): normaliza el correo, busca el usuario y verifica la contraseña con **`PasswordHasher`** (nunca se guarda en claro).
3. `TokenService.CreateToken`: crea un **JWT** firmado con la clave secreta que lleva el Id del usuario (`sub`), su correo y su nombre. Caduca a los 30 días.
4. La app guarda el token (cifrado con `SecureStorage` si marcó «mantener la sesión») y `ApiClient` lo envía en cada petición: `Authorization: Bearer <token>`.
5. En los controladores con `[Authorize]`, el usuario **sale del token** (`CurrentUserId`), nunca de la URL. Así nadie puede pedir las favoritas de otro cambiando un número.

### 3.3 Añadir una favorita repetida
1. `FavoritesService.AddAsync` (app) → `POST /api/favorites`.
2. `FavoriteService.AddAsync` (API) valida datos, comprueba que el usuario existe y que **no la tenga ya** → si existe, `ServiceError.Conflict`.
3. `ApiControllerBase.FromResult` traduce `Conflict` → **HTTP 409**.
4. Doble protección: además hay un **índice único** `(UserId, StationId)` en la base de datos (`AppDbContext`), por si llegan dos peticiones a la vez.

### 3.4 Reproducir una emisora
1. `PlayerViewModel.Play(station)` — es **singleton**: Inicio, Favoritos, el mini reproductor y la pestaña Reproductor comparten el mismo objeto, por eso todas muestran lo mismo.
2. Llama a `IAudioPlayer.Play(url)`. La interfaz tiene dos implementaciones: `AndroidAudioPlayer` (MediaPlayer de Android) y `WindowsAudioPlayer` (Windows.Media.Playback). `MauiProgram` registra la que toca con `#if ANDROID / #elif WINDOWS`.
3. El reproductor avisa de los estados (`Loading`, `Buffering`, `Playing`, `Stopped`) por eventos; el ViewModel los pasa al hilo de la interfaz con `MainThread.BeginInvokeOnMainThread`.

### 3.5 Spotify / YouTube sin que suenen dos cosas a la vez
- La pestaña Playlists guarda links en la API (`/api/spotify-stations`, `/api/youtube-stations`). La API valida el link y saca título y portada con **oEmbed** (no necesita claves).
- Al reproducir, `PlayerViewModel` **para la radio** y carga el reproductor oficial en el `WebView` de la pestaña Reproductor. Al poner una radio, **vacía el WebView** (`about:blank`), y así se corta seguro.
- Un único objeto controla las tres fuentes (`PlaybackSource`: Radio, Spotify, YouTube), así que es imposible que suenen dos.

### 3.6 Lo más escuchado en tu ciudad
1. La primera vez la app **pregunta** si puede usar la ubicación (`HomeViewModel.InitNearbyAsync`) y recuerda la respuesta (`LocationService`, `Preferences`).
2. Con permiso → `Geolocation` da latitud/longitud. Sin permiso → no se envían y la API usa la **ubicación aproximada por IP**.
3. `NearbyService` (API): `GeoClient` convierte coordenadas en ciudad con **OpenStreetMap (Nominatim)**; pide a Radio Browser las emisoras del país con coordenadas; calcula la distancia con la **fórmula del haversine**; se queda con las de menos de 80 km y las ordena por **escuchas de las últimas 24 h** (`clickcount`) y **tendencia** (`clicktrend`). Si hay menos de 6, completa con lo más escuchado del país.

### 3.7 Canción que suena ahora
- Muchas radios mandan el título dentro del stream (**metadatos ICY**). `NowPlayingService` pide el stream con la cabecera `Icy-MetaData: 1`, lee `icy-metaint` bytes de audio, luego el bloque de metadatos y extrae `StreamTitle='Artista - Canción'`.
- La app lo consulta cada 20 s **solo mientras suena** la radio.
- Seguridad: la API **no se conecta a direcciones internas** (protección SSRF, `GeoClient.IsPrivate`).

---

## 4. Mapa de carpetas

**API (`src/RadioFreeDAM.Api`)**
| Carpeta | Qué hay | Regla |
|---|---|---|
| `Controllers/` | Reciben HTTP y devuelven códigos de estado | Sin lógica: llaman al servicio y traducen el resultado |
| `Services/` | Reglas de negocio, clientes externos, JWT | No saben nada de HTTP: devuelven `ServiceResult` |
| `Repositories/` | Consultas a la base de datos | Único sitio que toca `AppDbContext` |
| `Data/` | `AppDbContext`, entidades, `DbInitializer` | Esquema, índices únicos y claves foráneas |
| `Dtos/` | Objetos que viajan en JSON | Nunca se devuelven entidades de la BD directamente |

**App (`src/RadioFreeDAM.App`)**
| Carpeta | Qué hay |
|---|---|
| `Views/` | Pantallas XAML. Solo diseño y bindings (el code-behind casi vacío) |
| `ViewModels/` | Estado de cada pantalla y comandos (`[ObservableProperty]`, `[RelayCommand]`) |
| `Services/` | `ApiClient` (único que hace HTTP), sesión, favoritas, historial, ubicación… |
| `Services/Audio` + `Platforms/` | Interfaz `IAudioPlayer` y su implementación en cada plataforma |
| `Controls/` | Componentes propios: `IconView`, `IconButton` e iconos vectoriales |
| `Models/` | Clases de datos de la app |

**Tests (`tests/RadioFreeDAM.Api.Tests`)**: pruebas automáticas con xUnit y SQLite en memoria (ver apartado 6).

---

## 5. Decisiones técnicas (y cómo justificarlas)

| Decisión | Por qué |
|---|---|
| **MVVM con CommunityToolkit.Mvvm** | Separa diseño y lógica; los generadores de código evitan repetir `OnPropertyChanged`. |
| **Inyección de dependencias** (`MauiProgram`, `Program.cs`) | Cada clase recibe lo que necesita; se puede cambiar una implementación (p. ej. el reproductor por plataforma) sin tocar el resto, y se puede probar con objetos falsos. |
| **`ServiceResult` en vez de excepciones** | Los errores de negocio (correo repetido, favorita duplicada) son resultados esperados, no fallos. El controlador los traduce a 400/401/404/409/502. |
| **JWT** | La API no guarda sesiones: cada petición lleva su token firmado. Escala y funciona igual en móvil y escritorio. |
| **Contraseñas con `PasswordHasher`** | Hash con sal (PBKDF2). Si roban la BD, no tienen las contraseñas. |
| **Clave JWT fuera de GitHub** | `appsettings.json` la deja vacía; en desarrollo se genera sola en `appsettings.Local.json` (ignorado por git); en producción iría en una variable de entorno. |
| **Límite de intentos** en login/registro | 10 por minuto y por IP: frena ataques de fuerza bruta. Responde 429. |
| **SQLite o PostgreSQL** | SQLite para trabajar en local sin instalar nada; PostgreSQL cambiando una línea de configuración para una BD remota. |
| **`DbInitializer` en lugar de migraciones** | Crea las tablas nuevas que falten sin borrar datos. Es más simple para un proyecto así; en un producto real usaría **migraciones de EF Core** para versionar el esquema. |
| **Caché de 5 min** del catálogo | Radio Browser es un servicio gratuito: no lo saturamos y la app va más rápida. |
| **Spotify/YouTube en WebView** | Su reproductor oficial dentro de la app. Descargar o extraer su audio está prohibido por sus condiciones; el SDK oficial de Spotify exige registrar la app y cuenta Premium. |

---

## 6. Tests automáticos

Están en `tests/RadioFreeDAM.Api.Tests` y se ejecutan con `dotnet test` (el script lo hace solo y guarda el resultado en `logs/06-tests.log`). En GitHub se ejecutan en cada `push` (pestaña **Actions**).

Qué comprueban:
- **Registro y login**: correo único sin importar mayúsculas, validaciones, contraseña guardada con hash, mismo mensaje para «usuario no existe» y «contraseña mal» (no revela qué correos hay).
- **Favoritas**: no se duplican, pertenecen a un usuario existente, cada usuario ve solo las suyas.
- **Historial**: una fila por emisora que suma escuchas, ordenado por la última.
- **Catálogo**: quita duplicados y streams no válidos; si Radio Browser falla, responde 502.
- **Cerca de ti**: las cercanas van primero aunque una lejana tenga más escuchas.
- **Links** de Spotify y YouTube, y detección de IPs internas.
- **Seguridad** (`AuthServiceTests`, `SecurityRulesTests`, `SecurityIntegrationTests`): política de contraseñas, bloqueo tras 5 fallos, cambio de contraseña, borrado de cuenta en cascada, y con la API completa arrancada en memoria: endpoints sin token → 401, token manipulado o con `alg: none` → 401, token revocado → 401, un usuario no puede borrar datos de otro, cabeceras de seguridad y límite de intentos (429).

Usan una **base de datos SQLite en memoria** con el esquema real (índices únicos incluidos) y **servicios falsos** (`Fakes.cs`) para no depender de internet.

---

## 7. Preguntas probables y respuestas

**¿Qué pasa si la API está apagada?**
`ApiClient` captura el error de conexión y lanza `ApiException` con un mensaje claro («No se puede conectar con el servidor…»). Cada pantalla lo muestra con un botón «Reintentar». La radio que ya sonaba sigue sonando porque el audio va directo a la emisora.

**¿Cómo sabe la API quién es el usuario?**
Por el token JWT de la cabecera `Authorization`. El middleware lo valida (firma, emisor, caducidad) y `ApiControllerBase.CurrentUserId` lee el claim `sub`.

**¿Y si alguien modifica el token?**
La firma deja de cuadrar con la clave secreta y la API responde 401. Tampoco sirve quitar la firma (`alg: none`): solo se acepta HS256. La app detecta el 401, cierra la sesión y vuelve al login (`ApiClient.SessionExpired`).

**¿Y si me roban el token?**
Desde **Perfil → Cuenta y seguridad** se pulsa «Cerrar sesión en todos los dispositivos» o se cambia la contraseña. Cada token lleva una versión (`ver`) y la API comprueba en cada petición que sea la actual (`OnTokenValidated` en `Program.cs`), así que los antiguos dejan de valer al momento. Para borrar la cuenta además se pide la contraseña.

**¿Cómo frenas la fuerza bruta?**
Dos capas: 10 intentos por minuto y por IP (rate limiter) y, para ataques lentos desde muchas IPs, bloqueo de la cuenta 15 minutos tras 5 fallos (`LoginThrottle`). Y el login tarda lo mismo exista o no el correo (hash señuelo), para no revelar quién está registrado.

**¿Qué es SSRF y cómo lo evitas?**
Que alguien use mi API para conectarse a máquinas internas (por ejemplo, `http://169.254.169.254`, los metadatos de la nube). La API lee streams y links que manda el usuario, así que `SafeHttp` resuelve el DNS y **solo conecta a IPs públicas**, comprobándolo en el momento de conectar (así no se cuela con una redirección ni cambiando el DNS a mitad).

**¿Qué es IDOR y cómo lo evitas?**
Acceder a datos de otro usuario cambiando un id. Nunca uso un id de usuario que venga de la app: todas las consultas filtran por el `sub` del token. Hay un test de integración que intenta borrar la favorita de otro usuario y recibe 404.

**¿Por qué http y no https en la app?**
Solo se permite `http://` para servidores de la red local (el PC de casa o el emulador). Si el servidor está en internet, la app exige `https://`, y la API en producción redirige a HTTPS y activa HSTS.

**¿Por qué el correo se guarda en minúsculas?**
Para que `Ana@mail.com` y `ana@mail.com` sean el mismo usuario. Además hay un índice único en la columna.

**¿Qué es un DTO y por qué no devuelves la entidad?**
Un objeto solo para transportar datos. Si devolviera la entidad `User`, saldría el hash de la contraseña. Con DTOs decido exactamente qué se envía.

**¿Para qué sirve el Repository si ya tienes EF Core?**
Para que la base de datos esté en un solo sitio. Los servicios no saben si detrás hay SQLite, PostgreSQL o una lista en memoria, y es más fácil de probar.

**¿Por qué `PlayerViewModel` es singleton y los demás no todos?**
Porque el estado de reproducción tiene que ser **uno solo** para toda la app. Las pantallas que se abren y cierran (login, registro, ajustes) son *transient* porque no necesitan conservar estado.

**¿Cómo se actualiza la pantalla cuando cambia un dato?**
Las propiedades con `[ObservableProperty]` lanzan `PropertyChanged` y las listas son `ObservableCollection`, que avisa al añadir o quitar elementos. El binding del XAML escucha esos eventos.

**¿Por qué la app guarda el token en SecureStorage y no en Preferences?**
`SecureStorage` lo cifra con el almacén seguro del sistema (Keystore en Android, DPAPI en Windows). `Preferences` es texto plano.

**¿Cómo pruebas con un móvil real?**
Móvil y PC en la misma Wi-Fi, abrir el puerto 5080 en el firewall y poner `http://<IP del PC>:5080` en Ajustes del servidor. La API escucha en `0.0.0.0` para aceptar conexiones de la red.

**¿Qué pasa con la ubicación si el usuario dice que no?**
No se pide permiso al sistema. Se muestra una tarjeta para activarla más tarde o usar la aproximada. Nunca se guarda la ubicación en la base de datos.

**¿Qué es el haversine?**
La fórmula que calcula la distancia entre dos puntos de la Tierra a partir de latitud y longitud, teniendo en cuenta que es una esfera (`NearbyService.HaversineKm`).

**¿Por qué se cerraba la app al iniciar sesión en Spotify y cómo lo arreglaste?**
Era un fallo de .NET MAUI en Windows: si se cierra una pantalla con WebView mientras termina de cargar, MAUI avisa a un WebView que ya no existe. Lo detecté con un registro de errores (`crash.log`), evité cerrar la pantalla en mitad de una carga y la app ignora ese aviso concreto.

---

**¿Y si se cae la API o Radio Browser?**
La app no depende de ninguna. Si cae Radio Browser, la API sirve la última copia guardada en disco o las 25 emisoras de reserva (`SeedCatalog`), y un *cortacircuitos* (`RadioBrowserHealth`) deja de insistir 30 s para responder al momento. Si cae nuestra API, la app usa su copia local cifrada (`LocalStore`), consulta Radio Browser directamente (`RadioBrowserDirect`) o usa las emisoras de reserva incluidas (`BundledCatalog`). Las favoritas y escuchas hechas sin conexión van a una cola (`OfflineQueue`) que `SyncService` envía al volver. Y sin cuenta se puede entrar en **modo invitado**.

**¿Cómo funciona en un móvil real sin escribir la IP?**
`ServerLocator` prueba la dirección guardada, `localhost`/`10.0.2.2` y manda un broadcast UDP a la Wi-Fi; `LanDiscoveryService` en la API contesta con su puerto, solo a IPs privadas y con límite de respuestas.

**¿Por qué ahora Spotify y YouTube van fluidos?**
Antes el WebView estaba dentro de un `ScrollView`: el sistema recalculaba la página entera en cada fotograma del vídeo. Ahora ocupa su propia fila del `Grid`, con aceleración por GPU, y el script compila en Release (AOT en Android), que es varias veces más rápido que Debug.

---

## 8. Limitaciones conocidas (dilo tú antes que te lo pregunten)

- **La API corre en local.** Para publicarla en la Play Store habría que desplegarla con HTTPS (Azure, Railway…) y usar PostgreSQL remoto.
- **Reproducción en segundo plano en Android** con la pantalla apagada: necesitaría un *foreground service* con notificación multimedia.
- **Esquema con `DbInitializer`**: en producción usaría migraciones de EF Core.
- **Spotify/YouTube** dependen de sus webs; si cambian, habría que adaptarlo.
- Los tests cubren la API; la interfaz se ha probado a mano en Windows.
- **Android permite `http://`** (`usesCleartextTraffic`) porque muchas radios solo emiten así; los datos de la cuenta solo viajan sin cifrar dentro de la red local.
- **El límite de intentos vive en memoria**: con varias instancias de la API se pasaría a Redis.
- **iPhone/iPad/Mac** están preparados (reproductor AVPlayer, Info.plist, sandbox) pero solo se pueden compilar y probar desde un Mac.
- **Las emisoras de reserva** son 25 emisiones públicas conocidas (SomaFM, Radio Paradise, 181.FM, SRG, NPR, BBC); alguna podría cambiar de dirección con el tiempo.

Reconocer las limitaciones y saber cómo se resolverían suma puntos.

---

## 9. Guion del vídeo (unos 7 minutos)

| Tiempo | Qué enseñar | Qué decir |
|---|---|---|
| 0:00–0:45 | Diagrama del apartado 2 | Las tres partes y por qué hay una API en medio |
| 0:45–1:15 | Arrancar con el script; abrir `http://localhost:5080/api/health` | La API está viva y conectada a la BD |
| 1:15–2:00 | Registro → intentar registrar el mismo correo (409) → login | Reglas: correo único, contraseña con hash, JWT |
| 2:00–3:00 | Inicio: buscar, chip Rap, «cerca de ti» (aceptar ubicación) | La API adapta Radio Browser; ranking por distancia y escuchas |
| 3:00–3:45 | Reproducir, ver la canción sonando, mini reproductor, temporizador | Reproductor único compartido; metadatos ICY |
| 3:45–4:30 | Favorita → intentar duplicarla → verla en Favoritos → quitarla | Validaciones y 409 |
| 4:30–5:15 | Playlists: pegar un link de Spotify y uno de YouTube; reproducir uno con la radio sonando | Nunca suenan dos a la vez |
| 5:15–5:45 | **Persistencia**: cerrar app, cerrar y abrir la API, volver a entrar | Favoritas, historial y playlists siguen ahí |
| 5:45–6:30 | Recorrer carpetas: Views/ViewModels/Services y Controllers/Services/Repositories/Data; enseñar `logs/06-tests.log` | Arquitectura por capas y tests |
| 6:30–7:00 | Dificultad principal y mejoras | El cierre del WebView y cómo lo diagnosticaste con el `crash.log`; limitaciones del apartado 8 |

---

## 10. Antes de entregar

- [ ] Ejecutar `scripts\compilar-y-ejecutar.bat` y comprobar `logs\resultado.txt` = OK y `logs\06-tests.log` sin fallos.
- [ ] Probar la persistencia (cerrar y abrir la API).
- [ ] Revisar que GitHub tiene la última versión y que la pestaña **Actions** está en verde.
- [ ] Grabar el vídeo siguiendo el guion.
- [ ] Ser capaz de contar los recorridos 3.1, 3.2 y 3.3 sin mirar.
