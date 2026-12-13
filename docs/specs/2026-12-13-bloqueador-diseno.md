# Bloqueador de anuncios de Velkor — diseño corto

**Qué pidió el usuario:** "que funcione como AdGuard y Pi-hole hayan tenido un bebé, pero fácil de usar".
**Decidido con él:** funciona solo mientras Velkor está abierto (no es un servicio de Windows).

## Enfoques
1. **DNS local dentro de Velkor (elegido).** Como Pi-hole/AdGuard DNS: un servidor DNS en 127.0.0.1 que bloquea
   dominios de anuncios y rastreo y pasa el resto a la DNS rápida de Velkor. Sin tocar el tráfico cifrado.
2. Archivo `hosts` de Windows: no necesita servidor, pero con listas de 100 000+ dominios Windows se vuelve lento,
   no hay estadísticas ni "permitir" rápido, y los antivirus lo marcan. Descartado.
3. Filtro HTTPS como AdGuard de escritorio (certificado raíz + proxy): quitaría anuncios de YouTube, pero rompe la
   seguridad del navegador y algunos anticheat lo detectan. Descartado (regla: nada que arriesgue un baneo).

## Cómo funciona
- `Velkor.Core/AdBlock`: lectura de listas (hosts y `||dominio^`, excepciones `@@`), filtro por dominio y
  subdominios (permitir gana a bloquear), lista fija de dominios de juegos/anticheat/Windows Update que nunca se
  bloquean, respuestas DNS (0.0.0.0 / `::` para A/AAAA, vacío para el resto, NXDOMAIN para el dominio "canario"
  de Firefox `use-application-dns.net`, que apaga su DNS propia), caché por TTL, estadísticas.
- `Velkor.Windows/AdBlock`: servidor UDP+TCP en 127.0.0.1:53 y [::1]:53 que reenvía a la DNS de subida;
  listas descargadas (AdGuard DNS filter) a `%LOCALAPPDATA%\Velkor\adblock`, se renuevan cada 24 h, se usa la copia
  guardada sin internet.
- Cambio del registro de cambios `adblock`: Ethernet y Wi-Fi apuntan a 127.0.0.1 (y ::1) con la DNS de subida como
  **secundaria**: si Velkor se cierra de golpe, Windows usa la secundaria y no te quedas sin internet. Sesión normal
  (no persistente): se deshace al salir de Velkor, al apagar la PC y al arrancar tras un cierre inesperado.
- Un solo dueño de la DNS de los adaptadores: al encender el bloqueador se quita antes la DNS que puso Velkor y esa
  DNS pasa a ser la de subida. Con el bloqueador encendido, "Aplicar" y el modo automático de DNS cambian la DNS de
  subida, no los adaptadores. Al apagarlo vuelve la DNS elegida.
- Pantalla "Bloqueador": interruptor, pausar 5 minutos, bloqueados hoy, últimos bloqueados con "Permitir",
  permitidos del usuario, estado de las listas, aviso si Chrome/Edge usan su propia DNS segura.
- Programas que piden anuncios: con el registro ETW del cliente DNS de Windows (sin tocar procesos); si no está
  disponible, no se muestra.
- Modo prueba: el servidor no se arranca y no se toca Windows (queda simulado).

## Límites honestos (se dicen en la pantalla)
- No quita anuncios dentro de videos de YouTube/Twitch (mismo dominio que el video): para eso, uBlock Origin.
- Una VPN o un navegador con DNS segura propia se lo saltan.
- El puerto 53 puede estar ocupado (Conexión compartida de Windows, Hyper-V/WSL): se dice y no se enciende.
