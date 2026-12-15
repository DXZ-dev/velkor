<div align="center">

<img src="docs/screenshots/logo.png" width="96" alt="Velkor"/>

# Velkor

**El optimizador de Windows para jugar online: menos lag, menos picos, cero riesgos.**

Para Fortnite, Warzone y cualquier juego online · Windows 10 (1607+) y 11, incluidas versiones modificadas

![Inicio](docs/screenshots/inicio.png)

</div>

---

## Qué es

Velkor detecta el juego que abres, prepara Windows para él mientras juegas y **deja todo exactamente como estaba** al cerrarlo. Además mide tu conexión de verdad, elige la DNS más rápida desde tu casa y bloquea anuncios en toda la PC.

### Sus 4 reglas

| | |
|---|---|
| 🛡️ **Nunca arriesga un baneo** | No inyecta nada, no lee ni toca la memoria ni los archivos de ningún juego. Si un anti-trampas no permite un cambio, Velkor lo respeta. |
| ↩️ **Todo se puede deshacer** | Cada cambio se apunta antes de hacerse y se puede revertir: uno a uno, por sección o todo a la vez. Si Velkor se cierra de golpe, lo pendiente se deshace al abrirlo. |
| 📏 **Nunca inventa números** | Cada cifra es una medición real y dice qué se midió. Si no hay dato, se muestra “—”. |
| 🧪 **Modo prueba** | Simula todo sin tocar el sistema, para ver qué haría antes de aplicarlo. |

## Funciones

### 🎮 Modo Juego
Se activa solo al abrir cualquier juego (Steam, Epic, Battle.net, EA, Ubisoft, Rockstar o los que agregues) y se deshace al cerrarlo.
- Prioridad alta y gráfica dedicada para el juego
- Pausa descargas de Steam, Epic, Battle.net, OneDrive y Windows Update
- Plan de energía de máximo rendimiento solo mientras juegas
- Prioridad del tráfico del juego (QoS), Wi-Fi sin escaneos y caché DNS limpia
- Copia de seguridad y punto de restauración antes de cambiar nada

![Modo Juego](docs/screenshots/juego.png)

### 📶 Ping en vivo e indicador en el juego
- Ping al servidor real de la partida (o a la región oficial del juego si el servidor no responde, como Fortnite)
- Jitter, pérdida y picos de los últimos 60 s, con historial por partida
- Indicador encima del juego (Ctrl+Shift+L) con ping, pérdida y FPS, y aviso si hay picos

### 🌐 DNS
Mide qué DNS responde más rápido **desde tu casa** y la aplica con un clic. El modo automático solo cambia si otra gana por 5 ms o más en 3 pruebas seguidas, y nunca con un juego abierto.

![DNS](docs/screenshots/dns.png)

### 🚫 Bloqueador de anuncios
Un DNS local dentro de Velkor (como AdGuard o Pi-hole, pero con un interruptor):
- Bloquea anuncios y rastreadores en navegadores, apps y juegos
- Listas a elegir: AdGuard DNS, HaGeZi Pro, OISD Big, StevenBlack, HaGeZi Amenazas, o cualquier lista tuya por https
- Bloquear dominios a mano, “Permitir” con un clic, pausa de 5 minutos
- Estadísticas de hoy y qué programas piden más anuncios
- Nunca bloquea servidores de juegos ni anti-trampas
- Solo funciona con Velkor abierto: al cerrarlo, tu DNS vuelve a como estaba

![Bloqueador](docs/screenshots/bloqueador.png)

### 🩺 Diagnóstico
En 30 segundos recorre el camino de tus datos (PC → router → proveedor → internet) y te dice dónde nace el lag y cómo arreglarlo.

![Diagnóstico](docs/screenshots/diagnostico.png)

### 📶 Prueba de bufferbloat
En Diagnóstico: en 25 segundos mide tu ping en reposo, con la descarga llena y con la subida llena, y te pone nota (A+ a F). Si sale mal, te dice qué opción activar en tu router (QoS/SQM) y qué límites poner, calculados con tu propia velocidad.

### 🔄 Actualizaciones
Velkor revisa GitHub al abrirse y cada 6 horas. Si hay versión nueva te avisa, te enseña las novedades y la instala con un clic: comprueba que el archivo sea idéntico al publicado (SHA-256), guarda una copia de la versión anterior y se vuelve a abrir solo.

![Actualizaciones](docs/screenshots/actualizaciones.png)

### 👋 Guía de bienvenida
La primera vez que abres Velkor, una guía de 5 pasos te explica qué hace y cómo usarlo (puedes empezar en Modo prueba). Se vuelve a ver desde Ajustes.

<img src="docs/screenshots/guia1.png" width="480" alt="Guía"/>

### ⚙️ Y además
| Sección | Qué hace |
|---|---|
| **Rendimiento** | Perfil según tu PC, medidores de CPU/RAM/GPU y apps en segundo plano que puedes cerrar |
| **Energía** | Plan de energía fijo o solo al jugar |
| **Limpieza** | Temporales, restos de actualizaciones y drivers viejos (solo archivos con más de 24 h) |
| **Windows** | Telemetría, apps preinstaladas y ajustes del sistema, todo reversible |
| **Red** | Ajustes de la tarjeta de red para juegos |
| **Ajustes** | Iniciar con Windows, indicador, modo prueba, copias de seguridad, “Deshacer todo” y la guía |

<details>
<summary>Más capturas</summary>

![Rendimiento](docs/screenshots/rendimiento.png)
![Energía](docs/screenshots/energia.png)
![Limpieza](docs/screenshots/limpieza.png)
![Windows](docs/screenshots/windows.png)
![Red](docs/screenshots/red.png)

</details>

## Descargar y usar

1. Descarga `Velkor.exe` de la última versión en [Releases](../../releases).
2. Ábrelo. Pide permisos de administrador porque cambia ajustes de Windows.
3. Windows puede avisar con “Windows protegió tu PC” porque el programa no está firmado: **Más información → Ejecutar de todas formas**.
4. La primera vez, prueba con **Modo prueba** (Ajustes) para ver qué haría sin cambiar nada.

No necesita instalar nada: el .exe lleva todo dentro (.NET incluido). Solo se abre un Velkor a la vez: si ya está abierto, te avisa y te muestra la ventana.

## Lo que Velkor no puede hacer (y nadie puede)

- **No baja el ping hasta el servidor**: eso depende de la distancia y de tu proveedor de internet. Lo que sí reduce son los **picos y el jitter** que provoca tu propia PC o tu red.
- El bloqueador **no quita los anuncios dentro de los videos de YouTube o Twitch** (vienen del mismo servidor que el video). Una VPN, o elegir un proveedor concreto de “DNS seguro” en Chrome/Edge, se lo saltan.

## Para desarrolladores

C# · .NET 10 · WPF (MVVM con CommunityToolkit.Mvvm) · xUnit

```
src/Velkor.Core      Lógica pura y probada (sin Windows): diario de cambios, DNS, bloqueador, perfiles
src/Velkor.Windows   Todo lo que toca Windows: registro, netsh, ETW, procesos, servidor DNS local
src/Velkor.App       La aplicación WPF
tests/Velkor.Tests   Pruebas de Velkor.Core
```

```powershell
dotnet test
dotnet publish src/Velkor.App -p:PublishProfile=win-x64 -p:PublishDir=artifacts\win-x64\
```

Los diseños están en [`docs/specs`](docs/specs).
