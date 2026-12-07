# herdr-bt-server

Remote control for herdr from another device (for example a phone), over TCP/WiFi and Bluetooth.
It accepts newline-terminated JSON requests and runs the matching `herdr` CLI command.

## Run

```powershell
$env:HERDR_BT_TOKEN = "<shared secret, at least 16 characters>"
dotnet run --project herdr-bt-server              # TCP/WiFi + Bluetooth
dotnet run --project herdr-bt-server -- --tcp-only
dotnet run --project herdr-bt-server -- --bt-only
```

Generate a strong token:

```powershell
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
```

```bash
openssl rand -base64 24
```

| `HERDR_BT_TOKEN` | default mode | `--tcp-only` | `--bt-only` |
|---|---|---|---|
| unset, blank or shorter than 16 characters | Bluetooth only (TCP disabled, with a warning) | exits with code 1 | Bluetooth only |
| 16 characters or more | TCP + Bluetooth | TCP only | Bluetooth only |

## TCP/WiFi transport (port 7373)

- **TLS is mandatory.** The server speaks TLS 1.2 or 1.3 only; plaintext clients are disconnected.
- **Certificate pinning.** On first start the server creates a self-signed certificate and saves it to
  `%LOCALAPPDATA%\herdr-bt-server\tls-cert.pfx` (on Linux: `~/.local/share/herdr-bt-server/tls-cert.pfx`).
  The file holds the private key and is readable only by the current user.
  If it cannot be loaded, `--tcp-only` exits with code 1 and the default mode runs Bluetooth only.
  Every start prints its SHA-256 fingerprint:

  ```
  [TCP] TLS certificate SHA-256 fingerprint (pin it in the client): AB:CD:...
  ```

  The client must accept the certificate only when the SHA-256 of the certificate (DER bytes)
  matches that value. Do not rely on a certificate authority or on the host name.
  Delete the file to create a new certificate. Clients must then pin the new fingerprint.
- **Token.** Every request must include `"token"` with the value of `HERDR_BT_TOKEN`.
  The server removes it before logging or dispatching the request.
- **Failures.** A request without a valid token gets `{"ok":false,"error":"Unauthorized"}` and the connection is closed.
  After 5 failed attempts within 1 minute, the client's IP address is refused for 5 minutes with
  `{"ok":false,"error":"Too many failed attempts. Try again later."}`. A successful request clears the count.

## Bluetooth transport

The Bluetooth transport (RFCOMM, serial port profile UUID `00001101-0000-1000-8000-00805f9b34fb`) uses the same
JSON protocol without TLS or token. The listener does not require Bluetooth authentication or encryption,
so any nearby device that can open an RFCOMM connection to this computer can send requests.
Use `--tcp-only` when that is not acceptable.

## Protocol

One JSON object per line in each direction. Responses are `{"ok":true,"data":...}` or `{"ok":false,"error":"..."}`.

```json
{"token":"<HERDR_BT_TOKEN>","action":"send_text","pane_id":"w1:p2","text":"hello"}
```

| action | fields |
|---|---|
| `list_sessions`, `list_workspaces`, `list_panes`, `list_agents` | none |
| `list_tabs` | `workspace_id` (optional) |
| `focus_workspace` | `workspace_id` |
| `focus_tab` | `tab_id` |
| `focus_agent` | `pane_id` |
| `send_text` | `pane_id`, `text` |
| `run_command` | `pane_id`, `command` |
| `send_prompt` | `pane_id`, `prompt` |
| `attach_session` | `session` |

IDs and session names must be non-empty and must not start with `-`, because herdr would read them as flags.
Text, command and prompt values are passed to herdr as single arguments, exactly as sent.
No value may contain a NUL character.
