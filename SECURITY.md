# Seguridad de RadioFreeDAM

Este documento resume las amenazas que se han tenido en cuenta y cómo se protege cada una.
Las referencias son al **OWASP Top 10 (2021)** y al **OWASP API Security Top 10 (2023)**.

## Cuentas y sesiones

| Amenaza | Protección | Dónde |
|---|---|---|
| Contraseñas robadas de la BD | Hash PBKDF2 con sal (`PasswordHasher`), nunca texto plano; rehash automático si cambia el algoritmo | `AuthService` |
| Contraseñas débiles | Mínimo 8 caracteres con letras y números, máximo 128, lista de contraseñas comunes, no puede contener el correo | `PasswordPolicy`, `PasswordRules` (app) |
| Fuerza bruta desde una IP | 10 intentos por minuto y por IP en login, registro y gestión de la cuenta (HTTP 429) | `Program.cs` (rate limiter `auth`) |
| Fuerza bruta lenta desde muchas IPs | Bloqueo de la cuenta 15 minutos tras 5 fallos seguidos | `LoginThrottle` |
| Saber qué correos están registrados | Mismo mensaje y mismo tiempo de respuesta exista o no el correo (hash señuelo) | `AuthService.LoginAsync` |
| Token falsificado o alterado | JWT HS256 con clave aleatoria de 512 bits; solo se admite HS256 (no `alg: none`), con firma y caducidad obligatorias | `Program.cs` |
| Token robado | Caduca en 7 días; **versión de token**: cambiar la contraseña o «Cerrar sesión en todos los dispositivos» invalida todos los anteriores | `TokenService`, `OnTokenValidated` |
| Token de una cuenta borrada | Cada petición comprueba que el usuario existe y que la versión del token es la actual | `OnTokenValidated` |
| Borrar la cuenta con un token robado | Hace falta la contraseña | `AuthService.DeleteAccountAsync` |
| Token en el móvil | `SecureStorage` (Keystore en Android, DPAPI en Windows) solo si se marca «Recordar sesión»; copias de seguridad de Android desactivadas (`allowBackup="false"`) | `SessionService`, `AndroidManifest.xml` |
| Sesión de Spotify heredada | Al cerrar sesión se borran las cookies del navegador interno | `SignOutService`, `PlayerPage` |

## Autorización (API1 – BOLA/IDOR)

Todos los datos de usuario (favoritas, historial, playlists) se filtran **siempre** por el `UserId` del token, nunca por un id que mande la app. Un usuario no puede leer ni borrar los datos de otro (hay un test que lo comprueba). Al borrar la cuenta se borran todos sus datos en una transacción.

## Peticiones a otros servidores (SSRF)

La API se conecta a direcciones que vienen del usuario (stream de una emisora, links cortos de Spotify). Para que nadie la use para atacar la red interna:
- Solo `http`/`https`.
- `SafeHttp`: cada conexión resuelve el DNS y **solo conecta a IPs públicas** (bloquea 127.0.0.0/8, 10/8, 172.16/12, 192.168/16, 169.254/16 —metadatos de la nube—, 100.64/10, multicast, IPv6 locales…). Al comprobar la IP en el momento de conectar se evitan también las redirecciones y el *DNS rebinding*.
- Máximo 3 redirecciones, tiempos de espera cortos y tamaño máximo de respuesta.

## Denegación de servicio y abuso (API4)

- Límite global de 300 peticiones por minuto y por IP; 40 por minuto y por usuario en los endpoints que llaman a servicios externos.
- Cuerpo de petición máximo de 32 KB, cabeceras de 32 KB y 15 s para enviarlas.
- Caché en memoria con tamaño máximo (20.000 entradas).
- Coordenadas redondeadas (~1 km): mejor caché y más privacidad.

## Datos de entrada

- Validación en la API de todo lo que llega (la app valida también, pero la API es la que manda).
- URLs: solo `http`/`https`, sin usuario:contraseña y con longitud máxima; los logos con otros esquemas (`file:`, `javascript:`, `data:`) se descartan.
- EF Core usa consultas parametrizadas: no hay SQL concatenado (sin inyección SQL).
- Nombres sin caracteres de control.

## Configuración y transporte

- Ningún secreto en el repositorio. La clave JWT se genera en desarrollo en `appsettings.Local.json` (ignorado por git); en producción la API **no arranca** sin `Jwt__Key`.
- En producción: HTTPS obligatorio + HSTS.
- La app solo acepta `http://` para servidores de la red local; cualquier servidor en internet debe ser `https://`.
- Cabeceras de seguridad en todas las respuestas: `X-Content-Type-Options`, `X-Frame-Options`, `Content-Security-Policy`, `Referrer-Policy`, `Permissions-Policy`, `Cache-Control: no-store`, y sin cabecera `Server`.
- Errores genéricos (nunca trazas internas) y correos enmascarados en los logs (`an***@mail.com`).
- OpenAPI solo en desarrollo.

## App

- **Copia local cifrada** (modo sin conexión): AES-256 + HMAC-SHA256 con una clave aleatoria guardada en el almacén seguro del sistema (Keystore, Keychain, DPAPI). Si alguien modifica un archivo, la firma no cuadra y se descarta. Cada usuario tiene su carpeta y se borra al cerrar sesión.
- **Actividad de la cuenta**: en *Cuenta y seguridad* se ven los últimos inicios de sesión, intentos fallidos y cambios, con el dispositivo y la IP recortada (`192.168.1.x`). Un aviso rojo alerta si ha habido intentos fallidos esa semana.
- **Descubrimiento del servidor** en la red local: la API solo contesta a IPs privadas, a un mensaje exacto de 64 bytes como máximo, con un límite de 5 respuestas cada 10 s por IP y anunciando solo el puerto. La app solo acepta respuestas de IPs privadas.
- **Navegador interno endurecido**: sin acceso a archivos del dispositivo, sin ventanas emergentes fuera de Spotify/YouTube, sin geolocalización, sin herramientas de desarrollo ni autorrelleno de contraseñas (Windows).
- **Mac**: app aislada (sandbox) que solo puede usar la red y la ubicación. **iOS**: solo se permite `http://` para el audio de las emisoras y la red local.
- El navegador interno (WebView) solo carga dominios de Spotify, YouTube y sus inicios de sesión; cualquier otro enlace se abre en el navegador del sistema y los esquemas peligrosos se bloquean (`WebNavigationGuard`).
- «Abrir web de la emisora» solo abre enlaces `http`/`https`.
- Pantalla **Cuenta y seguridad**: cambiar la contraseña, cerrar sesión en todos los dispositivos y borrar la cuenta (requisito de Google Play).

## Dependencias

- Versiones de paquetes fijadas.
- Auditoría de NuGet activada para dependencias directas y transitivas (`Directory.Build.props`).
- GitHub Actions falla si algún paquete tiene una vulnerabilidad conocida.
- Dependabot propone las actualizaciones de seguridad cada semana.
- **Escáner de secretos** (gitleaks) sobre todo el historial de git en cada push: si alguien sube una clave o contraseña, el CI falla.
- La imagen **Docker** de la API se ejecuta con un usuario sin privilegios.

## Tests de seguridad

`tests/RadioFreeDAM.Api.Tests` incluye pruebas de: política de contraseñas, bloqueo de cuenta, revocación de tokens (cambio de contraseña, cerrar sesión en todos, cuenta borrada), token manipulado y `alg: none`, IDOR entre usuarios, cabeceras de seguridad, límite de peticiones, errores sin detalles internos, IPs internas y URLs no permitidas, actividad de la cuenta (registro y aislamiento entre usuarios), IP recortada, descubrimiento solo en red local con límite, y catálogo de reserva cuando Radio Browser se cae.

## Limitaciones conocidas

- `usesCleartextTraffic` sigue activo en Android porque muchas emisoras de radio solo emiten por `http://`.
- El límite de peticiones y el bloqueo de cuentas se guardan en memoria: con varias instancias de la API habría que pasarlos a Redis.
- El análisis estático CodeQL necesita GitHub Advanced Security en repositorios privados; si el repositorio se hace público, basta con activarlo en *Settings → Code security*.

## Informar de un problema

Si encuentras una vulnerabilidad, no abras un issue público: escribe al autor del repositorio.
