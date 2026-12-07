# Usar `/tail` en OpenCode, Kiro, Pi y Antigravity

`/tail` muestra las últimas líneas de otra pestaña de Herdr para que el agente las analice.
En Claude Code es un skill (`~/.claude/skills/tail`). Esta guía explica cómo tener el mismo
comando en OpenCode, Kiro CLI, Pi y Antigravity (`agy`) reutilizando el mismo script, `tail.ps1`.

## Resumen

| Agente | Qué crear | Cómo se usa | ¿La salida llega antes de que responda el modelo? |
|---|---|---|---|
| OpenCode | Comando `~/.config/opencode/commands/tail.md` | `/tail prueba` | **Sí**: OpenCode ejecuta el script al enviar el comando |
| Kiro CLI | Skill `~/.kiro/skills/tail/SKILL.md` | `/tail prueba` | No: el modelo ejecuta el script con su terminal |
| Pi | Skill `~/.pi/agent/skills/tail/SKILL.md` | `/skill:tail prueba` | No |
| Antigravity (`agy`) | Skill `~/.gemini/config/skills/tail/SKILL.md` | `/tail prueba` | No |

> "No" significa que el modelo tiene que llamar a su herramienta de terminal: tarda un paso más
> (y puede pedir permiso), pero el resultado es el mismo.

## Antes de empezar

- [ ] El agente corre **dentro de un pane de Herdr** (`HERDR_ENV=1`). Fuera de Herdr el script responde
      `[tail] Not running inside a Herdr pane`.
- [ ] `pwsh` (PowerShell 7) y `herdr` están en el PATH.
- [ ] Existe `~/.claude/skills/tail/tail.ps1` (viene con el skill de Claude Code).
- [ ] En los archivos de esta guía, reemplaza `<usuario>` por tu usuario de Windows en
      `C:/Users/<usuario>/.claude/skills/tail/tail.ps1`. Se usa la ruta completa porque no todos
      los shells expanden `~`.

**Sintaxis** (igual en todos los agentes): `/tail <pestaña> [líneas|all] [pregunta]`

| Parte | Qué acepta |
|---|---|
| `<pestaña>` | Nombre de la pestaña, un prefijo único, `workspace/pestaña` o un id como `w1:t2` |
| `[líneas]` | 100 por defecto; `all` trae hasta 1000 |
| `[pregunta]` | Opcional. Sin pregunta, el agente resume la salida y marca errores y advertencias |

## OpenCode

1. Crea `~/.config/opencode/commands/tail.md`:

   ```markdown
   ---
   description: Show the recent output of a Herdr tab (/tail <tab> [lines|all] [question])
   ---
   Terminal output captured from a Herdr tab:

   !`echo $ARGUMENTS | pwsh -NoProfile -File C:/Users/<usuario>/.claude/skills/tail/tail.ps1`

   User request: $ARGUMENTS

   - If the request is only the tab name and an optional line count or `all`, briefly summarize the output and point out errors, failures, or warnings.
   - Otherwise answer the request using this output as evidence.
   - If the output starts with `[tail]`, relay that message and the tabs it lists; do not guess another tab.
   ```

2. Reinicia OpenCode.
3. Prueba `/tail <una de tus pestañas>`: debería responder con un resumen de esa pestaña.

**Cómo funciona.** OpenCode ejecuta lo que está entre ``!` `` y `` ` `` antes de enviar el prompt
y pega su salida. `tail.ps1` toma la pestaña y la cantidad de líneas de la entrada estándar y descarta
el resto de las palabras, así que funciona tanto si OpenCode usa Bash como PowerShell o cmd.

> ⚠️ OpenCode pega el texto que escribes dentro del comando de shell. Si la pregunta tiene caracteres
> como `&`, `|`, `;`, `$` o comillas, el shell puede interpretarlos. En ese caso escribe solo
> `/tail <pestaña> [líneas]` y haz la pregunta en el mensaje siguiente.

OpenCode también lee `~/.claude/skills`, así que ve el skill `tail` de Claude Code, pero ahí su bloque
de ejecución no corre. Usa el comando.

## Kiro CLI, Pi y Antigravity: un skill compartido

Los tres usan el formato estándar de skills (`SKILL.md`), así que el mismo archivo sirve para todos.

1. Contenido de `SKILL.md`:

   ```markdown
   ---
   name: tail
   description: "Show the recent terminal output of another Herdr tab, resolved by tab name or prefix. Use when the user runs /tail or asks what another Herdr tab shows."
   ---

   # tail

   The user's request has the form `<tab> [lines|all] [question]`.

   1. Run this command with your shell tool, using the first one or two words of the request:

      pwsh -NoProfile -File C:/Users/<usuario>/.claude/skills/tail/tail.ps1 <tab> [lines|all]

      - `<tab>`: a tab label, a unique label prefix, `workspace/label`, or a tab id such as `w1:t2`.
      - `[lines]`: defaults to 100; `all` returns up to 1000 lines.
   2. If the output starts with `[tail]`, relay that message and the tabs it lists; do not guess another tab.
   3. If the request has no question, briefly summarize the output and point out errors, failures, or warnings.
   4. Otherwise answer the question using the output as evidence.
   ```

2. Guárdalo en la carpeta de cada agente:

   | Agente | Ruta | Para que lo detecte | Invocar |
   |---|---|---|---|
   | Kiro CLI | `~/.kiro/skills/tail/SKILL.md` | Reinicia `kiro-cli` | `/tail prueba` |
   | Pi | `~/.pi/agent/skills/tail/SKILL.md` | `/reload` | `/skill:tail prueba` |
   | Antigravity (`agy`) | `~/.gemini/config/skills/tail/SKILL.md` | `/skills reload` | `/tail prueba` |

3. Prueba la invocación: el agente debe ejecutar (o pedir permiso para ejecutar) `pwsh ... tail.ps1 ...`
   y responder con la salida.

**Por qué no en `~/.agents/skills/`.** Kiro CLI 3.7.1 y Pi también leen esa carpeta, pero OpenCode
también, y ahí chocaría con el skill `tail` de `~/.claude/skills`.

**Detalles por agente:**

- **Kiro IDE:** el skill también aparece como `/tail`, pero el IDE pasa el texto extra como contexto,
  no como argumentos.
- **Pi en Windows:** su herramienta de terminal usa Git Bash; el comando `pwsh ...` funciona igual.
- **Antigravity:** `~/.gemini/antigravity/skills` es un enlace a `~/.gemini/config/skills`, así que
  la App, el CLI y el IDE ven el mismo skill.

## Opcional: que la salida llegue antes que el modelo

Para que Kiro, Pi o Antigravity se comporten igual que Claude Code y OpenCode, cada uno ofrece un
mecanismo distinto. **Ninguno está probado todavía.**

| Agente | Mecanismo | Idea |
|---|---|---|
| Kiro | Hook al enviar el prompt (`~/.kiro/hooks/*.json`) | Lee el prompt en `USER_PROMPT`. Si empieza con `/tail`, ejecuta `tail.ps1` y lo que imprime se agrega al contexto. Más de 3000 caracteres se truncan. |
| Pi | Extensión TypeScript (`~/.pi/agent/extensions/tail.ts`) | `pi.registerCommand("tail", ...)` ejecuta `pwsh` con `pi.exec` y envía la salida con `pi.sendUserMessage`. |
| Antigravity | Hook `PreInvocation` (`~/.gemini/config/hooks.json`) | Lee `lastUserInput` del JSON de entrada y devuelve la salida en `injectSteps`. |

## Problemas frecuentes

| Mensaje o síntoma | Causa | Solución |
|---|---|---|
| `[tail] Not running inside a Herdr pane` | El agente no corre dentro de Herdr | Abre el agente en un pane de Herdr |
| `[tail] The herdr command was not found in PATH.` | `herdr` no está en el PATH del agente | Agrega `herdr` al PATH |
| `[tail] No tab matches '...'` y una lista | La pestaña no existe | Usa un nombre de la lista |
| `pwsh` no se reconoce | PowerShell 7 no está instalado o no está en el PATH | Instala PowerShell 7 |
| `/tail` no aparece | El agente no recargó sus comandos o skills | Reinicia o recarga (ver tablas) |

## Estado de verificación (2026-12-07)

- **Verificado:** `tail.ps1` con argumentos y por entrada estándar (en una línea o en varias, con
  palabras de más). Versiones instaladas: OpenCode 2.4.2, Kiro CLI 3.7.1, Pi 1.5.2.
- **Según la documentación oficial, sin probar en cada agente:** los archivos de comando y skill,
  cómo se invocan y los mecanismos opcionales.

## Fuentes

- OpenCode: [comandos](https://opencode.ai/docs/commands/), [skills](https://opencode.ai/docs/skills/)
- Kiro: [skills](https://kiro.dev/docs/skills/), [slash commands](https://kiro.dev/docs/reference/slash-commands/), [hooks](https://kiro.dev/docs/hooks/)
- Pi 1.5.2: [skills](https://unpkg.com/@earendil-works/pi-coding-agent@1.5.2/docs/skills.md), [extensiones](https://unpkg.com/@earendil-works/pi-coding-agent@1.5.2/docs/extensions.md), [Windows](https://unpkg.com/@earendil-works/pi-coding-agent@1.5.2/docs/windows.md)
- Antigravity: [skills](https://antigravity.google/docs/skills/), [hooks](https://antigravity.google/docs/hooks/)
