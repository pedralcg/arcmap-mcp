<#
.SYNOPSIS
    Levanta y vigila el tunel del MCP de ArcMap "siempre que sea necesario".

.DESCRIPTION
    El "tunel" es el socket entre el servidor MCP externo (Py3) y el puente que
    corre DENTRO de ArcMap (el add-in .NET, barra de herramientas arcmap-mcp).
    Este script:
      1. Prepara el entorno Py3 si falta: el venv de %LOCALAPPDATA%\arcmap-mcp\venv
         (el mismo que crea install.ps1) mas las dependencias de requirements.txt.
      2. Sondea el puente (127.0.0.1:27179) y, si no esta, espera con reintentos
         mostrando las instrucciones para arrancarlo dentro de ArcMap.
      3. Cuando el puente responde, hace un ping y muestra la version de ArcGIS.
      4. Con -Server, arranca ademas el servidor MCP externo (modo standalone /
         pruebas). En uso normal el servidor lo lanza TU CLIENTE MCP a partir del
         registro que deja install.ps1 en su configuracion, asi que basta con que
         el puente este vivo.

.PARAMETER Server
    Arranca el servidor MCP externo tras confirmar el puente.

.PARAMETER BridgeHost
    Host del puente. Default 127.0.0.1, y en la practica ese siempre.

    El add-in escucha SOLO en el loopback de su maquina y eso no se puede cambiar
    (decision de seguridad, ADR-006; McpServer.cs fija el bind a IPAddress.Loopback).
    Poner aqui la IP del otro equipo NO funciona: alli no hay nada escuchando en esa
    interfaz. Para un ArcMap remoto se monta un TUNEL, que termina en el 127.0.0.1
    del destino:

        ssh -L 27179:127.0.0.1:27179 <usuario>@<host>     # SSH
        tailscale ... + reenvio de puerto al loopback     # Tailscale

    y entonces este script se conecta a su propio extremo LOCAL del tunel. Solo hace
    falta tocar -BridgeHost si ese extremo local no es 127.0.0.1.

.PARAMETER Port
    Puerto del puente (default 27179).

.PARAMETER TimeoutSeconds
    Segundos maximos esperando al puente (0 = infinito). Default 0.

.EXAMPLE
    .\start-arcmap-mcp.ps1
    Vigila hasta que el puente este vivo y deja el tunel confirmado.

.EXAMPLE
    .\start-arcmap-mcp.ps1 -Server
    Igual, y ademas arranca el servidor MCP externo para pruebas locales.
#>
[CmdletBinding()]
param(
    [switch] $Server,
    [string] $BridgeHost = $env:ARCMAP_BRIDGE_HOST,
    [int]    $Port = 0,
    [int]    $TimeoutSeconds = 0
)

$ErrorActionPreference = "Stop"
$RepoDir = $PSScriptRoot
$SrcDir  = Join-Path $RepoDir "src"   # arcmap_mcp_server.py vive en src/
if (-not $BridgeHost) { $BridgeHost = "127.0.0.1" }
if ($Port -le 0) { $Port = if ($env:ARCMAP_BRIDGE_PORT) { [int]$env:ARCMAP_BRIDGE_PORT } else { 27179 } }

function Write-Section($txt) { Write-Host "`n=== $txt ===" -ForegroundColor Cyan }

# --- 1. Entorno Py3 -------------------------------------------------------- #
function Resolve-Python {
    # El venv vive FUERA de Drive (local, no sincronizado): son miles de
    # archivos regenerables que romperian la sincronizacion.
    $venvDir = Join-Path $env:LOCALAPPDATA "arcmap-mcp\venv"
    $venvPy = Join-Path $venvDir "Scripts\python.exe"
    if (Test-Path $venvPy) { return $venvPy }
    Write-Section "Preparando entorno Python 3 (venv local en $venvDir)"
    # Sin el operador ?? : solo existe en PowerShell 7 y este script tambien se
    # ejecuta con la 5.1 que trae Windows.
    $py = Get-Command py -ErrorAction SilentlyContinue
    if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
    # El python.exe de WindowsApps es el atajo que abre la Microsoft Store, no un Python
    # (P-11, revision 2026-12-09; install.ps1 ya lo filtraba).
    if ($py -and $py.Source -like '*\WindowsApps\*') { $py = $null }
    if (-not $py) {
        throw "No encuentro Python 3 en el PATH. Usa install.ps1, que ademas lo busca en QGIS y en ArcGIS Pro."
    }
    # El flag -3 solo existe en el launcher py.exe, no en python.exe
    $argsPy = if ($py.Name -eq "py.exe") { @('-3') } else { @() }
    # El paquete mcp exige 3.10: con otro, el venv se crea y el servidor muere al importar.
    $ver = & $py.Source @argsPy -c "import sys; print('%d.%d' % sys.version_info[:2])"
    if ($LASTEXITCODE -ne 0 -or [version]$ver -lt [version]'3.10') {
        throw "El Python 3 del PATH es $ver y hace falta 3.10 o mas. Usa install.ps1, que busca uno valido."
    }
    & $py.Source @argsPy -m venv $venvDir
    if ($LASTEXITCODE -ne 0) { throw "No se pudo crear el venv en $venvDir." }
    & $venvPy -m pip install --quiet --upgrade pip
    & $venvPy -m pip install --quiet --upgrade -r (Join-Path $RepoDir "requirements.txt")
    if ($LASTEXITCODE -ne 0) {
        throw "pip no pudo instalar las dependencias (requirements.txt). Mira el mensaje de arriba."
    }
    Write-Host "Entorno listo." -ForegroundColor Green
    return $venvPy
}

# --- 2. Sondeo del puente (sin dependencias, TcpClient .NET) ---------------- #
function Send-Bridge($cmdType) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $client.Connect($BridgeHost, $Port)
    } catch {
        $client.Dispose(); return $null
    }
    try {
        $stream = $client.GetStream()
        $payload = "{`"type`":`"$cmdType`",`"params`":{}}"
        $bytes = [Text.Encoding]::UTF8.GetBytes($payload)
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush()
        $buf = New-Object byte[] 16384
        $client.ReceiveTimeout = 5000
        Start-Sleep -Milliseconds 250
        $n = $stream.Read($buf, 0, $buf.Length)
        return [Text.Encoding]::UTF8.GetString($buf, 0, $n)
    } catch {
        return $null
    } finally {
        $client.Dispose()
    }
}

function Show-BridgeInstructions {
    Write-Host @"

  El puente NO esta activo en ${BridgeHost}:${Port}.
  Para levantarlo (dentro de ArcMap):
    1. Abre tu .mxd en ArcMap.
    2. Activa la barra de herramientas "arcmap-mcp" en
       Customize > Toolbars > arcmap-mcp. NO aparece sola: hay que
       activarla una vez y ArcMap recuerda donde la dejaste.
    3. Pulsa el boton "Iniciar MCP" (o pon el desplegable
       "Autoarranque" en SI para que se levante solo cada sesion).

    (El boton "Estado MCP" debe mostrar ACTIVO en ${BridgeHost}:${Port})
"@ -ForegroundColor Yellow
}

# --- 3. Bucle de vigilancia ------------------------------------------------- #
Write-Section "Tunel MCP ArcMap  ->  ${BridgeHost}:${Port}"
$venvPy = Resolve-Python

$deadline = if ($TimeoutSeconds -gt 0) { (Get-Date).AddSeconds($TimeoutSeconds) } else { $null }
$instructionsShown = $false
while ($true) {
    $resp = Send-Bridge "ping"
    if ($resp -and $resp.Contains('"pong"')) {
        Write-Host "`nPuente VIVO. Respuesta ping:" -ForegroundColor Green
        Write-Host "  $resp"
        break
    }
    if (-not $instructionsShown) { Show-BridgeInstructions; $instructionsShown = $true }
    if ($deadline -and (Get-Date) -gt $deadline) {
        throw "Timeout: el puente no aparecio en $TimeoutSeconds s."
    }
    Write-Host "  esperando al puente... (Ctrl+C para cancelar)" -ForegroundColor DarkGray
    Start-Sleep -Seconds 3
}

# --- 4. Arranque opcional del servidor MCP externo -------------------------- #
if ($Server) {
    Write-Section "Arrancando servidor MCP externo (stdio)"
    Write-Host "Esto es modo standalone / pruebas. Para uso normal registra el servidor en" -ForegroundColor DarkGray
    Write-Host "tu cliente MCP con install.ps1 (lo hace solo); a mano seria:" -ForegroundColor DarkGray
    Write-Host "  command: $venvPy" -ForegroundColor DarkGray
    Write-Host "  args:    [`"$(Join-Path $SrcDir 'arcmap_mcp_server.py')`"]" -ForegroundColor DarkGray
    & $venvPy (Join-Path $SrcDir "arcmap_mcp_server.py")
} else {
    Write-Section "Tunel confirmado"
    Write-Host "Listo. El cliente MCP ya puede usar las herramientas." -ForegroundColor Green
    Write-Host "Registro en la config de tu cliente MCP (install.ps1 lo deja puesto):" -ForegroundColor DarkGray
    Write-Host "  command: $venvPy"
    Write-Host "  args:    [`"$(Join-Path $SrcDir 'arcmap_mcp_server.py')`"]"
}
