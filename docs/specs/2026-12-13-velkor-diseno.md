# Velkor — Documento de diseño

Fecha: 2026-12-13 · Diseño visual: [Figma · App-windows](https://www.figma.com/design/drFhALWrFAiysTwr6Ik06W/App-windows)

## 1. Qué es y para qué

App de escritorio para Windows 10/11 que hace que los juegos online vayan mejor:
menos **picos de lag**, la PC concentrada en el juego y Windows limpio y sin
basura. Debe servir igual en una **PC modesta** (i3, 8 GB, gráficos integrados,
disco mecánico) que en una **PC gamer**.

El usuario juega Fortnite y Warzone y su problema son los **picos de lag**, no un
ping alto constante. Eso marca las prioridades: detectar qué causa el pico
(descargas, Wi-Fi, procesos) y quitarlo.

### Honestidad técnica (lo que la app NO promete)
- La DNS **no** baja el ping dentro de la partida; solo acelera conexiones y lobbies.
- Sin servidores propios (tipo ExitLag) no se puede cambiar la ruta hasta el servidor
  del juego. Velkor quita lo que estorba en **tu** PC y **tu** red.
- Los ajustes TCP (Nagle) solo ayudan en juegos TCP; Fortnite y Warzone usan UDP.
- QoS para el juego solo ayuda si el router respeta las marcas DSCP.
- Nunca se muestran números inventados: si algo no se puede medir, se oculta.

## 2. Objetivos, no-objetivos y anti-objetivos

**Objetivos**
1. Monitor de ping/jitter/pérdida en vivo, con detección de la causa de los picos.
2. Modo Juego automático para **cualquier** juego, que se deshace al cerrarlo.
3. Optimización de red, DNS automática y diagnóstico con arreglos aplicables.
4. Energía, rendimiento, limpieza y optimización de Windows **sin dañar el sistema**.
5. Perfiles según el equipo (Básico / Equilibrado / Potente).
6. Copia de seguridad antes de cada cambio y deshacer cambio por cambio.

**No-objetivos (v1)**: red de servidores propia o VPN, actualizar drivers,
“limpiadores de registro”, overclock, versión para Mac/Linux.

**Anti-objetivos (fracaso aunque “funcione”)**
- Cualquier cosa que pueda provocar un **ban de anti-cheat**: nada de inyectar DLLs,
  leer memoria de juegos ni tocar sus archivos (Vanguard, EAC, BattlEye, Ricochet).
- Un cambio que no se pueda deshacer o que deje Windows inestable.
- Borrar a mano carpetas del sistema (WinSxS, DriverStore, Installer, System32).
- Que la app consuma tanto que empeore la PC básica que pretende ayudar.

## 3. Pantallas (ver Figma)

| # | Pantalla | Contenido clave |
|---|----------|-----------------|
| 00 | Bienvenida | Detecta hardware y recomienda perfil Básico / Equilibrado / Potente |
| 01b-d | Activar Modo Juego | Ventana en 3 pasos (ver 3.1) |
| 01 | Inicio | Botón **Activar Modo Juego**; ping en vivo con gráfico 60 s y causa del pico; “Tu sistema” (CPU, RAM, GPU, temperatura, disco); estado de optimización con puntuación; qué usa tu internet; servidores del juego |
| 02 | Modo Juego | Biblioteca de juegos detectados + agregar a mano; acciones con interruptor; restaurar |
| 03 | Rendimiento | Perfil del equipo con selector; medidores; “enfocar en el juego”; procesos en segundo plano (Discord nunca se cierra) |
| 04 | Energía | Alto rendimiento hasta que el usuario lo detenga; Máximo rendimiento apaga animaciones y efectos solo mientras juegas |
| 05 | Limpieza | Grupos desplegables: temporales, actualizaciones viejas, drivers viejos, registros; “No recomendado” sin marcar |
| 06 | Optimizar Windows | Bloatware seguro, privacidad y telemetría, ajustes del sistema; punto de restauración antes |
| 07 | Red | Prioridad para el juego y tarjeta de red |
| 08 | DNS | Modo automático; prueba de DNS conocidas + cercanas al usuario; aplicar/restaurar |
| 09 | Diagnóstico | Ruta PC → router → proveedor → internet → servidor; problema encontrado; arreglos con botón **Aplicar** |
| 10 | Ajustes | General, indicador en el juego (overlay), copias de seguridad, deshacer todo |

### 3.1 Botón “Activar Modo Juego” (Inicio)
1. **Opciones**: potencia (Normal / Alto rendimiento / Máximo) y interruptores: enfocar la
   PC en el juego, optimizar red, DNS automática, pausar descargas y actualizaciones,
   cerrar apps en segundo plano, indicador en el juego. Junto a **Continuar**, la casilla
   **“No volver a mostrar esta ventana”**.
2. **Diagnóstico** rápido (~20 s): equipo, conexión, DNS, servidor del juego. Antes se crea
   la copia de seguridad. Se puede cancelar.
3. **Listo**: mejoras aplicadas, lo que no se aplicó y por qué, ping/picos/RAM liberada.
- Si la casilla está marcada, la configuración se guarda y el botón activa directamente
  (diagnóstico incluido) sin mostrar la ventana. Si no, la ventana sale cada vez.
- Para volver a verla: botón **Opciones de activación** en Modo Juego (o Ajustes).
- Al cerrar el juego, todo vuelve a como estaba.

### 3.2 Reglas de coherencia
1. **Dos formas de activar**: automática (al abrir un juego del catálogo) y con el botón.
   La automática **nunca** abre la ventana: usa la última configuración guardada.
2. La ventana del botón y la pantalla Modo Juego editan **la misma configuración**
   (`GameModeSettings`). Lo que se cambia en un lado se ve en el otro.
3. **Energía “hasta que yo lo detenga” manda**: si está activa, la ventana muestra la
   potencia como “ya activa” y al cerrar el juego no se quita.
4. **Botón sin juego abierto**: se aplica todo lo que no depende del juego y queda
   “Modo Juego listo”; el diagnóstico del servidor se hace al abrir el juego.
5. **Perfil por juego** (opcional): un juego puede tener su propia configuración que
   sustituye a la general (p. ej. Máximo en Warzone, Alto en Fortnite).
6. Ninguna función muestra datos inventados: si no se puede medir, “sin datos”.

### 3.3 Mejoras añadidas
- **Modo prueba**: ejecuta todo pero solo anota en el journal lo que *cambiaría*, sin
  tocar Windows. Interruptor en Ajustes; activado por defecto en compilaciones Debug.
- **Informe antes/después**: 10 min sin y 10 min con Modo Juego (picos, pérdida, jitter,
  ping medio), con conclusión honesta (“mejoró”, “igual”, “empeoró”).
- **Historial de partidas**: cada partida guarda juego, duración, picos, pérdida y causa
  probable de cada pico; permite ver patrones (hora, Wi-Fi vs cable).
- **Privacidad**: Velkor no envía datos a nadie. Solo consulta si hay actualizaciones y
  descarga la lista de DNS públicas por país.
- **Antivirus**: sin ofuscación ni técnicas raras; las acciones se hacen con APIs y
  herramientas oficiales de Windows. Se documentará cómo comprobar el ejecutable.

Sistema visual: tema oscuro, acento verde `#22E5A0`, tipografías Rajdhani (títulos),
Inter (texto) y JetBrains Mono (números). Componentes y variables en la sección
**Componentes** del archivo de Figma.

## 4. Cómo se construye

### Enfoques considerados
| Enfoque | A favor | En contra |
|---|---|---|
| **C# .NET 10 + WPF** (elegido) | Acceso directo a Windows (WMI, registro, ETW, servicios), maduro, ligero comparado con web, buen soporte de MVVM | Solo Windows (es lo que se quiere) |
| WinUI 3 | Aspecto moderno nativo | Más pesado y empaquetado más complicado; menos maduro |
| Electron / Tauri + helper nativo | UI web rápida de hacer | Electron consume demasiado para PCs básicas; ambos necesitan un helper nativo para todo lo de Windows |

Elegido **WPF .NET 10** porque todo el valor de la app está en hablar con Windows y
debe ser ligera en PCs modestas.

### Arquitectura
- **Velkor.App** (WPF, MVVM con CommunityToolkit.Mvvm): pantallas, bandeja (tray), overlay.
- **Velkor.Core**: lógica pura y testeable (perfiles, reglas, cálculo de jitter/pérdida,
  elección de DNS con histéresis, clasificación de la ruta).
- **Velkor.Windows**: adaptadores al sistema (registro, servicios, powercfg, netsh,
  WMI, ETW, Appx, DISM, pnputil). Cada adaptador detrás de una interfaz para poder
  simularlo en pruebas.
- **Velkor.Journal**: registro de cambios. Cada acción guarda *valor anterior → valor
  nuevo* en JSON antes de aplicarse; “deshacer” aplica el inverso. Base de todo.
- La app se ejecuta como **administrador** (manifiesto). El inicio con Windows usa una
  tarea programada con privilegios elevados para evitar el aviso de UAC en cada arranque.

### Mecanismos por función
**Monitor de ping**: ICMP a la IP del servidor del juego. La IP se descubre con ETW
(Microsoft-Windows-Kernel-Network, librería TraceEvent) mirando el tráfico UDP del
proceso del juego; si falla, se usa una lista de servidores por región del catálogo.
Jitter = variación media entre pings consecutivos. Un “pico” es un ping por encima del
umbral (80 ms por defecto, o el doble de la mediana). La causa probable se busca
cruzando el pico con el consumo de red por proceso en ese momento.

**Detección de juegos**: catálogo `games.json` (nombre, exes, tienda, tipo de red) +
lectura de bibliotecas de Steam (`libraryfolders.vdf`), Epic (manifiestos),
Battle.net, Riot, EA, Ubisoft, Rockstar y Xbox (Appx). Un observador de procesos
(WMI `Win32_ProcessStartTrace`) activa el Modo Juego al abrir un exe del catálogo o
uno agregado a mano.

Catálogo inicial de juegos online populares: Fortnite, Call of Duty Warzone /
Black Ops, Valorant, Counter-Strike 2, League of Legends, Apex Legends, Roblox,
GTA Online, Dota 2, Rocket League, Overwatch 2, Rainbow Six Siege, PUBG: Battlegrounds,
Marvel Rivals, EA Sports FC, Minecraft, Destiny 2, Escape from Tarkov, Battlefield 2042,
The Finals, Dead by Daylight, Rust, Lost Ark, World of Warcraft, Genshin Impact,
Brawlhalla, Halo Infinite, Splitgate, Deadlock, Path of Exile 2, Hunt: Showdown,
Delta Force, Naraka: Bladepoint, Paladins, Smite 2, Warframe, Sea of Thieves, Fall Guys.

**Modo Juego / Rendimiento** (todo se revierte al cerrar el juego):
- Prioridad *Alta* (nunca *Tiempo real*) para el juego.
- Frenar descargas: políticas QoS de Windows (`New-NetQosPolicy` con límite de
  ancho de banda por exe) para Steam, Epic, Battle.net, OneDrive, etc. Windows
  Update: pausar el servicio de entrega y limitar la Optimización de entrega.
- Gráfica dedicada: preferencia de GPU por app (`UserGpuPreferences`).
- Grabación de Game Bar desactivada (`GameDVR`), Modo Juego de Windows activado.
- Bajar prioridad de los demás programas; liberar memoria en espera solo en perfil
  Básico o con poca RAM libre.

**Energía**: `powercfg` (Alto rendimiento; Máximo = duplicar el esquema Ultimate).
Máximo rendimiento además apaga animaciones, transparencias y efectos
(`SystemParametersInfo`, `UserPreferencesMask`, `EnableTransparency`) y lo
restaura al cerrar el juego. “Hasta que yo lo detenga” persiste entre reinicios.

**Red**: QoS DSCP 46 para el exe del juego; pausar el escaneo de Wi-Fi en partida
(`netsh wlan set autoconfig`); ahorro de energía de la tarjeta de red
(`Set-NetAdapterPowerManagement`); moderación de interrupciones (propiedad avanzada,
el nombre varía por driver: se detecta y se omite si no existe);
`NetworkThrottlingIndex` y `SystemResponsiveness`; ajustes TCP por interfaz.

**DNS**: prueba con consultas reales (librería DnsClient) de dominios aleatorios
para evitar caché; se usa la mediana. DNS conocidas: Cloudflare, Google, Quad9,
OpenDNS, AdGuard y la actual. **DNS cercanas**: lista pública por país
(public-dns.info) filtrada por fiabilidad; el país se toma de la región de Windows,
sin enviar la IP del usuario a nadie. **Modo automático**: prueba cada 10 min;
cambia solo si la nueva gana por ≥ 5 ms en 3 pruebas seguidas y nunca con un juego
abierto. Se aplica a Ethernet y Wi-Fi.

**Diagnóstico**: traceroute propio (ping con TTL creciente, 30 s), pérdida y
latencia por salto, clasificado en tramos: PC→router (primer salto), proveedor,
internet, servidor. Wi-Fi: banda, señal y redes conocidas con la API nativa de WLAN.
Cada recomendación declara si es **automática** (botón Aplicar) o **manual**.

**Limpieza**: temporales del usuario y de Windows, descargas de Windows Update,
Optimización de entrega, informes de errores (WER), registros, volcados de memoria,
miniaturas y papelera. **Componentes viejos de Windows** con
`DISM /Online /Cleanup-Image /StartComponentCleanup`. **Drivers viejos** con
`pnputil`: se borran solo versiones antiguas del mismo driver y nunca la que está en
uso (sin `/force`). Restos de instaladores de NVIDIA/AMD/Intel. **Windows.old** con el
liberador de Windows (`cleanmgr`), desmarcado por defecto. Prefetch y caché de
sombreadores: “No recomendado”. Archivos en uso se saltan.

**Optimizar Windows**:
- Bloatware: lista **cerrada** de apps seguras (`Remove-AppxPackage`). Nunca: Tienda,
  Fotos, Calculadora, Edge, drivers. Apps de Xbox desmarcadas (las usa Game Pass).
- Privacidad: telemetría al mínimo permitido por la edición, ID de publicidad,
  sugerencias de Inicio, historial de actividad, Recall, ubicación.
- Sistema: programas al iniciar, apps en segundo plano, servicios de una lista
  cerrada a **manual** (nunca se borran ni se deshabilitan servicios críticos),
  Optimización de entrega P2P, efectos visuales, hibernación (opcional).

**Copias de seguridad**: punto de restauración (`Checkpoint-Computer`) antes de cada
grupo de cambios. Windows limita un punto cada 24 h, así que la app ajusta
`SystemRestorePointCreationFrequency`. Si la Protección del sistema está apagada, se
pide permiso para activarla. Además, el journal propio permite deshacer cada cambio
por separado y “Deshacer todos los cambios de Velkor”.

**Perfiles de equipo**: WMI (`Win32_Processor`, `Win32_ComputerSystem`,
`Win32_VideoController`, `MSFT_PhysicalDisk`, `Win32_Battery`).
- Básico: ≤ 8 GB, gráficos integrados o ≤ 4 hilos → cierra apps en segundo plano,
  libera RAM, efectos visuales mínimos e interfaz de Velkor sin animaciones.
- Equilibrado: el término medio.
- Potente: ≥ 16 GB y gráfica dedicada → prioriza latencia; no cierra apps del usuario.

**Sistema y temperatura**: contadores de rendimiento para CPU, RAM y disco. GPU y
temperatura con LibreHardwareMonitorLib; si no hay sensor, se oculta.

**Indicador en el juego (overlay)**: ventana transparente siempre encima con ping,
pérdida y FPS (FPS por ETW, estilo PresentMon). Solo se ve en modo ventana o
ventana sin bordes, no en pantalla completa exclusiva. No se inyecta en el juego.

## 5. Restricciones
- **Windows 10 y 11, todas las versiones y ediciones** (Home, Pro, Enterprise, LTSC,
  Education) desde Windows 10 1607 (compilación 14393), en **x64, x86 (32 bits) y ARM64**.
- .NET 10 (LTS hasta nov 2028), publicado **autocontenido**: el usuario no instala nada.
  Microsoft solo prueba .NET 10 oficialmente en algunas versiones de Windows 10 (LTSC /
  Enterprise); en Windows 10 Home/Pro 22H2 funciona igual pero no está certificado, así
  que se probará en una máquina virtual con Windows 10 22H2 y otra con 1607/1809 LTSC.
- **Detección de capacidades**: cada función comprueba compilación, edición y hardware
  antes de mostrarse. Ejemplos: Recall solo en Windows 11 24H2+; el plan Máximo
  rendimiento se crea duplicando el esquema oculto si no existe; en Home la telemetría
  mínima es “Obligatoria” (no “Seguridad”); políticas QoS por app requieren Pro o se
  usa el método alternativo; sin Wi-Fi se ocultan las opciones de Wi-Fi; sin batería se
  oculta el aviso de portátil. Una función no disponible se muestra con el motivo, nunca
  falla en silencio.
- **Windows modificados** (Tiny11, Ghost Spectre, AtlasOS, ReviOS, “mini OS”, etc.):
  no son iguales a Windows normal porque les quitan piezas (Restaurar sistema, partes de
  WMI, Windows Update, servicios, la Tienda, planes de energía). Velkor **detecta cada
  pieza antes de usarla** en vez de suponer que existe: si falta un servicio, una clase
  WMI, una app o un plan, esa opción se marca “No disponible en tu Windows” con el motivo.
  Si no hay Restaurar sistema, la copia se hace con el journal propio + exportación del
  registro afectado (`reg export`), y se avisa. Se detecta si es un Windows modificado
  (marcas conocidas en el registro/archivos) solo para mostrarlo en Diagnóstico y ser más
  prudente: nunca se “reinstala” nada que el usuario quitó.
- Ligereza: objetivo ≤ 80 MB de RAM en reposo. El “45 MB” del diseño es provisional
  y se corregirá con la medición real.
- Idiomas: español e inglés.
- Sin firma de código, Windows SmartScreen avisará al instalar. Comprar un
  certificado de firma queda para cuando se publique.

## 6. Fases propuestas
1. **Núcleo**: estructura del proyecto, detección de capacidades, journal y copias,
   modo prueba, bandeja, Inicio con monitor de ping, perfil de equipo, botón Activar
   Modo Juego, Modo Juego con detección de juegos, Energía, historial de partidas.
2. **Red**: Red, DNS con modo automático y DNS cercanas, Diagnóstico con arreglos.
3. **Sistema**: Limpieza, Optimizar Windows, Rendimiento completo, overlay, Ajustes,
   instalador.

## 7. Lo que queda a criterio del desarrollador
Nombres internos, estructura exacta de carpetas, librería de gráficos (p. ej.
LiveCharts2 o dibujo propio), formato del instalador (Inno Setup o MSIX), umbrales
finos que se ajustarán con pruebas reales.
