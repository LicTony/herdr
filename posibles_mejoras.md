# Posibles mejoras

## 1. Detectar clientes de herdr con argumentos (lista cerrada)

### Contexto

Desde `herdr.bat` v2.1.0, el script decide si ya hay una ventana de herdr abierta
contando los procesos **cliente**: `herdr.exe` lanzado sin argumentos.

Antes se usaba `MainWindowHandle`, pero no sirve:

- Dentro de Windows Terminal, la ventana pertenece a `WindowsTerminal.exe` (ConPTY),
  no a `herdr.exe`, así que el handle siempre es `0`.
- El daemon corre como `herdr.exe server` y tampoco tiene ventana.

La CLI de herdr (`herdr status`, `herdr api snapshot`) no expone qué clientes
están conectados, por eso la detección se hace por línea de comandos del proceso.

### Hueco actual

Un cliente conectado a la sesión `default` con argumentos no se detecta, y el
script abre una ventana duplicada:

- `herdr --session default`
- `herdr session attach default`

### Qué NO es un hueco

Cada sesión con nombre tiene su propio servidor y socket (ver `herdr session list`).
`herdr.bat` y `herdr.sh` siempre trabajan sobre `default`, porque sus comandos
`workspace` / `tab` / `pane` no pasan `--session`.

Si el usuario tiene abierto `herdr --session trabajo`, el workspace del script **no**
aparece en esa ventana. Abrir una ventana nueva en ese caso es correcto.

### Propuesta: lista cerrada

Contar como cliente solo las formas conocidas de conectarse a `default`:

| Forma                              | Es cliente de `default` |
|------------------------------------|-------------------------|
| `herdr`                            | Sí                      |
| `herdr --session default`          | Sí                      |
| `herdr session attach default`     | Sí                      |
| `herdr server`                     | No (daemon)             |
| `herdr --session <otro>`           | No (otra sesión)        |
| `herdr workspace ...`, `tab ...`   | No (comando corto)      |

### Alternativa descartada: lista abierta

Contar "todo `herdr` que no sea `server`" es más simple pero frágil: cualquier
comando corto que corra en paralelo (`herdr tab list`, un `pane run` de otra pestaña)
contaría como ventana abierta, y el script no abriría ninguna cuando sí hace falta.

Fallar abriendo una ventana de más es molesto; fallar sin abrir ninguna deja al
usuario sin herdr visible. Por eso se prefiere la lista cerrada.

### Implementación en Windows (`herdr.bat`)

La línea de comandos se obtiene con `Win32_Process.CommandLine`. Es un string
único con comillas opcionales alrededor del ejecutable, por eso se usa regex.
Dentro de `for /f` las comillas dobles se escriben como `[\x22]`.

```powershell
@(Get-CimInstance Win32_Process -Filter "Name='herdr.exe'" | Where-Object {
    $_.CommandLine -match 'herdr\.exe[\x22]?\s*$' -or
    $_.CommandLine -match '\s--session\s+[\x22]?default[\x22]?\s*$' -or
    $_.CommandLine -match '\ssession\s+attach\s+[\x22]?default[\x22]?\s*$'
}).Count
```

Notas:

- `Get-Process` en Windows PowerShell 5.1 no expone `CommandLine`; hace falta CIM.
- Probar dentro de un `for /f` real: el escapado de comillas en batch es la parte frágil.

### Implementación en Linux (`herdr.sh`)

En Linux conviene leer `/proc/<pid>/cmdline`: contiene el argv exacto separado por
bytes NUL, sin problemas de comillas ni espacios. Es más preciso que parsear `ps`.

```bash
herdr_default_client_count() {
  local pid count=0
  local -a argv
  for pid in $(pgrep -x herdr); do
    mapfile -d '' -t argv < "/proc/$pid/cmdline" 2>/dev/null || continue
    argv[0]=$(basename "${argv[0]}")
    case "${argv[*]:1}" in
      ""|"--session default"|"session attach default") count=$((count + 1)) ;;
    esac
  done
  echo "$count"
}
```

Notas:

- `pgrep -x herdr` compara el nombre exacto del proceso, así no matchea `herdr.sh`.
- `argv[0]` puede ser una ruta completa (`~/.herdr/packages/.../herdr`); por eso `basename`.
- Complemento opcional: el daemon suele no tener TTY (`ps -o tty= -p <pid>` devuelve `?`).
  No alcanza solo, porque los comandos cortos lanzados desde una terminal también tienen TTY.
  Verificar este comportamiento antes de usarlo.

### Extensión futura: sesiones con nombre

Si el script empieza a soportar sesiones con nombre, reemplazar `default` por una
variable (por ejemplo `HERDR_SESSION`) y pasar `--session "$HERDR_SESSION"` a todos
los comandos `workspace` / `tab` / `pane`. Sin eso, el script y la ventana detectada
podrían apuntar a sesiones distintas.

### Mantenimiento

La lista cerrada depende de la CLI de herdr. Si una versión nueva agrega otra forma
de conectarse a una sesión, hay que sumarla a la lista.
